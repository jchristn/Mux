namespace Test.Shared.Support
{
    using Mux.Core.Telemetry;

    /// <summary>
    /// What the axes of the heatmap must say for one range.
    /// </summary>
    internal sealed class UsageHeatmapAxisCase
    {
        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="range">The range.</param>
        /// <param name="spots">The spot count text.</param>
        /// <param name="interval">The spot width text.</param>
        /// <param name="caption">The axis caption.</param>
        /// <param name="firstRow">The first row label.</param>
        /// <param name="lastRow">The last row label.</param>
        internal UsageHeatmapAxisCase(UsageRange range, string spots, string interval, string caption, string firstRow, string lastRow)
        {
            Range = range;
            Spots = spots;
            Interval = interval;
            Caption = caption;
            FirstRow = firstRow;
            LastRow = lastRow;
        }

        /// <summary>The range.</summary>
        internal UsageRange Range { get; }

        /// <summary>The spot count text.</summary>
        internal string Spots { get; }

        /// <summary>The spot width text.</summary>
        internal string Interval { get; }

        /// <summary>The axis caption.</summary>
        internal string Caption { get; }

        /// <summary>The first row label.</summary>
        internal string FirstRow { get; }

        /// <summary>The last row label.</summary>
        internal string LastRow { get; }
    }
}
