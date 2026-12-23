namespace Mux.Server.Runs
{
    using System;
    using System.Collections.Generic;
    using System.Net.WebSockets;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Runs;
    using Mux.Server.Exceptions;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.WebSockets;

    /// <summary>
    /// Bridges a WebSocket connection to a run's event stream. A client subscribes to a run (by run id or
    /// session id); the bridge replays the frames already emitted, then live-tails subsequent frames. Each
    /// frame is a canonical event envelope (identical to the headless JSONL contract), forwarded verbatim.
    /// Producers may also publish a run's frames into the hub over the same socket, and clients may answer
    /// tool-approval prompts.
    ///
    /// <para>The upgrade is authenticated before routing by <see cref="Security.LocalServerSecurity"/>: the API key as
    /// <c>Authorization: Bearer</c> (native clients, VS Code, the Mux Cloud forwarder) or a single-use
    /// <c>?ticket=</c> from <c>POST /v3.0/api/ws-tickets</c> (browsers, which cannot set the header). The key is never
    /// accepted in the URL. A refused upgrade gets one <c>error</c> frame (<c>Unauthorized</c>), is recorded in the
    /// audit log, and is closed with 1008 (policy violation). Error frames are <c>ErrorResponse</c> bodies with
    /// <c>eventType: "error"</c>.</para>
    /// </summary>
    public sealed class WebSocketBridge
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly RunRegistry _Runs;
        private readonly string _Version;
        private readonly Mux.Core.Cloud.CloudRoutePolicy? _Policy;
        private readonly ConfigEventBroadcaster? _ConfigEvents;
        private readonly Administration.ServerAdministration? _Admin;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="runs">The server's run registry.</param>
        /// <param name="version">Product version, announced on connect.</param>
        /// <param name="policy">Mux Cloud remote-approval policy; null allows every approval.</param>
        /// <param name="configEvents">Configuration change frames (<c>endpoints_changed</c>, <c>config_changed</c>) for
        /// sockets subscribed with <c>all: true</c>; null sends none.</param>
        /// <param name="admin">Administration state; refused upgrades are recorded in its audit log. Null records nothing.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="runs"/> is null.</exception>
        public WebSocketBridge(RunRegistry runs, string version, Mux.Core.Cloud.CloudRoutePolicy? policy = null, ConfigEventBroadcaster? configEvents = null, Administration.ServerAdministration? admin = null)
        {
            _Admin = admin;
            _Policy = policy;
            _ConfigEvents = configEvents;
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
            _Version = version ?? string.Empty;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Handles a WebSocket session for the lifetime of the connection.
        /// </summary>
        /// <param name="ctx">The upgrade HTTP context.</param>
        /// <param name="session">The WebSocket session.</param>
        public async Task HandleAsync(HttpContextBase ctx, WebSocketSession session)
        {
            if (ctx == null || session == null) return;

            SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
            bool relayed = RelayContext.IsRelayed(ctx);

            string requestId = Security.LocalServerSecurity.StateOf(ctx)?.RequestId ?? string.Empty;
            if (!Authorized(ctx))
            {
                // One ErrorResponse frame, then a policy-violation close (1008), recorded in the audit log.
                Security.AuthTelemetry.Deny(Mux.Core.Observability.MuxAuthTelemetry.ReasonUnauthenticated);
                await SafeSendAsync(session, sendLock, ErrorFrame(ErrorCodes.Unauthorized, "Authentication required.", requestId, null), ctx.Token).ConfigureAwait(false);
                if (_Admin?.Audit != null) await _Admin.Audit.RecordWebSocketDenialAsync(ctx, DenialReason(ctx), ctx.Token).ConfigureAwait(false);
                try { await session.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Authentication required.", ctx.Token).ConfigureAwait(false); } catch (Exception) { }
                sendLock.Dispose();
                return;
            }

            await SafeSendAsync(session, sendLock, ConnectedFrame(), ctx.Token).ConfigureAwait(false);

            object gate = new object();
            List<RunHandle> attached = new List<RunHandle>();
            List<RunSubscription> subscriptions = new List<RunSubscription>();
            List<Task> pumps = new List<Task>();
            RunHandle? approvalTarget = null;
            bool subscribed = false;
            Action<RunHandle>? watcher = null;
            Action<string>? sessionsListener = null;
            Action<string>? transcriptListener = null;
            Action<SessionRewoundNotice>? rewindListener = null;
            Action<string>? configListener = null;

            void Attach(RunHandle handle, bool closeOnComplete)
            {
                RunSubscription sub = handle.Subscribe();
                lock (gate)
                {
                    attached.Add(handle);
                    subscriptions.Add(sub);
                    if (approvalTarget == null || !handle.IsTerminal)
                    {
                        approvalTarget = handle;
                    }

                    pumps.Add(Task.Run(() => PumpAsync(session, sendLock, sub, ctx.Token, closeOnComplete)));
                }
            }

            try
            {
                await foreach (WebSocketMessage message in session.ReadMessagesAsync(ctx.Token).ConfigureAwait(false))
                {
                    if (message.MessageType != WebSocketMessageType.Text || string.IsNullOrWhiteSpace(message.Text))
                    {
                        continue;
                    }

                    ClientFrame? frame = TryParse(message.Text);
                    if (frame == null)
                    {
                        await SafeSendAsync(session, sendLock, ErrorFrame(ErrorCodes.BadRequest, "The frame is not a JSON object with an action.", requestId, null), ctx.Token).ConfigureAwait(false);
                        continue;
                    }

                    string action = (frame.Action ?? string.Empty).ToLowerInvariant();
                    if (action == "notify")
                    {
                        // A surface signalled an out-of-band conversation-list change (rename/duplicate/delete).
                        _Runs.NotifySessionsChanged(frame.SessionId ?? string.Empty);
                    }
                    else if (action == "notify_transcript")
                    {
                        // An in-process surface persisted a turn to a session without driving a run through this
                        // hub. Tell session-scoped viewers to reload the transcript, and refresh the list too
                        // (the session's updated time and ordering changed).
                        string changed = frame.SessionId ?? string.Empty;
                        _Runs.NotifyTranscriptChanged(changed);
                        _Runs.NotifySessionsChanged(changed);
                    }
                    else if (action == "notify_rewound")
                    {
                        // An in-process surface cut a session's conversation back (/retry, /undo --conversation).
                        // session_rewound reaches the session's viewers, then transcript_changed and sessions_changed.
                        _Runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = frame.SessionId ?? string.Empty, MessageCount = frame.MessageCount, RemovedCount = frame.RemovedCount, FilesRestored = frame.FilesRestored });
                    }
                    else if (action == "subscribe" && frame.All && sessionsListener == null)
                    {
                        // Global list-change notifications: refresh a surface's conversation list whenever any
                        // run completes or a surface signals a change. Independent of any run subscription.
                        sessionsListener = sid => { _ = SafeSendAsync(session, sendLock, SessionsChangedFrame(sid), ctx.Token); };
                        _Runs.AddSessionsListener(sessionsListener);

                        // Configuration changes (endpoints_changed, config_changed) ride the same global subscription.
                        configListener = frameText => { _ = SafeSendAsync(session, sendLock, frameText, ctx.Token); };
                        _ConfigEvents?.AddListener(configListener);
                    }
                    else if (action == "subscribe" && !subscribed)
                    {
                        if (!string.IsNullOrWhiteSpace(frame.RunId))
                        {
                            // Run-scoped: attach to exactly this run and close the socket when it ends.
                            if (_Runs.TryGet(frame.RunId!, out RunHandle? runHandle) && runHandle != null)
                            {
                                subscribed = true;
                                Attach(runHandle, closeOnComplete: true);
                            }
                            else
                            {
                                await SafeSendAsync(session, sendLock, ErrorFrame(ErrorCodes.NotFound, "No run matched the subscription.", requestId, null), ctx.Token).ConfigureAwait(false);
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(frame.SessionId))
                        {
                            // Session-scoped ("mirror on by default"): attach to any run already in flight for
                            // the session, and to future runs as they start — without erroring when the session
                            // is idle. The socket stays open across runs until the client disconnects.
                            subscribed = true;
                            string targetSession = frame.SessionId!;
                            foreach (RunHandle existing in _Runs.FindBySession(targetSession))
                            {
                                Attach(existing, closeOnComplete: false);
                            }

                            watcher = h =>
                            {
                                if (string.Equals(h.SessionId, targetSession, StringComparison.Ordinal))
                                {
                                    Attach(h, closeOnComplete: false);
                                }
                            };
                            _Runs.RunRegistered += watcher;

                            // Also reload on a transcript change that carried no run through this hub — an
                            // in-process surface's turn, or a bare session upsert. This is the signal a viewer
                            // needs when the writer did not stream a run here.
                            transcriptListener = sid =>
                            {
                                if (string.Equals(sid, targetSession, StringComparison.Ordinal))
                                {
                                    _ = SafeSendAsync(session, sendLock, TranscriptChangedFrame(sid), ctx.Token);
                                }
                            };
                            _Runs.AddTranscriptListener(transcriptListener);

                            // A rewind (a shorter conversation) is announced before its transcript_changed.
                            rewindListener = notice =>
                            {
                                if (string.Equals(notice.SessionId, targetSession, StringComparison.Ordinal))
                                {
                                    _ = SafeSendAsync(session, sendLock, notice.ToFrameJson(), ctx.Token);
                                }
                            };
                            _Runs.AddRewindListener(rewindListener);
                        }
                    }
                    else if (action == "approve" && _Policy != null && !_Policy.AllowsApprovalDecision(relayed))
                    {
                        Security.AuthTelemetry.Deny(Mux.Core.Observability.MuxAuthTelemetry.ReasonRemoteToolApprovalDisabled);
                        await SafeSendAsync(session, sendLock, ErrorFrame(ErrorCodes.Forbidden, "This machine does not accept tool approvals through Mux Cloud (cloud.allowRemoteToolApproval is false).", requestId, "remote_approval_off"), ctx.Token).ConfigureAwait(false);
                    }
                    else if (action == "approve")
                    {
                        // Resolve on the run the client names. Without a run id, fall back to the most recently
                        // attached non-terminal run (the original behavior).
                        RunHandle? target = null;
                        if (!string.IsNullOrWhiteSpace(frame.RunId) && _Runs.TryGet(frame.RunId!, out RunHandle? named) && named != null)
                        {
                            target = named;
                        }
                        else if (string.IsNullOrWhiteSpace(frame.RunId))
                        {
                            target = approvalTarget;
                        }

                        target?.ResolveApproval(frame.ToolCallId ?? string.Empty, NormalizeDecision(frame.Decision));
                    }
                    else if (action == "answer")
                    {
                        // Answer an ask_user question. Questions have no side effects of their own, so the remote
                        // approval switch does not gate them.
                        RunHandle? target = null;
                        if (!string.IsNullOrWhiteSpace(frame.RunId) && _Runs.TryGet(frame.RunId!, out RunHandle? named) && named != null)
                        {
                            target = named;
                        }
                        else if (string.IsNullOrWhiteSpace(frame.RunId))
                        {
                            target = approvalTarget;
                        }

                        target?.ResolveQuestion(frame.QuestionId ?? string.Empty, Mux.Server.Routes.ChatEventMapper.ToResponse(frame.Answers, frame.Other, frame.Skip));
                    }
                    else if (action == "publish" && !string.IsNullOrEmpty(frame.RunId))
                    {
                        // A producer (a run driven in another process) is streaming its events into this hub so
                        // subscribers on any surface can observe them. The first frame materializes the run.
                        RunHandle materialized = _Runs.GetOrCreate(frame.RunId!, frame.SessionId ?? string.Empty, frame.EndpointName ?? string.Empty, frame.Model ?? string.Empty);
                        if (!string.IsNullOrEmpty(frame.Frame))
                        {
                            materialized.ApplyEnvelope(frame.Frame);
                        }
                    }
                    else if (action == "steer")
                    {
                        // Same rules as POST /v3.0/api/runs/{runId}/steer; a refusal comes back as an error frame.
                        try
                        {
                            new Mux.Server.Routes.RunSteerRoutes(_Runs).Post(frame.RunId ?? string.Empty, frame.Text, "websocket");
                        }
                        catch (MuxApiException ex)
                        {
                            await SafeSendAsync(session, sendLock, ErrorFrame(ex.ErrorCode, ex.Message, requestId, ex.DetailCode), ctx.Token).ConfigureAwait(false);
                        }
                    }
                    else if (action != "subscribe" && action != "approve" && action != "publish")
                    {
                        await SafeSendAsync(session, sendLock, ErrorFrame(ErrorCodes.BadRequest, "Unknown action '" + action + "'.", requestId, null), ctx.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Connection closed.
            }
            catch (Exception)
            {
                // Best-effort: a transport fault ends the session.
            }
            finally
            {
                if (watcher != null)
                {
                    _Runs.RunRegistered -= watcher;
                }

                if (sessionsListener != null)
                {
                    _Runs.RemoveSessionsListener(sessionsListener);
                }

                if (transcriptListener != null)
                {
                    _Runs.RemoveTranscriptListener(transcriptListener);
                }

                if (rewindListener != null)
                {
                    _Runs.RemoveRewindListener(rewindListener);
                }

                if (configListener != null)
                {
                    _ConfigEvents?.RemoveListener(configListener);
                }

                List<RunHandle> attachedSnapshot;
                List<RunSubscription> subscriptionsSnapshot;
                List<Task> pumpsSnapshot;
                lock (gate)
                {
                    attachedSnapshot = new List<RunHandle>(attached);
                    subscriptionsSnapshot = new List<RunSubscription>(subscriptions);
                    pumpsSnapshot = new List<Task>(pumps);
                }

                for (int i = 0; i < attachedSnapshot.Count && i < subscriptionsSnapshot.Count; i++)
                {
                    attachedSnapshot[i].Unsubscribe(subscriptionsSnapshot[i]);
                }

                foreach (Task pump in pumpsSnapshot)
                {
                    try { await pump.ConfigureAwait(false); } catch (Exception) { }
                }

                sendLock.Dispose();
            }
        }

        #endregion

        #region Private-Methods

        // Replays the subscription's buffered frames, then live-tails until the run ends, forwarding each
        // frame verbatim. When closeOnComplete is true (a single run-scoped subscription) the socket is closed
        // once the run ends so the inbound read loop unblocks; when false (a session-scoped subscription that
        // may span several runs) the socket is left open for the next run.
        private async Task PumpAsync(WebSocketSession session, SemaphoreSlim sendLock, RunSubscription subscription, CancellationToken token, bool closeOnComplete)
        {
            try
            {
                foreach (string replayed in subscription.Replay)
                {
                    await SafeSendAsync(session, sendLock, replayed, token).ConfigureAwait(false);
                }

                while (await subscription.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    while (subscription.Reader.TryRead(out string? frame))
                    {
                        if (frame != null)
                        {
                            await SafeSendAsync(session, sendLock, frame, token).ConfigureAwait(false);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Connection closed.
            }
            catch (Exception)
            {
                // Best-effort tail.
            }

            if (closeOnComplete)
            {
                try { await session.CloseAsync(WebSocketCloseStatus.NormalClosure, "run ended", token).ConfigureAwait(false); } catch (Exception) { }
            }
        }

        private static bool Authorized(HttpContextBase ctx)
        {
            Security.RequestContext? state = Security.LocalServerSecurity.StateOf(ctx);
            return state != null && state.Authenticated;
        }

        private static async Task SafeSendAsync(WebSocketSession session, SemaphoreSlim sendLock, string text, CancellationToken token)
        {
            await sendLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await session.SendTextAsync(text, token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best-effort — the connection may already be gone.
            }
            finally
            {
                sendLock.Release();
            }
        }

        private static ClientFrame? TryParse(string text)
        {
            try
            {
                return JsonSerializer.Deserialize<ClientFrame>(text, _JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string NormalizeDecision(string? decision)
        {
            return Mux.Core.Approvals.ApprovalResponseParser.NormalizeRemote(decision);
        }

        private string ConnectedFrame()
        {
            return "{\"eventType\":\"server_connected\",\"product\":\"mux\",\"version\":" + JsonSerializer.Serialize(_Version) + "}";
        }

        private static string SessionsChangedFrame(string sessionId)
        {
            return "{\"eventType\":\"sessions_changed\",\"sessionId\":" + JsonSerializer.Serialize(sessionId ?? string.Empty) + "}";
        }

        private static string TranscriptChangedFrame(string sessionId)
        {
            return "{\"eventType\":\"transcript_changed\",\"sessionId\":" + JsonSerializer.Serialize(sessionId ?? string.Empty) + "}";
        }

        // An ErrorResponse with the error eventType: { eventType, code, message, requestId, reason? }.
        private static string ErrorFrame(string code, string message, string requestId, string? reason)
        {
            JsonObject frame = new JsonObject
            {
                ["eventType"] = "error",
                ["code"] = code,
                ["message"] = message,
                ["requestId"] = requestId
            };
            if (reason != null) frame["reason"] = reason;
            return frame.ToJsonString();
        }

        private static string DenialReason(HttpContextBase ctx)
        {
            bool presented = !string.IsNullOrEmpty(ctx.Request.Headers?["Authorization"]) || !string.IsNullOrEmpty(ctx.Request.Query?.Elements?["ticket"]);
            return presented ? "invalid_credential" : "missing_credential";
        }

        #endregion
    }
}
