namespace Mux.Cli.App
{
    using System;
    using System.Globalization;
    using Mux.Core.Telemetry;
    using Mux.Localization;

    /// <summary>
    /// The localized titles, labels, and value formats of the usage charts for what a <see cref="UsageChartsState"/> selects.
    /// </summary>
    internal static class UsageChartLabels
    {
        #region Private-Members

        private static readonly string[] _DimensionLabels = { "tui.usage.dimensionModel", "tui.usage.dimensionEndpoint", "tui.usage.dimensionProvider", "tui.usage.dimensionCallKind" };
        private static readonly string[] _DimensionNouns = { "tui.usage.dimensionModelNoun", "tui.usage.dimensionEndpointNoun", "tui.usage.dimensionProviderNoun", "tui.usage.dimensionCallKindNoun" };
        private static readonly string[] _MetricLabels = { "tui.usage.metricTokens", "tui.usage.metricCalls", "tui.usage.metricCost" };
        private static readonly string[] _MetricNouns = { "tui.usage.metricTokensNoun", "tui.usage.metricCallsNoun", "tui.usage.metricCostNoun" };

        #endregion

        #region Internal-Methods

        /// <summary>
        /// A bucket's short axis label, or its number when it has none.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="bucket">The bucket index.</param>
        /// <returns>The label.</returns>
        internal static string BucketLabel(UsageChartsState state, int bucket) => bucket >= 0 && bucket < state.Data.BucketLabels.Count ? state.Data.BucketLabels[bucket] : "#" + (bucket + 1);

        /// <summary>
        /// A bucket's local time window, or its short label when its start is unknown.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="bucket">The bucket index.</param>
        /// <returns>The label.</returns>
        internal static string BucketWindowLabel(UsageChartsState state, int bucket)
        {
            if (bucket >= 0 && bucket < state.Data.BucketStartsUnixMs.Count && state.Data.BucketStartsUnixMs[bucket] > 0)
            {
                return UsageChartFormat.BucketWindow(state.Data.BucketStartsUnixMs[bucket], state.BucketWidthMs());
            }

            return BucketLabel(state, bucket);
        }

        /// <summary>
        /// The selected dimension as a heading.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The label.</returns>
        internal static string DimensionLabel(UsageChartsState state) => Loc.T(_DimensionLabels[state.DimensionIndex]);

        /// <summary>
        /// The selected dimension inside a sentence.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The noun.</returns>
        internal static string DimensionNoun(UsageChartsState state) => Loc.T(_DimensionNouns[state.DimensionIndex]);

        /// <summary>
        /// The selected metric as a heading.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The label.</returns>
        internal static string MetricLabel(UsageChartsState state) => Loc.T(_MetricLabels[state.MetricIndex]);

        /// <summary>
        /// The selected metric inside a sentence.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The noun.</returns>
        internal static string MetricNoun(UsageChartsState state) => Loc.T(_MetricNouns[state.MetricIndex]);

        /// <summary>
        /// A page's title.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="page">The page index.</param>
        /// <returns>The title.</returns>
        internal static string PageTitle(UsageChartsState state, int page)
        {
            switch (page)
            {
                case UsageChartPages.Calls: return Loc.T("tui.usage.pageCalls");
                case UsageChartPages.Tokens: return Loc.T("tui.usage.pageTokens");
                case UsageChartPages.TokensBy: return Loc.T("tui.usage.pageMetricBy", MetricLabel(state), DimensionNoun(state));
                case UsageChartPages.Cost: return Loc.T("tui.usage.pageCost");
                case UsageChartPages.Latency: return Loc.T("tui.usage.pageLatency");
                case UsageChartPages.Ttft: return Loc.T("tui.usage.pageTtft");
                case UsageChartPages.Stream: return Loc.T("tui.usage.pageStream");
                case UsageChartPages.Throughput: return Loc.T("tui.usage.pageThroughput");
                case UsageChartPages.UsageBy: return Loc.T("tui.usage.pageUsageBy", DimensionNoun(state));
                default: return Loc.T("tui.usage.pageHeatmap");
            }
        }

        /// <summary>
        /// The selected range, with the bucket width for the all-time range.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The label.</returns>
        internal static string RangeLabel(UsageChartsState state)
        {
            switch (state.Range)
            {
                case UsageRange.Hour: return Loc.T("tui.usage.rangeHour");
                case UsageRange.Day: return Loc.T("tui.usage.rangeDay");
                case UsageRange.Week: return Loc.T("tui.usage.rangeWeek");
                case UsageRange.Month: return Loc.T("tui.usage.rangeMonth");
                case UsageRange.Quarter: return Loc.T("tui.usage.rangeQuarter");
                case UsageRange.Year: return Loc.T("tui.usage.rangeYear");
                default:
                    return state.Data.Buckets.Count > 0 ? Loc.T("tui.usage.rangeAllBuckets", UsageChartFormat.Interval(state.BucketWidthMs())) : Loc.T("tui.usage.rangeAll");
            }
        }

        /// <summary>
        /// The axis and value format for the selected metric.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <returns>The formatter.</returns>
        internal static Func<double, string> MetricFormat(UsageChartsState state)
        {
            switch (state.Metric)
            {
                case UsageCsv.MetricCalls: return v => v.ToString("0", CultureInfo.InvariantCulture);
                case UsageCsv.MetricCost: return UsageChartFormat.Usd;
                default: return UsageChartFormat.Tokens;
            }
        }

        /// <summary>
        /// A bucket's or row's total for the selected metric, with its unit: "1.2k tok", "14 calls", or "$0.12".
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="m">The metrics.</param>
        /// <returns>The text.</returns>
        internal static string MetricTotal(UsageChartsState state, UsageMetrics m)
        {
            switch (state.Metric)
            {
                case UsageCsv.MetricCalls: return Loc.Plural("tui.usage.totalCalls", m.Calls);
                case UsageCsv.MetricCost: return UsageChartFormat.Usd(m.CostUsd);
                default: return Loc.T("tui.usage.totalTokens", UsageChartFormat.Tokens(m.TotalTokens));
            }
        }

        /// <summary>
        /// A dimension value, or "unknown" with the dimension's noun when it is blank.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        internal static string ValueLabel(UsageChartsState state, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Loc.T("tui.usage.unknownValue", DimensionNoun(state));
            return value;
        }

        #endregion
    }
}
