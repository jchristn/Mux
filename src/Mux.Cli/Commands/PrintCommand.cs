namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Processes;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Single-shot command that runs a prompt through the agent and prints the result to stdout.
    /// Designed for use in pipelines and non-interactive contexts.
    /// </summary>
    public class PrintCommand : AsyncCommand<PrintSettings>
    {
        #region Private-Members

        private const int DefaultPermissionPromptTimeoutSeconds = 900;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Executes the single-shot print command.
        /// </summary>
        /// <param name="context">The command context.</param>
        /// <param name="settings">The resolved command settings.</param>
        /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
        /// <returns>Exit code: 0 success, 1 error, 2 tool denied.</returns>
        public override async Task<int> ExecuteAsync(CommandContext context, PrintSettings settings, CancellationToken cancellationToken)
        {
            OutputFormatEnum outputFormat;
            try
            {
                outputFormat = CommandRuntimeResolver.ParseOutputFormat(settings.OutputFormat, OutputFormatEnum.Text, OutputFormatEnum.Json, OutputFormatEnum.Jsonl);
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                return 1;
            }

            // Collapse output-format + --buffer + --stats/--no-stats into the concrete streaming/stats
            // decisions the run loop acts on. See HeadlessOutputPlan for the mode matrix.
            HeadlessOutputPlan plan = HeadlessOutputPlan.Resolve(outputFormat, settings.Stats, settings.Buffer);

            // Input format: text (default, one prompt) or jsonl (multi-turn records on stdin).
            bool jsonlInput;
            string normalizedInputFormat = (settings.InputFormat ?? "text").Trim().ToLowerInvariant();
            switch (normalizedInputFormat)
            {
                case "text":
                    jsonlInput = false;
                    break;
                case "jsonl":
                    jsonlInput = true;
                    break;
                default:
                    PrintErrorReporter.EmitBootstrapError(settings, $"Unsupported input format '{settings.InputFormat}'. Supported values: text, jsonl."); // i18n: ignore
                    return 1;
            }

            // --loop: parse the pacing up front so a typo fails before any model call.
            bool loopRequested = !string.IsNullOrWhiteSpace(settings.Loop);
            TimeSpan? loopInterval = null;
            if (loopRequested)
            {
                if (jsonlInput)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--loop cannot be combined with --input-format jsonl.");
                    return 1;
                }

                string pacing = settings.Loop!.Trim();
                if (!string.Equals(pacing, "self", StringComparison.OrdinalIgnoreCase))
                {
                    if (!LoopCommand.TryParseInterval(pacing, out TimeSpan parsedInterval))
                    {
                        PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --loop '{settings.Loop}'. Use an interval such as 30s, 5m, or 1h30m, or 'self' for a self-paced loop."); // i18n: ignore
                        return 1;
                    }

                    loopInterval = parsedInterval;
                }

                if (settings.LoopMax.HasValue && settings.LoopMax.Value < 1)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--loop-max must be at least 1.");
                    return 1;
                }
            }
            else if (settings.LoopMax.HasValue)
            {
                PrintErrorReporter.EmitBootstrapError(settings, "--loop-max needs --loop.");
                return 1;
            }

            // --permission-prompt-tool: tool calls that need approval are decided by an MCP tool, so ask works headless.
            bool permissionPromptRequested = !string.IsNullOrWhiteSpace(settings.PermissionPromptTool);
            int permissionPromptTimeoutSeconds = settings.PermissionPromptTimeout ?? DefaultPermissionPromptTimeoutSeconds;
            if (permissionPromptRequested)
            {
                if (string.IsNullOrWhiteSpace(settings.McpConfig) || settings.NoMcp)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-tool needs --mcp-config (and not --no-mcp) to reach the prompt tool's server.");
                    return 1;
                }

                if (permissionPromptTimeoutSeconds < 10 || permissionPromptTimeoutSeconds > 86400)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-timeout must be between 10 and 86400 seconds.");
                    return 1;
                }
            }
            else if (settings.PermissionPromptTimeout.HasValue || !string.IsNullOrWhiteSpace(settings.AutoApproveTools))
            {
                PrintErrorReporter.EmitBootstrapError(settings, "--permission-prompt-timeout and --auto-approve-tools need --permission-prompt-tool.");
                return 1;
            }

            // In jsonl input mode the prompt stream is read from stdin (one record per line) inside the run
            // loop; the positional prompt is ignored. In text mode the single prompt comes from the argument
            // or stdin as before.
            string prompt = string.Empty;
            if (!jsonlInput)
            {
                prompt = ResolvePrompt(settings);
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    PrintErrorReporter.EmitBootstrapError(settings, "No prompt provided. Pass a prompt argument or pipe input via stdin."); // i18n: ignore
                    return 1;
                }
            }

            // MCP is opt-in for print: supplying --mcp-config enables it (unless --no-mcp overrides). This
            // keeps a plain `mux print` hermetic while allowing scripted MCP tool use when asked for.
            bool mcpConfigSupplied = !string.IsNullOrWhiteSpace(settings.McpConfig);
            bool mcpRequested = mcpConfigSupplied && !settings.NoMcp;

            ResolvedRuntime runtime;
            try
            {
                runtime = CommandRuntimeResolver.ResolveRuntime(settings, "print", supportsMcp: mcpConfigSupplied, allowAskApproval: permissionPromptRequested);
                SettingsLoader.ValidateEnvironmentReferences(runtime.Endpoint);
            }
            catch (UnresolvedEnvironmentReferenceException ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, UnresolvedEnvironmentReferenceException.ErrorCode, ex.Message);
                return 1;
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                return 1;
            }

            LoopScheduler? loopScheduler = null;
            if (loopRequested)
            {
                loopScheduler = new LoopScheduler(runtime.MuxSettings.LoopMaxIterations, runtime.MuxSettings.LoopMinIntervalSeconds);
                if (loopInterval.HasValue && loopInterval.Value.TotalSeconds < loopScheduler.MinIntervalSeconds)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"--loop interval must be at least {LoopCommand.FormatInterval(TimeSpan.FromSeconds(loopScheduler.MinIntervalSeconds))} (setting loopMinIntervalSeconds).");
                    return 1;
                }
            }

            string? outputLastMessagePath;
            try
            {
                outputLastMessagePath = PrepareOutputLastMessagePath(settings.OutputLastMessage);
            }
            catch (Exception ex)
            {
                PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --output-last-message path: {ex.Message}"); // i18n: ignore
                return 1;
            }

            // Resolve any requested session up front so the run can continue its history and so its id is
            // surfaced on the run events. Persistence is opt-in: a plain `mux print` remains stateless and
            // only a session flag (--resume / --continue / --session-id / --fork-session) engages the store.
            SessionStore? sessionStore = null;
            SessionSnapshot? loadedSnapshot = null;
            string sessionId = string.Empty;
            bool persistSession = false;
            bool sessionRequested = !string.IsNullOrWhiteSpace(settings.Resume)
                || settings.Continue
                || !string.IsNullOrWhiteSpace(settings.SessionId)
                || settings.ForkSession;

            if (sessionRequested)
            {
                // Resolve the sessions directory via the config directory (honoring MUX_CONFIG_DIR) so headless
                // resume/continue reads the same store as the interactive TUI, desktop, and web surfaces.
                sessionStore = new SessionStore(Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions"));
                try
                {
                    loadedSnapshot = await PrintSessionResolver.ResolveSessionSnapshotAsync(sessionStore, settings, cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, ex.Message);
                    return 1;
                }

                persistSession = !settings.NoSessionPersistence;
                sessionId = PrintSessionResolver.ResolveEffectiveSessionId(settings, loadedSnapshot);
            }

            // Load and validate the optional output schema up front, and fold its directive into the system
            // prompt so the model is told to conform. The response is checked against it after the run.
            string? outputSchemaJson = null;
            if (!string.IsNullOrWhiteSpace(settings.OutputSchema))
            {
                try
                {
                    string schemaPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.OutputSchema!.Trim()));
                    outputSchemaJson = File.ReadAllText(schemaPath);
                }
                catch (Exception ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --output-schema path: {ex.Message}"); // i18n: ignore
                    return 1;
                }

                if (!OutputSchemaValidator.IsValidSchemaDocument(outputSchemaJson, out string schemaError))
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"--output-schema is not valid JSON: {schemaError}");
                    return 1;
                }
            }

            string effectiveSystemPrompt = outputSchemaJson == null
                ? runtime.SystemPrompt
                : runtime.SystemPrompt + Environment.NewLine + Environment.NewLine + BuildSchemaDirective(outputSchemaJson);

            // Load MCP servers for the run (from --mcp-config, plus the config directory unless strict).
            List<McpServerConfig> mcpServers = new List<McpServerConfig>();
            if (mcpRequested)
            {
                try
                {
                    mcpServers = LoadMcpServersForPrint(settings);
                }
                catch (Exception ex)
                {
                    PrintErrorReporter.EmitBootstrapError(settings, $"Invalid --mcp-config: {ex.Message}"); // i18n: ignore
                    return 1;
                }
            }

            // Durable usage telemetry for the one-shot run. Best-effort; disposed below to flush events.
            Mux.Core.Telemetry.UsageTelemetry usageTelemetry = Mux.Core.Telemetry.UsageTelemetry.Create(
                runtime.MuxSettings, runtime.Metadata.ConfigDirectory, null);

            AgentLoopOptions loopOptions = new AgentLoopOptions(runtime.Endpoint)
            {
                MuxSettings = runtime.MuxSettings,
                IgnoreCertErrors = runtime.MuxSettings.IgnoreCertErrors,
                UsageRecorder = usageTelemetry.Recorder,
                Pricing = SettingsLoader.LoadPricing(runtime.Endpoint.AdapterType),
                Routing = runtime.Routing,
                // Resumable only when the run is written to a session (a session flag without --no-session-persistence).
                SessionResumable = persistSession,
                SystemPrompt = effectiveSystemPrompt,
                // ask is only reachable with --permission-prompt-tool; like the interactive shell it runs as AutoSafe, so
                // read-only tools run and the rest are sent to the prompt tool.
                ApprovalPolicy = runtime.ApprovalPolicy == ApprovalPolicyEnum.Ask ? ApprovalPolicyEnum.AutoSafe : runtime.ApprovalPolicy,
                WorkingDirectory = runtime.WorkingDirectory,
                SessionId = sessionId,
                MaxTokenBudget = runtime.MuxSettings.MaxTokenBudget,
                Verify = settings.ResolveVerify(runtime.MuxSettings.Verify), ProjectVerify = string.IsNullOrWhiteSpace(settings.Verify),
                SandboxPosture = runtime.SandboxPosture,
                PlanMode = settings.Plan,
                AllowedTools = runtime.AllowedTools,
                DeniedTools = runtime.DeniedTools,
                AdditionalDirectories = runtime.AdditionalDirectories,
                ConversationHistory = loadedSnapshot?.ConversationHistory ?? new List<ConversationMessage>(),
                MaxIterations = runtime.MaxAgentIterations,
                TokenEstimationRatio = runtime.MuxSettings.TokenEstimationRatio,
                ContextWindowSafetyMarginPercent = runtime.MuxSettings.ContextWindowSafetyMarginPercent,
                AutoCompactEnabled = runtime.MuxSettings.AutoCompactEnabled,
                ContextWarningThresholdPercent = runtime.MuxSettings.ContextWarningThresholdPercent,
                CompactionStrategy = runtime.MuxSettings.CompactionStrategy,
                CompactionPreserveTurns = runtime.MuxSettings.CompactionPreserveTurns,
                CommandName = runtime.Metadata.CommandName,
                ConfigDirectory = runtime.Metadata.ConfigDirectory,
                EndpointSelectionSource = runtime.Metadata.EndpointSelectionSource,
                CliOverridesApplied = runtime.Metadata.CliOverridesApplied,
                McpSupported = runtime.Capabilities.McpSupported,
                McpConfigured = runtime.Capabilities.McpConfigured,
                McpServerCount = runtime.Capabilities.McpServerCount,
                BuiltInToolCount = runtime.Capabilities.BuiltInToolCount,
                EffectiveToolCount = runtime.Capabilities.EffectiveToolCount,
                Verbose = settings.Verbose,
                TaskPlan = runtime.MuxSettings.TaskPlanningEnabled ? new Mux.Core.Tasks.TaskPlan() : null,
                Hooks = Mux.Core.Plugins.PluginRegistry.LoadHooksOrNull(),
                OnRetry = (int attempt, int maxRetries, string message) =>
                    Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.retry", attempt, maxRetries, message)))
            };

            if (mcpRequested)
            {
                loopOptions.McpSupported = true;
                loopOptions.McpConfigured = mcpServers.Count > 0;
                loopOptions.McpServerCount = mcpServers.Count;
            }

            int exitCode = 0;
            string lastAssistantText = string.Empty;
            List<ConversationMessage> latestConversation = loadedSnapshot?.ConversationHistory ?? new List<ConversationMessage>();

            if (runtime.MuxSettings.IgnoreCertErrors)
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.tlsValidationDisabled")));
            }

            McpRuntime? mcpRuntime = null;
            SkillRuntime? skillRuntime = null;
            BackgroundProcessRegistry? processRegistry = null;

            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                Console.CancelKeyPress += (object? sender, ConsoleCancelEventArgs e) =>
                {
                    e.Cancel = true;
                    cts.Cancel();
                };

                try
                {
                    // Connect MCP servers once for the invocation (shared across turns in jsonl input mode):
                    // start, wait (bounded) for the first tool discovery, expose the tools to the loop, and
                    // dispose in the finally so the connections do not outlive the run.
                    if (mcpRequested && mcpServers.Count > 0)
                    {
                        mcpRuntime = new McpRuntime(() => mcpServers, () => { }, TimeSpan.FromSeconds(30));
                        mcpRuntime.Start();
                        await Task.WhenAny(
                            mcpRuntime.FirstRefreshCompleted,
                            Task.Delay(TimeSpan.FromSeconds(30), cts.Token)).ConfigureAwait(false);

                        loopOptions.AdditionalTools = mcpRuntime.CurrentTools;
                        loopOptions.ExternalToolExecutor = mcpRuntime.ExecuteToolAsync;
                        loopOptions.EffectiveToolCount = runtime.Capabilities.EffectiveToolCount + mcpRuntime.CurrentTools.Count;
                    }

                    if (permissionPromptRequested)
                    {
                        ConfigurePermissionPrompt(loopOptions, settings, mcpRuntime, permissionPromptTimeoutSeconds);
                    }

                    // Discover skills once for the invocation (user skills plus the project's checked-in skills,
                    // which need --trust-project-skills or a recorded trust decision when they carry commands).
                    // They join the loop as an external provider and are listed in the system prompt, and a
                    // "/<skill> args" prompt expands into that skill's instructions.
                    if (runtime.MuxSettings.SkillsEnabled)
                    {
                        skillRuntime = SkillRuntime.FromSettings(runtime.MuxSettings, () => { });
                        skillRuntime.TrustAllProjects = settings.TrustProjectSkills;
                        skillRuntime.Start();
                        await Task.WhenAny(
                            skillRuntime.FirstRefreshCompleted,
                            Task.Delay(TimeSpan.FromSeconds(10), cts.Token)).ConfigureAwait(false);

                        loopOptions.ExternalToolProviders = new List<IExternalToolProvider> { skillRuntime };
                        loopOptions.SystemPrompt += skillRuntime.BuildPromptSection(runtime.WorkingDirectory);
                        loopOptions.EffectiveToolCount += skillRuntime.GetToolDefinitions().Count;
                    }

                    // Background processes started with process_start live only as long as this command; the finally
                    // block below kills any that are still running.
                    processRegistry = new BackgroundProcessRegistry(runtime.MuxSettings.BackgroundProcessMaxConcurrent, runtime.MuxSettings.BackgroundProcessOutputBytes);
                    loopOptions.ExternalToolProviders ??= new List<IExternalToolProvider>();
                    loopOptions.ExternalToolProviders.Add(new BackgroundProcessToolProvider(processRegistry));

                    // Persistent memory: the remember/forget/recall tools and the memory index in the system prompt.
                    if (runtime.MuxSettings.MemoryEnabled)
                    {
                        Mux.Core.Memory.MemoryToolProvider memoryProvider = new Mux.Core.Memory.MemoryToolProvider(
                            Mux.Core.Memory.MemoryStore.FromConfigDirectory(), runtime.MuxSettings.MemoryMaxBytes);
                        loopOptions.ExternalToolProviders.Add(memoryProvider);
                        loopOptions.SystemPrompt += memoryProvider.BuildPromptSection(runtime.WorkingDirectory);
                    }

                    List<ConversationMessage> history = new List<ConversationMessage>(latestConversation);

                    if (jsonlInput)
                    {
                        // Multi-turn: each stdin line is one user turn against the accumulating history.
                        int turnCount = 0;
                        string? line;
                        while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) != null)
                        {
                            if (string.IsNullOrWhiteSpace(line))
                            {
                                continue;
                            }

                            string turnPrompt;
                            try
                            {
                                turnPrompt = ExtractTurnPrompt(line);
                            }
                            catch (Exception ex)
                            {
                                PrintErrorReporter.EmitRuntimeError(
                                    outputFormat,
                                    PrintErrorReporter.CreateRuntimeError("invalid_input_record", ex.Message, runtime),
                                    runtime.MuxSettings.IgnoreCertErrors);
                                exitCode = 1;
                                continue;
                            }

                            if (string.IsNullOrWhiteSpace(turnPrompt))
                            {
                                continue;
                            }

                            turnCount++;
                            loopOptions.ConversationHistory = history;
                            PrintTurnResult turn = await RunTurnAsync(
                                ExpandPrompt(turnPrompt, skillRuntime, runtime, cts.Token), loopOptions, runtime, plan, outputSchemaJson, sessionId, settings.Verbose, cts.Token).ConfigureAwait(false);

                            if (turn.ExitCode != 0)
                            {
                                exitCode = turn.ExitCode;
                            }

                            history = StripSystemMessages(turn.FinalConversation);
                            latestConversation = turn.FinalConversation;
                            lastAssistantText = turn.AssistantText;
                        }

                        if (turnCount == 0)
                        {
                            PrintErrorReporter.EmitBootstrapError(settings, "No input records were provided on stdin for --input-format jsonl."); // i18n: ignore
                            exitCode = 1;
                        }
                    }
                    else if (loopScheduler != null)
                    {
                        // A loop: every iteration is one turn against the accumulating history. Iterations never
                        // overlap; the driver waits for the next fire time and exits when the loop stops.
                        loopOptions.ExternalToolProviders ??= new List<IExternalToolProvider>();
                        loopOptions.ExternalToolProviders.Add(new LoopToolProvider(loopScheduler));
                        LoopDefinition created = loopScheduler.Create(
                            ExpandPrompt(prompt, skillRuntime, runtime, cts.Token), loopInterval, settings.LoopMax);
                        Console.Error.WriteLine(ConsoleMessageStyler.Notification(
                            created.IsSelfPaced ? Loc.Plural("cli.print.loopStartedSelfPaced", created.MaxIterations, created.Id) : Loc.Plural("cli.print.loopStartedInterval", created.MaxIterations, created.Id, LoopCommand.FormatInterval(loopInterval!.Value))));

                        LoopDriver driver = new LoopDriver(loopScheduler);
                        await driver.RunAsync(async (LoopDefinition loop, string iterationPrompt, CancellationToken token) =>
                        {
                            Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.Plural("cli.print.loopIteration", loop.MaxIterations, loop.Id, loop.IterationCount)));
                            loopOptions.ConversationHistory = history;
                            PrintTurnResult iteration = await RunTurnAsync(
                                iterationPrompt, loopOptions, runtime, plan, outputSchemaJson, sessionId, settings.Verbose, token).ConfigureAwait(false);
                            exitCode = iteration.ExitCode;
                            history = StripSystemMessages(iteration.FinalConversation);
                            latestConversation = iteration.FinalConversation;
                            lastAssistantText = iteration.AssistantText;
                            return iteration.ExitCode == 0;
                        }, cts.Token).ConfigureAwait(false);

                        LoopDefinition? final = loopScheduler.Get(created.Id);
                        if (final != null)
                        {
                            Console.Error.WriteLine(ConsoleMessageStyler.Notification(
                                Loc.Plural("cli.print.loopEnded", final.IterationCount, final.Id, final.StatusReason ?? final.Status.ToString().ToLowerInvariant())));
                        }

                        cts.Token.ThrowIfCancellationRequested();
                    }
                    else
                    {
                        loopOptions.ConversationHistory = history;
                        PrintTurnResult turn = await RunTurnAsync(
                            ExpandPrompt(prompt, skillRuntime, runtime, cts.Token), loopOptions, runtime, plan, outputSchemaJson, sessionId, settings.Verbose, cts.Token).ConfigureAwait(false);
                        exitCode = turn.ExitCode;
                        latestConversation = turn.FinalConversation;
                        lastAssistantText = turn.AssistantText;
                    }

                    if (exitCode == 0 && !string.IsNullOrWhiteSpace(outputLastMessagePath))
                    {
                        WriteLastMessageArtifact(outputLastMessagePath!, lastAssistantText);
                    }

                    // Persist the resumable session (opt-in). Saved after the run(s) so the stored history is
                    // exactly what the loop produced; the leading system message is dropped because the loop
                    // re-adds it from the system prompt on the next resume.
                    if (persistSession && sessionStore != null && latestConversation.Count > 0)
                    {
                        await PrintSessionResolver.PersistSessionAsync(
                            sessionStore,
                            sessionId,
                            loadedSnapshot,
                            runtime,
                            jsonlInput ? "(multi-turn session)" : prompt, // i18n: ignore
                            latestConversation,
                            settings.Labels,
                            settings.Tags,
                            cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    PrintErrorReporter.EmitRuntimeError(
                        outputFormat,
                        PrintErrorReporter.CreateRuntimeError("cancelled", "Operation was cancelled.", runtime), // i18n: ignore
                        runtime.MuxSettings.IgnoreCertErrors);
                    exitCode = 1;
                }
                catch (Exception ex)
                {
                    string errorCode = ex is IOException || ex is UnauthorizedAccessException
                        ? "artifact_write_error"
                        : "print_error";
                    PrintErrorReporter.EmitRuntimeError(
                        outputFormat,
                        PrintErrorReporter.CreateRuntimeError(errorCode, ex.Message, runtime),
                        runtime.MuxSettings.IgnoreCertErrors);
                    exitCode = 1;
                }
                finally
                {
                    mcpRuntime?.Dispose();
                    skillRuntime?.Dispose();
                    processRegistry?.Dispose();

                    // Flush and close usage telemetry so the one-shot run's events are written before exit.
                    usageTelemetry.Dispose();
                }
            }

            return exitCode;
        }

        #endregion

        #region Private-Methods

        private static void ConfigurePermissionPrompt(AgentLoopOptions loopOptions, PrintSettings settings, McpRuntime? mcpRuntime, int timeoutSeconds)
        {
            int timeoutMs = timeoutSeconds * 1000;
            McpPermissionPrompter prompter = new McpPermissionPrompter(
                settings.PermissionPromptTool!,
                (string toolName, JsonElement arguments, CancellationToken token) => mcpRuntime != null
                    ? mcpRuntime.ExecuteToolAsync(toolName, arguments, timeoutMs, token)
                    : Task.FromResult(new ToolResult
                    {
                        ToolCallId = toolName,
                        Success = false,
                        Content = JsonSerializer.Serialize(new { error = "unknown_mcp_tool", message = $"MCP tool '{toolName}' is not available." }) // i18n: ignore
                    }));

            loopOptions.PermissionPrompt = prompter.PromptAsync;
            loopOptions.AutoSafeApprovalAllowlist = ParseToolPatterns(settings.AutoApproveTools);

            // The prompt tool is Mux's, not the model's: hide it from the advertised tools and refuse a call to it.
            if (loopOptions.AdditionalTools != null)
            {
                int before = loopOptions.AdditionalTools.Count;
                loopOptions.AdditionalTools = loopOptions.AdditionalTools
                    .Where((ToolDefinition tool) => !string.Equals(tool.Name, prompter.ToolName, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                loopOptions.EffectiveToolCount -= before - loopOptions.AdditionalTools.Count;
            }

            List<string> denied = loopOptions.DeniedTools == null ? new List<string>() : new List<string>(loopOptions.DeniedTools);
            denied.Add(prompter.ToolName);
            loopOptions.DeniedTools = denied;

            bool available = mcpRuntime != null && mcpRuntime.CurrentTools.Any((ToolDefinition tool) => string.Equals(tool.Name, prompter.ToolName, StringComparison.OrdinalIgnoreCase));
            if (!available)
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(
                    Loc.T("cli.print.permissionToolUnavailable", prompter.ToolName)));
            }
        }

        private static List<string> ParseToolPatterns(string? patterns)
        {
            List<string> parsed = new List<string>();
            if (string.IsNullOrWhiteSpace(patterns)) return parsed;
            foreach (string pattern in patterns.Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                parsed.Add(pattern);
            }

            return parsed;
        }

        /// <summary>
        /// Resolves the prompt from the command argument or stdin.
        /// </summary>
        /// <param name="settings">The print command settings.</param>
        /// <returns>The resolved prompt string.</returns>
        private static List<McpServerConfig> LoadMcpServersForPrint(PrintSettings settings)
        {
            string raw = settings.McpConfig!.Trim();
            string json = raw.StartsWith("{", StringComparison.Ordinal)
                ? raw
                : File.ReadAllText(Path.GetFullPath(Environment.ExpandEnvironmentVariables(raw)));

            List<McpServerConfig> servers = new List<McpServerConfig>(SettingsLoader.ParseMcpServers(json));

            // Unless strict, merge in the config directory's servers so --mcp-config adds to, rather than
            // replaces, the standing configuration.
            if (!settings.StrictMcpConfig)
            {
                servers.AddRange(SettingsLoader.LoadMcpServers());
            }

            return servers;
        }

        private async Task<PrintTurnResult> RunTurnAsync(
            string prompt,
            AgentLoopOptions loopOptions,
            ResolvedRuntime runtime,
            HeadlessOutputPlan plan,
            string? outputSchemaJson,
            string sessionId,
            bool verbose,
            CancellationToken cancellationToken)
        {
            int exitCode = 0;
            int stepCount = 0;
            string lastProposedTool = string.Empty;
            StringBuilder finalAssistantResponse = new StringBuilder();
            RunCompletedEvent? completedForSummary = null;
            List<ConversationMessage> finalConversation = new List<ConversationMessage>();
            string resultText = string.Empty;

            using (AgentLoop agentLoop = new AgentLoop(loopOptions))
            {
                await foreach (AgentEvent agentEvent in agentLoop.RunAsync(prompt, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    if (agentEvent is ErrorEvent structuredErrorEvent)
                    {
                        PrintErrorReporter.EnrichErrorEvent(structuredErrorEvent, runtime);
                    }

                    if (agentEvent is RunCompletedEvent runCompletedForSummary)
                    {
                        completedForSummary = runCompletedForSummary;
                    }

                    if (plan.Format == OutputFormatEnum.Jsonl)
                    {
                        Console.WriteLine(StructuredOutputFormatter.FormatEvent(agentEvent, plan.IncludeStats));
                    }

                    switch (agentEvent)
                    {
                        case AssistantTextEvent textEvent:
                            finalAssistantResponse.Append(textEvent.Text);
                            if (plan.Format == OutputFormatEnum.Text && plan.Streamed)
                            {
                                Console.Write(textEvent.Text);
                            }
                            break;

                        case AssistantThinkingEvent thinkingEvent:
                            // Thinking is display-only: never part of the final response, and in text mode it
                            // goes to stderr so stdout stays the answer (and --output-last-message is clean).
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                Console.Error.Write(thinkingEvent.Text);
                            }
                            break;

                        case HeartbeatEvent heartbeatEvent:
                            stepCount = heartbeatEvent.StepNumber;
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.working", heartbeatEvent.StepNumber)));
                            }
                            break;

                        case ContextStatusEvent contextStatusEvent:
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                string contextLine =
                                    Loc.T("cli.print.contextUsage", contextStatusEvent.EstimatedTokens, contextStatusEvent.UsableInputLimit, contextStatusEvent.RemainingTokens);
                                if (string.Equals(contextStatusEvent.WarningLevel, "critical", StringComparison.Ordinal))
                                {
                                    Console.Error.WriteLine(ConsoleMessageStyler.Failure(contextLine));
                                }
                                else if (string.Equals(contextStatusEvent.WarningLevel, "approaching", StringComparison.Ordinal))
                                {
                                    Console.Error.WriteLine(ConsoleMessageStyler.Notification(contextLine));
                                }
                            }
                            break;

                        case VerifyStartedEvent verifyStartedEvent:
                            if (plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(ConsoleMessageStyler.Notification(VerifyEventText.Started(verifyStartedEvent)));
                            break;

                        case RouteSelectedEvent routeSelectedEvent:
                            if (plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(ConsoleMessageStyler.Notification(RoutingEventText.Route(routeSelectedEvent)));
                            break;

                        case SpendStatusEvent spendStatusEvent:
                            if (plan.Format == OutputFormatEnum.Text && RoutingEventText.Spend(spendStatusEvent) is string spendLine) Console.Error.WriteLine(ConsoleMessageStyler.Notification(spendLine));
                            break;

                        case VerifyCompletedEvent verifyCompletedEvent:
                            if (plan.Format == OutputFormatEnum.Text) Console.Error.WriteLine(verifyCompletedEvent.Passed ? ConsoleMessageStyler.Notification(VerifyEventText.Completed(verifyCompletedEvent)) : ConsoleMessageStyler.Failure(VerifyEventText.Completed(verifyCompletedEvent)));
                            break;

                        case ContextCompactedEvent contextCompactedEvent:
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                Console.Error.WriteLine(
                                    ConsoleMessageStyler.Notification(
                                        Loc.T("cli.print.autoCompacted", contextCompactedEvent.Strategy, contextCompactedEvent.EstimatedTokensBefore, contextCompactedEvent.EstimatedTokensAfter)));
                            }
                            break;

                        case ErrorEvent errorEvent:
                            // Under Deny a refused call is reported as such; an approval rule may have allowed others.
                            if (plan.Format == OutputFormatEnum.Text && errorEvent.Code == "tool_call_denied" && runtime.ApprovalPolicy == ApprovalPolicyEnum.Deny)
                            {
                                Console.Error.WriteLine(ConsoleMessageStyler.Failure(ToolCallRenderer.FormatToolLogLine(Loc.T("cli.print.toolCallDenied", lastProposedTool), isTerminal: true)));
                            }
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                Console.Error.WriteLine(ConsoleMessageStyler.Failure(Loc.T("cli.print.errorWithCode", errorEvent.Code, errorEvent.Message)));
                                CertificateWarningHint.WriteIfNeeded(
                                    errorEvent.Code,
                                    errorEvent.Message,
                                    runtime.MuxSettings.IgnoreCertErrors);
                            }
                            if (exitCode == 0 || errorEvent.Code != "tool_call_denied")
                            {
                                exitCode = errorEvent.Code == "tool_call_denied" ? 2 : errorEvent.Code == "spend_cap_reached" ? 3 : 1;
                            }
                            break;

                        case ToolCallProposedEvent proposedEvent:
                            stepCount++;
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                Console.Error.WriteLine(ConsoleMessageStyler.Notification(Loc.T("cli.print.working", stepCount)));
                                if (verbose)
                                {
                                    string summary = ToolCallRenderer.FormatToolSummary(
                                        proposedEvent.ToolCall.Name,
                                        proposedEvent.ToolCall.Arguments);
                                    Console.Error.WriteLine(
                                        ConsoleMessageStyler.Notification(ToolCallRenderer.FormatToolCallLine(summary)));
                                }
                            }
                            lastProposedTool = proposedEvent.ToolCall.Name;
                            break;

                        case ToolCallCompletedEvent completedEvent:
                            if (plan.Format == OutputFormatEnum.Text)
                            {
                                if (verbose)
                                {
                                    string resultPreview = completedEvent.Result.Content ?? Loc.T("cli.print.noContent");
                                    if (resultPreview.Length > 200)
                                    {
                                        resultPreview = resultPreview.Substring(0, 200) + "...";
                                    }
                                    string status = completedEvent.Result.Success ? "ok" : "failed";
                                    string line = ToolCallRenderer.FormatToolExecutionLine(
                                        completedEvent.ToolName,
                                        resultPreview,
                                        status,
                                        completedEvent.ElapsedMs);
                                    string styledLine = completedEvent.Result.Success
                                        ? ConsoleMessageStyler.Success(line)
                                        : ConsoleMessageStyler.Failure(line);
                                    Console.Error.WriteLine(styledLine);
                                    if (!completedEvent.Result.Success)
                                    {
                                        CertificateWarningHint.WriteIfNeeded(
                                            null,
                                            completedEvent.Result.Content,
                                            runtime.MuxSettings.IgnoreCertErrors);
                                    }
                                    Console.Error.WriteLine();
                                }
                                else if (!completedEvent.Result.Success)
                                {
                                    CertificateWarningHint.WriteIfNeeded(
                                        null,
                                        completedEvent.Result.Content,
                                        runtime.MuxSettings.IgnoreCertErrors);
                                }
                            }
                            break;

                        default:
                            break;
                    }
                }

                // Plan mode: the plan presented with exit_plan is the result (the streamed text is commentary).
                string? planText = loopOptions.PlanMode ? agentLoop.Interaction.LastProposal?.ToText() : null;
                resultText = planText ?? finalAssistantResponse.ToString();

                bool schemaFailed = false;
                if (outputSchemaJson != null && exitCode == 0)
                {
                    string? schemaViolation = OutputSchemaValidator.Validate(outputSchemaJson, resultText);
                    if (schemaViolation != null)
                    {
                        PrintErrorReporter.EmitRuntimeError(
                            plan.Format,
                            PrintErrorReporter.CreateRuntimeError("schema_validation_failed", $"Output did not conform to --output-schema: {schemaViolation}", runtime), // i18n: ignore
                            runtime.MuxSettings.IgnoreCertErrors);
                        exitCode = 1;
                        schemaFailed = true;
                    }
                }

                if (plan.Format == OutputFormatEnum.Text)
                {
                    // Buffered text withholds the answer until the run is done, then emits it in one write.
                    if (!plan.Streamed)
                    {
                        Console.Write(resultText);
                    }
                    else if (planText != null)
                    {
                        Console.WriteLine();
                        Console.WriteLine();
                        Console.Write(planText);
                    }

                    Console.WriteLine();

                    // Text output never carries stats inline; --stats surfaces them as a one-line stderr
                    // footer so stdout stays exactly the answer.
                    if (plan.EmitTextStatsFooter)
                    {
                        Console.Error.WriteLine(StructuredOutputFormatter.FormatTextStatsFooter(completedForSummary));
                    }
                }

                if (plan.Format == OutputFormatEnum.Json && !schemaFailed)
                {
                    Console.WriteLine(StructuredOutputFormatter.FormatRunSummary(
                        completedForSummary, resultText, sessionId, plan.IncludeStats));
                }

                finalConversation = new List<ConversationMessage>(agentLoop.FinalConversation);
            }

            return new PrintTurnResult
            {
                ExitCode = exitCode,
                AssistantText = resultText,
                FinalConversation = finalConversation
            };
        }

        internal static string ExtractTurnPrompt(string line)
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString() ?? string.Empty;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in new string[] { "prompt", "text", "content" })
                {
                    if (root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                    {
                        return value.GetString() ?? string.Empty;
                    }
                }

                throw new InvalidOperationException("input record must contain a 'prompt', 'text', or 'content' string field.");
            }

            throw new InvalidOperationException("input record must be a JSON object or a JSON string.");
        }

        internal static List<ConversationMessage> StripSystemMessages(IReadOnlyList<ConversationMessage> conversation)
        {
            List<ConversationMessage> result = new List<ConversationMessage>();
            foreach (ConversationMessage message in conversation)
            {
                if (message.Role != RoleEnum.System)
                {
                    result.Add(message);
                }
            }

            return result;
        }

        // Resolves @path mentions on the prompt as typed (reporting what was attached on stderr), expands a skill
        // invocation, and appends the attachment block to whatever text results, so a mention passed to a skill
        // is attached rather than swallowed into the skill's arguments.
        private static string ExpandPrompt(string prompt, SkillRuntime? skills, ResolvedRuntime runtime, CancellationToken cancellationToken)
        {
            string expanded = ExpandSkillInvocation(prompt, skills, runtime.WorkingDirectory);
            if (string.IsNullOrEmpty(prompt) || prompt.IndexOf('@') < 0)
            {
                return expanded;
            }

            Mux.Core.Context.FileMentionResolver resolver = new Mux.Core.Context.FileMentionResolver(runtime.WorkingDirectory, runtime.MuxSettings.FileMentionMaxBytes);
            Mux.Core.Context.FileMentionResult mentions = resolver.ResolveAsync(prompt, cancellationToken).GetAwaiter().GetResult();
            foreach (string line in Mux.Core.Context.FileMentionResolver.Describe(mentions))
            {
                Console.Error.WriteLine(ConsoleMessageStyler.Notification(line));
            }

            return mentions.Block.Length == 0 ? expanded : expanded.TrimEnd() + "\n\n" + mentions.Block;
        }

        private static string ExpandSkillInvocation(string prompt, SkillRuntime? skills, string workingDirectory)
        {
            if (skills == null || !SkillInvocationExpander.TryParse(prompt, out string name, out string arguments))
            {
                return prompt;
            }

            if (!skills.TryGetSkill(name, workingDirectory, out Skill skill) || !skill.Manifest.UserInvocable)
            {
                return prompt;
            }

            return SkillInvocationExpander.Expand(skill, arguments).Prompt;
        }

        private static string BuildSchemaDirective(string schemaJson)
        {
            return "You must respond with a single JSON value that strictly conforms to the following JSON " // i18n: ignore
                + "Schema. Output only the JSON value: no prose, no explanation, and no Markdown code fences." // i18n: ignore
                + Environment.NewLine + Environment.NewLine
                + "JSON Schema:" + Environment.NewLine + schemaJson; // i18n: ignore
        }

        private static string ResolvePrompt(PrintSettings settings)
        {
            if (!string.IsNullOrWhiteSpace(settings.Prompt))
            {
                return settings.Prompt!;
            }

            if (Console.IsInputRedirected)
            {
                return Console.In.ReadToEnd();
            }

            return string.Empty;
        }

        private static string? PrepareOutputLastMessagePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            string fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            return fullPath;
        }

        private static void WriteLastMessageArtifact(string path, string content)
        {
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath) ?? Directory.GetCurrentDirectory();
            Directory.CreateDirectory(directory);

            string tempFile = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(tempFile, content ?? string.Empty);
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }

                File.Move(tempFile, fullPath);
            }
            catch
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }

                throw;
            }
        }

        #endregion
    }
}
