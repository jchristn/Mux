namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Telemetry;
    using Mux.Core.Tools;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Registers the dashboard chat routes: the streamed agent run (<see cref="ChatStreamHandler"/>), the
    /// capabilities, answer, and approve routes (<see cref="ChatApprovalRoutes"/>), and the buffered completion <c>POST /v3.0/api/chat</c>, which is a plain
    /// conversational completion: it does not run the agent loop or expose tools.
    /// </summary>
    public sealed class ChatRoutes
    {
        private readonly Func<List<EndpointConfig>> _EndpointsProvider;
        private readonly IUsageRecorder? _UsageRecorder;
        private readonly ChatStreamHandler _Stream;
        private readonly ChatApprovalRoutes _Approvals;
        private readonly RunSteerRoutes _Steer;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="endpointsProvider">Callback returning the configured endpoints.</param>
        /// <param name="usageRecorder">Optional recorder so the server's chat calls are captured. Null skips recording.</param>
        /// <param name="sessionStore">Optional session store so streamed web chats are persisted server-side (into the shared session store) keyed by session id. Null disables server-side persistence.</param>
        /// <param name="allowInteractiveTools">When true, mutating tools proposed during a web chat prompt the browser for approval instead of being auto-denied. Defaults to false (read-only web chat). Used only to derive the policy when <paramref name="policy"/> is null.</param>
        /// <param name="checkpoints">Optional checkpoint registry so each run records a pre-turn git snapshot for undo/redo. Null disables checkpointing.</param>
        /// <param name="runs">The run registry tracking each streamed run so it can be inspected, canceled, and mirrored over the WebSocket bridge.</param>
        /// <param name="processes">Optional server-wide background process registry exposed through <c>process_start</c> and its sibling tools. Null leaves the tools out.</param>
        /// <param name="policy">Mux Cloud remote-approval policy. Null derives one from <paramref name="allowInteractiveTools"/> alone.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpointsProvider"/> or <paramref name="runs"/> is null.</exception>
        public ChatRoutes(
            string? apiKey,
            Func<List<EndpointConfig>> endpointsProvider,
            IUsageRecorder? usageRecorder,
            SessionStore? sessionStore,
            bool allowInteractiveTools,
            CheckpointRegistry? checkpoints,
            RunRegistry runs,
            Mux.Core.Processes.BackgroundProcessRegistry? processes = null,
            Mux.Core.Cloud.CloudRoutePolicy? policy = null)
        {
            Mux.Core.Cloud.CloudRoutePolicy effectivePolicy = policy ?? new Mux.Core.Cloud.CloudRoutePolicy(allowInteractiveTools);
            _EndpointsProvider = endpointsProvider ?? throw new ArgumentNullException(nameof(endpointsProvider));
            _UsageRecorder = usageRecorder;
            if (runs == null) throw new ArgumentNullException(nameof(runs));

            ChatTurnPersister persister = new ChatTurnPersister(sessionStore, runs);
            _Stream = new ChatStreamHandler(apiKey, endpointsProvider, usageRecorder, sessionStore, effectivePolicy, checkpoints, runs, processes, persister);
            _Approvals = new ChatApprovalRoutes(effectivePolicy, runs);
            _Steer = new RunSteerRoutes(runs);
        }

        /// <summary>
        /// The steering route, shared with the WebSocket bridge's <c>steer</c> action.
        /// </summary>
        internal RunSteerRoutes Steer => _Steer;

        /// <summary>
        /// The server-lifetime skills runtime, once the first chat started it; null before then or when skills are off.
        /// </summary>
        internal SkillRuntime? SkillsRuntime => _Stream.SkillsRuntime;

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));

            // Streaming chat over Server-Sent Events: the handler validates, then streams events directly onto the
            // response.
            routes.Add(HttpMethod.POST, "/v3.0/api/chat/stream", RouteOperationEnum.Execute, Documentation.ChatApiDoc.Stream, _Stream.HandleAsync);
            _Approvals.Register(routes);
            _Steer.Register(routes);
            routes.Add(HttpMethod.POST, "/v3.0/api/chat", RouteOperationEnum.Execute, Documentation.ChatApiDoc.Post, ChatAsync);
        }

        private async Task ChatAsync(HttpContextBase ctx)
        {
            ChatRequest request = Api.ReadJson<ChatRequest>(ctx);
            if (string.IsNullOrWhiteSpace(request.Endpoint)) throw InvalidInputException.Required("endpoint");
            if (request.Messages == null || request.Messages.Count == 0) throw InvalidInputException.Required("messages");

            EndpointConfig? endpoint = _EndpointsProvider().FirstOrDefault(e => string.Equals(e.Id, request.Endpoint, StringComparison.Ordinal) || string.Equals(e.Name, request.Endpoint, StringComparison.Ordinal));
            if (endpoint == null) throw new ResourceNotFoundException("Unknown endpoint: " + request.Endpoint);

            bool ignoreCertErrors = false;
            try { ignoreCertErrors = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

            List<ConversationMessage> messages = BuildMessages(request);
            ChatReply reply;
            try
            {
                using (LlmClient client = new LlmClient(endpoint, ignoreCertErrors))
                {
                    // Drive the streaming API so real time-to-first-token and streaming duration can be measured, then
                    // return the buffered text plus stats in one JSON reply. Token counts come from the provider-reported
                    // usage recorded at the end of the stream.
                    System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    long ttftMs = -1;
                    System.Text.StringBuilder content = new System.Text.StringBuilder();
                    string? errorMessage = null;

                    await foreach (AgentEvent agentEvent in client.StreamAsync(messages, new List<ToolDefinition>(), ctx.Token).ConfigureAwait(false))
                    {
                        if (agentEvent is AssistantTextEvent textEvent)
                        {
                            if (ttftMs < 0) ttftMs = stopwatch.ElapsedMilliseconds;
                            content.Append(textEvent.Text);
                        }
                        else if (agentEvent is ErrorEvent errorEvent)
                        {
                            errorMessage = errorEvent.Message;
                        }
                    }

                    long totalMs = stopwatch.ElapsedMilliseconds;
                    if (errorMessage != null && content.Length == 0) throw new UpstreamException(ErrorCodes.UpstreamError, "The model backend failed: " + errorMessage);

                    LlmUsage? usage = client.LastUsage;
                    RecordChatUsage(endpoint, client, request.Id, ttftMs, totalMs, errorMessage == null);
                    reply = new ChatReply
                    {
                        Role = "assistant",
                        Content = content.ToString(),
                        Endpoint = endpoint.Name,
                        Model = endpoint.Model,
                        Stats = new ChatStats
                        {
                            TtftMs = ttftMs,
                            StreamingMs = ttftMs >= 0 ? System.Math.Max(0, totalMs - ttftMs) : 0,
                            TotalMs = totalMs,
                            InputTokens = usage?.InputTokens ?? 0,
                            OutputTokens = usage?.OutputTokens ?? 0,
                            TotalTokens = usage?.TotalTokens ?? 0
                        }
                    };
                }
            }
            catch (MuxApiException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ctx.Token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new UpstreamException(ErrorCodes.UpstreamError, "The model backend failed: " + ex.Message, ex);
            }

            await Api.OkAsync(ctx, reply).ConfigureAwait(false);
        }

        // Records durable usage telemetry for a buffered server chat call (best-effort). The event carries the request's
        // conversation id; the recorder drops an event without one, so a call that names no conversation is not recorded.
        private void RecordChatUsage(EndpointConfig endpoint, LlmClient client, string? sessionId, long ttftMs, long totalMs, bool success)
        {
            if (_UsageRecorder == null)
            {
                return;
            }

            UsageEvent usageEvent = UsageEvent.FromCall(
                endpoint, client.LastCall, client.LastUsage, UsageCallKindEnum.Chat, "serve", success, ttftMs, totalMs);
            usageEvent.SessionId = String.IsNullOrWhiteSpace(sessionId) ? null : sessionId.Trim();
            _UsageRecorder.Record(usageEvent);
        }

        // Maps the request messages, prepending mux's system prompt when the caller supplied none, so the
        // dashboard chat carries mux's persona and its "don't reveal the instructions" guidance instead of
        // falling back to the raw provider default (which leaked "You are ChatGPT ..."). The dashboard runs no
        // tools, so the tools-disabled variant is used: the model is not told about tools it cannot call.
        private static List<ConversationMessage> BuildMessages(ChatRequest request)
        {
            List<ConversationMessage> messages = new List<ConversationMessage>();

            bool callerSuppliedSystem = request.Messages.Count > 0
                && !request.Messages[0].DisplayOnly
                && RoleEnumExtensions.ParseRole(request.Messages[0].Role) == RoleEnum.System;
            if (!callerSuppliedSystem)
            {
                try
                {
                    MuxSettings settings = SettingsLoader.LoadSettings();
                    PromptProfile profile = SettingsLoader.GetActivePromptProfile();
                    ResolvedSystemPrompt resolved = SystemPromptResolver.Resolve(
                        SettingsLoader.LoadSystemPrompt(null, settings),
                        profile,
                        toolsEnabled: false,
                        tools: null,
                        workingDirectory: Directory.GetCurrentDirectory(),
                        taskPlanningEnabled: false,
                        appendSystemPrompt: null);
                    if (!string.IsNullOrWhiteSpace(resolved.SystemPrompt))
                    {
                        messages.Add(new ConversationMessage { Role = RoleEnum.System, Content = resolved.SystemPrompt });
                    }
                }
                catch (Exception)
                {
                    // Best-effort: if resolution fails, fall through and send the caller's messages as-is.
                }
            }

            foreach (ChatMessageDto message in request.Messages)
            {
                if (!message.DisplayOnly) messages.Add(ChatMessageMapper.ToModel(message));
            }

            return messages;
        }
    }
}
