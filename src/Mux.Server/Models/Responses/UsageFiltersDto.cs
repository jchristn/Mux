namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// The available filter values for the usage dashboard: the distinct endpoints and models seen in the
    /// telemetry store, plus whether telemetry is enabled at all. When telemetry is disabled the dashboard
    /// renders an empty state explaining that recording is off.
    /// </summary>
    public class UsageFiltersDto
    {
        /// <summary>Whether usage telemetry is enabled and queryable on this server.</summary>
        public bool Enabled { get; set; }

        /// <summary>The distinct endpoint names seen in the store.</summary>
        public List<string> Endpoints { get; set; } = new List<string>();

        /// <summary>The distinct models seen in the store.</summary>
        public List<string> Models { get; set; } = new List<string>();

        /// <summary>The distinct session labels available to filter by.</summary>
        public List<string> Labels { get; set; } = new List<string>();

        /// <summary>The distinct session tags available to filter by.</summary>
        public List<UsageTagDto> Tags { get; set; } = new List<UsageTagDto>();
    }
}
