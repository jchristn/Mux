namespace Mux.Desktop.Views
{
    using System;
    using Avalonia.Media;

    /// <summary>
    /// One entry of a chart legend: a label and its color.
    /// </summary>
    internal sealed class UsageLegendKey
    {
        /// <summary>Instantiate an entry.</summary>
        /// <param name="label">The localized label. Required.</param>
        /// <param name="color">The color. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageLegendKey(string label, IBrush color)
        {
            Label = label ?? throw new ArgumentNullException(nameof(label));
            Color = color ?? throw new ArgumentNullException(nameof(color));
        }

        /// <summary>The localized label.</summary>
        internal string Label { get; }

        /// <summary>The color.</summary>
        internal IBrush Color { get; }
    }
}
