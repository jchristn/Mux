namespace Mux.Desktop.Views
{
    using System;
    using Avalonia.Media;

    /// <summary>
    /// One line of a lines-mode chart: a value per bucket and the line color.
    /// </summary>
    internal sealed class UsageLineSeries
    {
        /// <summary>Instantiate a line.</summary>
        /// <param name="values">One value per bucket. Required.</param>
        /// <param name="color">The line color. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageLineSeries(double[] values, IBrush color)
        {
            Values = values ?? throw new ArgumentNullException(nameof(values));
            Color = color ?? throw new ArgumentNullException(nameof(color));
        }

        /// <summary>One value per bucket.</summary>
        internal double[] Values { get; }

        /// <summary>The line color.</summary>
        internal IBrush Color { get; }
    }
}
