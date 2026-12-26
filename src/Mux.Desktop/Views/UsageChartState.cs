namespace Mux.Desktop.Views
{
    using System.Collections.Generic;
    using Mux.Core.Telemetry;
    using Mux.Desktop.Services;

    /// <summary>
    /// What the usage window currently shows: the selected range, chart, dimension, split metric, and chart style, the
    /// loaded data, and the bucket the call table is narrowed to. The window changes it; the chart, toolbar, and export
    /// collaborators read it. Used on the UI thread only.
    /// </summary>
    internal sealed class UsageChartState
    {
        /// <summary>The selected range. Defaults to one day.</summary>
        internal UsageRange Range { get; set; } = UsageRange.Day;

        /// <summary>The selected chart. Defaults to calls.</summary>
        internal ChartMetric Metric { get; set; } = ChartMetric.Calls;

        /// <summary>The dimension shared by the split and "Usage by" charts. Defaults to "model".</summary>
        internal string Dimension { get; set; } = "model";

        /// <summary>The metric shared by the split and "Usage by" charts. Defaults to tokens.</summary>
        internal string SplitMetric { get; set; } = UsageCsv.MetricTokens;

        /// <summary>Whether the stacked over-time charts draw lines instead of bars. Defaults to false.</summary>
        internal bool Lines { get; set; }

        /// <summary>The loaded data, or null before the first load and when telemetry is off.</summary>
        internal UsageDashboardData? Data { get; set; }

        /// <summary>The start of the bucket the call table is narrowed to (Unix epoch milliseconds), or null.</summary>
        internal long? DrillStart { get; set; }

        /// <summary>The width of the bucket the call table is narrowed to, in milliseconds; 0 when it is not narrowed.</summary>
        internal long DrillWidth { get; set; }

        /// <summary>The loaded time series, or an empty list.</summary>
        internal List<UsageBucket> Buckets
        {
            get => Data?.Timeseries ?? new List<UsageBucket>();
        }

        /// <summary>The width of one time series bucket, in milliseconds.</summary>
        internal long BucketWidth
        {
            get => UsageChartShaping.BucketWidthMs(Buckets, Data?.Window);
        }
    }
}
