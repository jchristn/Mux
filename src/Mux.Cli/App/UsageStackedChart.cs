namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// An over-time chart of one or more series: stacked columns, or lines through <see cref="UsageLineChart"/>.
    /// </summary>
    internal sealed class UsageStackedChart
    {
        #region Private-Members

        // Eighth-block glyphs (U+2581..U+2588) for sub-cell bar heights.
        private static readonly string[] _Eighths = { "▁", "▂", "▃", "▄", "▅", "▆", "▇", "█" };

        private readonly UsageChartsState _State;
        private readonly UsageChartAxes _Axes;
        private readonly UsageLineChart _LineChart;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageStackedChart"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <param name="axes">Draws the axes and the detail line.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="axes"/> is null.</exception>
        internal UsageStackedChart(UsageChartsState state, UsageChartAxes axes)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _Axes = axes ?? throw new ArgumentNullException(nameof(axes));
            _LineChart = new UsageLineChart(state);
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws a caption, one column per bucket (or one line per series) with a stable Y scale, X-axis ticks, a highlighted
        /// cursor column, a detail line for the cursor's bucket, and a legend packed into lines (scrolled with ↑/↓ when it
        /// does not fit).
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="y">The top row.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="h">The height in rows.</param>
        /// <param name="caption">The caption above the chart.</param>
        /// <param name="series">The series, bottom of the stack first; at least one.</param>
        /// <param name="value">The value of a series (first argument) in a bucket (second argument).</param>
        /// <param name="fmt">Formats an axis value.</param>
        /// <param name="detail">Describes a bucket.</param>
        /// <param name="muted">The style of secondary text.</param>
        /// <param name="scrollLegend">True when the legend is the page's scrolling list.</param>
        internal void Render(
            ISurface surface,
            int x,
            int y,
            int w,
            int h,
            string caption,
            IReadOnlyList<UsageChartSeries> series,
            Func<int, int, double> value,
            Func<double, string> fmt,
            Func<int, string> detail,
            CellStyle muted,
            bool scrollLegend = false)
        {
            surface.DrawText(x, y, UsageChartFormat.Trim(_State.Lines ? Loc.T("tui.usage.captionLines", caption) : caption, w), muted);
            y++;
            h -= 1;

            List<List<UsageChartSeries>> legendLines = PackLegend(series, w);
            int legendVisible = Math.Min(legendLines.Count, Math.Max(1, h / 4));
            int plotH = h - 2 - legendVisible;
            if (plotH < 2)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.enlargeChart"), w), muted);
                return;
            }

            int bucketCount = _State.Data.Buckets.Count;
            int plotX = x + UsageChartAxes.YAxisWidth, plotW = w - UsageChartAxes.YAxisWidth;
            _State.FitBuckets(plotW, bucketCount);

            // Bars stack, so their scale is the largest bucket total; lines do not, so theirs is the largest single value.
            double max = 0;
            for (int b = 0; b < bucketCount; b++)
            {
                double total = 0;
                for (int s = 0; s < series.Count; s++) total = _State.Lines ? Math.Max(total, value(s, b)) : total + Math.Max(0, value(s, b));
                max = Math.Max(max, total);
            }

            UsageChartAxes.DrawYAxis(surface, x, y, plotX, plotH, max, fmt, muted);
            if (_State.Lines)
            {
                _LineChart.Draw(surface, plotX, y, plotW, plotH, series, value, max);
            }

            for (int c = 0; c < _State.VisibleBuckets && !_State.Lines; c++)
            {
                int bucket = _State.BarBucketOffset + c;
                int left = plotX + c * plotW / _State.VisibleBuckets;
                int right = plotX + (c + 1) * plotW / _State.VisibleBuckets;
                int width = Math.Max(1, right - left - 1);
                Color? tint = bucket == _State.Cursor ? UsageChartColors.CursorTint : null;
                if (tint.HasValue) surface.Fill(new Rect(left, y, width, plotH), Cell.Blank(CellStyle.Default.WithBackground(UsageChartColors.CursorTint)));
                if (max <= 0) continue;

                // Quantize cumulative boundaries, so rounding cannot increase the stack total.
                int lower = 0;
                double cumulative = 0;
                Color previous = series[0].Color;
                for (int s = 0; s < series.Count; s++)
                {
                    cumulative += Math.Max(0, value(s, bucket));
                    int upper = Math.Clamp((int)Math.Round(cumulative / max * plotH * 8), 0, plotH * 8);
                    DrawSegment(surface, left, y + plotH - 1, width, lower, upper, series[s].Color, previous, tint);
                    if (upper > lower) previous = series[s].Color;
                    lower = upper;
                }
            }

            if (max <= 0) surface.DrawText(plotX, y + plotH / 2, UsageChartFormat.Trim(Loc.T("tui.usage.noActivity"), plotW), muted);
            _Axes.DrawXAxis(surface, plotX, y + plotH, plotW, muted);
            _Axes.DrawDetail(surface, x, y + plotH + 1, w, detail, muted);

            _State.ApplyListScroll(scrollLegend, legendLines.Count, legendVisible);
            int legendOffset = scrollLegend ? _State.ListOffset : 0;
            for (int row = 0; row < legendVisible && legendOffset + row < legendLines.Count; row++)
            {
                int lx = x;
                foreach (UsageChartSeries entry in legendLines[legendOffset + row])
                {
                    surface.DrawText(lx, y + plotH + 2 + row, _State.Lines ? "━" : "■", CellStyle.Default.WithForeground(entry.Color));
                    string label = UsageChartFormat.Trim(entry.Name, Math.Max(0, x + w - lx - 2));
                    surface.DrawText(lx + 2, y + plotH + 2 + row, label, CellStyle.Default);
                    lx += label.Length + 5;
                }
            }
        }

        #endregion

        #region Private-Methods

        private static List<List<UsageChartSeries>> PackLegend(IReadOnlyList<UsageChartSeries> series, int width)
        {
            List<List<UsageChartSeries>> lines = new List<List<UsageChartSeries>>();
            List<UsageChartSeries> line = new List<UsageChartSeries>();
            int used = 0;
            foreach (UsageChartSeries entry in series)
            {
                int need = entry.Name.Length + 5;
                if (line.Count > 0 && used + need - 3 > width)
                {
                    lines.Add(line);
                    line = new List<UsageChartSeries>();
                    used = 0;
                }

                line.Add(entry);
                used += need;
            }

            if (line.Count > 0) lines.Add(line);
            return lines;
        }

        private static void DrawSegment(ISurface surface, int x, int bottom, int width, int lower, int upper, Color color, Color previousColor, Color? tint)
        {
            if (upper <= lower) return;
            for (int cell = lower / 8; cell < (upper + 7) / 8; cell++)
            {
                int top = Math.Min(8, upper - cell * 8);
                int start = Math.Max(0, lower - cell * 8);

                // A terminal cell can show two segment colors at a boundary. Use the lower block
                // in the preceding color and this segment as its background when the cell is full.
                for (int dx = 0; dx < width; dx++)
                {
                    CellStyle style = CellStyle.Default.WithForeground(color);
                    if (tint.HasValue) style = style.WithBackground(tint.Value);
                    string glyph = _Eighths[top - 1];
                    if (start > 0 && top == 8)
                    {
                        style = CellStyle.Default.WithForeground(previousColor).WithBackground(color);
                        glyph = _Eighths[start - 1];
                    }

                    surface.Set(x + dx, bottom - cell, Cell.Glyph(glyph, style, 1));
                }
            }
        }

        #endregion
    }
}
