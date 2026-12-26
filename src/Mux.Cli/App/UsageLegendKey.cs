namespace Mux.Cli.App
{
    using System;
    using TUIKit;

    /// <summary>
    /// One entry of the box plot legend: a glyph in its chart style and what it means. Immutable.
    /// </summary>
    internal sealed class UsageLegendKey
    {
        #region Internal-Members

        /// <summary>The glyph, one column wide.</summary>
        internal string Glyph { get; }

        /// <summary>The style the chart draws the glyph in.</summary>
        internal CellStyle Style { get; }

        /// <summary>What the glyph means.</summary>
        internal string Label { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageLegendKey"/> class.
        /// </summary>
        /// <param name="glyph">The glyph, one column wide.</param>
        /// <param name="style">The style the chart draws the glyph in.</param>
        /// <param name="label">What the glyph means.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="glyph"/> is null.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="label"/> is null.</exception>
        internal UsageLegendKey(string glyph, CellStyle style, string label)
        {
            Glyph = glyph ?? throw new ArgumentNullException(nameof(glyph));
            Style = style;
            Label = label ?? throw new ArgumentNullException(nameof(label));
        }

        #endregion
    }
}
