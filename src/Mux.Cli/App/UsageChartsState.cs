namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Telemetry;
    using Mux.Localization;

    /// <summary>
    /// What <see cref="UsageChartsModal"/> is showing: the loaded data and any load error, the selected page, range,
    /// dimension, metric, and chart style, and the cursor and scroll positions. The key handler changes it, and the page
    /// renderers read it and clamp its positions to what fits on screen. Not thread safe: used on the UI thread only.
    /// </summary>
    internal sealed class UsageChartsState
    {
        #region Internal-Members

        /// <summary>The selected range.</summary>
        internal UsageRange Range { get; set; }

        /// <summary>The zero-based index of the current page (see <see cref="UsageChartPages"/>).</summary>
        internal int Page { get; private set; }

        /// <summary>The index of the selected dimension in <see cref="UsageChartsModal.Dimensions"/>.</summary>
        internal int DimensionIndex { get; set; }

        /// <summary>The selected dimension key.</summary>
        internal string Dimension
        {
            get => UsageChartsModal.Dimensions[DimensionIndex];
        }

        /// <summary>The index of the selected metric in <see cref="UsageChartsModal.Metrics"/>.</summary>
        internal int MetricIndex { get; set; }

        /// <summary>The selected metric key.</summary>
        internal string Metric
        {
            get => UsageChartsModal.Metrics[MetricIndex];
        }

        /// <summary>True when the stacked over-time charts draw lines instead of bars.</summary>
        internal bool Lines { get; set; }

        /// <summary>The index of the bucket under the cursor, or -1 when there are no buckets.</summary>
        internal int Cursor { get; set; } = -1;

        /// <summary>The first visible bucket.</summary>
        internal int BarBucketOffset { get; set; }

        /// <summary>The number of visible buckets, at least 1.</summary>
        internal int VisibleBuckets { get; private set; } = 1;

        /// <summary>The first visible row of the page's scrolling list.</summary>
        internal int ListOffset { get; set; }

        /// <summary>The number of visible rows of the page's scrolling list, at least 1.</summary>
        internal int ListVisibleRows { get; set; } = 1;

        /// <summary>The number of rows of the page's scrolling list.</summary>
        internal int ListRows { get; set; }

        /// <summary>The heatmap's first visible column when it scrolls sideways (int.MaxValue: scrolled to the newest).</summary>
        internal int HeatmapColumnOffset { get; set; } = int.MaxValue;

        /// <summary>The number of visible heatmap columns, at least 1.</summary>
        internal int HeatmapVisibleColumns { get; set; } = 1;

        /// <summary>The number of heatmap columns, at least 1.</summary>
        internal int HeatmapColumns { get; set; } = 1;

        /// <summary>The loaded chart data; empty when loading failed.</summary>
        internal UsageChartData Data { get; private set; } = new UsageChartData();

        /// <summary>The loaded split by the selected dimension; empty when loading failed.</summary>
        internal UsageDimensionData Dim { get; private set; } = new UsageDimensionData();

        /// <summary>The selected metric per split series and main bucket.</summary>
        internal double[][] DimValues { get; private set; } = Array.Empty<double[]>();

        /// <summary>Why the chart data could not be loaded, or empty.</summary>
        internal string Error { get; private set; } = string.Empty;

        /// <summary>Why the split could not be loaded, or empty.</summary>
        internal string DimError { get; private set; } = string.Empty;

        #endregion

        #region Private-Members

        private readonly Func<UsageRange, UsageChartData> _Provider;
        private readonly Func<UsageChartData, string, UsageDimensionData>? _DimensionProvider;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartsState"/> class.
        /// </summary>
        /// <param name="provider">Supplies pre-computed chart data for a requested range.</param>
        /// <param name="dimensionProvider">Supplies the split for a dimension over the window of loaded chart data; null leaves it empty.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is null.</exception>
        internal UsageChartsState(Func<UsageRange, UsageChartData> provider, Func<UsageChartData, string, UsageDimensionData>? dimensionProvider)
        {
            _Provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _DimensionProvider = dimensionProvider;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Shows a page from the top of its list.
        /// </summary>
        /// <param name="page">The page index.</param>
        internal void SetPage(int page)
        {
            Page = page;
            ListOffset = 0;
        }

        /// <summary>
        /// Loads the chart data for the selected range and the split for the selected dimension, and moves the cursor to
        /// the newest bucket. A provider failure sets <see cref="Error"/>.
        /// </summary>
        internal void Load()
        {
            try
            {
                Data = _Provider(Range) ?? new UsageChartData();
                Error = string.Empty;
            }
            catch (Exception ex)
            {
                Data = new UsageChartData();
                Error = Loc.T("tui.usage.readFailed", ex.Message);
            }

            Cursor = Data.Buckets.Count - 1;
            LoadDimension();
        }

        /// <summary>
        /// Loads the split for the selected dimension. A provider failure sets <see cref="DimError"/>.
        /// </summary>
        internal void LoadDimension()
        {
            DimError = string.Empty;
            try
            {
                Dim = Error.Length == 0 && _DimensionProvider != null
                    ? _DimensionProvider(Data, Dimension) ?? new UsageDimensionData()
                    : new UsageDimensionData();
            }
            catch (Exception ex)
            {
                Dim = new UsageDimensionData();
                DimError = Loc.T("tui.usage.readByFailed", UsageChartLabels.DimensionNoun(this), ex.Message);
            }

            AlignDimension();
        }

        /// <summary>
        /// Aligns every split series with the main buckets by start time (falling back to position), reading the selected
        /// metric.
        /// </summary>
        internal void AlignDimension()
        {
            Dictionary<long, int> index = new Dictionary<long, int>();
            for (int i = 0; i < Data.BucketStartsUnixMs.Count; i++) index[Data.BucketStartsUnixMs[i]] = i;
            DimValues = new double[Dim.Series.Count][];
            for (int s = 0; s < Dim.Series.Count; s++)
            {
                double[] values = new double[Data.Buckets.Count];
                List<UsageBucket> buckets = Dim.Series[s].Buckets;
                for (int b = 0; b < buckets.Count; b++)
                {
                    int at = index.Count > 0 ? (index.TryGetValue(buckets[b].BucketStartUnixMs, out int found) ? found : -1) : b;
                    if (at >= 0 && at < values.Length) values[at] += UsageCsv.MetricValue(buckets[b].Metrics, Metric);
                }

                DimValues[s] = values;
            }
        }

        /// <summary>
        /// The width of one bucket: as loaded, else derived from the bucket starts, the window, or the range.
        /// </summary>
        /// <returns>The width in milliseconds.</returns>
        internal long BucketWidthMs()
        {
            if (Data.BucketMs > 0) return Data.BucketMs;
            List<long> starts = Data.BucketStartsUnixMs;
            if (starts.Count >= 2 && starts[1] > starts[0]) return starts[1] - starts[0];
            if (Data.WindowToUnixMs > Data.WindowFromUnixMs && Data.WindowFromUnixMs > 0) return Data.WindowToUnixMs - Data.WindowFromUnixMs;
            UsageWindow.Bucketing(UsageWindow.KeyOf(Range), out long bucketMs, out _);
            return bucketMs;
        }

        /// <summary>
        /// Whether any bucket has calls, tokens, or cost.
        /// </summary>
        /// <returns>True when there is something to chart.</returns>
        internal bool HasUsage()
        {
            foreach (UsageMetrics m in Data.Buckets)
            {
                if (m.Calls > 0 || m.TotalTokens > 0 || m.CostUsd > 0) return true;
            }

            return false;
        }

        /// <summary>
        /// The "Usage by" rows ranked by the selected metric.
        /// </summary>
        /// <param name="max">The number of top rows to return; 0 returns every row.</param>
        /// <returns>The ranked rows.</returns>
        internal List<UsageBreakdownRow> UsageByRows(int max)
        {
            return UsageChartQueries.RankRows(Dim.AllRows.Count > 0 ? Dim.AllRows : Dim.Rows, Metric, max);
        }

        /// <summary>
        /// Sizes the visible bucket window to the plot width and keeps the cursor inside it.
        /// </summary>
        /// <param name="plotW">The plot width in columns.</param>
        /// <param name="bucketCount">The number of buckets.</param>
        internal void FitBuckets(int plotW, int bucketCount)
        {
            VisibleBuckets = Math.Max(1, Math.Min(bucketCount, plotW));
            Cursor = bucketCount == 0 ? -1 : Math.Clamp(Cursor, 0, bucketCount - 1);
            if (Cursor >= 0 && Cursor < BarBucketOffset) BarBucketOffset = Cursor;
            if (Cursor >= BarBucketOffset + VisibleBuckets) BarBucketOffset = Cursor - VisibleBuckets + 1;
            BarBucketOffset = Math.Clamp(BarBucketOffset, 0, Math.Max(0, bucketCount - VisibleBuckets));
        }

        /// <summary>
        /// Records the size of the page's scrolling list and keeps its offset inside it.
        /// </summary>
        /// <param name="scroll">False when the list does not scroll; nothing changes then.</param>
        /// <param name="lines">The number of lines.</param>
        /// <param name="visible">The number of visible lines.</param>
        internal void ApplyListScroll(bool scroll, int lines, int visible)
        {
            if (!scroll) return;
            ListRows = lines;
            ListVisibleRows = visible;
            ListOffset = Math.Clamp(ListOffset, 0, Math.Max(0, lines - visible));
        }

        #endregion
    }
}
