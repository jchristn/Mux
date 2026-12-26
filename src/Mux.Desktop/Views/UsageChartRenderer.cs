namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// Draws the selected usage chart, or the empty text when there is nothing to show, and sizes the chart area.
    /// </summary>
    internal sealed class UsageChartRenderer
    {
        private readonly UsageChartState _State;
        private readonly UsageOverTimeChart _OverTime;
        private readonly UsageByChart _UsageBy;
        private readonly UsageHeatmapChart _Heatmap;

        /// <summary>Instantiate the renderer.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <param name="selectBucket">Called with a clicked bucket's start and width (null for the time series width). Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageChartRenderer(UsageChartState state, Action<long, long?> selectBucket)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            ArgumentNullException.ThrowIfNull(selectBucket);
            _OverTime = new UsageOverTimeChart(state, selectBucket);
            _UsageBy = new UsageByChart(state);
            _Heatmap = new UsageHeatmapChart(state, selectBucket);
        }

        /// <summary>Draws the selected chart.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal Control Build(AppTheme theme)
        {
            List<UsageBucket> buckets = _State.Buckets;
            if (_State.Metric == ChartMetric.Heatmap)
            {
                return _State.Data?.Heatmap != null && _State.Data.Heatmap.HasUsage() ? _Heatmap.Build(theme) : UsageChartFrame.EmptyState(theme);
            }

            if (_State.Data == null || buckets.Count == 0 || !UsageChartShaping.HasUsage(buckets))
            {
                return UsageChartFrame.EmptyState(theme);
            }

            switch (_State.Metric)
            {
                case ChartMetric.UsageBy:
                    return _UsageBy.Build(theme);
                case ChartMetric.Calls:
                    Grid split = new Grid { ColumnDefinitions = new ColumnDefinitions("*,240") };
                    Control chart = _OverTime.Build(buckets, theme);
                    Grid.SetColumn(chart, 0);
                    split.Children.Add(chart);
                    Control failures = BuildFailurePanel(theme);
                    Grid.SetColumn(failures, 1);
                    split.Children.Add(failures);
                    return split;
                default:
                    return _OverTime.Build(buckets, theme);
            }
        }

        /// <summary>The chart area's height: the fixed chart height, or enough for every heatmap row.</summary>
        /// <returns>The height.</returns>
        internal double HostHeight()
        {
            if (_State.Metric != ChartMetric.Heatmap || _State.Data?.Heatmap == null)
            {
                return 340;
            }

            UsageHeatmapLayout layout = _State.Data.Heatmap.Layout;
            return Math.Max(340, (layout.Rows * UsageChartShaping.HeatmapRowHeight(layout.Rows, layout.Columns)) + 120);
        }

        private Control BuildFailurePanel(AppTheme theme)
        {
            StackPanel panel = new StackPanel { Spacing = 6, Margin = new Thickness(16, 0, 0, 0) };
            panel.Children.Add(new TextBlock { Text = Localizer.T("usage.failures.title"), Foreground = theme.Text, FontSize = 13, FontWeight = FontWeight.SemiBold });

            List<UsageErrorCount> reasons = UsageChartShaping.FailureReasons(_State.Data?.Errors);
            if (reasons.Count == 0)
            {
                panel.Children.Add(new TextBlock { Text = Localizer.T("usage.failures.none"), Foreground = theme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            }

            foreach (UsageErrorCount reason in reasons)
            {
                DockPanel row = new DockPanel();
                TextBlock count = new TextBlock { Text = reason.Count.ToString("#,##0", CultureInfo.CurrentCulture), Foreground = theme.Error, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(count, Dock.Right);
                row.Children.Add(count);
                TextBlock code = new TextBlock { Text = reason.ErrorCode, Foreground = theme.Text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
                code.Tip(reason.ErrorCode);
                row.Children.Add(code);
                panel.Children.Add(row);
            }

            return new Border
            {
                BorderBrush = theme.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }
            };
        }
    }
}
