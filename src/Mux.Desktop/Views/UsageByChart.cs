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
    /// Draws the "Usage by" chart: one ranked bar per value of the selected dimension.
    /// </summary>
    internal sealed class UsageByChart
    {
        private readonly UsageChartState _State;

        /// <summary>Instantiate the chart.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageByChart(UsageChartState state)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
        }

        /// <summary>Draws the chart.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal Control Build(AppTheme theme)
        {
            // Ranked, and drawn, by the shared metric; every row still lists tokens, cost, and calls.
            List<UsageBreakdownRow> rows = UsageChartShaping.RankBreakdown(_State.Data?.Breakdown, _State.SplitMetric);
            if (rows.Count == 0)
            {
                return UsageChartFrame.EmptyState(theme);
            }

            string metricName = Localizer.T(UsageChartShaping.SplitMetricLabelKey(_State.SplitMetric));
            List<UsageLegendKey> keys = _State.SplitMetric == UsageCsv.MetricCalls
                ? new List<UsageLegendKey> { new UsageLegendKey(Localizer.T("usage.legend.succeeded"), theme.Success), new UsageLegendKey(Localizer.T("usage.legend.failed"), theme.Error) }
                : _State.SplitMetric == UsageCsv.MetricCost
                    ? new List<UsageLegendKey> { new UsageLegendKey(Localizer.T("usage.kpi.cost"), theme.Accent) }
                    : new List<UsageLegendKey> { new UsageLegendKey(Localizer.T("usage.legend.prompt"), UsageChartPalette.PromptColor), new UsageLegendKey(Localizer.T("usage.legend.cached"), UsageChartPalette.CachedColor), new UsageLegendKey(Localizer.T("usage.legend.output"), UsageChartPalette.OutputColor) };
            double max = Math.Max(1e-12, rows.Max(r => UsageChartShaping.SplitValue(r.Metrics, _State.SplitMetric)));
            StackPanel list = new StackPanel { Spacing = 6 };
            StackPanel heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 4) };
            heading.Children.Add(new TextBlock { Text = UsageText.ByLabel("usage.metric.usageBy", _State.Dimension), Foreground = theme.Text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            heading.Children.Add(new TextBlock { Text = UsageText.Format("usage.usageBy.sortedBy", metricName), Foreground = theme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(heading);

            foreach (UsageBreakdownRow row in rows)
            {
                long uncached = UsageChartShaping.TokenStack(row.Metrics).Uncached;
                long cached = UsageChartShaping.TokenStack(row.Metrics).Cached;
                long output = UsageChartShaping.TokenStack(row.Metrics).Output;
                long total = UsageChartShaping.TokenStack(row.Metrics).Total;
                string value = string.IsNullOrWhiteSpace(row.Value) ? "\u2014" : row.Value;
                string detail = UsageText.Format("usage.usageBy.tokens", UsageText.FormatCount(total)) + " · $" + row.Metrics.CostUsd.ToString("0.0000")
                    + " · " + UsageText.Format("usage.usageBy.calls", row.Metrics.Calls.ToString("#,##0", CultureInfo.CurrentCulture));

                Grid line = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*,260"), Height = 20 };
                TextBlock label = new TextBlock { Text = value, Foreground = theme.Text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
                label.Tip(value);
                Grid.SetColumn(label, 0);
                line.Children.Add(label);

                long succeeded = UsageChartShaping.CallStack(row.Metrics).Succeeded;
                long failed = UsageChartShaping.CallStack(row.Metrics).Failed;
                double[] parts = _State.SplitMetric == UsageCsv.MetricCalls
                    ? new double[] { succeeded, failed }
                    : _State.SplitMetric == UsageCsv.MetricCost
                        ? new[] { row.Metrics.CostUsd }
                        : new double[] { uncached, cached, output };
                Grid bar = new Grid { Height = 14, VerticalAlignment = VerticalAlignment.Center };
                for (int p = 0; p < parts.Length; p++)
                {
                    bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0, parts[p]), GridUnitType.Star));
                    AddBarPart(bar, p, keys[p].Color);
                }

                bar.ColumnDefinitions.Add(new ColumnDefinition(Math.Max(0, max - parts.Sum()), GridUnitType.Star));
                Border barHost = new Border { Background = Brushes.Transparent, Child = bar };
                ToolTip.SetTip(barHost, value
                    + "\n" + Localizer.T("usage.legend.prompt") + ": " + uncached.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.cached") + ": " + cached.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.output") + ": " + output.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.succeeded") + ": " + succeeded.ToString("#,##0")
                    + "\n" + Localizer.T("usage.legend.failed") + ": " + failed.ToString("#,##0")
                    + "\n" + detail);
                Grid.SetColumn(barHost, 1);
                line.Children.Add(barHost);

                TextBlock info = new TextBlock { Text = detail, Foreground = theme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(info, 2);
                line.Children.Add(info);
                list.Children.Add(line);
            }

            WrapPanel legend = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(200, 6, 0, 0) };
            foreach (UsageLegendKey key in keys)
            {
                legend.Children.Add(UsageChartFrame.LegendItem(key.Label, key.Color, theme));
            }

            list.Children.Add(legend);
            return new ScrollViewer { Content = list, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        }

        private static void AddBarPart(Grid bar, int column, IBrush color)
        {
            Border part = new Border { Background = color };
            Grid.SetColumn(part, column);
            bar.Children.Add(part);
        }
    }
}
