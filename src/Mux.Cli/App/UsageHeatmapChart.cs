namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Telemetry;
    using Mux.Localization;
    using TUIKit;

    /// <summary>
    /// The token activity heatmap page.
    /// </summary>
    internal sealed class UsageHeatmapChart
    {
        #region Private-Members

        // Heatmap shades for levels 1-4 (low to high): one green hue, dark to bright, validated for monotone lightness,
        // visible steps, and at least 2:1 contrast for the darkest step on a dark terminal. Level 0 (no usage) has no
        // fill and is drawn as a dim dot, so it never reads as a dark shade.
        private static readonly Color[] _HeatColors =
        {
            Color.FromRgb(31, 107, 72), Color.FromRgb(47, 154, 102), Color.FromRgb(79, 201, 138), Color.FromRgb(155, 232, 189)
        };

        private readonly UsageChartsState _State;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageHeatmapChart"/> class.
        /// </summary>
        /// <param name="state">The charts state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is null.</exception>
        internal UsageHeatmapChart(UsageChartsState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Draws the caption, the labeled grid (scrolled sideways when it does not fit), and the legend.
        /// </summary>
        /// <param name="surface">The surface to draw on.</param>
        /// <param name="x">The left column.</param>
        /// <param name="y">The top row.</param>
        /// <param name="w">The width in columns.</param>
        /// <param name="h">The height in rows.</param>
        /// <param name="muted">The style of secondary text.</param>
        internal void Render(ISurface surface, int x, int y, int w, int h, CellStyle muted)
        {
            UsageHeatmap? heatmap = _State.Data.Heatmap;
            if (heatmap == null || !heatmap.HasUsage())
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.noUsage"), w), muted);
                return;
            }

            UsageHeatmapLayout layout = heatmap.Layout;
            int rows = layout.Rows, columns = layout.Columns, count = layout.CellCount;
            int axisWidth = Math.Min(12, layout.RowLabels.Max(l => l.Length)) + 1;
            int plotX = x + axisWidth, plotWidth = w - axisWidth, plotHeight = h - 6;
            if (plotHeight < rows || plotWidth < 8)
            {
                surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.enlargeHeatmap"), w), muted);
                return;
            }

            // The shared clock-aligned grid: time runs left to right, each column one local period (labeled along the
            // top), each row one step within it (labeled on the left); the month is a calendar of half-day columns
            // and week rows. Cells stretch to the terminal's width; when even one-character cells without gaps do
            // not fit, the grid scrolls sideways (PgUp/PgDn), starting at the newest columns.
            HeatmapCellSize(columns, rows, plotWidth, plotHeight, out int cellWidth, out int cellHeight, out int gapX, out int gapY);
            int pitchX = cellWidth + gapX, pitchY = cellHeight + gapY;
            int visible = Math.Min(columns, Math.Max(1, (plotWidth + gapX) / pitchX));
            _State.HeatmapColumns = columns;
            _State.HeatmapVisibleColumns = visible;
            _State.HeatmapColumnOffset = Math.Clamp(_State.HeatmapColumnOffset, 0, columns - visible);
            int offset = _State.HeatmapColumnOffset;
            double[] values = heatmap.TotalTokens.Select(v => (double)v).ToArray();
            double max = values.Length > 0 ? values.Max() : 0;
            UsageHeatmapScale scale = UsageHeatmapScale.FromValues(values);
            surface.DrawText(x, y, UsageChartFormat.Trim(Loc.T("tui.usage.heatmapCaption", layout.Caption), w), muted);

            // Column labels, thinned so they never collide, each left-justified at the first column it names (a weekday
            // at its AM column); one that would run past the grid is dropped, never moved.
            int span = (visible * pitchX) - gapX;
            int widest = layout.ColumnLabels.Max(l => l.Length);
            foreach (int column in HeatmapLabels(layout, offset, visible, (widest + 1 + pitchX - 1) / pitchX))
            {
                surface.DrawText(plotX + (column * pitchX), y + 1, UsageChartFormat.Trim(layout.ColumnLabels[column + offset], span - (column * pitchX)), muted);
            }

            for (int row = 0; row < rows; row++)
            {
                int top = y + 2 + row * pitchY;
                surface.DrawText(x, top + (cellHeight - 1) / 2, UsageChartFormat.Trim(layout.RowLabels[row], axisWidth - 1), muted);
                for (int v = 0; v < visible; v++)
                {
                    int i = layout.IndexAt(row, offset + v);
                    int left = plotX + v * pitchX;
                    if (layout.IsOutsideWindow(i)) continue; // After now, or before the month's or year's window: no data.
                    double value = values[i];
                    int level = scale.LevelOf(value);
                    if (level == 0)
                    {
                        surface.Fill(new Rect(left, top, cellWidth, cellHeight), Cell.Blank(CellStyle.Default));
                        surface.DrawText(left + (cellWidth - 1) / 2, top + (cellHeight - 1) / 2, "·", muted);
                        continue;
                    }

                    CellStyle style = CellStyle.Default.WithBackground(_HeatColors[level - 1]);
                    surface.Fill(new Rect(left, top, cellWidth, cellHeight), Cell.Blank(style));
                    if (cellHeight >= 3)
                    {
                        string label = UsageChartFormat.Trim(UsageChartFormat.Tokens(value), cellWidth);
                        Color foreground = level >= 3 ? Color.FromRgb(12, 35, 21) : Color.FromRgb(225, 238, 228);
                        surface.DrawText(left + Math.Max(0, (cellWidth - label.Length) / 2), top + cellHeight / 2, label, style.WithForeground(foreground));
                    }
                }
            }

            // When the grid scrolls, the visible columns lead the line so they survive a narrow terminal.
            string navigation = visible < columns ? Loc.T("tui.usage.heatmapColumns", offset + 1, offset + visible, columns) : string.Empty;
            surface.DrawText(x, y + h - 4, UsageChartFormat.Trim(navigation + Loc.Plural("tui.usage.heatmapSpots", count, UsageChartFormat.Interval(layout.BucketMs)), w), muted);
            string order = layout.ColumnKind == UsageHeatmapLayout.ColumnKindHalfDay ? Loc.T("tui.usage.heatmapOrderHalfDay") : Loc.T("tui.usage.heatmapOrder");
            surface.DrawText(x, y + h - 3, UsageChartFormat.Trim(Loc.T("tui.usage.heatmapPeak", order, UsageChartFormat.Tokens(max)), w), muted);
            // Legend: "· none  less ▇▇ ▇▇ ▇▇ ▇▇ more (quartiles) · peak".
            surface.DrawText(x, y + h - 2, UsageChartFormat.Trim(Loc.T("tui.usage.heatmapLegendLess"), w), muted);
            for (int i = 0; i < _HeatColors.Length; i++)
            {
                int left = x + 13 + i * 3;
                if (left + 2 > x + w) break;
                surface.Fill(new Rect(left, y + h - 2, 2, 1), Cell.Blank(CellStyle.Default.WithBackground(_HeatColors[i])));
            }

            if (w > 26) surface.DrawText(x + 25, y + h - 2, UsageChartFormat.Trim(Loc.T("tui.usage.heatmapLegendMore", UsageChartFormat.Tokens(max)), w - 25), muted);
        }

        #endregion

        #region Private-Methods

        // The labeled columns of the visible part of the grid, relative to its first visible column. The whole grid
        // uses the layout's placement; a scrolled part places the anchors whose columns are all visible (plus its
        // first and last column when labels are not grouped), greedily.
        private static List<int> HeatmapLabels(UsageHeatmapLayout layout, int offset, int visible, int minGap)
        {
            if (offset == 0 && visible == layout.Columns) return layout.PlaceColumnLabels(minGap);
            int group = layout.ColumnGroup;
            List<int> anchors = layout.ColumnLabelAnchors.Where(a => a >= offset && a + group <= offset + visible).Select(a => a - offset).ToList();
            if (group == 1)
            {
                anchors.Add(0);
                anchors.Add(visible - 1);
            }

            anchors = anchors.Distinct().OrderBy(a => a).ToList();
            return UsageHeatmapLayout.PlaceLabels(anchors, visible, minGap, false);
        }

        // The cell size that fills the plot's width: cells up to 8 characters wide and about half as tall (terminal
        // cells are about twice as tall as wide, up to 3 lines), with a one-character gap between columns and a
        // one-line gap between rows when they fit. When one-character cells with gaps do not fit, the gaps go; when
        // even that does not fit, cells stay one character wide and the grid scrolls sideways.
        private static void HeatmapCellSize(int columns, int rows, int width, int height, out int cellWidth, out int cellHeight, out int gapX, out int gapY)
        {
            gapX = 1;
            cellWidth = Math.Min(8, ((width + 1) / Math.Max(1, columns)) - 1);
            if (cellWidth < 1)
            {
                gapX = 0;
                cellWidth = Math.Max(1, width / Math.Max(1, columns));
                cellWidth = Math.Min(cellWidth, 1);
            }

            cellHeight = 1;
            gapY = rows * 2 - 1 <= height ? 1 : 0;
            for (int size = 2; size <= Math.Min(3, cellWidth / 2); size++)
            {
                if (rows * (size + gapY) - gapY > height) break;
                cellHeight = size;
            }
        }

        #endregion
    }
}
