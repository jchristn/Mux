namespace Test.Shared.Support
{
    using Mux.Core.Telemetry;

    /// <summary>
    /// A named heatmap layout to draw.
    /// </summary>
    internal sealed class UsageHeatmapLayoutCase
    {
        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="name">The name shown in failures.</param>
        /// <param name="layout">The layout.</param>
        internal UsageHeatmapLayoutCase(string name, UsageHeatmapLayout layout)
        {
            Name = name;
            Layout = layout;
        }

        /// <summary>The name shown in failures.</summary>
        internal string Name { get; }

        /// <summary>The layout.</summary>
        internal UsageHeatmapLayout Layout { get; }
    }
}
