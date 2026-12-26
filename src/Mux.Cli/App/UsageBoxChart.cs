namespace Mux.Cli.App
{
    using System;
    using Mux.Core.Telemetry;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// An over-time box plot chart of a timing distribution.
    /// </summary>
    internal sealed class UsageBoxChart
    {
        #region Private-Members

        private readonly UsageChartsState _State;
        private readonly UsageChartAxes _Axes;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageBoxChart"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="axes">Draws the axes and the detail line.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="axes"/> is null.</exception>
        internal UsageBoxChart(UsageChartsState state, UsageChartAxes axes)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _Axes = axes ?? throw new ArgumentNullException(nameof(axes));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws a caption and one box plot per bucket: a min-max wick, an avg-p95 box, an avg mark, and a p99 tick.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="y">The top row.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="h">The height in rows.</param>
        /// <param name="caption">The caption above the chart.</param>
        /// <param name="pick">Picks the distribution from a bucket's metrics.</param>
        /// <param name="fmt">Formats a value.</param>
        /// <param name="color">The box color.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void Render(ISurface surface, int x, int y, int w, int h, string caption, Func<UsageMetrics, UsageDistribution> pick, Func<double, string> fmt, Color color, CellStyle muted)
        {
            int bucketCount = _State.Data.Buckets.Count;
            double max = 0;
            bool any = false;
            for (int b = 0; b < bucketCount; b++)
            {
                UsageDistribution? d = pick(_State.Data.Buckets[b]);
                if (d == null || d.Count <= 0) continue;
                any = true;
                max = Math.Max(max, Math.Max(d.Max, Math.Max(d.P99, Math.Max(d.P95, d.Avg))));
            }

            surface.DrawText(x, y, UsageChartFormat.Trim(caption, w), muted);
            if (!any)
            {
                surface.DrawText(x, y + 1, UsageChartFormat.Trim(Loc.T("tui.usage.noTimingSamples"), w), muted);
                return;
            }

            y++;
            h--;
            int plotH = h - 3;
            if (plotH < 2)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.enlargeChart"), w), muted);
                return;
            }

            int plotX = x + UsageChartAxes.YAxisWidth, plotW = w - UsageChartAxes.YAxisWidth;
            _State.FitBuckets(plotW, bucketCount);
            UsageChartAxes.DrawYAxis(surface, x, y, plotX, plotH, max, fmt, muted);
            int RowOf(double v) => y + plotH - 1 - (int)Math.Round(Math.Clamp(max > 0 ? v / max : 0, 0, 1) * (plotH - 1));

            for (int c = 0; c < _State.VisibleBuckets; c++)
            {
                int bucket = _State.BarBucketOffset + c;
                int left = plotX + c * plotW / _State.VisibleBuckets;
                int right = plotX + (c + 1) * plotW / _State.VisibleBuckets;
                int width = Math.Max(1, right - left - 1);
                int center = left + (width - 1) / 2;
                bool cursor = bucket == _State.Cursor;
                CellStyle Style(Color fg) => cursor ? CellStyle.Default.WithForeground(fg).WithBackground(UsageChartColors.CursorTint) : CellStyle.Default.WithForeground(fg);
                if (cursor) surface.Fill(new Rect(left, y, width, plotH), Cell.Blank(CellStyle.Default.WithBackground(UsageChartColors.CursorTint)));

                UsageDistribution? d = pick(_State.Data.Buckets[bucket]);
                if (d == null || d.Count <= 0) continue;
                for (int row = RowOf(d.Max); row <= RowOf(d.Min); row++) surface.Set(center, row, Cell.Glyph("│", Style(color), 1));
                int boxTop = RowOf(Math.Max(d.Avg, d.P95)), boxBottom = RowOf(Math.Min(d.Avg, d.P95));
                for (int row = boxTop; row <= boxBottom; row++)
                    for (int dx = 0; dx < width; dx++) surface.Set(left + dx, row, Cell.Glyph("█", Style(color), 1));
                surface.Set(center, RowOf(d.P99), Cell.Glyph("┼", Style(UsageChartColors.P99Color), 1));
                for (int dx = 0; dx < width; dx++) surface.Set(left + dx, RowOf(d.Avg), Cell.Glyph("━", CellStyle.Default.WithForeground(UsageChartColors.AvgColor).WithBackground(color), 1));
            }

            _Axes.DrawXAxis(surface, plotX, y + plotH, plotW, muted);
            _Axes.DrawDetail(surface, x, y + plotH + 1, w, b =>
            {
                UsageDistribution? d = pick(_State.Data.Buckets[b]);
                return d == null || d.Count <= 0 ? Loc.T("tui.usage.noSamples") : Loc.T("tui.usage.boxDetail", d.Count, fmt(d.Min), fmt(d.Avg), fmt(d.P95), fmt(d.P99), fmt(d.Max));
            }, muted);

            int ky = y + plotH + 2, kx = x;
            foreach (UsageLegendKey key in new[]
            {
                new UsageLegendKey("│", CellStyle.Default.WithForeground(color), Loc.T("tui.usage.legendMinMax")),
                new UsageLegendKey("█", CellStyle.Default.WithForeground(color), Loc.T("tui.usage.legendAvgP95")),
                new UsageLegendKey("━", CellStyle.Default.WithForeground(UsageChartColors.AvgColor).WithBackground(color), Loc.T("tui.usage.legendAvg")),
                new UsageLegendKey("┼", CellStyle.Default.WithForeground(UsageChartColors.P99Color), Loc.T("tui.usage.legendP99"))
            })
            {
                if (kx + 2 + key.Label.Length > x + w) break;
                surface.Set(kx, ky, Cell.Glyph(key.Glyph, key.Style, 1));
                surface.DrawText(kx + 2, ky, key.Label, muted);
                kx += key.Label.Length + 5;
            }
        }

        #endregion
    }
}
