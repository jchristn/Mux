namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// A usage/monitoring window mirroring the mux serve dashboard's Usage page: a range selector (hour through
    /// all), a KPI strip, chart tabs (calls with failure reasons, tokens, tokens by a dimension, cost, the
    /// latency/TTFT/streaming/throughput box plots, usage by a dimension, and a heatmap) with one shared
    /// dimension picker and one shared metric picker (tokens, calls, or cost) for the "&lt;Metric&gt; by" and
    /// "Usage by" charts, a chart toolbar (bars or lines for the stacked over-time charts, Export CSV, and Save
    /// PNG), and a sortable per-call table. All chart data comes from the shared usage query service through
    /// <see cref="IUsageAnalyticsService"/>; export shaping lives in <see cref="UsageChartExport"/>. Clicking a
    /// bucket in an over-time chart (bars or lines) narrows the call table to that bucket's window, shown by a
    /// clearable indicator. Only the call table scrolls.
    /// </summary>
    public sealed class UsageDashboardWindow : Window
    {
        // Rows loaded into the call table (the store clamps pages at 500); the status line shows the total.
        private const int TablePageSize = 500;

        private readonly IUsageAnalyticsService _Analytics;
        private readonly WrapPanel _MetricTabs = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        private readonly Border _ChartHost = new Border { Height = 340, Margin = new Thickness(0, 0, 0, 8) };
        private readonly TextBlock _Status = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private readonly Dictionary<UsageRange, Button> _RangeButtons = new Dictionary<UsageRange, Button>();
        private readonly Dictionary<ChartMetric, Button> _MetricButtons = new Dictionary<ChartMetric, Button>();
        private readonly TextBox _EndpointFilter = new TextBox { Width = 210, PlaceholderText = Localizer.T("usage.endpointFilter.placeholder") };
        private readonly TextBox _ConversationFilter = new TextBox { Width = 230, PlaceholderText = Localizer.T("usage.conversationFilter.placeholder") };
        private readonly ComboBox _DimensionPicker = new ComboBox { MinWidth = 130, VerticalAlignment = VerticalAlignment.Center };
        private readonly ComboBox _SplitMetricPicker = new ComboBox { MinWidth = 110, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _DrillChip = new Border { IsVisible = false, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _DrillText = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        private readonly DispatcherTimer _FilterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly IReadOnlyDictionary<string, string> _Conversations;
        private readonly UsageChartState _State = new UsageChartState();
        private readonly UsageKpiStrip _Kpis = new UsageKpiStrip();
        private readonly UsageEventsTable _Events;
        private readonly UsageChartRenderer _Charts;
        private readonly UsageChartToolbar _Toolbar;

        private UsageScope _Scope = UsageScope.Any;
        private List<string> _KnownEndpoints = new List<string>();
        private long _EventsTotal;
        private int _LoadVersion;
        private int _EventsVersion;

        /// <summary>
        /// Instantiate the usage window.
        /// </summary>
        /// <param name="analytics">The usage analytics service. Required.</param>
        /// <param name="conversationNameResolver">Optional map from a session id to a conversation title.</param>
        /// <param name="conversations">Optional known conversations (session id to title), used to resolve the
        /// conversation filter into session ids for the shared queries.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="analytics"/> is null.</exception>
        public UsageDashboardWindow(IUsageAnalyticsService analytics, Func<string?, string?>? conversationNameResolver = null, IReadOnlyDictionary<string, string>? conversations = null)
        {
            ArgumentNullException.ThrowIfNull(analytics);
            _Analytics = analytics;
            _Conversations = conversations ?? new Dictionary<string, string>();
            _Events = new UsageEventsTable(_Conversations, conversationNameResolver);
            _Charts = new UsageChartRenderer(_State, SelectBucket);
            _Toolbar = new UsageChartToolbar(_State, _Analytics, new UsageChartExporter(this, _State, _ChartHost), () => RenderChart(AppTheme.Current));

            AppTheme theme = AppTheme.Current;

            Title = Localizer.T("usage.title");
            Icon = IconResources.LoadWindowIcon();
            Width = 940;
            Height = 720;
            MinWidth = 720;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowState = WindowState.Maximized;
            Background = theme.Surface;

            _FilterTimer.Tick += (sender, args) =>
            {
                _FilterTimer.Stop();
                _ = ReloadAsync(CancellationToken.None);
            };
            Closed += (sender, args) => _FilterTimer.Stop();

            Content = BuildLayout(theme);
            _ = ReloadAsync(CancellationToken.None);
        }

        private Control BuildLayout(AppTheme theme)
        {
            Grid grid = new Grid
            {
                Margin = new Thickness(20),
                RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,*")
            };

            AddRow(grid, 0, BuildHeader(theme));

            _Kpis.Panel.Margin = new Thickness(0, 14, 0, 6);
            AddRow(grid, 1, _Kpis.Panel);

            BuildMetricTabs(theme);
            AddRow(grid, 2, _MetricTabs);

            // The chart toolbar sits directly above the chart it acts on.
            _ChartHost.Background = theme.Surface;
            StackPanel chartArea = new StackPanel { Spacing = 6 };
            chartArea.Children.Add(_Toolbar.Build(theme));
            chartArea.Children.Add(_ChartHost);
            AddRow(grid, 3, chartArea);

            AddRow(grid, 4, BuildFilterBar(theme));

            _Status.Foreground = theme.Muted;
            _Status.Margin = new Thickness(2, 8, 0, 6);
            AddRow(grid, 5, _Status);

            _Events.BuildHeader(theme);
            AddRow(grid, 6, new Border { BorderBrush = theme.Border, BorderThickness = new Thickness(0, 0, 0, 1), Child = _Events.Header });

            ScrollViewer scroll = new ScrollViewer { Classes = { Mux.Desktop.Styling.MuxThemeStyles.GutterClass }, Content = _Events.Rows, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            AddRow(grid, 7, scroll);

            return grid;
        }

        private Control BuildFilterBar(AppTheme theme)
        {
            WrapPanel bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            bar.Children.Add(new TextBlock { Text = Localizer.T("usage.filter"), VerticalAlignment = VerticalAlignment.Center, Foreground = theme.Muted, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 8, 0) });

            _EndpointFilter.Tip(Localizer.T("usage.endpointFilter.tip"));
            _EndpointFilter.Margin = new Thickness(0, 0, 8, 0);
            _EndpointFilter.TextChanged += (sender, args) => ScheduleReload();
            bar.Children.Add(_EndpointFilter);

            _ConversationFilter.Tip(Localizer.T("usage.conversationFilter.tip"));
            _ConversationFilter.Margin = new Thickness(0, 0, 8, 0);
            _ConversationFilter.TextChanged += (sender, args) => ScheduleReload();
            bar.Children.Add(_ConversationFilter);

            Button clear = new Button { Content = Localizer.T("usage.clear"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 12, 0) };
            clear.Tip(Localizer.T("usage.clear.tip"));
            clear.Click += (sender, args) =>
            {
                _EndpointFilter.Text = string.Empty;
                _ConversationFilter.Text = string.Empty;
            };
            bar.Children.Add(clear);

            // Drill-down indicator: "Calls <bucket window> ×", visible while the table is narrowed to one bucket.
            _DrillText.Foreground = theme.AccentText;
            _DrillChip.Background = theme.AccentButton;
            Button close = new Button
            {
                Content = new TextBlock { Text = "×", Foreground = theme.AccentText, FontSize = 13, FontWeight = FontWeight.SemiBold },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            close.Tip(Localizer.T("usage.drill.clear.tip"));
            close.Click += (sender, args) => ClearDrill();
            StackPanel chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            chip.Children.Add(_DrillText);
            chip.Children.Add(close);
            _DrillChip.Child = chip;
            bar.Children.Add(_DrillChip);
            return bar;
        }

        private Control BuildHeader(AppTheme theme)
        {
            DockPanel header = new DockPanel();
            TextBlock title = new TextBlock { Text = Localizer.T("usage.title"), FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = theme.Text, VerticalAlignment = VerticalAlignment.Center };
            title.Tip(Localizer.T("usage.title.tip"));
            DockPanel.SetDock(title, Dock.Left);
            header.Children.Add(title);

            StackPanel ranges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (UsageRange range in UsageChartShaping.Ranges)
            {
                ranges.Children.Add(RangeButton(Localizer.T(UsageChartShaping.RangeLabelKey(range)), range, theme).Tip(Localizer.T(UsageChartShaping.RangeTipKey(range))));
            }

            DockPanel.SetDock(ranges, Dock.Right);
            header.Children.Add(ranges);
            return header;
        }

        private Button RangeButton(string label, UsageRange range, AppTheme theme)
        {
            Button button = new Button { Content = label, BorderBrush = theme.Border, Padding = new Thickness(12, 6, 12, 6) };
            _RangeButtons[range] = button;
            UsageChartToolbar.ApplyTabStyle(button, range == _State.Range, theme);
            button.Click += (sender, args) =>
            {
                _State.Range = range;
                foreach (KeyValuePair<UsageRange, Button> entry in _RangeButtons)
                {
                    UsageChartToolbar.ApplyTabStyle(entry.Value, entry.Key == _State.Range, theme);
                }

                // A bucket from the old grid has no meaning in the new one.
                SetDrill(null, 0);
                _ = ReloadAsync(CancellationToken.None);
            };
            return button;
        }

        private void BuildMetricTabs(AppTheme theme)
        {
            AddMetricTab(Localizer.T("usage.metric.calls"), ChartMetric.Calls, theme, Localizer.T("usage.metric.calls.tip"));
            AddMetricTab(Localizer.T("usage.metric.tokens"), ChartMetric.Tokens, theme, Localizer.T("usage.metric.tokens.tip"));
            AddMetricTab(UsageText.SplitLabel(_State.SplitMetric, _State.Dimension), ChartMetric.TokensBy, theme, Localizer.T("usage.metric.tokensBy.tip"));
            AddMetricTab(Localizer.T("usage.metric.cost"), ChartMetric.Cost, theme, Localizer.T("usage.metric.cost.tip"));
            AddMetricTab(Localizer.T("usage.metric.latency"), ChartMetric.Latency, theme, Localizer.T("usage.metric.latency.tip"));
            AddMetricTab(Localizer.T("usage.metric.ttft"), ChartMetric.Ttft, theme, Localizer.T("usage.metric.ttft.tip"));
            AddMetricTab(Localizer.T("usage.metric.streaming"), ChartMetric.Streaming, theme, Localizer.T("usage.metric.streaming.tip"));
            AddMetricTab(Localizer.T("usage.metric.throughput"), ChartMetric.Throughput, theme, Localizer.T("usage.metric.throughput.tip"));
            AddMetricTab(UsageText.ByLabel("usage.metric.usageBy", _State.Dimension), ChartMetric.UsageBy, theme, Localizer.T("usage.metric.usageBy.tip"));
            AddMetricTab(Localizer.T("usage.metric.heatmap"), ChartMetric.Heatmap, theme, Localizer.T("usage.metric.heatmap.tip"));

            // One dimension picker shared by "Tokens by" and "Usage by".
            foreach (string dimension in UsageChartShaping.Dimensions)
            {
                _DimensionPicker.Items.Add(new ComboBoxItem { Content = Localizer.T(UsageChartShaping.DimensionLabelKey(dimension)), Tag = dimension });
            }

            _DimensionPicker.SelectedIndex = 0;
            _DimensionPicker.Tip(Localizer.T("usage.dim.tip"));
            _DimensionPicker.SelectionChanged += (sender, args) =>
            {
                if (_DimensionPicker.SelectedItem is ComboBoxItem item && item.Tag is string dimension && dimension != _State.Dimension)
                {
                    _State.Dimension = dimension;
                    _MetricButtons[ChartMetric.TokensBy].Content = UsageText.SplitLabel(_State.SplitMetric, _State.Dimension);
                    _MetricButtons[ChartMetric.UsageBy].Content = UsageText.ByLabel("usage.metric.usageBy", _State.Dimension);
                    _ = ReloadAsync(CancellationToken.None);
                }
            };

            // One metric picker shared by "<Metric> by" and "Usage by" (which ranks by it). The split series and
            // breakdown rows already carry tokens, calls, and cost, so a change only redraws.
            foreach (string metric in UsageChartShaping.SplitMetrics)
            {
                _SplitMetricPicker.Items.Add(new ComboBoxItem { Content = Localizer.T(UsageChartShaping.SplitMetricLabelKey(metric)), Tag = metric });
            }

            _SplitMetricPicker.SelectedIndex = 0;
            _SplitMetricPicker.Tip(Localizer.T("usage.splitMetric.tip"));
            _SplitMetricPicker.SelectionChanged += (sender, args) =>
            {
                if (_SplitMetricPicker.SelectedItem is ComboBoxItem item && item.Tag is string metric && metric != _State.SplitMetric)
                {
                    _State.SplitMetric = metric;
                    _MetricButtons[ChartMetric.TokensBy].Content = UsageText.SplitLabel(_State.SplitMetric, _State.Dimension);
                    RenderChart(AppTheme.Current);
                }
            };

            StackPanel picker = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(12, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            picker.Children.Add(new TextBlock { Text = Localizer.T("usage.splitMetric.label"), Foreground = theme.Muted, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            picker.Children.Add(_SplitMetricPicker);
            picker.Children.Add(new TextBlock { Text = Localizer.T("usage.dim.label"), Foreground = theme.Muted, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            picker.Children.Add(_DimensionPicker);
            _MetricTabs.Children.Add(picker);
        }

        private void AddMetricTab(string label, ChartMetric metric, AppTheme theme, string tip)
        {
            Button button = new Button { Content = label, BorderBrush = theme.Border, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
            button.Tip(tip);
            _MetricButtons[metric] = button;
            UsageChartToolbar.ApplyTabStyle(button, metric == _State.Metric, theme);
            button.Click += (sender, args) =>
            {
                _State.Metric = metric;
                foreach (KeyValuePair<ChartMetric, Button> entry in _MetricButtons)
                {
                    UsageChartToolbar.ApplyTabStyle(entry.Value, entry.Key == _State.Metric, theme);
                }

                RenderChart(theme);
            };
            _MetricTabs.Children.Add(button);
        }

        private void RenderChart(AppTheme theme)
        {
            _ChartHost.Height = _Charts.HostHeight();
            _Toolbar.Update(theme);
            _ChartHost.Child = _Charts.Build(theme);
        }

        private void ScheduleReload()
        {
            _FilterTimer.Stop();
            _FilterTimer.Start();
        }

        private bool IsFiltered()
        {
            return (_EndpointFilter.Text ?? string.Empty).Trim().Length > 0 || (_ConversationFilter.Text ?? string.Empty).Trim().Length > 0;
        }

        private async Task ReloadAsync(CancellationToken cancellationToken)
        {
            AppTheme theme = AppTheme.Current;
            int version = ++_LoadVersion;

            if (!_Analytics.IsEnabled)
            {
                _Status.Text = Localizer.T("usage.disabled");
                _Kpis.Clear();
                _ChartHost.Child = null;
                _Toolbar.Update(theme);
                _Events.Clear();
                _State.Data = null;
                return;
            }

            try
            {
                // The text filters are resolved into exact endpoint names and session ids, so every chart and KPI
                // comes from the shared query service (see UsageScope and UsageAnalyticsService).
                List<string> endpoints = await _Analytics.GetEndpointsAsync(cancellationToken);
                if (version != _LoadVersion)
                {
                    return;
                }

                _KnownEndpoints = endpoints;
                UsageScope scope = new UsageScope(
                    UsageScope.MatchEndpoints(_EndpointFilter.Text, _KnownEndpoints),
                    UsageScope.MatchSessions(_ConversationFilter.Text, _Conversations));

                UsageDashboardData data = await _Analytics.LoadDashboardAsync(_State.Range, scope, _State.Dimension, cancellationToken);
                if (version != _LoadVersion)
                {
                    return;
                }

                _State.Data = data;
                _Scope = scope;
                _Kpis.Render(data.Summary.Metrics, theme);
                RenderChart(theme);
                await ReloadEventsAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                if (version == _LoadVersion)
                {
                    _Status.Text = Localizer.T("usage.loadError") + ex.Message;
                }
            }
        }

        private async Task ReloadEventsAsync(CancellationToken cancellationToken)
        {
            if (_State.Data == null)
            {
                return;
            }

            int version = ++_EventsVersion;
            AppTheme theme = AppTheme.Current;
            long from;
            long to;
            if (_State.DrillStart.HasValue)
            {
                from = UsageChartShaping.DrillWindow(_State.DrillStart.Value, _State.DrillWidth).FromUnixMs;
                to = UsageChartShaping.DrillWindow(_State.DrillStart.Value, _State.DrillWidth).ToUnixMs;
            }
            else
            {
                from = _State.Data.Window.FromUnixMs;
                to = _State.Data.Window.ToUnixMs - 1;
            }

            try
            {
                UsageEventPage page = await _Analytics.GetEventsInWindowAsync(from, to, _Scope, TablePageSize, cancellationToken);
                if (version != _EventsVersion)
                {
                    return;
                }

                _EventsTotal = page.TotalCount;
                _Events.Show(page.Items, theme);
                UpdateStatus();
            }
            catch (Exception ex)
            {
                if (version == _EventsVersion)
                {
                    _Status.Text = Localizer.T("usage.loadError") + ex.Message;
                }
            }
        }

        private void UpdateStatus()
        {
            string shown = _Events.Count.ToString("#,##0", CultureInfo.CurrentCulture);
            string total = _EventsTotal.ToString("#,##0", CultureInfo.CurrentCulture);
            string text;
            if (_State.DrillStart.HasValue)
            {
                text = UsageText.Format("usage.status.bucket", shown, total, UsageChartShaping.FormatBucketWindow(_State.DrillStart.Value, _State.DrillWidth));
            }
            else if (_State.Range == UsageRange.All)
            {
                text = UsageText.Format("usage.status.rangeAll", shown, total);
            }
            else
            {
                text = UsageText.Format("usage.status.range", shown, total, Localizer.T(UsageChartShaping.RangeLabelKey(_State.Range)));
            }

            if (IsFiltered())
            {
                text += " " + Localizer.T("usage.status.filteredNote");
            }

            if (_Scope.Endpoints != null && _Scope.Endpoints.Count > 1)
            {
                text += " " + Localizer.T("usage.status.approx");
            }

            _Status.Text = text;
        }

        private void SelectBucket(long bucketStartUnixMs, long? widthMs)
        {
            long width = widthMs ?? _State.BucketWidth;
            if (_State.DrillStart == bucketStartUnixMs)
            {
                ClearDrill();
                return;
            }

            SetDrill(bucketStartUnixMs, width);
            RenderChart(AppTheme.Current);
            _ = ReloadEventsAsync(CancellationToken.None);
        }

        private void ClearDrill()
        {
            if (!_State.DrillStart.HasValue)
            {
                return;
            }

            SetDrill(null, 0);
            RenderChart(AppTheme.Current);
            _ = ReloadEventsAsync(CancellationToken.None);
        }

        private void SetDrill(long? start, long width)
        {
            _State.DrillStart = start;
            _State.DrillWidth = width;
            _DrillChip.IsVisible = start.HasValue;
            _DrillText.Text = start.HasValue ? UsageText.Format("usage.drill.chip", UsageChartShaping.FormatBucketWindow(start.Value, width)) : string.Empty;
        }

        private static void AddRow(Grid grid, int row, Control child)
        {
            Grid.SetRow(child, row);
            grid.Children.Add(child);
        }
    }
}
