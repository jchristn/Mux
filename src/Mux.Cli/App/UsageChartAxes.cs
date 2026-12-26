namespace Mux.Cli.App
{
    using System;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// The axes and the cursor detail line shared by the over-time usage charts.
    /// </summary>
    internal sealed class UsageChartAxes
    {
        #region Internal-Members

        /// <summary>The columns the Y axis takes, its line included.</summary>
        internal const int YAxisWidth = 10;

        #endregion

        #region Private-Members

        private readonly UsageChartsState _State;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartAxes"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageChartAxes(UsageChartsState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws the Y axis: the largest, middle, and zero values, and the axis line.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column of the labels.</param>
        /// <param name="y">The top row of the plot.</param>
        /// <param name="plotX">The left column of the plot.</param>
        /// <param name="plotH">The plot height in rows.</param>
        /// <param name="max">The largest value.</param>
        /// <param name="fmt">Formats a value.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal static void DrawYAxis(ISurface surface, int x, int y, int plotX, int plotH, double max, Func<double, string> fmt, CellStyle muted)
        {
            DrawRightAligned(surface, x, y, YAxisWidth - 1, fmt(max), muted);
            if (plotH >= 3) DrawRightAligned(surface, x, y + plotH / 2, YAxisWidth - 1, fmt(max / 2), muted);
            DrawRightAligned(surface, x, y + plotH - 1, YAxisWidth - 1, fmt(0), muted);
            for (int row = 0; row < plotH; row++) surface.Set(plotX - 1, y + row, Cell.Glyph("│", muted, 1));
        }

        /// <summary>
        /// Draws as many bucket labels under the plot as fit without touching.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="plotX">The left column of the plot.</param>
        /// <param name="row">The row to draw on.</param>
        /// <param name="plotW">The plot width in columns.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void DrawXAxis(ISurface surface, int plotX, int row, int plotW, CellStyle muted)
        {
            int labelWidth = 5;
            for (int i = 0; i < _State.VisibleBuckets; i++) labelWidth = Math.Max(labelWidth, UsageChartLabels.BucketLabel(_State, _State.BarBucketOffset + i).Length);
            labelWidth = Math.Min(12, labelWidth);
            int ticks = Math.Min(_State.VisibleBuckets, Math.Max(1, plotW / (labelWidth + 2)));
            int lastEnd = int.MinValue;
            for (int t = 0; t < ticks; t++)
            {
                int c = ticks == 1 ? 0 : t * (_State.VisibleBuckets - 1) / (ticks - 1);
                int bucket = _State.BarBucketOffset + c;
                if (bucket >= _State.Data.BucketLabels.Count) continue;
                string label = UsageChartFormat.Trim(_State.Data.BucketLabels[bucket], Math.Min(labelWidth, plotW));
                int labelX = Math.Min(plotX + c * plotW / _State.VisibleBuckets, plotX + plotW - label.Length);
                if (labelX <= lastEnd) continue; // Never let a clamped label run into its neighbor.
                surface.DrawText(labelX, row, label, muted);
                lastEnd = labelX + label.Length;
            }
        }

        /// <summary>
        /// Draws the detail line for the bucket under the cursor, with the visible bucket range when it fits.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="row">The row to draw on.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="detail">Describes a bucket.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void DrawDetail(ISurface surface, int x, int row, int w, Func<int, string> detail, CellStyle muted)
        {
            int count = _State.Data.Buckets.Count;
            string paging = Loc.T("tui.usage.bucketsPaging", _State.BarBucketOffset + 1, _State.BarBucketOffset + _State.VisibleBuckets, count);
            string text = _State.Cursor >= 0 && _State.Cursor < count ? "▸ " + UsageChartLabels.BucketWindowLabel(_State, _State.Cursor) + " · " + detail(_State.Cursor) : string.Empty;
            if (text.Length + paging.Length <= w) text += paging;
            surface.DrawText(x, row, UsageChartFormat.Trim(text, w), CellStyle.Default);
        }

        /// <summary>
        /// Draws text against the right edge of a column span, cutting it when it is too long.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column of the span.</param>
        /// <param name="y">The row.</param>
        /// <param name="width">The width of the span in columns.</param>
        /// <param name="value">The text.</param>
        /// <param name="style">The style.</param>
        internal static void DrawRightAligned(ISurface surface, int x, int y, int width, string value, CellStyle style)
        {
            string trimmed = value.Length > width ? value.Substring(0, Math.Max(0, width)) : value;
            surface.DrawText(x + Math.Max(0, width - trimmed.Length), y, trimmed, style);
        }

        #endregion
    }
}
