namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Approvals;
    using Mux.Core.Models;
    using Mux.Core.Processes;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Connects the tools a <c>mux print</c> run adds to the built-in ones (MCP servers, skills, background processes, and
    /// memory) and owns them until disposed. Not thread safe.
    /// </summary>
    internal sealed class PrintToolHost : IDisposable
    {
        private McpRuntime? _McpRuntime = null;
        private SkillRuntime? _SkillRuntime = null;
        private BackgroundProcessRegistry? _ProcessRegistry = null;

        /// <summary>The run's skills. Null before <see cref="AttachAsync"/>, or when skills are disabled.</summary>
        internal SkillRuntime? Skills
        {
            get => _SkillRuntime;
        }

        /// <summary>
        /// Starts the run's tool sources and adds them to the loop options. Call once.
        /// </summary>
        /// <param name="loopOptions">The loop options to extend. Must not be null.</param>
        /// <param name="settings">The parsed command settings. Must not be null.</param>
        /// <param name="options">The checked options. Must not be null.</param>
        /// <param name="inputs">The loaded run inputs. Must not be null.</param>
        /// <param name="cancellationToken">A token that ends the wait for the first tool discovery.</param>
        internal async Task AttachAsync(AgentLoopOptions loopOptions, PrintSettings settings, PrintRunOptions options, PrintRunInputs inputs, CancellationToken cancellationToken)
        {
            ResolvedRuntime runtime = inputs.Runtime;

            // Connect MCP servers once for the invocation (shared across turns in jsonl input mode):
            // start, wait (bounded) for the first tool discovery, expose the tools to the loop, and
            // dispose with this host so the connections do not outlive the run.
            if (inputs.McpRequested && inputs.McpServers.Count > 0)
            {
                _McpRuntime = new McpRuntime(() => inputs.McpServers, () => { }, TimeSpan.FromSeconds(30));
                _McpRuntime.Start();
                await Task.WhenAny(
                    _McpRuntime.FirstRefreshCompleted,
                    Task.Delay(TimeSpan.FromSeconds(30), cancellationToken)).ConfigureAwait(false);

                loopOptions.AdditionalTools = _McpRuntime.CurrentTools;
                loopOptions.ExternalToolExecutor = _McpRuntime.ExecuteToolAsync;
                loopOptions.EffectiveToolCount = runtime.Capabilities.EffectiveToolCount + _McpRuntime.CurrentTools.Count;
            }

            if (options.PermissionPromptRequested)
            {
                ConfigurePermissionPrompt(loopOptions, settings, _McpRuntime, options.PermissionPromptTimeoutSeconds);
            }

            // Discover skills once for the invocation (user skills plus the project's checked-in skills,
            // which need --trust-project-skills or a recorded trust decision when they carry commands).
            // They join the loop as an external provider and are listed in the system prompt, and a
            // "/<skill> args" prompt expands into that skill's instructions.
            if (runtime.MuxSettings.SkillsEnabled)
            {
                _SkillRuntime = SkillRuntime.FromSettings(runtime.MuxSettings, () => { });
                _SkillRuntime.TrustAllProjects = settings.TrustProjectSkills;
                _SkillRuntime.Start();
                await Task.WhenAny(
                    _SkillRuntime.FirstRefreshCompleted,
                    Task.Delay(TimeSpan.FromSeconds(10), cancellationToken)).ConfigureAwait(false);

                loopOptions.ExternalToolProviders = new List<IExternalToolProvider> { _SkillRuntime };
                loopOptions.SystemPrompt += _SkillRuntime.BuildPromptSection(runtime.WorkingDirectory);
                loopOptions.EffectiveToolCount += _SkillRuntime.GetToolDefinitions().Count;
            }

            // Background processes started with process_start live only as long as this command; disposing
            // this host kills any that are still running.
            _ProcessRegistry = new BackgroundProcessRegistry(runtime.MuxSettings.BackgroundProcessMaxConcurrent, runtime.MuxSettings.BackgroundProcessOutputBytes);
            loopOptions.ExternalToolProviders ??= new List<IExternalToolProvider>();
            loopOptions.ExternalToolProviders.Add(new BackgroundProcessToolProvider(_ProcessRegistry));

            // Persistent memory: the remember/forget/recall tools and the memory index in the system prompt.
            if (runtime.MuxSettings.MemoryEnabled)
            {
                Mux.Core.Memory.MemoryToolProvider memoryProvider = new Mux.Core.Memory.MemoryToolProvider(
                    Mux.Core.Memory.MemoryStore.FromConfigDirectory(), runtime.MuxSettings.MemoryMaxBytes);
                loopOptions.ExternalToolProviders.Add(memoryProvider);
                loopOptions.SystemPrompt += memoryProvider.BuildPromptSection(runtime.WorkingDirectory);
            }
        }

        /// <summary>
        /// Disconnects the MCP servers, stops the skills, and kills background processes still running.
        /// </summary>
        public void Dispose()
        {
            _McpRuntime?.Dispose();
            _SkillRuntime?.Dispose();
            _ProcessRegistry?.Dispose();
        }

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
    }
}
