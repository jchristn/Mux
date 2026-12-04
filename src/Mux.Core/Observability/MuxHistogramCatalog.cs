namespace Mux.Core.Observability
{
    /// <summary>
    /// The bucket catalog behind <see cref="MuxTelemetry.LongHistogramNames"/> and
    /// <see cref="MuxTelemetry.ShortHistogramNames"/>: which mux histograms span milliseconds to minutes and which
    /// time fast local operations, with the recommended bucket boundaries in seconds for each group. Every mux
    /// histogram belongs to exactly one group.
    /// <para>Thread safety: read-only after type initialization; callers receive the arrays through defensive copies.</para>
    /// </summary>
    internal static class MuxHistogramCatalog
    {
        /// <summary>
        /// Histograms whose values span milliseconds to tens of minutes.
        /// </summary>
        internal static readonly string[] LongNames = new string[]
        {
            MuxTelemetryNames.AgentRunDuration,
            MuxTelemetryNames.AgentStageDuration,
            MuxTelemetryNames.SubagentDuration,
            MuxTelemetryNames.LlmRequestDuration,
            MuxTelemetryNames.LlmTimeToFirstToken,
            MuxTelemetryNames.IntegrationDuration,
            MuxTelemetryNames.JobStageDuration,
            MuxTelemetryNames.WriteLeaseWaitDuration,
            MuxTelemetryNames.ToolDuration,
            MuxTelemetryNames.CloudTunnelHandshakeDuration,
            MuxTelemetryNames.CloudTunnelConnectionDuration,
            MuxTelemetryNames.CloudRelayDuration,
            MuxTelemetryNames.McpServerCallDuration
        };

        /// <summary>
        /// Histograms for fast local operations.
        /// </summary>
        internal static readonly string[] ShortNames = new string[]
        {
            MuxTelemetryNames.UsageWriteDuration,
            MuxTelemetryNames.SessionOperationDuration,
            MuxTelemetryNames.CheckpointDuration,
            MuxTelemetryNames.ConfigWriteDuration
        };

        /// <summary>
        /// Boundaries in seconds for <see cref="LongNames"/>: 10 ms to 30 minutes.
        /// </summary>
        internal static readonly double[] LongBuckets = new double[]
        {
            0.01, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 20, 30, 60, 120, 300, 600, 1800
        };

        /// <summary>
        /// Boundaries in seconds for <see cref="ShortNames"/>: 0.5 ms to 10 s.
        /// </summary>
        internal static readonly double[] ShortBuckets = new double[]
        {
            0.0005, 0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10
        };
    }
}
