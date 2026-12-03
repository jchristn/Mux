namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Telemetry;
    using Mux.Core.Tools;
    using Mux.Core.Runs;
    using Mux.Server.Models;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// A plain (tool-free) chat completion over a configured endpoint, for the dashboard chat surface. This
    /// is a conversational completion — it does not run the agent loop or expose tools.
    /// </summary>
    public sealed class ChatRoutes
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly string? _ApiKey;
        private readonly Func<List<EndpointConfig>> _EndpointsProvider;
        private readonly IUsageRecorder? _UsageRecorder;
        private readonly SessionStore? _SessionStore;
        private readonly bool _AllowInteractiveTools;
        private readonly Mux.Core.Cloud.CloudRoutePolicy _Policy;
        private readonly CheckpointRegistry? _Checkpoints;
        private readonly RunRegistry _Runs;
        private readonly Mux.Core.Processes.BackgroundProcessRegistry? _Processes;

        // Server-lifetime tool runtimes, created lazily on the first chat so MCP servers are connected once
        // and reused across requests. Not disposed — they live for the server process.
        private readonly object _ToolSync = new object();

        /// <summary>How long a run waits for an answer to an <c>ask_user</c> question before continuing without one.</summary>
        internal const int AskUserTimeoutSeconds = 900;
        private McpRuntime? _Mcp;
        private SkillRuntime? _Skills;
        private bool _ToolsInitialized;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="endpointsProvider">Callback returning the configured endpoints.</param>
        /// <param name="usageRecorder">Optional recorder so the server's chat calls are captured. Null skips recording.</param>
        /// <param name="sessionStore">Optional session store so streamed web chats are persisted server-side (into the shared session store) keyed by session id. Null disables server-side persistence.</param>
        /// <param name="allowInteractiveTools">When true, mutating tools proposed during a web chat prompt the browser for approval instead of being auto-denied. Defaults to false (read-only web chat).</param>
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
            _Processes = processes;
            _Policy = policy ?? new Mux.Core.Cloud.CloudRoutePolicy(allowInteractiveTools);
            _ApiKey = apiKey;
            _EndpointsProvider = endpointsProvider ?? throw new ArgumentNullException(nameof(endpointsProvider));
            _UsageRecorder = usageRecorder;
            _SessionStore = sessionStore;
            _AllowInteractiveTools = allowInteractiveTools;
            _Checkpoints = checkpoints;
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        /// <summary>
        /// The server-lifetime skills runtime, once the first chat started it; null before then or when skills are off.
        /// </summary>
        internal SkillRuntime? SkillsRuntime => _Skills;

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="app">Watson webserver.</param>
        public void Register(Webserver app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            // Streaming chat over Server-Sent Events: tokens are pushed to the browser as the model produces
            // them (a "token" event per delta), followed by a terminal "done" event carrying the final stats.
            // The handler streams directly onto the response and marks it sent, so the framework's
            // ResponseSent guard skips serializing the (null) return value.
            app.Post("/v3.0/api/chat/stream", async (req) =>
            {
                await StreamChatAsync(req.Http).ConfigureAwait(false);
                return (object?)null;
            }, Documentation.ChatApiDoc.Stream);

            // Answer an approval prompt raised during an interactive web chat run. The streaming run is
            // blocked awaiting this decision; resolving the pending completion source unblocks it.
            // What this caller may do about tool approvals: lets the dashboard enable or disable its auto-approve
            // switch. The run itself enforces the same rule, so this is informational only.
            app.Get("/v3.0/api/chat/capabilities", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return (object)new ApiError("Unauthorized", "Authentication required.");
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(Capabilities(RelayContext.IsRelayed(req.Http))).ConfigureAwait(false);
            }, Documentation.ChatApiDoc.CapabilitiesGet);

            // Answer an ask_user question raised during a streamed run. ask_user has no side effects of its own (the
            // model only receives the answer), so it is answerable through the relay even when remote tool approval
            // is off.
            app.Post("/v3.0/api/chat/answer", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                ChatAnswerRequest? answer;
                try
                {
                    answer = JsonSerializer.Deserialize<ChatAnswerRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (answer == null || string.IsNullOrWhiteSpace(answer.RunId) || string.IsNullOrWhiteSpace(answer.QuestionId))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'runId' and 'questionId' are required.");
                }

                if (_Runs.TryGet(answer.RunId, out RunHandle? handle) && handle != null
                    && handle.ResolveQuestion(answer.QuestionId, ToResponse(answer.Answers, answer.Other, answer.Skip)))
                {
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new { ok = true }).ConfigureAwait(false);
                }

                req.Http.Response.StatusCode = 404;
                return (object)new ApiError("NotFound", "No pending question for that run and question id.");
            }, Documentation.ChatApiDoc.Answer);

            app.Post("/v3.0/api/chat/approve", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                if (!_Policy.AllowsApprovalDecision(RelayContext.IsRelayed(req.Http)))
                {
                    req.Http.Response.StatusCode = 403;
                    return (object)new ApiError("Forbidden", "This machine does not accept tool approvals through Mux Cloud (cloud.allowRemoteToolApproval is false).");
                }

                ChatApproveRequest? decision;
                try
                {
                    decision = JsonSerializer.Deserialize<ChatApproveRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (decision == null || string.IsNullOrWhiteSpace(decision.RunId) || string.IsNullOrWhiteSpace(decision.ToolCallId))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'runId' and 'toolCallId' are required.");
                }

                string verdict = (decision.Decision ?? "n").Trim().ToLowerInvariant();
                if (verdict != "y" && verdict != "always")
                {
                    verdict = "n";
                }

                if (_Runs.TryGet(decision.RunId, out RunHandle? handle) && handle != null
                    && handle.ResolveApproval(decision.ToolCallId, verdict))
                {
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new { ok = true }).ConfigureAwait(false);
                }

                req.Http.Response.StatusCode = 404;
                return (object)new ApiError("NotFound", "No pending approval for that run and tool call.");
            }, Documentation.ChatApiDoc.Approve);

            // Warm (load) a model so the next chat's first token is fast. The dashboard calls this when the
            // chat surface opens and whenever the selected endpoint changes. Best-effort: it probes the model
            // via a short streaming request and reports reachability.
            app.Post("/v3.0/api/model/load", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                ChatRequest? loadRequest;
                try
                {
                    loadRequest = JsonSerializer.Deserialize<ChatRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (loadRequest == null || string.IsNullOrWhiteSpace(loadRequest.Endpoint))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'endpoint' is required.");
                }

                EndpointConfig? loadEndpoint = _EndpointsProvider().FirstOrDefault(e => string.Equals(e.Name, loadRequest.Endpoint, StringComparison.Ordinal));
                if (loadEndpoint == null)
                {
                    req.Http.Response.StatusCode = 404;
                    return (object)new ApiError("NotFound", "Unknown endpoint: " + loadRequest.Endpoint);
                }

                bool ignoreCert = false;
                try { ignoreCert = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

                ModelLoadResult result = await LlmClient.LoadModelAsync(loadEndpoint, ignoreCert, req.Http.Token).ConfigureAwait(false);
                return (object)new ModelLoadReply { Ok = result.Success, Reachable = result.Reachable, Error = result.Error };
            }, Documentation.ChatApiDoc.ModelLoad);

            app.Post("/v3.0/api/chat", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                ChatRequest? request;
                try
                {
                    string body = req.Http.Request.DataAsString ?? string.Empty;
                    request = JsonSerializer.Deserialize<ChatRequest>(body, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (request == null || string.IsNullOrWhiteSpace(request.Endpoint) || request.Messages == null || request.Messages.Count == 0)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'endpoint' and a non-empty 'messages' array are required.");
                }

                EndpointConfig? endpoint = _EndpointsProvider().FirstOrDefault(e => string.Equals(e.Name, request.Endpoint, StringComparison.Ordinal));
                if (endpoint == null)
                {
                    req.Http.Response.StatusCode = 404;
                    return (object)new ApiError("NotFound", "Unknown endpoint: " + request.Endpoint);
                }

                bool ignoreCertErrors = false;
                try { ignoreCertErrors = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

                List<ConversationMessage> messages = BuildMessages(request);

                try
                {
                    using LlmClient client = new LlmClient(endpoint, ignoreCertErrors);

                    // Drive the streaming API so we can measure real time-to-first-token and streaming
                    // duration, then return the buffered text plus stats in a single JSON reply (no SSE
                    // needed on the wire). Token counts come from the provider-reported usage recorded at
                    // the end of the stream.
                    System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    long ttftMs = -1;
                    System.Text.StringBuilder content = new System.Text.StringBuilder();
                    string? errorMessage = null;

                    await foreach (Mux.Core.Agent.AgentEvent agentEvent in client.StreamAsync(messages, new List<ToolDefinition>(), req.Http.Token).ConfigureAwait(false))
                    {
                        if (agentEvent is Mux.Core.Agent.AssistantTextEvent textEvent)
                        {
                            if (ttftMs < 0)
                            {
                                ttftMs = stopwatch.ElapsedMilliseconds;
                            }

                            content.Append(textEvent.Text);
                        }
                        else if (agentEvent is Mux.Core.Agent.ErrorEvent errorEvent)
                        {
                            errorMessage = errorEvent.Message;
                        }
                    }

                    long totalMs = stopwatch.ElapsedMilliseconds;

                    if (errorMessage != null && content.Length == 0)
                    {
                        req.Http.Response.StatusCode = 502;
                        return (object)new ApiError("UpstreamError", "The model backend failed: " + errorMessage);
                    }

                    Mux.Core.Llm.LlmUsage? usage = client.LastUsage;

                    // Record durable usage telemetry for the server's own chat call (best-effort).
                    RecordChatUsage(endpoint, client, ttftMs, totalMs, errorMessage == null);

                    req.Http.Response.StatusCode = 200;
                    return (object)new ChatReply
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
                catch (Exception ex)
                {
                    req.Http.Response.StatusCode = 502;
                    return (object)new ApiError("UpstreamError", "The model backend failed: " + ex.Message);
                }
            }, Documentation.ChatApiDoc.Post);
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

        private async Task StreamChatAsync(HttpContextBase ctx)
        {
            if (!ApiAuth.Authorize(ctx, _ApiKey))
            {
                await SendJsonAsync(ctx, 401, new ApiError("Unauthorized", "Authentication required.")).ConfigureAwait(false);
                return;
            }

            ChatRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<ChatRequest>(ctx.Request.DataAsString ?? string.Empty, _JsonOptions);
            }
            catch (Exception)
            {
                await SendJsonAsync(ctx, 400, new ApiError("BadRequest", "Request body is not valid JSON.")).ConfigureAwait(false);
                return;
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Endpoint) || request.Messages == null || request.Messages.Count == 0)
            {
                await SendJsonAsync(ctx, 400, new ApiError("BadRequest", "'endpoint' and a non-empty 'messages' array are required.")).ConfigureAwait(false);
                return;
            }

            EndpointConfig? endpoint = _EndpointsProvider().FirstOrDefault(e => string.Equals(e.Name, request.Endpoint, StringComparison.Ordinal));
            if (endpoint == null)
            {
                await SendJsonAsync(ctx, 404, new ApiError("NotFound", "Unknown endpoint: " + request.Endpoint)).ConfigureAwait(false);
                return;
            }

            bool ignoreCertErrors = false;
            try { ignoreCertErrors = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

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
                    await SendJsonAsync(ctx, 400, new ApiError("BadRequest", "workingDirectory does not exist: " + request.WorkingDirectory)).ConfigureAwait(false);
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

            // A per-run id correlating interactive approval prompts with their decisions, and the addressable
            // run handle other surfaces cancel, inspect, and mirror. The handle's token is linked to the
            // request token, so a client disconnect and an explicit cancel both stop the run.
            string runId = Guid.NewGuid().ToString("N");
            RunHandle runHandle = _Runs.Create(runId, sessionId, endpoint.Name, endpoint.Model, ctx.Token);

            // Everything validated — switch the response into Server-Sent Events mode and stream.
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/event-stream";
            ctx.Response.ServerSentEvents = true;

            // Announce the run/session ids first so the client can address the run (cancel, WS subscribe).
            await ctx.Response.SendEvent(new ServerSentEvent
            {
                Event = "run",
                Data = JsonSerializer.Serialize(new ChatRunEvent { RunId = runId, SessionId = sessionId })
            }, false, ctx.Token).ConfigureAwait(false);

            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            long ttftMs = -1;
            System.Text.StringBuilder content = new System.Text.StringBuilder();
            System.Text.StringBuilder thinking = new System.Text.StringBuilder();
            RunCompletedEvent? runCompleted = null;
            string? errorMessage = null;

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
                            : (toolCall, seconds, token) => RequestBrowserApprovalAsync(ctx, runHandle, toolCall, seconds, token))
                        : null,
                    // ask_user questions go to a client that opted in (AskUser) over this stream and to run subscribers;
                    // the run waits for an answer, a skip, or the timeout. Other clients keep the no-user answer.
                    AskUserFunc = request.AskUser ? (question, token) => RequestBrowserAnswerAsync(ctx, runHandle, question, token) : null,
                    WorkingDirectory = runDirectory,
                    MuxSettings = settings,
                    MaxIterations = settings.GetEffectiveMaxAgentIterations(endpoint),
                    ConfigDirectory = SettingsLoader.GetConfigDirectory(),
                    CommandName = "dashboard",
                    SessionId = sessionId,
                    UsageRecorder = _UsageRecorder,
                    Hooks = Mux.Core.Plugins.PluginRegistry.LoadHooksOrNull()
                };

                if (toolsEnabled)
                {
                    IReadOnlyList<ToolDefinition> mcpTools = _Mcp?.CurrentTools ?? new List<ToolDefinition>();
                    Func<string, System.Text.Json.JsonElement, string, System.Threading.CancellationToken, System.Threading.Tasks.Task<ToolResult>>? executor =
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
                            await ctx.Response.SendEvent(new ServerSentEvent { Event = "attachments", Data = JsonSerializer.Serialize(ToAttachmentsEvent(mentions)) }, false, ctx.Token).ConfigureAwait(false);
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
                            await checkpointManager.RecordAsync(CheckpointLabel(prompt), runHandle.Token).ConfigureAwait(false);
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
                            await ctx.Response.SendEvent(new ServerSentEvent { Event = "token", Data = JsonSerializer.Serialize(textEvent.Text) }, false, ctx.Token).ConfigureAwait(false);
                            break;
                        case AssistantThinkingEvent thinkingEvent:
                            if (string.IsNullOrEmpty(thinkingEvent.Text)) break;
                            thinking.Append(thinkingEvent.Text);
                            await ctx.Response.SendEvent(new ServerSentEvent { Event = "thinking", Data = JsonSerializer.Serialize(thinkingEvent.Text) }, false, ctx.Token).ConfigureAwait(false);
                            break;
                        case ToolCallProposedEvent proposed:
                            await ctx.Response.SendEvent(new ServerSentEvent { Event = "tool", Data = JsonSerializer.Serialize(new ChatToolEvent { Id = proposed.ToolCall.Id ?? string.Empty, Name = proposed.ToolCall.Name, Status = "running", Arguments = proposed.ToolCall.Arguments ?? string.Empty }) }, false, ctx.Token).ConfigureAwait(false);
                            break;
                        case ToolCallCompletedEvent completed:
                            bool ok = completed.Result != null && completed.Result.Success;
                            string resultText = completed.Result?.Content ?? string.Empty;
                            bool truncated = resultText.Length > ChatToolEvent.MaxResultChars;
                            await ctx.Response.SendEvent(new ServerSentEvent { Event = "tool", Data = JsonSerializer.Serialize(new ChatToolEvent { Id = completed.ToolCallId ?? string.Empty, Name = completed.ToolName, Status = ok ? "ok" : "fail", ElapsedMs = completed.ElapsedMs, Result = truncated ? resultText.Substring(0, ChatToolEvent.MaxResultChars) : resultText, ResultTruncated = truncated }) }, false, ctx.Token).ConfigureAwait(false);
                            break;
                        case ContextCompactedEvent compacted:
                            await ctx.Response.SendEvent(new ServerSentEvent
                            {
                                Event = "compacted",
                                Data = JsonSerializer.Serialize(new ChatCompactedEvent
                                {
                                    MessagesBefore = compacted.MessagesBefore,
                                    MessagesAfter = compacted.MessagesAfter,
                                    EstimatedTokensBefore = compacted.EstimatedTokensBefore,
                                    EstimatedTokensAfter = compacted.EstimatedTokensAfter,
                                    SummaryCreated = compacted.SummaryCreated,
                                    Strategy = compacted.Strategy,
                                    Reason = compacted.Reason
                                })
                            }, false, ctx.Token).ConfigureAwait(false);
                            break;
                        case ErrorEvent errorEvent:
                            errorMessage = errorEvent.Message;
                            break;
                        case RunCompletedEvent rc:
                            runCompleted = rc;
                            break;
                        default:
                            break;
                    }
                }

                long totalMs = stopwatch.ElapsedMilliseconds;

                // Plan mode: the plan the model presented with exit_plan, for the client to show and approve (an
                // approval is a follow-up turn without planMode).
                Mux.Core.Interaction.PlanProposal? proposal = request.PlanMode ? loop.Interaction.LastProposal : null;
                if (proposal != null)
                {
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Event = "plan",
                        Data = JsonSerializer.Serialize(new { plan = proposal.Plan, steps = proposal.Steps, text = proposal.ToText(), executionPrompt = proposal.ToExecutionPrompt() })
                    }, false, ctx.Token).ConfigureAwait(false);
                }

                if (errorMessage != null && content.Length == 0)
                {
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Event = "error",
                        Data = JsonSerializer.Serialize("The model backend failed: " + errorMessage)
                    }, true, ctx.Token).ConfigureAwait(false);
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

                await PersistTurnAsync(sessionId, endpoint, runDirectory, history, prompt, content.ToString(), thinking.ToString(), reply.Stats, loop.FinalConversation).ConfigureAwait(false);

                await ctx.Response.SendEvent(new ServerSentEvent
                {
                    Event = "done",
                    Data = JsonSerializer.Serialize(reply)
                }, true, ctx.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The run was canceled (explicit cancel request or client disconnect). Publish a terminal
                // run_completed(status=canceled) so WebSocket subscribers observe closure, then best-effort
                // notify the SSE client (which may already be gone).
                runHandle.ApplyEvent(new RunCompletedEvent { RunId = runId, SessionId = sessionId, Status = "canceled" });
                try
                {
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Event = "canceled",
                        Data = JsonSerializer.Serialize(new ChatRunEvent { RunId = runId, SessionId = sessionId })
                    }, true, ctx.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best-effort — the connection may already be gone.
                }
            }
            catch (Exception ex)
            {
                runHandle.MarkTerminal(RunStatusEnum.Failed);
                try
                {
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Event = "error",
                        Data = JsonSerializer.Serialize("The model backend failed: " + ex.Message)
                    }, true, ctx.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best-effort — the connection may already be gone.
                }
            }
            finally
            {
                // Guarantee the handle reaches a terminal state (no-op when already terminal) so the registry
                // can evict it after the retention window.
                runHandle.MarkTerminal(RunStatusEnum.Completed);
            }
        }

        // Persists a completed web-chat turn into the shared session store (best-effort). Loads the existing
        // snapshot first so prior turns' full-fidelity history (including tool calls) is preserved, then
        // appends the new user prompt and assistant reply. Non-cancellable — the browser may have already
        // disconnected once the run finished, but the turn must still be saved.
        private async Task PersistTurnAsync(
            string sessionId,
            EndpointConfig endpoint,
            string workingDirectory,
            List<ConversationMessage> priorFromRequest,
            string prompt,
            string assistantText,
            string assistantThinking,
            ChatStats stats,
            IReadOnlyList<ConversationMessage>? completedConversation = null)
        {
            if (_SessionStore == null || string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            try
            {
                SessionSnapshot? existing = await _SessionStore.LoadAsync(sessionId, CancellationToken.None).ConfigureAwait(false);
                DateTime now = DateTime.UtcNow;
                SessionSnapshot snapshot = existing ?? new SessionSnapshot { Id = sessionId, CreatedUtc = now };
                snapshot.Id = sessionId;
                int charsBefore = SessionTitleGenerator.ConversationCharCount(existing?.ConversationHistory ?? priorFromRequest);

                // Prefer the stored history (preserves tool-call structure from prior turns); fall back to the
                // request's prior messages only for a brand-new session.
                List<ConversationMessage> prior = existing != null && existing.ConversationHistory.Count > 0
                    ? existing.ConversationHistory
                    : priorFromRequest;

                List<ConversationMessage> updated = new List<ConversationMessage>(prior)
                {
                    new ConversationMessage { Role = RoleEnum.User, Content = prompt },
                    new ConversationMessage
                    {
                        Role = RoleEnum.Assistant,
                        Content = assistantText,
                        Reasoning = string.IsNullOrEmpty(assistantThinking) ? null : assistantThinking,
                        Telemetry = new MessageTelemetry
                        {
                            Model = endpoint.Model,
                            TtftMs = stats.TtftMs, StreamingMs = stats.StreamingMs, TotalMs = stats.TotalMs,
                            InputTokens = stats.InputTokens, OutputTokens = stats.OutputTokens, TotalTokens = stats.TotalTokens
                        }
                    }
                };

                if (endpoint.AdapterType == AdapterTypeEnum.XAi && completedConversation != null && completedConversation.Count > 0)
                {
                    // A single display reply cannot represent Responses function outputs or encrypted state.
                    var telemetry = updated[updated.Count - 1].Telemetry;
                    updated = completedConversation.Where(m => m.Role != RoleEnum.System || m.DisplayOnly).ToList();
                    ConversationMessage? finalAssistant = updated.LastOrDefault(m => m.Role == RoleEnum.Assistant);
                    if (finalAssistant != null)
                    {
                        finalAssistant.Telemetry = telemetry;
                        finalAssistant.Reasoning = string.IsNullOrEmpty(assistantThinking) ? null : assistantThinking;
                    }
                }
                snapshot.ConversationHistory = updated;
                snapshot.EndpointName = endpoint.Name;
                snapshot.Model = endpoint.Model;
                snapshot.UpdatedUtc = now;
                if (!string.IsNullOrWhiteSpace(workingDirectory))
                {
                    snapshot.WorkingDirectory = workingDirectory;
                }

                if (!snapshot.TitlePinned && string.IsNullOrWhiteSpace(snapshot.Title))
                {
                    snapshot.Title = SessionTitleHelper.Normalize(prompt, SessionTitleHelper.DefaultTitle);
                }

                // Persist through the shared service so the web/editor path uses the same anti-truncation
                // reconcile and field-preservation as the terminal and desktop apps.
                await new SessionService(_SessionStore).PersistConversationAsync(snapshot, CancellationToken.None).ConfigureAwait(false);

                // Tell every surface viewing this session to reload the transcript. The run's own
                // run_completed already reaches same-hub run subscribers, but transcript_changed is the
                // uniform signal that also reaches viewers attached only session-scoped, and it fires for the
                // upsert path too.
                _Runs.NotifyTranscriptChanged(sessionId);

                // Once the conversation crosses the summary threshold, replace the first-prompt title with an AI
                // summary of the whole conversation, the way the desktop does. Runs in the background so the reply
                // is not held up; viewers reload on the transcript signal it raises.
                if (!snapshot.TitlePinned && SessionTitleGenerator.CrossesThreshold(charsBefore, SessionTitleGenerator.ConversationCharCount(snapshot.ConversationHistory)))
                {
                    List<ConversationMessage> titleHistory = new List<ConversationMessage>(snapshot.ConversationHistory);
                    _ = Task.Run(() => ApplyGeneratedTitleAsync(sessionId, endpoint, titleHistory));
                }
            }
            catch (Exception)
            {
                // Best-effort persistence.
            }
        }

        // Generates an AI title for a session and saves it unless a title was pinned meanwhile. Best-effort.
        private async Task ApplyGeneratedTitleAsync(string sessionId, EndpointConfig endpoint, List<ConversationMessage> history)
        {
            if (_SessionStore == null)
            {
                return;
            }

            try
            {
                bool ignoreCert = false;
                try { ignoreCert = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

                string? title = await SessionTitleGenerator.GenerateAsync(endpoint, history, ignoreCert, CancellationToken.None).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(title))
                {
                    return;
                }

                SessionSnapshot? current = await _SessionStore.LoadAsync(sessionId, CancellationToken.None).ConfigureAwait(false);
                if (current == null || current.TitlePinned)
                {
                    return;
                }

                current.Title = title!;
                await _SessionStore.SaveAsync(current, CancellationToken.None).ConfigureAwait(false);
                _Runs.NotifyTranscriptChanged(sessionId);
            }
            catch (Exception)
            {
                // A title is cosmetic; failures keep the first-prompt title.
            }
        }

        // Builds the ask_user answer the agent loop receives from a client's answer (labels, free text, or skip).
        internal static Mux.Core.Interaction.AskUserResponse ToResponse(List<string>? answers, string? other, bool skip)
        {
            if (skip)
            {
                return Mux.Core.Interaction.AskUserResponse.Dismiss();
            }

            Mux.Core.Interaction.AskUserResponse response = new Mux.Core.Interaction.AskUserResponse();
            if (answers != null)
            {
                foreach (string label in answers)
                {
                    if (!string.IsNullOrWhiteSpace(label)) response.Selected.Add(label.Trim());
                }
            }

            response.OtherText = string.IsNullOrWhiteSpace(other) ? null : other!.Trim();
            if (response.Selected.Count == 0 && response.OtherText == null)
            {
                response.Dismissed = true;
            }

            return response;
        }

        // Projects a resolved @mention set into the attachments event.
        private static ChatAttachmentsEvent ToAttachmentsEvent(Mux.Core.Context.FileMentionResult mentions)
        {
            ChatAttachmentsEvent result = new ChatAttachmentsEvent { TotalBytes = mentions.TotalBytes, Notes = new List<string>(mentions.Notes) };
            foreach (Mux.Core.Context.FileMentionAttachment attachment in mentions.Attachments)
            {
                result.Attached.Add(new ChatAttachmentDto
                {
                    Path = attachment.RelativePath,
                    Kind = attachment.Kind == Mux.Core.Context.FileMentionKindEnum.Directory ? "directory" : "file",
                    Bytes = attachment.Bytes,
                    Lines = attachment.Lines,
                    Inlined = attachment.Inlined
                });
            }

            foreach (string unresolved in mentions.Unresolved)
            {
                int split = unresolved.IndexOf(": ", StringComparison.Ordinal);
                result.Skipped.Add(split > 0
                    ? new ChatSkippedAttachmentDto { Path = unresolved.Substring(0, split), Reason = unresolved.Substring(split + 2) }
                    : new ChatSkippedAttachmentDto { Path = unresolved, Reason = string.Empty });
            }

            return result;
        }

        // Streams an approval prompt to the browser and blocks the run until the browser answers (via
        // POST /v3.0/api/chat/approve or an "approve" WebSocket frame), the run is cancelled, or the client
        // disconnects. The pending approval is registered on the run handle so either transport can resolve it.
        // Returns "y"/"always" to approve or "n" to deny. Only used when the server was started with
        // interactive web tools enabled.
        /// <summary>
        /// The approval capabilities for a caller.
        /// </summary>
        /// <param name="relayed">Whether the request came through the Mux Cloud relay.</param>
        /// <returns>The capabilities.</returns>
        internal ChatCapabilities Capabilities(bool relayed)
        {
            bool available = _Policy.AllowsInteractiveApproval(relayed);
            string reason = string.Empty;
            if (!available)
            {
                reason = relayed && !_Policy.AllowRemoteToolApproval ? "remote_approval_off" : "read_only";
            }

            return new ChatCapabilities { ToolApprovals = available, AutoApproveTools = available, Relayed = relayed, Reason = reason };
        }

        private async Task<string> RequestBrowserApprovalAsync(HttpContextBase ctx, RunHandle handle, ToolCall toolCall, int seconds, CancellationToken cancellationToken)
        {
            string toolCallId = toolCall?.Id ?? string.Empty;
            if (string.IsNullOrEmpty(toolCallId))
            {
                return "n";
            }

            TaskCompletionSource<string> source = handle.RegisterApproval(toolCallId, toolCall?.Name ?? string.Empty, toolCall?.Arguments ?? string.Empty, seconds);

            try
            {
                await ctx.Response.SendEvent(new ServerSentEvent
                {
                    Event = "approval",
                    Data = JsonSerializer.Serialize(new ChatApprovalRequest
                    {
                        RunId = handle.RunId,
                        ToolCallId = toolCallId,
                        Name = toolCall?.Name ?? string.Empty,
                        Arguments = toolCall?.Arguments ?? string.Empty,
                        ToolAutoApproveSeconds = seconds
                    })
                }, false, ctx.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                handle.ResolveApproval(toolCallId, "n");
                return "n";
            }

            try
            {
                // The visible client owns the countdown and posts its normal approval decision.
                // Disconnecting or cancelling a run must never leave a server-side auto-approval timer.
                using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(handle.Token, ctx.Token, cancellationToken);
                return await source.Task.WaitAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Fall through to deny on cancellation/disconnect.
            }

            handle.ResolveApproval(toolCallId, "n");
            return "n";
        }

        // Streams an ask_user question to the client and waits for its answer (POST /v3.0/api/chat/answer or an "answer"
        // WebSocket frame), a skip, the run ending, or the timeout. A timeout surfaces to the model as an unanswered
        // question so it picks a sensible default and continues.
        private async Task<Mux.Core.Interaction.AskUserResponse> RequestBrowserAnswerAsync(HttpContextBase ctx, RunHandle handle, Mux.Core.Interaction.AskUserRequest question, CancellationToken cancellationToken)
        {
            string questionId = "q_" + Guid.NewGuid().ToString("N");
            TaskCompletionSource<Mux.Core.Interaction.AskUserResponse> source = handle.RegisterQuestion(questionId, question, AskUserTimeoutSeconds);

            ChatAskUserEvent payload = new ChatAskUserEvent
            {
                RunId = handle.RunId,
                QuestionId = questionId,
                Question = question.Question,
                MultiSelect = question.MultiSelect,
                TimeoutSeconds = AskUserTimeoutSeconds
            };

            foreach (Mux.Core.Interaction.AskUserOption option in question.Options)
            {
                payload.Options.Add(new ChatAskUserOptionDto { Label = option.Label, Description = option.Description });
            }

            try
            {
                await ctx.Response.SendEvent(new ServerSentEvent { Event = "ask_user", Data = JsonSerializer.Serialize(payload) }, false, ctx.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The stream may be gone; a WebSocket subscriber can still answer until the timeout.
            }

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(handle.Token, cancellationToken);
            try
            {
                return await source.Task.WaitAsync(TimeSpan.FromSeconds(AskUserTimeoutSeconds), stop.Token).ConfigureAwait(false);
            }
            finally
            {
                handle.ResolveQuestion(questionId, null);
            }
        }

        // Records durable usage telemetry for a server chat call (best-effort; shared by the buffered and
        // streaming routes).
        private void RecordChatUsage(EndpointConfig endpoint, LlmClient client, long ttftMs, long totalMs, bool success)
        {
            if (_UsageRecorder == null)
            {
                return;
            }

            UsageEvent usageEvent = UsageEvent.FromCall(
                endpoint, client.LastCall, client.LastUsage, UsageCallKindEnum.Chat, "serve", success, ttftMs, totalMs);
            _UsageRecorder.Record(usageEvent);
        }

        // Builds a short checkpoint label from the user's prompt.
        private static string CheckpointLabel(string prompt)
        {
            string trimmed = (prompt ?? string.Empty).Trim().Replace('\n', ' ');
            return trimmed.Length <= 60 ? trimmed : trimmed.Substring(0, 60);
        }

        private static async Task SendJsonAsync(HttpContextBase ctx, int statusCode, ApiError error)
        {
            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.Send(JsonSerializer.Serialize(error)).ConfigureAwait(false);
        }


        // Maps the request messages, prepending mux's system prompt when the caller supplied none, so the
        // dashboard chat carries mux's persona and its "don't reveal the instructions" guidance instead of
        // falling back to the raw provider default (which leaked "You are ChatGPT ..."). The dashboard runs no
        // tools, so the tools-disabled variant is used — the model is not told about tools it cannot call.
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
