namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The token heatmap on the shared clock-aligned grid: time runs left to right, each column one local period
    /// (labeled along the top), each row one step within it (labeled on the left); the month is a calendar of
    /// half-day columns and week rows. Columns stretch to the window; an axis caption names both axes.
    /// </summary>
    internal sealed class UsageHeatmapChart
    {
        private readonly UsageChartState _State;
        private readonly Action<long, long?> _SelectBucket;

        /// <summary>Instantiate the chart.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <param name="selectBucket">Called with a clicked bucket's start and width (null for the time series width). Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageHeatmapChart(UsageChartState state, Action<long, long?> selectBucket)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _SelectBucket = selectBucket ?? throw new ArgumentNullException(nameof(selectBucket));
        }

        /// <summary>Draws the heatmap. The loaded data must hold one.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal Control Build(AppTheme theme)
        {
            UsageHeatmap heatmap = _State.Data!.Heatmap!;
            UsageHeatmapLayout layout = heatmap.Layout;
            CultureInfo culture = CultureInfo.CurrentCulture;
            StackPanel host = new StackPanel { Spacing = 8 };
            host.Children.Add(new TextBlock { Text = Localizer.T("usage.heatmap.title"), Foreground = theme.Text, FontSize = 14 });
            host.Children.Add(new TextBlock { Text = UsageChartShaping.HeatmapCaption(layout, Localizer.T), Foreground = theme.Muted, FontSize = 12 });

            double rowHeight = UsageChartShaping.HeatmapRowHeight(layout.Rows, layout.Columns);
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            for (int c = 0; c < layout.Columns; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            }

            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int r = 0; r < layout.Rows; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition(new GridLength(rowHeight, GridUnitType.Pixel)));
            }

            // Column labels along the x-axis, thinned to the width the grid gets so they never collide, each over the
            // columns it names.
            List<string> columnLabels = Enumerable.Range(0, layout.Columns).Select(c => layout.FormatColumnLabel(c, culture)).ToList();
            UsageHeatmapXAxis axis = new UsageHeatmapXAxis(layout, columnLabels, theme.Muted) { Height = 14, Margin = new Thickness(0, 0, 0, 2) };
            Grid.SetRow(axis, 0);
            Grid.SetColumn(axis, 1);
            Grid.SetColumnSpan(axis, layout.Columns);
            grid.Children.Add(axis);

            foreach (int r in UsageChartShaping.HeatmapLabeledRows(layout.Rows, rowHeight))
            {
                TextBlock label = new TextBlock { Text = layout.FormatRowLabel(r, culture), Foreground = theme.Muted, FontSize = 11, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(label, r + 1);
                Grid.SetColumn(label, 0);
                grid.Children.Add(label);
            }

            long max = heatmap.TotalTokens.Length > 0 ? heatmap.TotalTokens.Max() : 0;

            // Shades by quartile of the used cells; an empty cell is a neutral grey, and a cell outside the window
            // (after now, or before the month's last 30 days) is left blank and not clickable.
            UsageHeatmapScale scale = UsageHeatmapScale.FromValues(heatmap.TotalTokens.Select(v => (double)v));
            for (int i = 0; i < layout.CellCount; i++)
            {
                if (layout.IsOutsideWindow(i))
                {
                    continue;
                }

                long tokens = heatmap.TotalTokens[i];
                int level = scale.LevelOf(tokens);
                long start = layout.CellStartUnixMs(i);
                bool selected = _State.DrillStart == start;
                Border cell = HeatmapSwatch(level, theme, Math.Max(4, rowHeight - 3));
                cell.Margin = new Thickness(1.5);
                if (selected)
                {
                    cell.BorderBrush = theme.Text;
                    cell.BorderThickness = new Thickness(2);
                }

                cell.Cursor = UsageChartPalette.HandCursor;
                ToolTip.SetTip(cell, UsageChartShaping.FormatBucketWindow(start, layout.BucketMs, null, culture)
                    + "\n" + Localizer.T("usage.tip.total") + ": " + tokens.ToString("#,##0", culture)
                    + "\n" + Localizer.T("us.calls") + ": " + heatmap.Calls[i].ToString("#,##0", culture)
                    + "\n" + Localizer.T("usage.tip.drill"));
                long width = layout.BucketMs;
                cell.PointerPressed += (sender, args) => _SelectBucket(start, width);
                Grid.SetColumn(cell, (i % layout.Columns) + 1);
                Grid.SetRow(cell, (i / layout.Columns) + 1);
                grid.Children.Add(cell);
            }

            host.Children.Add(grid);
            host.Children.Add(BuildHeatmapLegend(theme, max));
            return host;
        }

        // A grey swatch for no usage, then the four shades from less to more, then the order and the peak.
        private static Control BuildHeatmapLegend(AppTheme theme, long max)
        {
            StackPanel legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            TextBlock Label(string text) => new TextBlock { Text = text, Foreground = theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            legend.Children.Add(Label(Localizer.T("usage.heatmap.order") + " · "));
            legend.Children.Add(HeatmapSwatch(0, theme, 12, 12));
            legend.Children.Add(Label(Localizer.T("usage.heatmap.none") + " · " + Localizer.T("usage.heatmap.less")));
            for (int level = 1; level <= UsageHeatmapScale.Levels; level++)
            {
                legend.Children.Add(HeatmapSwatch(level, theme, 12, 12));
            }

            legend.Children.Add(Label(Localizer.T("usage.heatmap.more") + " · " + UsageText.Format("usage.heatmap.peak", max.ToString("#,##0", CultureInfo.CurrentCulture))));
            return legend;
        }

        // A heatmap cell or legend swatch: a solid fill, the neutral grey for level 0 (no usage), with no border. A NaN
        // width stretches to the grid column.
        private static Border HeatmapSwatch(int level, AppTheme theme, double height, double width = double.NaN)
        {
            return new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.Parse(UsageChartShaping.HeatmapFill(level, theme.IsDark))),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }
}
