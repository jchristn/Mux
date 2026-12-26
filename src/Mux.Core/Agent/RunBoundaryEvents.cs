namespace Mux.Core.Agent
{
    using System.Collections.Generic;
    using System.Diagnostics;
    using Mux.Core.Llm;
    using Mux.Core.Models;

    /// <summary>
    /// Builds the events that open and close a run, including the final status and cost.
    /// <para>Thread safety: not thread-safe; one instance per agent loop, used from the run's loop.</para>
    /// </summary>
    internal sealed class RunBoundaryEvents
    {
        #region Private-Members

        private readonly AgentLoopOptions _Options;
        private readonly RunRoutingState _Routing;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="RunBoundaryEvents"/> class.
        /// </summary>
        /// <param name="options">The run's options, read at each call.</param>
        /// <param name="routing">The run's routing state: token usage and spend.</param>
        internal RunBoundaryEvents(AgentLoopOptions options, RunRoutingState routing)
        {
            _Options = options;
            _Routing = routing;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Builds the event that opens a run.
        /// </summary>
        /// <param name="runId">The run id.</param>
        /// <param name="initialSnapshot">The context budget before the first model call.</param>
        /// <returns>The event.</returns>
        internal RunStartedEvent CreateStarted(string runId, ContextBudgetSnapshot initialSnapshot)
        {
            return new RunStartedEvent
            {
                RunId = runId,
                SessionId = _Options.SessionId,
                EndpointName = _Options.Endpoint.Name,
                AdapterType = _Options.Endpoint.AdapterType.ToString(),
                BaseUrl = _Options.Endpoint.BaseUrl,
                Model = _Options.Endpoint.Model,
                ApprovalPolicy = _Options.ApprovalPolicy.ToString(),
                WorkingDirectory = _Options.WorkingDirectory,
                MaxIterations = _Options.MaxIterations,
                ToolsEnabled = _Options.Endpoint.Quirks?.SupportsTools ?? true,
                CommandName = _Options.CommandName,
                ConfigDirectory = _Options.ConfigDirectory,
                EndpointSelectionSource = _Options.EndpointSelectionSource,
                CliOverridesApplied = new List<string>(_Options.CliOverridesApplied),
                McpSupported = _Options.McpSupported,
                McpConfigured = _Options.McpConfigured,
                McpServerCount = _Options.McpServerCount,
                BuiltInToolCount = _Options.BuiltInToolCount,
                EffectiveToolCount = _Options.EffectiveToolCount,
                ContextWindow = initialSnapshot.ContextWindowSize,
                ContextWindowSource = _Options.Endpoint.ContextWindowSource,
                ReservedOutputTokens = initialSnapshot.ReservedOutputTokens,
                UsableInputLimit = initialSnapshot.UsableInputLimit,
                WarningThresholdTokens = initialSnapshot.WarningThresholdTokens,
                TokenEstimationRatio = _Options.TokenEstimationRatio,
                CompactionStrategy = _Options.CompactionStrategy,
                IgnoreCertErrors = _Options.IgnoreCertErrors,
                SandboxPosture = ToolGovernance.PostureName(_Options.SandboxPosture),
                ReasoningEffort = _Options.Endpoint.ReasoningEffort,
                ShowThinking = _Options.Endpoint.ShowThinking
            };
        }

        /// <summary>
        /// Builds the event that closes a run.
        /// </summary>
        /// <param name="runId">The run id.</param>
        /// <param name="run">The run's final counters and flags.</param>
        /// <param name="finalSnapshot">The context budget of the final conversation.</param>
        /// <param name="stopwatch">The run's stopwatch, already stopped.</param>
        /// <returns>The event.</returns>
        internal RunCompletedEvent CreateCompleted(string runId, AgentRunState run, ContextBudgetSnapshot finalSnapshot, Stopwatch stopwatch)
        {
            return new RunCompletedEvent
            {
                RunId = runId,
                SessionId = _Options.SessionId,
                Status = ResolveRunStatus(run.BudgetExceeded, run.MaxIterationsReached, run.EndedOnError, run.ErrorCount),
                IterationsCompleted = run.IterationCount,
                ModelCallCount = run.ModelCallCount,
                FirstModelCallTtftMs = run.ModelTiming.FirstCallTtftMs,
                ModelStreamingMs = run.ModelTiming.StreamingMs,
                ToolCallCount = run.ToolCallCount,
                ErrorCount = run.ErrorCount,
                AssistantTextChars = run.AssistantTextChars,
                DurationMs = stopwatch.ElapsedMilliseconds,
                FinalEstimatedTokens = finalSnapshot.UsedTokens,
                CompactionCount = run.CompactionCount,
                InputTokens = _Routing.CumulativeUsage.InputTokens,
                OutputTokens = _Routing.CumulativeUsage.OutputTokens,
                TotalTokens = _Routing.CumulativeUsage.TotalTokens,
                CachedTokens = _Routing.CumulativeUsage.CachedTokens,
                ReasoningTokens = _Routing.CumulativeUsage.ReasoningTokens,
                CostUsd = _Routing.Switched ? _Routing.Spend.RunUsd : ComputeRunCost(_Routing.CumulativeUsage),
                Resumable = _Options.SessionResumable,
                TaskSummary = _Options.TaskPlan != null && !_Options.TaskPlan.IsEmpty
                    ? Mux.Core.Tasks.TaskPlanSummary.FromTasks(_Options.TaskPlan.Snapshot())
                    : null
            };
        }

        #endregion

        #region Private-Methods

        // Prices the run's cumulative usage, or null when no pricing table was supplied or the model is unpriced.
        private double? ComputeRunCost(LlmUsage usage)
        {
            if (_Options.Pricing == null || !_Options.Pricing.TryGetPricing(_Options.Endpoint.Model, out _))
            {
                return null;
            }

            return _Options.Pricing.ComputeCostUsd(_Options.Endpoint.Model, usage.InputTokens, usage.CachedTokens, usage.OutputTokens);
        }

        // Picks the final run status. "failed" means the run ended on an error before the model gave an answer (a
        // failed model call or a context limit it could not compact under); "completed_with_errors" means the model
        // answered but something along the way failed (a denied or blocked tool call, for example).
        private static string ResolveRunStatus(bool budgetExceeded, bool maxIterationsReached, bool endedOnError, int errorCount)
        {
            if (budgetExceeded) return "budget_exceeded";
            if (maxIterationsReached) return "max_iterations_reached";
            if (endedOnError) return "failed";
            return errorCount > 0 ? "completed_with_errors" : "completed";
        }

        #endregion
    }
}
