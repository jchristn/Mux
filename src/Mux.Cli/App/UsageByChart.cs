namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Telemetry;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// The "Usage by" page: one horizontal bar per value of the selected dimension, ranked by the selected metric.
    /// </summary>
    internal sealed class UsageByChart
    {
        #region Private-Members

        private readonly UsageChartsState _State;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageByChart"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageByChart(UsageChartsState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws the caption, the color key, and the visible rows with their bars and totals.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="y">The top row.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="h">The height in rows.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void Render(ISurface surface, int x, int y, int w, int h, CellStyle muted)
        {
            if (_State.DimError.Length > 0)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(_State.DimError, w), CellStyle.Default.WithForeground(Color.FromPalette(9)));
                return;
            }

            List<UsageBreakdownRow> rows = _State.UsageByRows(UsageChartQueries.BreakdownRows);
            if (rows.Count == 0)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.noUsage"), w), muted);
                return;
            }

            string metric = _State.Metric;
            string axis = metric == UsageCsv.MetricCost ? Loc.T("tui.usage.axisCostUnit") : UsageChartLabels.MetricLabel(_State);
            surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.usageByCaption", UsageChartLabels.DimensionLabel(_State), axis, UsageChartLabels.MetricNoun(_State)), w), muted);
            UsageChartSeries[] keys = metric == UsageCsv.MetricCalls
                ? new[] { new UsageChartSeries(Loc.T("tui.usage.seriesSucceeded"), UsageChartColors.SucceededColor), new UsageChartSeries(Loc.T("tui.usage.failed"), UsageChartColors.FailedColor) }
                : metric == UsageCsv.MetricCost
                    ? new[] { new UsageChartSeries(Loc.T("tui.usage.seriesCost"), UsageChartColors.CostColor) }
                    : new[] { new UsageChartSeries(Loc.T("tui.usage.seriesUncached"), UsageChartColors.UncachedColor), new UsageChartSeries(Loc.T("tui.usage.seriesCached"), UsageChartColors.CachedColor), new UsageChartSeries(Loc.T("tui.usage.seriesOutput"), UsageChartColors.OutputColor) };
            int kx = x;
            foreach (UsageChartSeries key in keys)
            {
                if (h < 3 || kx + 2 + key.Name.Length > x + w) break;
                surface.DrawText(kx, y + 1, "■", CellStyle.Default.WithForeground(key.Color));
                surface.DrawText(kx + 2, y + 1, key.Name, CellStyle.Default);
                kx += key.Name.Length + 5;
            }

            int top = y + 3;
            _State.ListRows = rows.Count;
            _State.ListVisibleRows = Math.Max(1, Math.Min(rows.Count, y + h - top));
            _State.ListOffset = Math.Clamp(_State.ListOffset, 0, Math.Max(0, rows.Count - _State.ListVisibleRows));
            if (top >= y + h) return;

            List<string> stats = rows.Select(r => Loc.Plural("tui.usage.rowStats", r.Metrics.Calls, UsageChartFormat.Tokens(r.Metrics.TotalTokens), UsageChartFormat.Usd(r.Metrics.CostUsd))).ToList();
            int statsW = Math.Min(w / 2, stats.Max(s => s.Length));
            int labelW = Math.Min(32, Math.Max(8, w / 4));
            int barW = Math.Max(1, w - labelW - statsW - 2);
            double max = rows.Max(r => UsageCsv.MetricValue(r.Metrics, metric));
            for (int i = 0; i < _State.ListVisibleRows && _State.ListOffset + i < rows.Count; i++)
            {
                UsageBreakdownRow row = rows[_State.ListOffset + i];
                int ry = top + i;
                surface.DrawText(x, ry, UsageChartFormat.Trim(UsageChartLabels.ValueLabel(_State, row.Value), labelW - 1), CellStyle.Default);
                UsageMetrics m = row.Metrics;
                double[] parts = metric == UsageCsv.MetricCalls
                    ? new double[] { Math.Max(0, m.Calls - m.Errors), m.Errors }
                    : metric == UsageCsv.MetricCost
                        ? new[] { m.CostUsd }
                        : new double[] { Math.Max(0, m.InputTokens - m.CachedTokens), m.CachedTokens, m.OutputTokens };
                Color[] colors = keys.Select(k => k.Color).ToArray();
                double scale = max > 0 ? barW / max : 0;
                double cumulative = 0;
                int lower = 0;
                for (int p = 0; p < parts.Length; p++)
                {
                    cumulative += parts[p];
                    int upper = Math.Clamp((int)Math.Round(cumulative * scale), 0, barW);
                    if (upper > lower) surface.DrawText(x + labelW + lower, ry, new string('█', upper - lower), CellStyle.Default.WithForeground(colors[p]));
                    lower = upper;
                }

                surface.DrawText(x + labelW + barW + 2, ry, UsageChartFormat.Trim(stats[_State.ListOffset + i], statsW), muted);
            }
        }

        #endregion
    }
}
