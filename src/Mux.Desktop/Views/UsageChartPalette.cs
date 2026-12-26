namespace Mux.Desktop.Views
{
    using Avalonia.Input;
    using Avalonia.Media;

    /// <summary>
    /// The colors and the cursor the usage charts share.
    /// </summary>
    internal static class UsageChartPalette
    {
        /// <summary>Uncached input tokens.</summary>
        internal static readonly IBrush PromptColor = new SolidColorBrush(Color.Parse("#4c8bf5"));

        /// <summary>Cached input tokens.</summary>
        internal static readonly IBrush CachedColor = new SolidColorBrush(Color.Parse("#3fb950"));

        /// <summary>Output tokens.</summary>
        internal static readonly IBrush OutputColor = new SolidColorBrush(Color.Parse("#d29922"));

        /// <summary>The p99 tick of a distribution.</summary>
        internal static readonly IBrush P99Color = new SolidColorBrush(Color.Parse("#dc2626"));

        /// <summary>The cursor over anything clickable in a chart.</summary>
        internal static readonly Cursor HandCursor = new Cursor(StandardCursorType.Hand);

        private static readonly IBrush OtherColor = new SolidColorBrush(Color.Parse("#8b949e"));

        // Stable "Tokens by" series colors, by rank; "Other" is always OtherColor.
        private static readonly IBrush[] SeriesPalette =
        {
            new SolidColorBrush(Color.Parse("#4c8bf5")),
            new SolidColorBrush(Color.Parse("#3fb950")),
            new SolidColorBrush(Color.Parse("#d29922")),
            new SolidColorBrush(Color.Parse("#a371f7")),
            new SolidColorBrush(Color.Parse("#0891b2")),
            new SolidColorBrush(Color.Parse("#db61a2"))
        };

        /// <summary>The stable color of a split series.</summary>
        /// <param name="colorIndex">The palette index; negative for "Other".</param>
        /// <returns>The brush.</returns>
        internal static IBrush SeriesColor(int colorIndex)
        {
            return colorIndex < 0 ? OtherColor : SeriesPalette[colorIndex % SeriesPalette.Length];
        }

        /// <summary>The box color of a distribution chart, or the theme accent for any other chart.</summary>
        /// <param name="metric">The chart.</param>
        /// <param name="theme">The active theme.</param>
        /// <returns>The brush.</returns>
        internal static IBrush BoxColor(ChartMetric metric, AppTheme theme)
        {
            switch (metric)
            {
                case ChartMetric.Ttft:
                    return new SolidColorBrush(Color.Parse("#7c3aed"));
                case ChartMetric.Streaming:
                    return new SolidColorBrush(Color.Parse("#0891b2"));
                case ChartMetric.Throughput:
                    return new SolidColorBrush(Color.Parse("#16a34a"));
                case ChartMetric.Latency:
                    return new SolidColorBrush(Color.Parse("#2563eb"));
                default:
                    return theme.Accent;
            }
        }
    }
}
