namespace Mux.Desktop.Views
{
    using System;
    using System.Threading;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// Bars/Lines on the left (stacked over-time charts only); Export CSV and Save PNG on the right with the last
    /// export's result beside them.
    /// </summary>
    internal sealed class UsageChartToolbar
    {
        private readonly StackPanel _StyleToggle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _BarsButton = new Button { Padding = new Thickness(10, 3, 10, 3) };
        private readonly Button _LinesButton = new Button { Padding = new Thickness(10, 3, 10, 3) };
        private readonly Button _ExportCsvButton = new Button { Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0) };
        private readonly Button _SavePngButton = new Button { Padding = new Thickness(10, 3, 10, 3) };
        private readonly UsageChartState _State;
        private readonly IUsageAnalyticsService _Analytics;
        private readonly UsageChartExporter _Exporter;
        private readonly Action _Redraw;

        /// <summary>Instantiate the toolbar.</summary>
        /// <param name="state">The window state. Required.</param>
        /// <param name="analytics">The usage analytics service. Required.</param>
        /// <param name="exporter">Saves the chart. Required.</param>
        /// <param name="redraw">Redraws the chart after a style change. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageChartToolbar(UsageChartState state, IUsageAnalyticsService analytics, UsageChartExporter exporter, Action redraw)
        {
            _State = state ?? throw new ArgumentNullException(nameof(state));
            _Analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _Exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
            _Redraw = redraw ?? throw new ArgumentNullException(nameof(redraw));
        }

        /// <summary>Builds the toolbar.</summary>
        /// <param name="theme">The active theme.</param>
        /// <returns>The control.</returns>
        internal Control Build(AppTheme theme)
        {
            _BarsButton.Content = Localizer.T("usage.chart.bars");
            _BarsButton.Tip(Localizer.T("usage.chart.bars.tip"));
            _BarsButton.BorderBrush = theme.Border;
            _BarsButton.CornerRadius = new CornerRadius(6, 0, 0, 6);
            _BarsButton.Click += (sender, args) => SetLines(false);
            _LinesButton.Content = Localizer.T("usage.chart.lines");
            _LinesButton.Tip(Localizer.T("usage.chart.lines.tip"));
            _LinesButton.BorderBrush = theme.Border;
            _LinesButton.CornerRadius = new CornerRadius(0, 6, 6, 0);
            _LinesButton.Click += (sender, args) => SetLines(true);
            _StyleToggle.Children.Add(_BarsButton);
            _StyleToggle.Children.Add(_LinesButton);

            _ExportCsvButton.Content = Localizer.T("usage.export.csv");
            _ExportCsvButton.Tip(Localizer.T("usage.export.csv.tip"));
            _ExportCsvButton.Click += (sender, args) => _ = _Exporter.ExportCsvAsync(CancellationToken.None);
            _SavePngButton.Content = Localizer.T("usage.export.png");
            _SavePngButton.Tip(Localizer.T("usage.export.png.tip"));
            _SavePngButton.Click += (sender, args) => _ = _Exporter.SavePngAsync(CancellationToken.None);
            _Exporter.Status.Foreground = theme.Muted;

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actions.Children.Add(_Exporter.Status);
            actions.Children.Add(new Border { Width = 10 });
            actions.Children.Add(_ExportCsvButton);
            actions.Children.Add(_SavePngButton);

            DockPanel bar = new DockPanel { LastChildFill = false };
            DockPanel.SetDock(_StyleToggle, Dock.Left);
            bar.Children.Add(_StyleToggle);
            DockPanel.SetDock(actions, Dock.Right);
            bar.Children.Add(actions);
            Update(theme);
            return bar;
        }

        /// <summary>Shows the bars/lines toggle on the stacked charts and enables export only when the chart has data.</summary>
        /// <param name="theme">The active theme.</param>
        internal void Update(AppTheme theme)
        {
            string kind = UsageMetricSelector.ChartKind(_State.Metric);
            _StyleToggle.IsVisible = UsageChartExport.IsStacked(kind);
            ApplyTabStyle(_BarsButton, !_State.Lines, theme);
            ApplyTabStyle(_LinesButton, _State.Lines, theme);
            bool exportable = _Analytics.IsEnabled && UsageChartExport.HasData(_State.Data, kind);
            _ExportCsvButton.IsEnabled = exportable;
            _SavePngButton.IsEnabled = exportable;
        }

        /// <summary>Fills a toggle or tab button when it is the active one.</summary>
        /// <param name="button">The button.</param>
        /// <param name="active">Whether it is active.</param>
        /// <param name="theme">The active theme.</param>
        internal static void ApplyTabStyle(Button button, bool active, AppTheme theme)
        {
            button.Background = active ? theme.AccentButton : Brushes.Transparent;
            button.Foreground = active ? theme.AccentText : theme.Text;
        }

        private void SetLines(bool lines)
        {
            if (_State.Lines == lines)
            {
                return;
            }

            _State.Lines = lines;
            _Redraw();
        }
    }
}
