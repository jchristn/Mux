namespace Mux.Cli.App
{
    using TUIKit;

    /// <summary>
    /// The colors shared by the usage chart pages.
    /// </summary>
    internal static class UsageChartColors
    {
        #region Internal-Members

        /// <summary>Series colors, by rank; more series than colors wrap around.</summary>
        internal static readonly Color[] Palette =
        {
            Color.FromRgb(110, 168, 230), Color.FromRgb(91, 192, 174),
            Color.FromRgb(224, 179, 102), Color.FromRgb(177, 151, 218),
            Color.FromRgb(223, 142, 153), Color.FromRgb(137, 190, 214),
            Color.FromRgb(180, 196, 128), Color.FromRgb(205, 165, 128)
        };

        /// <summary>The "Other" series.</summary>
        internal static readonly Color OtherColor = Color.FromRgb(128, 128, 128);

        /// <summary>Succeeded calls.</summary>
        internal static readonly Color SucceededColor = Color.FromPalette(2);

        /// <summary>Failed calls and error codes.</summary>
        internal static readonly Color FailedColor = Color.FromPalette(1);

        /// <summary>Uncached input tokens.</summary>
        internal static readonly Color UncachedColor = Palette[0];

        /// <summary>Cached input tokens.</summary>
        internal static readonly Color CachedColor = Palette[1];

        /// <summary>Output tokens.</summary>
        internal static readonly Color OutputColor = Palette[3];

        /// <summary>Cost.</summary>
        internal static readonly Color CostColor = Palette[2];

        /// <summary>The average mark of a box plot.</summary>
        internal static readonly Color AvgColor = Color.FromRgb(240, 240, 240);

        /// <summary>The 99th percentile tick of a box plot.</summary>
        internal static readonly Color P99Color = Color.FromRgb(223, 142, 153);

        /// <summary>The background of the bucket cursor's column.</summary>
        internal static readonly Color CursorTint = Color.FromRgb(60, 64, 72);

        #endregion
    }
}
