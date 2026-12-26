namespace Mux.Cli.App
{
    /// <summary>
    /// The pages of <see cref="UsageChartsModal"/> by zero-based index, in display order, and which of them share a behavior.
    /// </summary>
    internal static class UsageChartPages
    {
        #region Internal-Members

        /// <summary>Calls, succeeded and failed.</summary>
        internal const int Calls = 0;

        /// <summary>Tokens by type.</summary>
        internal const int Tokens = 1;

        /// <summary>The selected metric by the selected dimension.</summary>
        internal const int TokensBy = 2;

        /// <summary>Cost.</summary>
        internal const int Cost = 3;

        /// <summary>Total latency box plots.</summary>
        internal const int Latency = 4;

        /// <summary>Time to first token box plots.</summary>
        internal const int Ttft = 5;

        /// <summary>Streaming time box plots.</summary>
        internal const int Stream = 6;

        /// <summary>Throughput box plots.</summary>
        internal const int Throughput = 7;

        /// <summary>Usage by the selected dimension.</summary>
        internal const int UsageBy = 8;

        /// <summary>The token activity heatmap.</summary>
        internal const int Heatmap = 9;

        /// <summary>The number of pages.</summary>
        internal const int Total = 10;

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Whether a page charts buckets over time (and so has a bucket cursor).
        /// </summary>
        /// <param name="page">The page index.</param>
        /// <returns>True for an over-time page.</returns>
        internal static bool IsOverTimePage(int page) => page <= Throughput;

        /// <summary>
        /// Whether an over-time chart stacks series and can switch to lines.
        /// </summary>
        /// <param name="page">The page index.</param>
        /// <returns>True for a stacked page.</returns>
        internal static bool IsStackedPage(int page) => page == Calls || page == Tokens || page == TokensBy || page == Cost;

        #endregion
    }
}
