namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Localization;

    /// <summary>
    /// Writes the current page's data as CSV (<see cref="UsageCsv"/>) and keeps the footer notice that reports the result.
    /// </summary>
    internal sealed class UsageChartExporter
    {
        #region Internal-Members

        /// <summary>The full path of the last export, or null when nothing has been exported.</summary>
        internal string? LastExportPath { get; private set; }

        /// <summary>The footer notice from the last export (the saved path or why nothing was saved), or empty.</summary>
        internal string Notice { get; private set; } = string.Empty;

        /// <summary>True when the notice says why nothing was saved.</summary>
        internal bool NoticeIsError { get; private set; }

        #endregion

        #region Private-Members

        private readonly UsageChartsState _State;
        private readonly string? _ExportDirectory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartExporter"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="exportDirectory">The folder exports are written to; null uses <c>exports</c> under
        /// <see cref="SettingsLoader.GetConfigDirectory"/>.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageChartExporter(UsageChartsState state, string? exportDirectory)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _ExportDirectory = exportDirectory;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Clears the footer notice.
        /// </summary>
        internal void ClearNotice()
        {
            Notice = string.Empty;
        }

        /// <summary>
        /// Writes the current page's data as CSV into the exports folder and puts the path (or the reason nothing was
        /// written) in the notice.
        /// </summary>
        internal void Export()
        {
            string? csv = null;
            string chart;
            long width = _State.BucketWidthMs();
            List<UsageBucket> buckets = new List<UsageBucket>();
            for (int i = 0; i < _State.Data.Buckets.Count; i++)
            {
                long start = i < _State.Data.BucketStartsUnixMs.Count ? _State.Data.BucketStartsUnixMs[i] : 0;
                buckets.Add(new UsageBucket { BucketStartUnixMs = start, Metrics = _State.Data.Buckets[i] ?? new UsageMetrics() });
            }

            bool usage = _State.Error.Length == 0 && _State.HasUsage();
            switch (_State.Page)
            {
                case UsageChartPages.Calls:
                    chart = UsageCsv.ChartCalls;
                    if (usage) csv = UsageCsv.Calls(buckets, width);
                    break;
                case UsageChartPages.Tokens:
                    chart = UsageCsv.ChartTokens;
                    if (usage) csv = UsageCsv.Tokens(buckets, width);
                    break;
                case UsageChartPages.TokensBy:
                    chart = UsageCsv.SplitChart(_State.Metric, _State.Dimension);
                    if (usage && _State.DimError.Length == 0 && _State.Dim.Series.Count > 0) csv = UsageCsv.Split(_State.Data.BucketStartsUnixMs, width, _State.Dim.Series, _State.Metric);
                    break;
                case UsageChartPages.Cost:
                    chart = UsageCsv.ChartCost;
                    if (usage) csv = UsageCsv.Cost(buckets, width);
                    break;
                case UsageChartPages.Latency:
                    chart = UsageCsv.ChartLatency;
                    if (usage) csv = UsageCsv.Distribution(buckets, width, m => m.TotalMsDist);
                    break;
                case UsageChartPages.Ttft:
                    chart = UsageCsv.ChartTtft;
                    if (usage) csv = UsageCsv.Distribution(buckets, width, m => m.TtftMsDist);
                    break;
                case UsageChartPages.Stream:
                    chart = UsageCsv.ChartStreaming;
                    if (usage) csv = UsageCsv.Distribution(buckets, width, m => m.StreamMsDist);
                    break;
                case UsageChartPages.Throughput:
                    chart = UsageCsv.ChartThroughput;
                    if (usage) csv = UsageCsv.Distribution(buckets, width, m => m.ThroughputDist);
                    break;
                case UsageChartPages.UsageBy:
                    chart = UsageCsv.UsageByChart(_State.Dimension);
                    List<UsageBreakdownRow> rows = _State.UsageByRows(0);
                    if (_State.Error.Length == 0 && _State.DimError.Length == 0 && rows.Count > 0) csv = UsageCsv.UsageBy(_State.Data.WindowFromUnixMs, _State.Data.WindowToUnixMs, _State.Dimension, rows);
                    break;
                default:
                    chart = UsageCsv.ChartHeatmap;
                    if (_State.Error.Length == 0 && _State.Data.Heatmap != null && _State.Data.Heatmap.HasUsage()) csv = UsageCsv.Heatmap(_State.Data.Heatmap);
                    break;
            }

            if (csv == null)
            {
                SetNotice(Loc.T("tui.usage.nothingToExport"), true);
                return;
            }

            try
            {
                string directory = _ExportDirectory ?? Path.Combine(SettingsLoader.GetConfigDirectory(), "exports");
                Directory.CreateDirectory(directory);
                string path = Path.GetFullPath(Path.Combine(directory, UsageCsv.FileName(chart, UsageWindow.KeyOf(_State.Range), DateTime.Now)));
                File.WriteAllText(path, csv, new UTF8Encoding(false));
                LastExportPath = path;
                SetNotice(Loc.T("tui.usage.savedCsv", path), false);
            }
            catch (Exception ex)
            {
                SetNotice(Loc.T("tui.usage.exportFailed", ex.Message), true);
            }
        }

        #endregion

        #region Private-Methods

        private void SetNotice(string text, bool error)
        {
            Notice = text;
            NoticeIsError = error;
        }

        #endregion
    }
}
