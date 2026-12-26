namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The parts around a usage plot: gridlines, axes, legend entries, and the text shown when there is no usage.
    /// </summary>
    internal static class UsageChartFrame
    {
        /// <summary>The height of the plot area, in device-independent pixels.</summary>
        internal const double PlotHeight = 270;

        /// <summary>The text shown instead of a chart when there is no usage.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal static Control EmptyState(AppTheme theme)
        {
            return new TextBlock { Text = Localizer.T("usage.noUsage"), Foreground = theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }

        /// <summary>Horizontal lines at each quarter of the plot and vertical lines between the x-axis label columns.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal static Control BuildGridlines(AppTheme theme)
        {
            Grid lines = new Grid { Height = PlotHeight };

            double[] fractions = { 0.25, 0.5, 0.75, 1.0 };
            foreach (double fraction in fractions)
            {
                lines.Children.Add(new Border
                {
                    Height = 1,
                    Background = theme.Border,
                    Opacity = 0.5,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, fraction * PlotHeight)
                });
            }

            Grid vertical = new Grid();
            for (int k = 0; k < 6; k++)
            {
                vertical.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            }

            for (int k = 0; k < 5; k++)
            {
                Border line = new Border
                {
                    Width = 1,
                    Background = theme.Border,
                    Opacity = 0.4,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                Grid.SetColumn(line, k);
                vertical.Children.Add(line);
            }

            lines.Children.Add(vertical);
            return lines;
        }

        /// <summary>The y-axis labels: the maximum, half of it, and zero.</summary>
        /// <param name="max">The scale maximum.</param>
        /// <param name="state">The window state.</param>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal static Control BuildYAxis(double max, UsageChartState state, AppTheme theme)
        {
            Grid axis = new Grid { Height = PlotHeight, Width = 52 };
            axis.Children.Add(YLabel(UsageText.FormatY(max, state.Metric, state.SplitMetric), VerticalAlignment.Top, theme));
            axis.Children.Add(YLabel(UsageText.FormatY(max / 2, state.Metric, state.SplitMetric), VerticalAlignment.Center, theme));
            axis.Children.Add(YLabel(UsageText.FormatY(0, state.Metric, state.SplitMetric), VerticalAlignment.Bottom, theme));
            return axis;
        }

        /// <summary>Six time labels spread over the loaded buckets.</summary>
        /// <param name="state">The window state.</param>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal static Control BuildXAxis(UsageChartState state, AppTheme theme)
        {
            List<UsageBucket> buckets = state.Buckets;
            Grid axis = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            const int ticks = 6;
            for (int k = 0; k < ticks; k++)
            {
                axis.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            }

            int count = buckets.Count;
            if (count == 0)
            {
                return axis;
            }

            string format = UsageChartShaping.AxisFormat(state.Range, state.BucketWidth);
            for (int k = 0; k < ticks; k++)
            {
                int index = count <= 1 ? 0 : (int)Math.Round(k / (double)(ticks - 1) * (count - 1));
                long ts = buckets[Math.Clamp(index, 0, count - 1)].BucketStartUnixMs;

                TextBlock label = new TextBlock
                {
                    Text = DateTimeOffset.FromUnixTimeMilliseconds(ts).LocalDateTime.ToString(format),
                    Foreground = theme.Muted,
                    FontSize = 10,
                    HorizontalAlignment = k == 0 ? HorizontalAlignment.Left : (k == ticks - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center)
                };
                Grid.SetColumn(label, k);
                axis.Children.Add(label);
            }

            return axis;
        }

        /// <summary>A legend entry: a color swatch and its label.</summary>
        /// <param name="label">The localized label.</param>
        /// <param name="color">The swatch color.</param>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal static Control LegendItem(string label, IBrush color, AppTheme theme)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 0, 12, 2) };
            row.Children.Add(new Border { Width = 10, Height = 10, Background = color, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = label, Foreground = theme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private static TextBlock YLabel(string text, VerticalAlignment alignment, AppTheme theme)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = theme.Muted,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = alignment,
                Margin = new Thickness(0, 0, 6, 0)
            };
        }
    }
}
