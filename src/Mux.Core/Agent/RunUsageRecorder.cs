namespace Mux.Core.Agent
{
    using System;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Records durable usage telemetry for each model call of a run. Never throws from the recorder: a telemetry fault
    /// cannot break a run.
    /// <para>Thread safety: not thread-safe; one instance per agent loop, used from the run's loop.</para>
    /// </summary>
    internal sealed class RunUsageRecorder
    {
        #region Private-Members

        private readonly AgentLoopOptions _Options;
        private readonly RunRoutingState _Routing;
        private readonly IUsageRecorder _UsageRecorder;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="RunUsageRecorder"/> class.
        /// </summary>
        /// <param name="options">The run's options, read at each call.</param>
        /// <param name="routing">The run's routing state: the endpoint and rule each call used.</param>
        internal RunUsageRecorder(AgentLoopOptions options, RunRoutingState routing)
        {
            _Options = options;
            _Routing = routing;
            _UsageRecorder = options.UsageRecorder ?? NullUsageRecorder.Instance;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Records one model call.
        /// </summary>
        /// <param name="runId">The run id.</param>
        /// <param name="iteration">The iteration that made the call, counted from 1.</param>
        /// <param name="metrics">The call's metrics, or null when no call completed.</param>
        /// <param name="errorCode">The error the call ended with, or null.</param>
        internal void RecordCallUsage(string runId, int iteration, LlmCallMetrics? metrics, string? errorCode)
        {
            // Nothing worth recording: no completed call this iteration and no error to note. (The
            // compaction sidecar uses the non-streaming path, which reports no usage, so its spend is not
            // captured here, a known gap pending a provider-library change.)
            bool errored = !string.IsNullOrEmpty(errorCode);
            if (metrics == null && !errored)
            {
                return;
            }

            UsageEvent usageEvent = UsageEvent.FromCall(
                _Routing.ActiveEndpoint,
                metrics,
                metrics?.Usage,
                _Options.UsageCallKind,
                _Options.CommandName,
                !errored && (metrics?.Success ?? false));
            usageEvent.RunId = runId;
            usageEvent.SessionId = string.IsNullOrEmpty(_Options.SessionId) ? null : _Options.SessionId;
            usageEvent.JobId = string.IsNullOrEmpty(_Options.JobId) ? null : _Options.JobId;
            usageEvent.Project = ExtractProject(_Options.WorkingDirectory);
            usageEvent.Iteration = iteration;
            usageEvent.ErrorCode = errored ? errorCode : null;
            usageEvent.RoutingRule = _Routing.RuleLabel;

            // Best-effort: the recorder never throws, but guard anyway so a telemetry fault cannot break a run.
            try
            {
                _UsageRecorder.Record(usageEvent);
            }
            catch (Exception)
            {
                // Intentionally swallowed, usage recording must never affect the agent loop.
            }
        }

        #endregion

        #region Private-Methods

        private static string? ExtractProject(string? workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(workingDirectory))
            {
                return null;
            }

            string trimmed = workingDirectory.TrimEnd('/', '\\');
            string name = System.IO.Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? null : name;
        }

        #endregion
    }
}
