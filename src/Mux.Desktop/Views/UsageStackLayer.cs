namespace Mux.Desktop.Views
{
    using System;
    using Mux.Core.Telemetry;

    /// <summary>
    /// One layer of a split chart: its series and its palette index.
    /// </summary>
    internal sealed class UsageStackLayer
    {
        /// <summary>Instantiate a layer.</summary>
        /// <param name="series">The split series. Required.</param>
        /// <param name="colorIndex">The palette index; -1 for "Other".</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageStackLayer(UsageSeries series, int colorIndex)
        {
            Series = series ?? throw new ArgumentNullException(nameof(series));
            ColorIndex = colorIndex;
        }

        /// <summary>The split series.</summary>
        internal UsageSeries Series { get; }

        /// <summary>The palette index; -1 for "Other".</summary>
        internal int ColorIndex { get; }
    }
}
