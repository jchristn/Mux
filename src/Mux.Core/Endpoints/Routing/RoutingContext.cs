namespace Mux.Core.Endpoints.Routing
{
    using System;

    /// <summary>
    /// What the router knows about one model call when it picks the endpoint.
    /// <para>Thread safety: not thread-safe; build one per call.</para>
    /// </summary>
    public sealed class RoutingContext
    {
        #region Private-Members

        private string _CallKind = RoutingCallKinds.Main;

        #endregion

        #region Public-Members

        /// <summary>The call kind (see <see cref="RoutingCallKinds"/>). Defaults to <c>main</c>; blank resets to it.</summary>
        public string CallKind
        {
            get => _CallKind;
            set => _CallKind = String.IsNullOrWhiteSpace(value) ? RoutingCallKinds.Main : value.Trim().ToLowerInvariant();
        }

        /// <summary>True when the run is in plan mode (mode <c>plan</c>); false for <c>normal</c>.</summary>
        public bool PlanMode { get; set; }

        /// <summary>The subagent name when the call is made inside a subagent; null for the main run.</summary>
        public string? Subagent { get; set; }

        /// <summary>Percent of the usable context window in use, 0 to 100 or more; null when not measured.</summary>
        public double? ContextPercent { get; set; }

        /// <summary>Today's spend in US dollars (usage telemetry plus the current run); 0 when unknown.</summary>
        public double SpendTodayUsd { get; set; }

        #endregion
    }
}
