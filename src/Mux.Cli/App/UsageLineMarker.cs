namespace Mux.Cli.App
{
    /// <summary>
    /// A point marker of the lines mode: the cell it is drawn in and the series it belongs to. Immutable.
    /// </summary>
    internal sealed class UsageLineMarker
    {
        #region Internal-Members

        /// <summary>The surface column.</summary>
        internal int X { get; }

        /// <summary>The surface row.</summary>
        internal int Row { get; }

        /// <summary>The zero-based series index.</summary>
        internal int Series { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageLineMarker"/> class.
        /// </summary>
        /// <param name="x">The surface column.</param>
        /// <param name="row">The surface row.</param>
        /// <param name="series">The zero-based series index.</param>
        internal UsageLineMarker(int x, int row, int series)
        {
            X = x;
            Row = row;
            Series = series;
        }

        #endregion
    }
}
