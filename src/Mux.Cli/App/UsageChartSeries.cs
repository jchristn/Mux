namespace Mux.Cli.App
{
    using System;
    using TUIKit;

    /// <summary>
    /// A named, colored series of a usage chart, as its legend shows it. Immutable.
    /// </summary>
    internal sealed class UsageChartSeries
    {
        #region Internal-Members

        /// <summary>The legend name.</summary>
        internal string Name { get; }

        /// <summary>The color.</summary>
        internal Color Color { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageChartSeries"/> class.
        /// </summary>
        /// <param name="name">The legend name.</param>
        /// <param name="color">The color.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> is null.</exception>
        internal UsageChartSeries(string name, Color color)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Color = color;
        }

        #endregion
    }
}
