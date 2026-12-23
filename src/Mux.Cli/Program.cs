namespace Mux.Cli
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Localization;
    using TUIKit.Terminal;

    /// <summary>
    /// Entry point for the mux CLI application.
    /// </summary>
    public static class Program
    {
        #region Public-Methods

        /// <summary>
        /// Application entry point. Dispatches the mux command pipeline.
        /// </summary>
        /// <param name="args">Command-line arguments.</param>
        /// <returns>The process exit code.</returns>
        public static int Main(string[] args)
        {
            // The interface language comes from settings, MUX_LOCALE, LC_ALL, LANG, or the OS (CliLocale). It is
            // restored on return so an in-process caller (the test hosts) keeps its own locale.
            string previousLocale = Loc.LocaleCode;
            try
            {
                return Run(args);
            }
            finally
            {
                Loc.SetLocale(previousLocale);
            }
        }

        #endregion

        #region Private-Methods

        private static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            bool isVersionRequest = args.Any(a => a == "--version" || a == "/version")
                || (args.Length == 1 && args[0] == "-v");
            if (isVersionRequest)
            {
                Console.WriteLine($"mux v{Defaults.ProductVersion}");
                return 0;
            }

            string? configDirectoryOverride = GetConfigDirectoryOverride(args);
            CliLocale.Apply(configDirectoryOverride);
            if (args.Any(a => a == "--help" || a == "-h" || a == "-?" || a == "/?"))
            {
                PrintHelp();
                return 0;
            }

            using IDisposable configScope = SettingsLoader.PushConfigDirectoryOverride(configDirectoryOverride);

            // OpenTelemetry export (off unless "observability.enabled" or MUX_OBSERVABILITY_ENABLED). One host per
            // process, disposed on exit so buffered spans and metrics flush. Only `mux serve` is long-running
            // enough to serve the Prometheus endpoint; other commands push over OTLP. Never throws.
            bool isServeCommand = args.Any(a => a == "serve") && !(args.Length > 0 && string.Equals(args[0], "mcp", StringComparison.OrdinalIgnoreCase));
            using Mux.Hosting.MuxObservabilityHost observability = Mux.Hosting.MuxObservabilityHost.StartFromSettings(isServeCommand, null);

            bool isNonInteractiveCommand = args.Any(a =>
                a == "--print"
                || a == "-p"
                || a == "print"
                || a == "probe"
                || a == "endpoint"
                || a == "serve"
                || a == "export"
                || a == "plugin"
                || a == "worktree" || a == "pricing"
                || a == "memory"
                || a == "mcp"
                || a == "mirror"
                || a == "cloud")
                || (args.Length > 0 && string.Equals(args[0], "agent", StringComparison.OrdinalIgnoreCase));

            if (!isNonInteractiveCommand && !Console.IsOutputRedirected)
            {
                // Printed to the normal screen (before the TUI switches to its alternate screen) so the
                // wordmark stays in the terminal scrollback after mux exits. Blank lines fence the art.
                Console.WriteLine(Loc.T("cli.banner.tagline", Defaults.ProductVersion));
                Console.WriteLine();
                // Terminal.app draws block glyphs from the font, leaving bands between rows, so there the
                // wordmark is printed as reverse-video cells instead (MUX_BLOCK_ART overrides the choice).
                foreach (string row in MuxBanner.ScrollbackLines(Mux.Core.Branding.BlockArt.TerminalMode()))
                {
                    Console.WriteLine(row);
                }

                Console.WriteLine();

                // Bring up the background tray agent (REST server + dashboard) if it is not already running,
                // so the dashboard and usage telemetry are available while the interactive session runs.
                // Best-effort: never blocks or fails startup.
                Mux.Core.Startup.AgentLauncher.EnsureRunning();
            }

            return Dispatch(args);
        }

        /// <summary>
        /// Prints the branded help text matching the mux specification.
        /// </summary>
        private static void PrintHelp()
        {
            Console.WriteLine(Loc.T("cli.help.text", Defaults.ProductVersion));
        }

        // Normalize launch-time --label/--tag values and seed them onto the interactive app. Invalid entries
        // are silently dropped (the flags are a convenience; the /label and /tag commands report errors).
        private static void SeedLaunchMetadata(MuxTuiApp app, List<string> labels, List<string> tags)
        {
            List<string> normalizedLabels = new List<string>();
            foreach (string raw in labels)
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(raw, out string label, out _)
                    && !normalizedLabels.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                {
                    normalizedLabels.Add(label);
                }
            }

            List<Mux.Core.Sessions.SessionTag> normalizedTags = new List<Mux.Core.Sessions.SessionTag>();
            foreach (string raw in tags)
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(raw, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null
                    && !normalizedTags.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    normalizedTags.Add(tag);
                }
            }

            if (normalizedLabels.Count > 0 || normalizedTags.Count > 0)
            {
                app.SeedLaunchMetadata(normalizedLabels, normalizedTags);
            }
        }

        private static string? GetConfigDirectoryOverride(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--config-dir", StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1 < args.Length ? args[i + 1] : null;
                }

                const string Prefix = "--config-dir=";
                if (arg.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring(Prefix.Length);
                }
            }

            return null;
        }

        private static int Dispatch(string[] args)
        {
            try
            {
                if (args.Length > 0 && string.Equals(args[0], "agent", StringComparison.OrdinalIgnoreCase))
                {
                    return Mux.Cli.Commands.AgentCommand.Run(args.Skip(1).ToArray(), Console.Out, Console.Error);
                }

                if (args.Length > 0 && string.Equals(args[0], "cloud", StringComparison.OrdinalIgnoreCase))
                {
                    return Mux.Cli.Commands.CloudCommand.Run(args.Skip(1).ToArray(), Console.In, Console.Out, Console.Error);
                }

                if (args.Length > 0 && string.Equals(args[0], "print", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    PrintSettings settings = CliArgumentParser.ParsePrint(commandArgs);

                    // print is not bracketed with blank lines: it streams the model's answer straight to
                    // stdout (terminated by a single newline), so it stays clean for humans and pipes alike.
                    return new PrintCommand()
                        .ExecuteAsync(new CommandContext("print", args), settings, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }

                if (args.Any(a => string.Equals(a, "--print", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a, "-p", StringComparison.OrdinalIgnoreCase)))
                {
                    PrintSettings settings = CliArgumentParser.ParsePrint(args);
                    settings.Print = true;
                    return new PrintCommand()
                        .ExecuteAsync(new CommandContext("print", args), settings, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }

                if (args.Length > 0 && string.Equals(args[0], "probe", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    ProbeSettings settings = CliArgumentParser.ParseProbe(commandArgs);
                    return RunWrapped(() => new ProbeCommand()
                        .ExecuteAsync(new CommandContext("probe", args), settings, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 0 && string.Equals(args[0], "endpoint", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    EndpointSettings settings = CliArgumentParser.ParseEndpoint(commandArgs);
                    return RunWrapped(() => new EndpointCommand()
                        .ExecuteAsync(new CommandContext("endpoint", args), settings, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 1 && string.Equals(args[0], "skill", StringComparison.OrdinalIgnoreCase) && Mux.Cli.Commands.SkillPackCommand.Handles(args.Skip(1).ToArray()))
                {
                    string[] packArgs = args.Skip(1).ToArray();
                    return RunWrapped(() => Mux.Cli.Commands.SkillPackCommand.Run(packArgs));
                }

                if (args.Length > 0 && string.Equals(args[0], "skill", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    SkillSettings settings = CliArgumentParser.ParseSkill(commandArgs);
                    return RunWrapped(() => new Mux.Cli.Commands.SkillCommand()
                        .ExecuteAsync(new CommandContext("skill", args), settings, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 0 && string.Equals(args[0], "serve", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return RunWrapped(() => new Mux.Cli.Commands.ServeCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 0 && string.Equals(args[0], "export", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return new Mux.Cli.Commands.ExportCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }

                if (args.Length > 0 && string.Equals(args[0], "mirror", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return new Mux.Cli.Commands.MirrorCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }

                if (args.Length > 0 && string.Equals(args[0], "session", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return RunWrapped(() => new Mux.Cli.Commands.SessionCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 0 && string.Equals(args[0], "memory", StringComparison.OrdinalIgnoreCase))
                {
                    string[] memoryArgs = args.Skip(1).ToArray();
                    return RunWrapped(() => new Mux.Cli.Commands.MemoryCommand()
                        .RunAsync(memoryArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                if (args.Length > 0 && string.Equals(args[0], "worktree", StringComparison.OrdinalIgnoreCase)) return RunWrapped(() => new Mux.Cli.Commands.WorktreeCommand().RunAsync(args.Skip(1).ToArray(), CancellationToken.None).GetAwaiter().GetResult());
                if (args.Length > 0 && string.Equals(args[0], "pricing", StringComparison.OrdinalIgnoreCase)) return RunWrapped(() => new Mux.Cli.Commands.PricingCommand().RunAsync(args.Skip(1).ToArray(), CancellationToken.None).GetAwaiter().GetResult());

                // `mux mcp serve`: stdout carries the MCP protocol, so no banner and no spacing wrapper.
                if (args.Length > 0 && string.Equals(args[0], "mcp", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return new Mux.Cli.Commands.McpServeCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }

                if (args.Length > 0 && string.Equals(args[0], "plugin", StringComparison.OrdinalIgnoreCase))
                {
                    string[] commandArgs = args.Skip(1).ToArray();
                    return RunWrapped(() => new Mux.Cli.Commands.PluginCommand()
                        .RunAsync(commandArgs, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult());
                }

                // Default path: the TUIKit-hosted interactive shell.
                return RunInteractive(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        /// <summary>
        /// Runs a table-rendering command (<c>probe</c>, <c>endpoint</c>, <c>skill</c>) bracketed by exactly
        /// one blank line before and one blank line after its stdout, so its output is visually separated
        /// from the shell prompt. A tracking writer observes what the command emits: because some renderers
        /// (the table widget) leave the cursor mid-line, the trailing block first terminates the last line
        /// when needed and then adds the blank line, giving each command the same symmetric spacing. JSON and
        /// JSONL consumers tolerate the surrounding whitespace. The trailing block is emitted even when the
        /// command throws. <c>print</c> is intentionally not wrapped: it streams the assistant's answer to
        /// stdout terminated by a single newline, so it stays clean for humans and pipes without extra blanks.
        /// </summary>
        /// <param name="run">The command invocation to execute.</param>
        /// <returns>The command's exit code.</returns>
        private static int RunWrapped(Func<int> run)
        {
            TextWriter original = Console.Out;
            OutputSpacingWriter tracker = new OutputSpacingWriter(original);
            Console.SetOut(tracker);
            tracker.Write(Environment.NewLine);
            try
            {
                return run();
            }
            finally
            {
                if (!tracker.LastWriteEndedLine)
                {
                    tracker.Write(Environment.NewLine);
                }

                tracker.Write(Environment.NewLine);
                tracker.Flush();
                Console.SetOut(original);
            }
        }

        /// <summary>
        /// A pass-through <see cref="TextWriter"/> that forwards every write to an inner writer while
        /// remembering whether the most recent write ended on a line break. Used to bracket command output
        /// with consistent spacing regardless of whether the command's last write terminated its line.
        /// </summary>
        private sealed class OutputSpacingWriter : TextWriter
        {
            private readonly TextWriter _Inner;

            /// <summary>
            /// Initializes a new instance of the <see cref="OutputSpacingWriter"/> class.
            /// </summary>
            /// <param name="inner">The writer to forward output to.</param>
            public OutputSpacingWriter(TextWriter inner)
            {
                _Inner = inner;
            }

            /// <summary>
            /// True when the most recently written character was a line feed (or nothing has been written).
            /// </summary>
            public bool LastWriteEndedLine { get; private set; } = true;

            /// <inheritdoc />
            public override System.Text.Encoding Encoding => _Inner.Encoding;

            /// <inheritdoc />
            public override void Write(char value)
            {
                _Inner.Write(value);

                // Ignore carriage returns so a "\r\n" sequence is still recognized as ending a line.
                if (value != '\r')
                {
                    LastWriteEndedLine = value == '\n';
                }
            }

            /// <inheritdoc />
            public override void Write(string? value)
            {
                _Inner.Write(value);

                if (string.IsNullOrEmpty(value))
                {
                    return;
                }

                char last = value[value.Length - 1];
                if (last != '\r')
                {
                    LastWriteEndedLine = last == '\n';
                }
            }

            /// <inheritdoc />
            public override void Flush()
            {
                _Inner.Flush();
            }
        }

        /// <summary>
        /// Resolves runtime configuration and runs the TUIKit interactive shell to completion.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        /// <returns>The process exit code.</returns>
        private static int RunInteractive(string[] args)
        {
            InteractiveSettings settings = CliArgumentParser.ParseInteractive(args);
            ResolvedRuntime runtime = CommandRuntimeResolver.ResolveRuntime(
                settings, "interactive", supportsMcp: true, allowAskApproval: true);

            // The default "ask" policy maps to AutoSafe: read-only tools run automatically and mutating tools escalate
            // to the approval modal (wired below). --yolo or --approval-policy auto approves all; deny blocks all.
            ApprovalPolicyEnum effectivePolicy = runtime.ApprovalPolicy;
            if (effectivePolicy == ApprovalPolicyEnum.Ask)
            {
                effectivePolicy = ApprovalPolicyEnum.AutoSafe;
            }

            AgentLoopOptions template = BuildInteractiveTemplate(runtime, settings, effectivePolicy, null);
            Mux.Cli.App.TuiRoutingSession.LaunchProfile = settings.Routing;

            // Durable usage telemetry: one store/recorder per process, shared by every job (and, through
            // the template, by subagents). Best-effort — a disabled or unopenable store yields a no-op
            // recorder and never affects the run. Disposed in the finally below to flush buffered events.
            Mux.Core.Telemetry.UsageTelemetry usageTelemetry = Mux.Core.Telemetry.UsageTelemetry.Create(
                runtime.MuxSettings, runtime.Metadata.ConfigDirectory, null);
            template.UsageRecorder = usageTelemetry.Recorder;

            // Subagent delegation: load the user-authored subagents and, when any are valid, offer the
            // spawn_subagent tool. The executor runs each subagent as an isolated nested agent loop off the
            // live template, and resolves a subagent's optional endpoint override against endpoints.json.
            List<EndpointConfig> subagentEndpoints = SettingsLoader.LoadEndpoints();
            Mux.Core.Subagents.SubagentRegistry subagentRegistry =
                new Mux.Core.Subagents.SubagentRegistry(SettingsLoader.LoadSubagents());
            if (subagentRegistry.Count > 0)
            {
                template.Subagents = subagentRegistry;
                template.SubagentExecutor = new Mux.Core.Subagents.AgentLoopSubagentExecutor(
                    () => template,
                    (string name) =>
                    {
                        try
                        {
                            return SettingsLoader.ResolveEndpoint(subagentEndpoints, name, null, null, null, null, null);
                        }
                        catch (InvalidOperationException)
                        {
                            return null;
                        }
                    });
            }

            JobManager jobManager = JobManager.CreateForAgentLoop(template, runtime.MuxSettings.MaxConcurrency);

            // The built-in tool set fills {ToolDescriptions}; MCP tools are appended on top of the resulting
            // base prompt as servers connect. `basePrompt`/`baseCompaction` hold the MCP-free prompt so the
            // MCP section can be rebuilt without disturbing the model's core instructions.
            List<ToolDefinition> builtInTools = new BuiltInToolRegistry(runtime.MuxSettings).GetToolDefinitions();
            string basePrompt = runtime.SystemPrompt;
            string baseCompaction = runtime.CompactionSystemPrompt;
            McpRuntime? mcpRuntime = null;
            SkillRuntime? skillRuntime = null;

            // Set once the interactive shell exists so MCP connection notices raised on the runtime's
            // background thread can be routed into the transcript. Null before the shell is built.
            MuxTuiApp? shell = null;

            // The shared coordinator that composes the live MCP tools + skills runtime (callable tools +
            // prompt awareness) onto the template. Rebind runs at startup, whenever the MCP tool set or the
            // skill set changes, and on profile switch; the template is read per job run so updates apply to
            // the next submitted turn.
            ToolRuntimeBinder toolBinder = new ToolRuntimeBinder(template, basePrompt, baseCompaction, builtInTools.Count);

            // Recurring prompts (/loop). The schedule_next tool is composed onto every turn but only offered while
            // a self-paced loop iteration is running.
            Mux.Core.Jobs.LoopScheduler loopScheduler = new Mux.Core.Jobs.LoopScheduler(
                runtime.MuxSettings.LoopMaxIterations, runtime.MuxSettings.LoopMinIntervalSeconds);
            // Background processes (process_start and friends) belong to this shell; disposing the registry when the
            // shell exits kills every process tree it started.
            using Mux.Core.Processes.BackgroundProcessRegistry processRegistry = new Mux.Core.Processes.BackgroundProcessRegistry(
                runtime.MuxSettings.BackgroundProcessMaxConcurrent, runtime.MuxSettings.BackgroundProcessOutputBytes);
            toolBinder.AdditionalProviders = new List<IExternalToolProvider>
            {
                new Mux.Core.Jobs.LoopToolProvider(loopScheduler),
                new Mux.Core.Processes.BackgroundProcessToolProvider(processRegistry)
            };

            // Persistent memory: the remember/forget/recall tools plus the memory index in the system prompt. Any
            // change (a tool call, '#' quick-add, /memory) rebinds so the next turn sees the new index.
            Mux.Core.Memory.MemoryStore memoryStore = Mux.Core.Memory.MemoryStore.FromConfigDirectory();
            Mux.Core.Memory.MemoryToolProvider memoryProvider = new Mux.Core.Memory.MemoryToolProvider(memoryStore, runtime.MuxSettings.MemoryMaxBytes);
            if (runtime.MuxSettings.MemoryEnabled)
            {
                toolBinder.AdditionalProviders.Add(memoryProvider);
                memoryStore.Changed += (object? sender, EventArgs e) => toolBinder.Rebind();
            }

            mcpRuntime = new McpRuntime(
                SettingsLoader.LoadMcpServers,
                toolBinder.Rebind,
                TimeSpan.FromSeconds(30),
                onNotice: message => shell?.PostNotice(message));
            toolBinder.McpRuntime = mcpRuntime;

            if (runtime.MuxSettings.SkillsEnabled)
            {
                skillRuntime = SkillRuntime.FromSettings(runtime.MuxSettings, toolBinder.Rebind);
                skillRuntime.TrustAllProjects = settings.TrustProjectSkills;
                toolBinder.SkillRuntime = skillRuntime;
            }

            try
            {
                string title = string.IsNullOrWhiteSpace(runtime.Endpoint.Model)
                    ? runtime.Endpoint.Name
                    : $"{runtime.Endpoint.Name} · {runtime.Endpoint.Model}";

                // Resolve the sessions directory the same way every other surface does (serve, desktop, tray
                // agent, export/print) so the interactive TUI reads and writes the SAME store — honoring
                // MUX_CONFIG_DIR. Using the bare default would pin the TUI to ~/.mux/sessions and hide sessions
                // created by the other surfaces whenever the config directory is relocated.
                SessionStore sessionStore = new SessionStore(
                    Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions"));

                // Per-turn undo/redo is available only inside a git work tree. Probe once at startup; when
                // the working directory is a repository, hand the shell a checkpoint manager so each turn is
                // snapshotted and /undo and /redo work. Outside a repo the shell reports the feature off.
                Mux.Core.Checkpoints.CheckpointManager? checkpointManager = null;
                try
                {
                    Mux.Core.Checkpoints.GitCheckpointService checkpointService =
                        new Mux.Core.Checkpoints.GitCheckpointService(runtime.WorkingDirectory);
                    if (checkpointService.IsRepositoryAsync(CancellationToken.None).GetAwaiter().GetResult())
                    {
                        checkpointManager = new Mux.Core.Checkpoints.CheckpointManager(checkpointService);
                    }
                }
                catch (Exception)
                {
                    // git unavailable or probe failed; leave undo/redo disabled.
                }

                // Load the plugin registry (event hooks + custom slash commands) once. The shell registers
                // the custom commands, fires session-start hooks in the background, and gates prompt
                // submission on user-prompt-submit hooks.
                Mux.Core.Plugins.PluginRegistry pluginRegistry =
                    new Mux.Core.Plugins.PluginRegistry(SettingsLoader.LoadPluginConfig());

                // pre-tool-use, post-tool-use, and stop hooks run inside each turn's agent loop.
                template.Hooks = pluginRegistry;

                // Baseline bind (wires the executor and leaves the prompt at its MCP-free base until the
                // first MCP discovery completes).
                toolBinder.Rebind();

                using MuxTuiApp app = new MuxTuiApp(
                    new ConsoleBackend(),
                    jobManager,
                    title,
                    effectivePolicy,
                    sessionStore,
                    runtime.Endpoint.Name,
                    runtime.Endpoint.Model,
                    onEndpointSelected: (EndpointConfig endpoint) =>
                    {
                        template.Endpoint = endpoint;

                        // Re-resolve the iteration cap for the newly selected endpoint so a per-model
                        // override (or its absence, falling back to the global default) takes effect on the
                        // next turn rather than staying pinned to whatever the startup endpoint resolved to.
                        template.MaxIterations = template.MuxSettings.GetEffectiveMaxAgentIterations(endpoint);
                    },
                    onValidateModel: (EndpointConfig endpoint, CancellationToken ct) =>
                        LlmClient.LoadModelAsync(endpoint, runtime.MuxSettings.IgnoreCertErrors, ct),
                    onPromptProfileSelected: (PromptProfile profile) =>
                    {
                        // Re-substitute placeholders for the current endpoint's tool support to form the new
                        // base prompt, then re-append the MCP section so the selected profile keeps MCP
                        // awareness.
                        bool toolsEnabled = template.Endpoint.Quirks?.SupportsTools ?? true;
                        (string systemPrompt, string compactionPrompt) = CommandRuntimeResolver.ResolveProfilePrompts(
                            profile, toolsEnabled, template.WorkingDirectory, builtInTools,
                            LoadInteractiveInstructions(settings, runtime.MuxSettings, template.WorkingDirectory));
                        toolBinder.SetProfilePrompt(systemPrompt, compactionPrompt);
                    },
                    onWorkingDirectoryChanged: (string newWorkingDirectory) =>
                    {
                        // /cwd changed the working directory. Point subsequent turns' tools at it and
                        // re-substitute {WorkingDirectory} in the active profile's system prompt so the model
                        // is told the new directory. The template is read per job run, so this takes effect on
                        // the next submitted turn.
                        template.WorkingDirectory = newWorkingDirectory;
                        bool toolsEnabled = template.Endpoint.Quirks?.SupportsTools ?? true;
                        PromptProfile activeProfile = SettingsLoader.GetActivePromptProfile();
                        Mux.Core.Prompting.ProjectInstructions instructions =
                            LoadInteractiveInstructions(settings, runtime.MuxSettings, newWorkingDirectory);
                        (string systemPrompt, string compactionPrompt) = CommandRuntimeResolver.ResolveProfilePrompts(
                            activeProfile, toolsEnabled, newWorkingDirectory, builtInTools, instructions);
                        toolBinder.SetProfilePrompt(systemPrompt, compactionPrompt);
                        PostProjectNotices(shell, instructions, skillRuntime, newWorkingDirectory);
                    },
                    onSettingsChanged: (MuxSettings changed) =>
                    {
                        // Apply the values the agent loop reads per turn from the template. The template is
                        // read per job run, so these take effect on the next submitted turn. Fields not on
                        // the template (concurrency, tool/process timeouts baked into tool instances, skills
                        // and task-planning wiring) are persisted and apply on next launch.
                        template.MuxSettings = changed;
                        template.MaxIterations = changed.GetEffectiveMaxAgentIterations(template.Endpoint);
                        template.MaxTokenBudget = changed.MaxTokenBudget;
                        template.TokenEstimationRatio = changed.TokenEstimationRatio;
                        template.ContextWindowSafetyMarginPercent = changed.ContextWindowSafetyMarginPercent;
                        template.AutoCompactEnabled = changed.AutoCompactEnabled;
                        template.ContextWarningThresholdPercent = changed.ContextWarningThresholdPercent;
                        template.CompactionStrategy = changed.CompactionStrategy;
                        template.CompactionPreserveTurns = changed.CompactionPreserveTurns;
                        template.IgnoreCertErrors = changed.IgnoreCertErrors;
                        loopScheduler.Configure(changed.LoopMaxIterations, changed.LoopMinIntervalSeconds);
                        processRegistry.Configure(changed.BackgroundProcessMaxConcurrent, changed.BackgroundProcessOutputBytes);
                        memoryProvider.MaxPromptBytes = changed.MemoryMaxBytes;
                        toolBinder.Rebind();
                    },
                    showSplash: string.IsNullOrWhiteSpace(settings.Prompt),
                    showBoundaries: runtime.MuxSettings.ShowBoundaryLines,
                    mcpRuntime: mcpRuntime,
                    skillRuntime: skillRuntime,
                    initialPrompt: settings.Prompt,
                    checkpointManager: checkpointManager,
                    pluginRegistry: pluginRegistry,
                    workingDirectory: runtime.WorkingDirectory,
                    usageQuery: usageTelemetry.CreateQueryService(
                        () => SettingsLoader.LoadPricing(),
                        new Mux.Core.Telemetry.SessionStoreMetadataIndex(sessionStore)),
                    enableFirstRunWizard: true,
                    loopScheduler: loopScheduler,
                    processRegistry: processRegistry,
                    memoryStore: runtime.MuxSettings.MemoryEnabled ? memoryStore : null);

                // Expose the shell so MCP connection notices (raised on the runtime's background thread once
                // Start() is called below) can be written into the transcript.
                shell = app;

                // Seed any launch-time labels/tags (`mux --label wip --tag env:prod`). Normalization drops
                // invalid entries; they attach to the session on its first save.
                SeedLaunchMetadata(app, settings.Labels, settings.Tags);

                // Route escalated tool approvals to the shell's modal. The template is captured by
                // CreateForAgentLoop and read per job run, so setting this before the run loop starts
                // (jobs only run after the user submits) takes effect for every job.
                template.InteractiveApprovalPrompt = app.RequestApprovalAsync;
                template.AskUserFunc = app.AskUserAsync;
                template.ReviewPlanFunc = app.ReviewPlanAsync;

                // Connect MCP servers and discover skills in the background. Once skills are known, report the
                // project instruction files and any project skills waiting on a trust decision.
                mcpRuntime.Start();
                skillRuntime?.Start();
                if (skillRuntime != null)
                {
                    SkillRuntime startedSkills = skillRuntime;
                    _ = startedSkills.FirstRefreshCompleted.ContinueWith(
                        (Task completed) => PostProjectNotices(shell, runtime.ProjectInstructions, startedSkills, template.WorkingDirectory),
                        TaskScheduler.Default);
                }
                else
                {
                    PostProjectNotices(shell, runtime.ProjectInstructions, null, runtime.WorkingDirectory);
                }

                using CancellationTokenSource cts = new CancellationTokenSource();
                app.RunAsync(cts.Token).GetAwaiter().GetResult();

                // Fire session-end hooks best-effort on a clean exit so cleanup plugins run.
                if (pluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.SessionEnd).Count > 0)
                {
                    try
                    {
                        new Mux.Core.Plugins.HookRunner()
                            .RunAsync(pluginRegistry, Mux.Core.Plugins.HookEventEnum.SessionEnd, "{\"event\":\"session-end\"}", runtime.WorkingDirectory, CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    }
                    catch (Exception)
                    {
                        // Session-end hooks are advisory; never fail the exit path.
                    }
                }

                return 0;
            }
            finally
            {
                skillRuntime?.Dispose();
                mcpRuntime.Dispose();
                jobManager.DisposeAsync().AsTask().GetAwaiter().GetResult();

                // Flush and close usage telemetry last so any events enqueued during the final turns land.
                usageTelemetry.Dispose();
            }
        }

        /// <summary>
        /// Builds the baseline agent-loop options cloned for each interactive job.
        /// </summary>
        private static void PostProjectNotices(MuxTuiApp? shell, Mux.Core.Prompting.ProjectInstructions instructions, SkillRuntime? skills, string workingDirectory)
        {
            if (shell == null)
            {
                return;
            }

            try
            {
                if (instructions.Sources.Count > 0)
                {
                    string root = SkillRuntime.ResolveProjectRoot(workingDirectory) ?? workingDirectory;
                    List<string> names = new List<string>();
                    foreach (string source in instructions.Sources)
                    {
                        string relative = Path.GetRelativePath(root, source);
                        names.Add(relative.StartsWith("..", StringComparison.Ordinal) ? source : relative.Replace('\\', '/'));
                    }

                    string list = string.Join(", ", names);
                    shell.PostNotice(instructions.DroppedSources.Count > 0
                        ? Loc.Plural("tui.notice.projectInstructionsSkipped", instructions.DroppedSources.Count, list)
                        : Loc.T(instructions.Truncated ? "tui.notice.projectInstructionsTruncated" : "tui.notice.projectInstructions", list));
                }

                SkillCatalogView? view = skills?.GetView(workingDirectory);
                if (view != null && view.BlockedCount > 0 && view.TrustLevel == ProjectTrustLevelEnum.Unknown)
                {
                    shell.PostNotice(Loc.Plural("tui.notice.projectSkillsBlocked", view.BlockedCount));
                }
            }
            catch (Exception)
            {
                // Notices are informational; never let them disturb the shell.
            }
        }

        private static Mux.Core.Prompting.ProjectInstructions LoadInteractiveInstructions(CommonSettings settings, MuxSettings muxSettings, string workingDirectory)
        {
            return settings.NoProjectInstructions
                ? new Mux.Core.Prompting.ProjectInstructions()
                : Mux.Core.Prompting.ProjectInstructionsLoader.LoadForSettings(muxSettings, workingDirectory);
        }

        private static AgentLoopOptions BuildInteractiveTemplate(
            ResolvedRuntime runtime,
            InteractiveSettings settings,
            ApprovalPolicyEnum approvalPolicy,
            Func<ToolCall, Task<string>>? promptFunc)
        {
            return new AgentLoopOptions(runtime.Endpoint)
            {
                MuxSettings = runtime.MuxSettings,
                IgnoreCertErrors = runtime.MuxSettings.IgnoreCertErrors,
                SystemPrompt = runtime.SystemPrompt,
                CompactionSystemPrompt = runtime.CompactionSystemPrompt,
                ApprovalPolicy = approvalPolicy,
                PromptUserFunc = promptFunc,
                WorkingDirectory = runtime.WorkingDirectory,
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
                MaxTokenBudget = runtime.MuxSettings.MaxTokenBudget,
                Verify = runtime.MuxSettings.Verify, Routing = runtime.Routing,
                SandboxPosture = runtime.SandboxPosture,
                AllowedTools = runtime.AllowedTools,
                DeniedTools = runtime.DeniedTools,
                AdditionalDirectories = runtime.AdditionalDirectories,
                Verbose = settings.Verbose
            };
        }

        #endregion
    }
}
