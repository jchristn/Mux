namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Cloud;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Telemetry;
    using Mux.Core.Tools;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Runs a streamed dashboard chat (<c>POST /v3.0/api/chat/stream</c>): validates the request, resolves the
    /// run's working directory and system prompt, runs the agent loop, and streams its events to the client as
    /// Server-Sent Events, then persists the turn. Owns the server-lifetime MCP and skills runtimes, started on the
    /// first streamed chat. Thread-safe; one instance serves every request.
    /// </summary>
    internal sealed class ChatStreamHandler
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly string? _ApiKey;
        private readonly Func<List<EndpointConfig>> _EndpointsProvider;
        private readonly IUsageRecorder? _UsageRecorder;
        private readonly SessionStore? _SessionStore;
        private readonly CloudRoutePolicy _Policy;
        private readonly CheckpointRegistry? _Checkpoints;
        private readonly RunRegistry _Runs;
        private readonly Mux.Core.Processes.BackgroundProcessRegistry? _Processes;
        private readonly ChatTurnPersister _Persister;

        // Server-lifetime tool runtimes, created lazily on the first chat so MCP servers are connected once
        // and reused across requests. Not disposed: they live for the server process.
        private readonly object _ToolSync = new object();
        private McpRuntime? _Mcp;
        private SkillRuntime? _Skills;
        private bool _ToolsInitialized;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="endpointsProvider">Callback returning the configured endpoints.</param>
        /// <param name="usageRecorder">Optional usage recorder handed to the agent loop. Null skips recording.</param>
        /// <param name="sessionStore">Optional session store used to resolve a session's working directory and native xAI history. Null skips both.</param>
        /// <param name="policy">Mux Cloud remote-approval policy deciding whether a caller gets interactive approvals.</param>
        /// <param name="checkpoints">Optional checkpoint registry recording a pre-turn git snapshot. Null disables checkpointing.</param>
        /// <param name="runs">The run registry tracking each streamed run.</param>
        /// <param name="processes">Optional background process registry exposed as tools. Null leaves the tools out.</param>
        /// <param name="persister">Persists each completed turn.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpointsProvider"/>, <paramref name="policy"/>,
        /// <paramref name="runs"/>, or <paramref name="persister"/> is null.</exception>
        internal ChatStreamHandler(
            string? apiKey,
            Func<List<EndpointConfig>> endpointsProvider,
            IUsageRecorder? usageRecorder,
            SessionStore? sessionStore,
            CloudRoutePolicy policy,
            CheckpointRegistry? checkpoints,
            RunRegistry runs,
            Mux.Core.Processes.BackgroundProcessRegistry? processes,
            ChatTurnPersister persister)
        {
            _ApiKey = apiKey;
            _EndpointsProvider = endpointsProvider ?? throw new ArgumentNullException(nameof(endpointsProvider));
            _UsageRecorder = usageRecorder;
            _SessionStore = sessionStore;
            _Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _Checkpoints = checkpoints;
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
            _Processes = processes;
            _Persister = persister ?? throw new ArgumentNullException(nameof(persister));
        }

        /// <summary>
        /// The server-lifetime skills runtime, once the first chat started it; null before then or when skills are off.
        /// </summary>
        internal SkillRuntime? SkillsRuntime => _Skills;

        /// <summary>
        /// Handle one streamed chat request. Validation failures are answered as JSON errors before the response
        /// switches to Server-Sent Events; after that, failures are reported as <c>error</c> or <c>canceled</c>
        /// events. The run is canceled by the request token (client disconnect) or an explicit run cancel.
        /// </summary>
        /// <param name="ctx">The request context.</param>
        /// <returns>A task that completes when the response is finished.</returns>
        internal async Task HandleAsync(HttpContextBase ctx)
        {
            ChatRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<ChatRequest>(ctx.Request.DataAsString ?? string.Empty, _JsonOptions);
            }
            catch (Exception)
            {
                await Http.Api.SendErrorAsync(ctx, 400, "BadRequest", "Request body is not valid JSON.").ConfigureAwait(false);
                return;
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Endpoint) || request.Messages == null || request.Messages.Count == 0)
            {
                await Http.Api.SendErrorAsync(ctx, 400, "BadRequest", "'endpoint' and a non-empty 'messages' array are required.").ConfigureAwait(false);
                return;
            }

            EndpointConfig? endpoint = _EndpointsProvider().FirstOrDefault(e => string.Equals(e.Id, request.Endpoint, StringComparison.Ordinal) || string.Equals(e.Name, request.Endpoint, StringComparison.Ordinal));
            if (endpoint == null)
            {
                await Http.Api.SendErrorAsync(ctx, 404, "NotFound", "Unknown endpoint: " + request.Endpoint).ConfigureAwait(false);
                return;
            }

            EnsureToolRuntimes();

            MuxSettings settings;
            try { settings = SettingsLoader.LoadSettings(); } catch (Exception) { settings = new MuxSettings(); }

            // Split the message array into prior history + the newest user prompt (the agent loop appends the
            // prompt itself). The dashboard always sends the user's new message last.
            List<ConversationMessage> history = new List<ConversationMessage>();
            for (int i = 0; i < request.Messages.Count - 1; i++)
            {
                ChatMessageDto m = request.Messages[i];
                history.Add(ChatMessageMapper.ToModel(m));
            }
            string prompt = request.Messages[request.Messages.Count - 1].Content ?? string.Empty;

            bool toolsEnabled = endpoint.Quirks?.SupportsTools ?? true;
            List<ToolDefinition> builtInTools = new BuiltInToolRegistry(settings).GetToolDefinitions();

            // Resolve the session id up front (minting one when the caller sent none) so the run is tagged,
            // the server can persist it, and the caller can adopt it from the terminal "done" event.
            string sessionId = string.IsNullOrWhiteSpace(request.Id) ? Guid.NewGuid().ToString("N") : request.Id!.Trim();

            // Resolve the directory the run's tools execute in: an explicit request value (which must exist),
            // else the persisted session's working directory, else the server's current directory. This lets
            // an editor or automation run mux against a specific workspace rather than wherever the server was
            // launched. Validated before switching to SSE so a bad path returns a clean 400, not a stream.
            string runDirectory = Directory.GetCurrentDirectory();
            if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
            {
                if (!Directory.Exists(request.WorkingDirectory))
                {
                    await Http.Api.SendErrorAsync(ctx, 400, "BadRequest", "workingDirectory does not exist: " + request.WorkingDirectory).ConfigureAwait(false);
                    return;
                }

                runDirectory = request.WorkingDirectory!;
            }
            else if (_SessionStore != null)
            {
                try
                {
                    SessionSnapshot? existingSession = await _SessionStore.LoadAsync(sessionId, ctx.Token).ConfigureAwait(false);
                    if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.WorkingDirectory) && Directory.Exists(existingSession.WorkingDirectory))
                    {
                        runDirectory = existingSession.WorkingDirectory;
                    }
                }
                catch (Exception)
                {
                    // Fall back to the server's current directory.
                }
            }

            // Native xAI continuation must use the complete persisted transcript, including function
            // outputs and encrypted reasoning that display-only clients may omit from their history.
            if (endpoint.AdapterType == AdapterTypeEnum.XAi && _SessionStore != null && !string.IsNullOrWhiteSpace(request.Id))
            {
                SessionSnapshot? prior = await _SessionStore.LoadAsync(sessionId, ctx.Token).ConfigureAwait(false);
                if (prior != null && string.Equals(prior.EndpointName, endpoint.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(prior.Model, endpoint.Model, StringComparison.Ordinal)
                    && prior.ConversationHistory.Exists(m => m.ProviderState.HasValue))
                {
                    history = prior.ConversationHistory.Where(m => m.Role != RoleEnum.System || m.DisplayOnly).ToList();
                }
            }

            ResolvedSystemPrompt resolved = SystemPromptResolver.Resolve(
                SettingsLoader.LoadSystemPrompt(null, settings),
                SettingsLoader.GetActivePromptProfile(),
                toolsEnabled,
                builtInTools,
                runDirectory,
                settings.TaskPlanningEnabled,
                null,
                ProjectInstructionsLoader.LoadForSettings(settings, runDirectory));

            // The run's one id: the hub registers the run under it and the loop stamps it on its own events
            // (AgentLoopOptions.RunId), so run_accepted, the run envelopes, approvals, questions, and the run routes
            // all name the run alike. The handle's token is linked to the request token, so a client disconnect and
            // an explicit cancel both stop the run.
            string runId = Guid.NewGuid().ToString("N");
            RunHandle runHandle = _Runs.Create(runId, sessionId, endpoint.Name, endpoint.Model, ctx.Token);
            SteeringInbox steering = new SteeringInbox();
            runHandle.Steering = steering;
            List<RunSteeredEvent> steered = new List<RunSteeredEvent>();

            // Everything validated: switch the response into Server-Sent Events mode and stream.
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            ctx.Response.ServerSentEvents = true;

            // Announce the run/session ids first so the client can address the run (cancel, WS subscribe).
            await ctx.Response.SendEvent(ChatEventMapper.ToRunEvent("run_accepted", runId, sessionId), false, ctx.Token).ConfigureAwait(false);

            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            long ttftMs = -1;
            System.Text.StringBuilder content = new System.Text.StringBuilder();
            System.Text.StringBuilder thinking = new System.Text.StringBuilder();
            RunCompletedEvent? runCompleted = null;
            string? errorMessage = null;
            string? errorCode = null;

            try
            {
                AgentLoopOptions options = new AgentLoopOptions(endpoint)
                {
                    ConversationHistory = history,
                    SystemPrompt = resolved.SystemPrompt,
                    CompactionSystemPrompt = resolved.CompactionSystemPrompt,
                    // Read-only tools auto-run under AutoSafe. By default anything that would prompt (mutating
                    // tools like write_file / run_process) is denied so a web chat can never mutate the host.
                    // When the server was started with interactive web tools enabled, such tools instead
                    // prompt the browser for approval over the SSE channel.
                    ApprovalPolicy = ApprovalPolicyEnum.AutoSafe,
                    PlanMode = request.PlanMode,
                    PromptUserFunc = _ => Task.FromResult("n"),
                    // Interactive approvals: on with --allow-tools, and while Mux Cloud is connected with remote
                    // approval allowed. A relayed run follows cloud.allowRemoteToolApproval (CloudRoutePolicy).
                    // AutoApproveTools answers those prompts with "approve" and is honored only when the caller
                    // could approve interactively, so it never widens what a remote user may do.
                    InteractiveApprovalPrompt = _Policy.AllowsInteractiveApproval(RelayContext.IsRelayed(ctx))
                        ? (request.AutoApproveTools
                            ? (toolCall, seconds, token) => Task.FromResult("y")
                            : (toolCall, seconds, token) => BrowserInteractionBroker.RequestApprovalAsync(ctx, runHandle, toolCall, seconds, token, Mux.Core.Approvals.Rules.ApprovalRuleLoader.DescribeMatch(settings, runDirectory, toolCall?.Name, toolCall?.Arguments)))
                        : null,
                    // ask_user questions go to a client that opted in (AskUser) over this stream and to run subscribers;
                    // the run waits for an answer, a skip, or the timeout. Other clients keep the no-user answer.
                    AskUserFunc = request.AskUser ? (question, token) => BrowserInteractionBroker.RequestAnswerAsync(ctx, runHandle, question, token) : null,
                    WorkingDirectory = runDirectory,
                    MuxSettings = settings,
                    MaxIterations = settings.GetEffectiveMaxAgentIterations(endpoint),
                    Verify = settings.Verify,
                    Steering = steering,
                    Routing = Mux.Core.Endpoints.Routing.RoutingRuntime.Load(settings),
                    ConfigDirectory = SettingsLoader.GetConfigDirectory(),
                    CommandName = "dashboard",
                    SessionId = sessionId,
                    RunId = runId,
                    UsageRecorder = _UsageRecorder,
                    Hooks = Mux.Core.Plugins.PluginRegistry.LoadHooksOrNull()
                };

                if (toolsEnabled)
                {
                    IReadOnlyList<ToolDefinition> mcpTools = _Mcp?.CurrentTools ?? new List<ToolDefinition>();
                    Func<string, JsonElement, string, System.Threading.CancellationToken, Task<ToolResult>>? executor =
                        _Mcp != null ? _Mcp.ExecuteToolAsync : null;
                    ExternalToolsBinder.Apply(options, resolved.SystemPrompt, resolved.CompactionSystemPrompt, mcpTools, executor, _Skills, builtInTools.Count);
                    if (_Processes != null)
                    {
                        options.ExternalToolProviders ??= new List<IExternalToolProvider>();
                        options.ExternalToolProviders.Add(new Mux.Core.Processes.BackgroundProcessToolProvider(_Processes));
                    }

                    // Persistent memory for the run's directory: the tools plus the memory index.
                    if (settings.MemoryEnabled)
                    {
                        Mux.Core.Memory.MemoryToolProvider memoryProvider = new Mux.Core.Memory.MemoryToolProvider(
                            Mux.Core.Memory.MemoryStore.FromConfigDirectory(), settings.MemoryMaxBytes);
                        options.ExternalToolProviders ??= new List<IExternalToolProvider>();
                        options.ExternalToolProviders.Add(memoryProvider);
                        options.SystemPrompt += memoryProvider.BuildPromptSection(runDirectory);
                    }
                }

                // Resolve @path mentions against the run's directory so a browser or editor client only sends text;
                // the attached files reach the model in a delimited block.
                if (prompt.IndexOf('@') >= 0)
                {
                    try
                    {
                        Mux.Core.Context.FileMentionResult mentions = await new Mux.Core.Context.FileMentionResolver(runDirectory, settings.FileMentionMaxBytes).ResolveAsync(prompt, runHandle.Token).ConfigureAwait(false);
                        prompt = mentions.Prompt;
                        if (mentions.HadMentions)
                        {
                            await ctx.Response.SendEvent(ChatEventMapper.ToAttachmentsServerSentEvent(mentions), false, ctx.Token).ConfigureAwait(false);
                        }
                    }
                    catch (Exception ex) when (!(ex is OperationCanceledException))
                    {
                        // A mention that cannot be read leaves the prompt as typed.
                    }
                }

                // Snapshot the working tree before the turn so an editor can undo the turn's file changes,
                // matching the TUI and desktop. Best-effort and only in a git repository; a checkpoint is a
                // shadow ref that never touches the user's branch, history, or stash.
                if (_Checkpoints != null)
                {
                    try
                    {
                        Mux.Core.Checkpoints.CheckpointManager? checkpointManager = await _Checkpoints.GetOrCreateAsync(runDirectory, runHandle.Token).ConfigureAwait(false);
                        if (checkpointManager != null)
                        {
                            await checkpointManager.RecordAsync(CheckpointLabel(prompt), await TurnStartLengthAsync(sessionId, history.Count, runHandle.Token).ConfigureAwait(false), runHandle.Token).ConfigureAwait(false);
                        }
                    }
                    catch (Exception)
                    {
                        // Checkpointing is best-effort; a failure must not block the run.
                    }
                }

                using AgentLoop loop = new AgentLoop(options);
                await foreach (AgentEvent agentEvent in loop.RunAsync(prompt, runHandle.Token).ConfigureAwait(false))
                {
                    // Update the addressable run state and fan the event out to WebSocket subscribers using
                    // the canonical envelope before projecting the dashboard-shaped SSE event below.
                    runHandle.ApplyEvent(agentEvent);

                    switch (agentEvent)
                    {
                        case AssistantTextEvent textEvent:
                            if (string.IsNullOrEmpty(textEvent.Text)) break;
                            if (ttftMs < 0) ttftMs = stopwatch.ElapsedMilliseconds;
                            content.Append(textEvent.Text);
                            break;
                        case AssistantThinkingEvent thinkingEvent:
                            if (string.IsNullOrEmpty(thinkingEvent.Text)) break;
                            thinking.Append(thinkingEvent.Text);
                            break;
                        case ErrorEvent errorEvent:
                            errorMessage = errorEvent.Message;
                            errorCode = errorEvent.Code;
                            break;
                        case RunCompletedEvent rc:
                            runCompleted = rc;
                            break;
                        case RunSteeredEvent steeredEvent:
                            steered.Add(steeredEvent);
                            break;
                        default:
                            break;
                    }

                    ServerSentEvent? streamed = ChatEventMapper.ToServerSentEvent(agentEvent);
                    if (streamed != null)
                    {
                        await ctx.Response.SendEvent(streamed, false, ctx.Token).ConfigureAwait(false);
                    }
                }

                long totalMs = stopwatch.ElapsedMilliseconds;
                await SendUndeliveredSteeringAsync(ctx, runId, steering).ConfigureAwait(false);

                // Plan mode: the plan the model presented with exit_plan, for the client to show and approve (an
                // approval is a follow-up turn without planMode).
                Mux.Core.Interaction.PlanProposal? proposal = request.PlanMode ? loop.Interaction.LastProposal : null;
                if (proposal != null)
                {
                    await ctx.Response.SendEvent(ChatEventMapper.ToPlanEvent(proposal), false, ctx.Token).ConfigureAwait(false);
                }

                if (errorMessage != null && content.Length == 0)
                {
                    await ctx.Response.SendEvent(ChatEventMapper.ToErrorEvent(errorMessage, errorCode), true, ctx.Token).ConfigureAwait(false);
                    return;
                }

                // Persist the turn server-side into the shared session store so a web-started conversation is
                // durable without depending on a follow-up PUT from the browser, and appears (and is
                // resumable) on every surface. Best-effort and non-cancellable (the client may have already
                // disconnected once the run finished).
                ChatReply reply = new ChatReply
                {
                    Role = "assistant",
                    Id = sessionId,
                    Content = content.ToString(),
                    Endpoint = endpoint.Name,
                    Model = endpoint.Model,
                    Stats = new ChatStats
                    {
                        TtftMs = ttftMs,
                        StreamingMs = ttftMs >= 0 ? System.Math.Max(0, totalMs - ttftMs) : 0,
                        TotalMs = totalMs,
                        InputTokens = runCompleted?.InputTokens ?? 0,
                        OutputTokens = runCompleted?.OutputTokens ?? 0,
                        TotalTokens = (runCompleted?.InputTokens ?? 0) + (runCompleted?.OutputTokens ?? 0)
                    }
                };

                await _Persister.PersistTurnAsync(sessionId, endpoint, runDirectory, history, prompt, content.ToString(), thinking.ToString(), reply.Stats, loop.FinalConversation, steered).ConfigureAwait(false);

                await ctx.Response.SendEvent(ChatEventMapper.ToCompletedEvent(reply), true, ctx.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The run was canceled (explicit cancel request or client disconnect). Publish a terminal
                // run_completed(status=canceled) so WebSocket subscribers observe closure, then best-effort
                // notify the SSE client (which may already be gone).
                runHandle.ApplyEvent(new RunCompletedEvent { RunId = runId, SessionId = sessionId, Status = "canceled" });
                try
                {
                    await ctx.Response.SendEvent(ChatEventMapper.ToRunEvent("run_canceled", runId, sessionId), true, ctx.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best-effort: the connection may already be gone.
                }
            }
            catch (Exception ex)
            {
                runHandle.MarkTerminal(RunStatusEnum.Failed);
                try
                {
                    await ctx.Response.SendEvent(ChatEventMapper.ToErrorEvent(ex.Message), true, ctx.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best-effort: the connection may already be gone.
                }
            }
            finally
            {
                // Guarantee the handle reaches a terminal state (no-op when already terminal) so the registry
                // can evict it after the retention window. Closing the inbox makes a late steer answer 409.
                steering.Close();
                runHandle.MarkTerminal(RunStatusEnum.Completed);
            }
        }

        // Steering the run ended before delivering (canceled mid-way, failed, or at the iteration limit) goes back
        // to the client, which sends it as new prompts so nothing the user typed is lost.
        private static async Task SendUndeliveredSteeringAsync(HttpContextBase ctx, string runId, SteeringInbox steering)
        {
            IReadOnlyList<SteeringMessage> leftovers = steering.Close();
            if (leftovers.Count == 0) return;
            await ctx.Response.SendEvent(ChatEventMapper.ToSteeringUndeliveredEvent(runId, leftovers), false, ctx.Token).ConfigureAwait(false);
        }

        // Lazily starts the server-lifetime MCP + skills runtimes on the first chat so the dashboard model can
        // call MCP tools and use skills. Best-effort: if either fails to start, chat still works without it.
        private void EnsureToolRuntimes()
        {
            if (_ToolsInitialized)
            {
                return;
            }

            lock (_ToolSync)
            {
                if (_ToolsInitialized)
                {
                    return;
                }

                try
                {
                    _Mcp = new McpRuntime(SettingsLoader.LoadMcpServers, () => { }, TimeSpan.FromSeconds(30), onNotice: null);
                    _Mcp.Start();
                }
                catch (Exception)
                {
                    _Mcp = null;
                }

                try
                {
                    MuxSettings settings = SettingsLoader.LoadSettings();
                    if (settings.SkillsEnabled)
                    {
                        _Skills = SkillRuntime.FromSettings(settings, () => { });
                        _Skills.Start();
                    }
                }
                catch (Exception)
                {
                    _Skills = null;
                }

                _ToolsInitialized = true;
            }
        }

        // Builds a short checkpoint label from the user's prompt.
        // The conversation length the turn starts at, as the persister will save it: the stored transcript when the
        // session exists (the persister prefers it), else the request's prior messages. -1 when the store cannot say.
        private async Task<int> TurnStartLengthAsync(string sessionId, int requestLength, System.Threading.CancellationToken cancellationToken)
        {
            if (_SessionStore == null) return requestLength;
            try
            {
                SessionSnapshot? stored = await _SessionStore.LoadAsync(sessionId, cancellationToken).ConfigureAwait(false);
                return stored != null && stored.ConversationHistory.Count > 0 ? stored.ConversationHistory.Count : requestLength;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return Mux.Core.Checkpoints.Checkpoint.UnknownConversationLength;
            }
        }

        private static string CheckpointLabel(string prompt)
        {
            string trimmed = (prompt ?? string.Empty).Trim().Replace('\n', ' ');
            return trimmed.Length <= 60 ? trimmed : trimmed.Substring(0, 60);
        }
    }
}
