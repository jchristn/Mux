namespace Mux.Desktop.Views
{
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;

    /// <summary>
    /// The KPI tiles above the usage charts.
    /// </summary>
    internal sealed class UsageKpiStrip
    {
        /// <summary>The panel the tiles are in.</summary>
        internal WrapPanel Panel { get; } = new WrapPanel { Orientation = Orientation.Horizontal };

        /// <summary>Replaces the tiles.</summary>
        /// <param name="metrics">The totals over the window.</param>
        /// <param name="theme">The active theme.</param>
        internal void Render(UsageMetrics metrics, AppTheme theme)
        {
            Panel.Children.Clear();
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.totalTokens"), metrics.TotalTokens.ToString("#,##0"), Localizer.T("usage.kpi.totalTokens.tip"), theme));
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.cost"), "$" + metrics.CostUsd.ToString("0.0000"), Localizer.T("usage.kpi.cost.tip"), theme));
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.calls"), metrics.Calls.ToString("#,##0"), Localizer.T("usage.kpi.calls.tip"), theme));
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.errorRate"), (metrics.ErrorRate * 100).ToString("0.#") + "%", Localizer.T("usage.kpi.errorRate.tip"), theme));
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.avgTtft"), metrics.AvgTtftMs.ToString("#,##0") + " ms", Localizer.T("usage.kpi.avgTtft.tip"), theme));
            Panel.Children.Add(Kpi(Localizer.T("usage.kpi.avgLatency"), metrics.AvgTotalMs.ToString("#,##0") + " ms", Localizer.T("usage.kpi.avgLatency.tip"), theme));
        }

        /// <summary>Removes the tiles.</summary>
        internal void Clear()
        {
            Panel.Children.Clear();
        }

        private static Control Kpi(string label, string value, string tip, AppTheme theme)
        {
            StackPanel content = new StackPanel { Spacing = 2 };
            content.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), Foreground = theme.Muted, FontSize = 10, FontWeight = FontWeight.SemiBold });
            content.Children.Add(new TextBlock { Text = value, Foreground = theme.Text, FontSize = 18, FontWeight = FontWeight.SemiBold });

            return new Border
            {
                Background = theme.SurfaceAlt,
                BorderBrush = theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 10, 10),
                MinWidth = 130,
                Child = content
            }.Tip(tip);
        }
    }
}
