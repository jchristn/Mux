namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Builds the agent loop options of a <c>mux print</c> run. Stateless.
    /// </summary>
    internal static class PrintLoopOptionsBuilder
    {
        /// <summary>
        /// Builds the options shared by every turn of the run. Tools beyond the built-in ones are attached later by
        /// <see cref="PrintToolHost"/>.
        /// </summary>
        /// <param name="settings">The parsed command settings. Must not be null.</param>
        /// <param name="inputs">The loaded run inputs. Must not be null.</param>
        /// <param name="usageTelemetry">The telemetry the run's usage is recorded to. Must not be null.</param>
        /// <returns>The loop options.</returns>
        internal static AgentLoopOptions Build(PrintSettings settings, PrintRunInputs inputs, Mux.Core.Telemetry.UsageTelemetry usageTelemetry)
        {
            ResolvedRuntime runtime = inputs.Runtime;
            AgentLoopOptions loopOptions = new AgentLoopOptions(runtime.Endpoint)
            {
                MuxSettings = runtime.MuxSettings,
                IgnoreCertErrors = runtime.MuxSettings.IgnoreCertErrors,
                UsageRecorder = usageTelemetry.Recorder,
                Pricing = SettingsLoader.LoadPricing(runtime.Endpoint.AdapterType),
                Routing = runtime.Routing,
                // Resumable only when the run is written to a session (a session flag without --no-session-persistence).
                SessionResumable = inputs.PersistSession,
                SystemPrompt = inputs.SystemPrompt,
                // ask is only reachable with --permission-prompt-tool; like the interactive shell it runs as AutoSafe, so
                // read-only tools run and the rest are sent to the prompt tool.
                ApprovalPolicy = runtime.ApprovalPolicy == ApprovalPolicyEnum.Ask ? ApprovalPolicyEnum.AutoSafe : runtime.ApprovalPolicy,
                WorkingDirectory = runtime.WorkingDirectory,
                SessionId = inputs.SessionId,
                MaxTokenBudget = runtime.MuxSettings.MaxTokenBudget,
                Verify = settings.ResolveVerify(runtime.MuxSettings.Verify), ProjectVerify = string.IsNullOrWhiteSpace(settings.Verify),
                SandboxPosture = runtime.SandboxPosture,
                PlanMode = settings.Plan,
                AllowedTools = runtime.AllowedTools,
                DeniedTools = runtime.DeniedTools,
                AdditionalDirectories = runtime.AdditionalDirectories,
                ConversationHistory = inputs.LoadedSnapshot?.ConversationHistory ?? new List<ConversationMessage>(),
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

            if (inputs.McpRequested)
            {
                loopOptions.McpSupported = true;
                loopOptions.McpConfigured = inputs.McpServers.Count > 0;
                loopOptions.McpServerCount = inputs.McpServers.Count;
            }

            return loopOptions;
        }
    }
}
