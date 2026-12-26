namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Prompting;
    using Mux.Core.Tools;

    /// <summary>
    /// The tools one agent loop can call: built-in tools, external providers (MCP connections, skills), and the user
    /// interaction tools. Lists what the model is offered, classifies and governs calls, and executes them under the
    /// shared write lease.
    /// <para>Thread safety: not thread-safe; one instance per agent loop, used from the run's loop.</para>
    /// </summary>
    internal sealed class AgentToolset
    {
        #region Private-Members

        private readonly AgentLoopOptions _Options;
        private readonly BuiltInToolRegistry _ToolRegistry;
        private readonly Mux.Core.Interaction.InteractionToolProvider _Interaction;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="AgentToolset"/> class.
        /// </summary>
        /// <param name="options">The run's options, read at each call.</param>
        /// <param name="toolRegistry">The built-in tools.</param>
        /// <param name="interaction">The <c>ask_user</c> and <c>exit_plan</c> tools.</param>
        internal AgentToolset(AgentLoopOptions options, BuiltInToolRegistry toolRegistry, Mux.Core.Interaction.InteractionToolProvider interaction)
        {
            _Options = options;
            _ToolRegistry = toolRegistry;
            _Interaction = interaction;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Merges every tool source and drops the tools the allow/deny policy or the read-only posture forbids.
        /// </summary>
        /// <returns>The definitions to offer the model.</returns>
        internal List<ToolDefinition> MergeToolDefinitions()
        {
            List<ToolDefinition> allTools = new List<ToolDefinition>();

            // Built-in tools
            List<ToolDefinition> builtInTools = _ToolRegistry.GetToolDefinitions();
            allTools.AddRange(builtInTools);

            // Additional (MCP) tools
            if (_Options.AdditionalTools != null)
            {
                allTools.AddRange(_Options.AdditionalTools);
            }

            // External tool providers (MCP connections, skills catalog).
            if (_Options.ExternalToolProviders != null)
            {
                foreach (IExternalToolProvider provider in _Options.ExternalToolProviders)
                {
                    allTools.AddRange(provider.GetToolDefinitions());
                }
            }

            // ask_user (and exit_plan in plan mode): the model's channel to the user.
            allTools.AddRange(_Interaction.GetToolDefinitions());

            // Apply tool governance so the model is never offered a tool it may not call: drop tools
            // excluded by the allow/deny policy, and (under the read-only posture) drop mutating tools.
            bool hasAllowDeny = (_Options.AllowedTools != null && _Options.AllowedTools.Count > 0)
                || (_Options.DeniedTools != null && _Options.DeniedTools.Count > 0);
            if (hasAllowDeny || _Options.SandboxPosture == SandboxPostureEnum.ReadOnly)
            {
                List<ToolDefinition> permitted = new List<ToolDefinition>();
                foreach (ToolDefinition tool in allTools)
                {
                    if (!ToolGovernance.IsPermitted(tool.Name, _Options.AllowedTools, _Options.DeniedTools))
                    {
                        continue;
                    }

                    if (_Options.SandboxPosture == SandboxPostureEnum.ReadOnly
                        && ClassifyTool(tool.Name) == ToolMutationKind.Mutating)
                    {
                        continue;
                    }

                    permitted.Add(tool);
                }

                return permitted;
            }

            return allTools;
        }

        /// <summary>
        /// Checks a call against the allow/deny lists and the sandbox posture.
        /// </summary>
        /// <param name="toolCall">The proposed call.</param>
        /// <returns>Why the call is refused, or null when it may proceed.</returns>
        internal string? EvaluateToolGovernance(ToolCall toolCall)
        {
            if (!ToolGovernance.IsPermitted(toolCall.Name, _Options.AllowedTools, _Options.DeniedTools))
            {
                return PromptResolver.Shared.Resolve("result.tool_policy_denied", new Dictionary<string, string> { { "{ToolName}", toolCall.Name } });
            }

            if (_Options.SandboxPosture == SandboxPostureEnum.ReadOnly
                && ClassifyTool(toolCall.Name) == ToolMutationKind.Mutating)
            {
                return $"Tool '{toolCall.Name}' is blocked by the read-only sandbox posture.";
            }

            if (_Options.SandboxPosture == SandboxPostureEnum.WorkspaceWrite)
            {
                JsonElement arguments = ParseToolArguments(toolCall.Arguments);
                return ToolGovernance.CheckWorkspaceWrite(
                    toolCall.Name,
                    arguments,
                    _Options.WorkingDirectory,
                    _Options.AdditionalDirectories);
            }

            return null;
        }

        /// <summary>
        /// Whether a tool mutates. Unknown tools count as mutating.
        /// </summary>
        /// <param name="toolName">The tool name.</param>
        /// <returns>The mutation kind.</returns>
        internal ToolMutationKind ClassifyTool(string toolName)
        {
            if (_ToolRegistry.HasTool(toolName))
            {
                return _ToolRegistry.GetMutationKind(toolName);
            }

            // A provider that owns the tool decides its classification (a read-only skill, for example).
            IExternalToolProvider? provider = FindProviderFor(toolName);
            if (provider != null)
            {
                return provider.GetMutationKind(toolName);
            }

            // Unknown/external tools are treated as mutating, the safe default.
            return ToolMutationKind.Mutating;
        }

        /// <summary>
        /// The tool's source for telemetry: <c>builtin</c>, <c>skill</c>, <c>mcp</c>, <c>external</c>, or <c>unknown</c>.
        /// </summary>
        /// <param name="toolName">The tool name.</param>
        /// <returns>The kind label.</returns>
        internal string ToolKindOf(string toolName)
        {
            if (_ToolRegistry.HasTool(toolName)) return "builtin";

            IExternalToolProvider? provider = FindProviderFor(toolName);
            if (provider != null)
            {
                return provider is Mux.Core.Skills.SkillToolProvider || provider is Mux.Core.Skills.SkillRuntime
                    ? "skill"
                    : (toolName.Contains('.') ? "mcp" : "external");
            }

            return _Options.ExternalToolExecutor != null ? "mcp" : "unknown";
        }

        /// <summary>
        /// The tool's metric label: its name when built in, otherwise its kind.
        /// </summary>
        /// <param name="toolName">The tool name.</param>
        /// <returns>The label.</returns>
        internal string ToolLabelOf(string toolName)
        {
            // Only built-in tool names are a bounded set; every other tool collapses to its kind so MCP and
            // skill tool names (user configuration) never become metric label values. Spans keep the full name.
            return _ToolRegistry.HasTool(toolName) ? toolName : ToolKindOf(toolName);
        }

        /// <summary>
        /// Executes a tool call. A mutating tool holds the shared write lease, when one is configured, while it runs.
        /// </summary>
        /// <param name="toolCall">The approved call.</param>
        /// <param name="cancellationToken">Cancels the lease wait and the tool.</param>
        /// <returns>The tool result.</returns>
        internal async Task<ToolResult> ExecuteToolCallAsync(ToolCall toolCall, CancellationToken cancellationToken)
        {
            JsonElement arguments = ParseToolArguments(toolCall.Arguments);

            // Classify the tool: unknown/external (MCP) tools are treated as mutating (the safe default).
            ToolMutationKind mutationKind = ClassifyTool(toolCall.Name);

            // Mutating tools serialize through the shared workspace write lease when one is configured;
            // read-only tools bypass it and run concurrently across jobs.
            if (_Options.WriteLease != null && mutationKind == ToolMutationKind.Mutating)
            {
                Task<WriteLeaseHandle> acquire = _Options.WriteLease.AcquireAsync(_Options.JobId, cancellationToken);
                bool waited = !acquire.IsCompleted;
                long leaseWaitStart = Stopwatch.GetTimestamp();
                Activity? leaseActivity = null;
                if (waited)
                {
                    leaseActivity = MuxTelemetry.StartActivity("stage:write_lease_wait");
                    _Options.OnWriteLeaseWaitChanged?.Invoke(true);
                }

                WriteLeaseHandle handle;
                try
                {
                    handle = await acquire.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    MuxTelemetry.RecordException(leaseActivity, ex);
                    MuxTelemetry.Stop(leaseActivity);
                    if (waited) MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageWriteLeaseWait, MuxTelemetryNames.OutcomeError, MuxTelemetry.SecondsSince(leaseWaitStart));
                    throw;
                }

                if (waited)
                {
                    MuxTelemetry.SetOk(leaseActivity);
                    MuxTelemetry.Stop(leaseActivity);
                    MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageWriteLeaseWait, MuxTelemetryNames.OutcomeSuccess, MuxTelemetry.SecondsSince(leaseWaitStart));
                }

                try
                {
                    if (waited)
                    {
                        _Options.OnWriteLeaseWaitChanged?.Invoke(false);
                    }

                    return await ExecuteToolCallCoreAsync(toolCall, arguments, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    handle.Dispose();
                }
            }

            return await ExecuteToolCallCoreAsync(toolCall, arguments, cancellationToken).ConfigureAwait(false);
        }

        #endregion

        #region Private-Methods

        private IExternalToolProvider? FindProviderFor(string toolName)
        {
            if (_Interaction != null && _Interaction.HasTool(toolName))
            {
                return _Interaction;
            }

            if (_Options.ExternalToolProviders == null)
            {
                return null;
            }

            foreach (IExternalToolProvider provider in _Options.ExternalToolProviders)
            {
                if (provider.HasTool(toolName))
                {
                    return provider;
                }
            }

            return null;
        }

        private async Task<ToolResult> ExecuteToolCallCoreAsync(ToolCall toolCall, JsonElement arguments, CancellationToken cancellationToken)
        {
            // Check if it is a built-in tool
            if (_ToolRegistry.HasTool(toolCall.Name))
            {
                return await _ToolRegistry
                    .ExecuteAsync(toolCall.Id, toolCall.Name, arguments, _Options.WorkingDirectory, cancellationToken)
                    .ConfigureAwait(false);
            }

            // Try an external tool provider (MCP connection, skills catalog) that owns the tool.
            IExternalToolProvider? provider = FindProviderFor(toolCall.Name);
            if (provider != null)
            {
                return await provider
                    .ExecuteAsync(toolCall.Name, arguments, _Options.WorkingDirectory, cancellationToken)
                    .ConfigureAwait(false);
            }

            // Fall back to the legacy single external executor for MCP tools.
            if (_Options.ExternalToolExecutor != null)
            {
                return await _Options
                    .ExternalToolExecutor(toolCall.Name, arguments, _Options.WorkingDirectory, cancellationToken)
                    .ConfigureAwait(false);
            }

            // Unknown tool
            return new ToolResult
            {
                ToolCallId = toolCall.Id,
                Success = false,
                Content = JsonSerializer.Serialize(new { error = "unknown_tool", message = PromptResolver.Shared.Resolve("result.unknown_tool", new Dictionary<string, string> { { "{ToolName}", toolCall.Name } }) })
            };
        }

        private static JsonElement ParseToolArguments(string argumentsJson)
        {
            try
            {
                return JsonDocument.Parse(argumentsJson).RootElement.Clone();
            }
            catch (JsonException)
            {
                string repairedJson = argumentsJson.Replace("\\", "\\\\", StringComparison.Ordinal);
                return JsonDocument.Parse(repairedJson).RootElement.Clone();
            }
        }

        #endregion
    }
}
