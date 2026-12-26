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
    /// Draws the over-time usage charts: stacked bars or lines for calls, tokens, the split metric, and cost, and box plots
    /// for the distributions, with axes, gridlines, and legend. Clicking a bucket selects it.
    /// </summary>
    internal sealed class UsageOverTimeChart
    {
        private readonly UsageChartState _State;
        private readonly Action<long, long?> _SelectBucket;
        private readonly UsageBucketTooltips _Tooltips;

        /// <summary>Instantiate the chart.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <param name="selectBucket">Called with a clicked bucket's start and width (null for the time series width). Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageOverTimeChart(UsageChartState state, Action<long, long?> selectBucket)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _SelectBucket = selectBucket ?? throw new ArgumentNullException(nameof(selectBucket));
            _Tooltips = new UsageBucketTooltips(state);
        }

        /// <summary>Draws the selected chart over the buckets.</summary>
        /// <param name="buckets">The buckets, ascending.</param>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal Control Build(List<UsageBucket> buckets, AppTheme theme)
        {
            List<UsageStackLayer> stack = _State.Metric == ChartMetric.TokensBy
                ? UsageChartShaping.SplitStack(_State.Data?.Split).Select(s => new UsageStackLayer(s.Series, s.ColorIndex)).ToList()
                : new List<UsageStackLayer>();
            List<Dictionary<long, UsageMetrics>> stackByStart = stack
                .Select(s => s.Series.Buckets.GroupBy(b => b.BucketStartUnixMs).ToDictionary(g => g.Key, g => g.First().Metrics))
                .ToList();

            // Lines mode (stacked charts only): one unstacked line per series, scaled to the largest single value.
            bool lines = _State.Lines && UsageChartExport.IsStacked(UsageMetricSelector.ChartKind(_State.Metric));
            List<UsageLineSeries> lineSeries = lines ? LineSeries(buckets, stack, theme) : new List<UsageLineSeries>();
            double max = lines
                ? UsageChartShaping.LineMax(lineSeries.Select(s => (IReadOnlyList<double>)s.Values))
                : _State.Metric == ChartMetric.TokensBy ? UsageChartShaping.SplitMax(stack.Select(s => s.Series), _State.SplitMetric) : UsageMetricSelector.ComputeMax(buckets, _State.Metric);
            if (max <= 0)
            {
                max = 1;
            }

            Grid plot = new Grid();
            for (int i = 0; i < buckets.Count; i++)
            {
                plot.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            }

            bool distribution = UsageMetricSelector.IsDistribution(_State.Metric);
            IBrush boxColor = UsageChartPalette.BoxColor(_State.Metric, theme);

            for (int i = 0; i < buckets.Count; i++)
            {
                UsageBucket bucket = buckets[i];
                UsageMetrics m = bucket.Metrics;
                Control column;

                if (lines)
                {
                    // The lines are drawn over the whole plot; the column only carries the hover, click, and selection.
                    column = new Panel();
                }
                else if (_State.Metric == ChartMetric.Calls)
                {
                    long succeeded = UsageChartShaping.CallStack(m).Succeeded;
                    long failed = UsageChartShaping.CallStack(m).Failed;
                    StackPanel bars = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1, 0, 1, 0) };
                    AddSegment(bars, failed, max, theme.Error);
                    AddSegment(bars, succeeded, max, theme.Success);
                    column = bars;
                }
                else if (_State.Metric == ChartMetric.Tokens)
                {
                    long uncached = UsageChartShaping.TokenStack(m).Uncached;
                    long cached = UsageChartShaping.TokenStack(m).Cached;
                    long output = UsageChartShaping.TokenStack(m).Output;
                    StackPanel bars = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1, 0, 1, 0) };
                    AddSegment(bars, output, max, UsageChartPalette.OutputColor);
                    AddSegment(bars, cached, max, UsageChartPalette.CachedColor);
                    AddSegment(bars, uncached, max, UsageChartPalette.PromptColor);
                    column = bars;
                }
                else if (_State.Metric == ChartMetric.TokensBy)
                {
                    // Rank 0 at the bottom, "Other" on top.
                    StackPanel bars = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1, 0, 1, 0) };
                    for (int k = stack.Count - 1; k >= 0; k--)
                    {
                        double amount = stackByStart[k].TryGetValue(bucket.BucketStartUnixMs, out UsageMetrics? part) ? UsageChartShaping.SplitValue(part, _State.SplitMetric) : 0;
                        AddSegment(bars, amount, max, UsageChartPalette.SeriesColor(stack[k].ColorIndex));
                    }

                    column = bars;
                }
                else if (distribution)
                {
                    column = BuildCandlestick(UsageMetricSelector.DistFor(m, _State.Metric), max, boxColor, theme);
                }
                else
                {
                    StackPanel bars = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1, 0, 1, 0) };
                    AddSegment(bars, UsageMetricSelector.MetricValue(m, _State.Metric), max, theme.Accent);
                    column = bars;
                }

                bool selected = _State.DrillStart == bucket.BucketStartUnixMs;
                Border cell = new Border
                {
                    Background = selected ? theme.Hover : Brushes.Transparent,
                    Child = column,
                    Cursor = UsageChartPalette.HandCursor
                };
                ToolTip.SetTip(cell, _State.Metric == ChartMetric.TokensBy ? _Tooltips.SplitTooltip(bucket, stack, stackByStart) : _Tooltips.BucketTooltip(bucket, _State.Metric));
                long start = bucket.BucketStartUnixMs;
                cell.PointerPressed += (sender, args) => _SelectBucket(start, null);
                Grid.SetColumn(cell, i);
                plot.Children.Add(cell);
            }

            Grid chart = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("56,*"),
                RowDefinitions = new RowDefinitions(UsageChartFrame.PlotHeight.ToString(CultureInfo.InvariantCulture) + ",Auto")
            };

            Control yAxis = UsageChartFrame.BuildYAxis(max, _State, theme);
            Grid.SetRow(yAxis, 0);
            Grid.SetColumn(yAxis, 0);
            chart.Children.Add(yAxis);

            Panel plotArea = new Panel { Height = UsageChartFrame.PlotHeight };
            plotArea.Children.Add(UsageChartFrame.BuildGridlines(theme));
            plotArea.Children.Add(plot);
            if (lines)
            {
                plotArea.Children.Add(new UsageLinesControl(lineSeries, max) { Height = UsageChartFrame.PlotHeight, IsHitTestVisible = false });
            }
            Grid.SetRow(plotArea, 0);
            Grid.SetColumn(plotArea, 1);
            chart.Children.Add(plotArea);

            Control xAxis = UsageChartFrame.BuildXAxis(_State, theme);
            Grid.SetRow(xAxis, 1);
            Grid.SetColumn(xAxis, 1);
            chart.Children.Add(xAxis);

            Control? legend = BuildLegend(boxColor, stack, theme);
            if (legend == null && lines)
            {
                // A single cost line still gets a key, so lines mode always says what each line is.
                WrapPanel key = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(56, 6, 0, 0) };
                key.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.kpi.cost"), theme.Accent, theme));
                legend = key;
            }

            if (legend == null)
            {
                return chart;
            }

            DockPanel content = new DockPanel();
            DockPanel.SetDock(legend, Dock.Bottom);
            content.Children.Add(legend);
            content.Children.Add(chart);
            return content;
        }

        // The series lines mode draws for the current stacked chart, in the bars' colors and stacking order.
        private List<UsageLineSeries> LineSeries(List<UsageBucket> buckets, List<UsageStackLayer> stack, AppTheme theme)
        {
            List<UsageLineSeries> series = new List<UsageLineSeries>();
            switch (_State.Metric)
            {
                case ChartMetric.Calls:
                    series.Add(new UsageLineSeries(buckets.Select(b => (double)UsageChartShaping.CallStack(b.Metrics).Succeeded).ToArray(), theme.Success));
                    series.Add(new UsageLineSeries(buckets.Select(b => (double)UsageChartShaping.CallStack(b.Metrics).Failed).ToArray(), theme.Error));
                    break;
                case ChartMetric.Tokens:
                    series.Add(new UsageLineSeries(buckets.Select(b => (double)UsageChartShaping.TokenStack(b.Metrics).Uncached).ToArray(), UsageChartPalette.PromptColor));
                    series.Add(new UsageLineSeries(buckets.Select(b => (double)UsageChartShaping.TokenStack(b.Metrics).Cached).ToArray(), UsageChartPalette.CachedColor));
                    series.Add(new UsageLineSeries(buckets.Select(b => (double)UsageChartShaping.TokenStack(b.Metrics).Output).ToArray(), UsageChartPalette.OutputColor));
                    break;
                case ChartMetric.TokensBy:
                    foreach (UsageStackLayer layer in stack)
                    {
                        series.Add(new UsageLineSeries(UsageChartShaping.AlignSeries(layer.Series, buckets, _State.SplitMetric), UsageChartPalette.SeriesColor(layer.ColorIndex)));
                    }

                    break;
                default:
                    series.Add(new UsageLineSeries(buckets.Select(b => b.Metrics.CostUsd).ToArray(), theme.Accent));
                    break;
            }

            return series;
        }

        private Control? BuildLegend(IBrush boxColor, List<UsageStackLayer> stack, AppTheme theme)
        {
            WrapPanel legend = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(56, 6, 0, 0) };

            switch (_State.Metric)
            {
                case ChartMetric.Calls:
                    legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.succeeded"), theme.Success, theme));
                    legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.failed"), theme.Error, theme));
                    return legend;
                case ChartMetric.Tokens:
                    legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.prompt"), UsageChartPalette.PromptColor, theme));
                    legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.cached"), UsageChartPalette.CachedColor, theme));
                    legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.output"), UsageChartPalette.OutputColor, theme));
                    return legend;
                case ChartMetric.TokensBy:
                    foreach (UsageStackLayer layer in stack)
                    {
                        legend.Children.Add(UsageChartFrame.LegendItem(UsageText.SeriesLabel(layer.Series), UsageChartPalette.SeriesColor(layer.ColorIndex), theme));
                    }

                    return legend;
            }

            if (UsageMetricSelector.IsDistribution(_State.Metric))
            {
                legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.avgP95"), boxColor, theme));
                legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.minMax"), theme.Muted, theme));
                legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.avg"), theme.Text, theme));
                legend.Children.Add(UsageChartFrame.LegendItem(Localizer.T("usage.legend.p99"), UsageChartPalette.P99Color, theme));
                return legend;
            }

            return null;
        }

        private static Control BuildCandlestick(UsageDistribution distribution, double max, IBrush boxColor, AppTheme theme)
        {
            Grid column = new Grid { Height = UsageChartFrame.PlotHeight, Margin = new Thickness(1, 0, 1, 0) };
            if (distribution.Count == 0)
            {
                return column;
            }

            double minY = ToY(distribution.Min, max);
            double maxY = ToY(distribution.Max, max);
            double avgY = ToY(distribution.Avg, max);
            double p95Y = ToY(distribution.P95, max);
            double p99Y = ToY(distribution.P99, max);

            // min to max wick with end caps
            column.Children.Add(new Border { Width = 2, Height = Math.Max(1, maxY - minY), Background = theme.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, minY) });
            column.Children.Add(Cap(minY, theme.Muted));
            column.Children.Add(Cap(maxY, theme.Muted));

            // avg to p95 filled box
            column.Children.Add(new Border { Height = Math.Max(1, p95Y - avgY), Background = boxColor, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, avgY) });

            // avg line and p99 tick
            column.Children.Add(HLine(avgY, theme.Text));
            column.Children.Add(HLine(p99Y, UsageChartPalette.P99Color));
            return column;
        }

        private static Border Cap(double y, IBrush brush)
        {
            return new Border { Width = 8, Height = 2, Background = brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, y) };
        }

        private static Border HLine(double y, IBrush brush)
        {
            return new Border { Height = 2, Background = brush, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, y) };
        }

        private static double ToY(double value, double max)
        {
            return value / max * UsageChartFrame.PlotHeight;
        }

        private static void AddSegment(StackPanel column, double value, double max, IBrush color)
        {
            if (value <= 0)
            {
                return;
            }

            double height = Math.Max(1, value / max * UsageChartFrame.PlotHeight);
            column.Children.Add(new Border { Height = height, Background = color });
        }
    }
}
