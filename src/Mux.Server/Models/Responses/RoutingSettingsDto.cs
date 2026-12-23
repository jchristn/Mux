namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// Routing profiles and spend caps (<c>GET</c> and <c>PUT /v3.0/api/settings/routing</c>).
    /// </summary>
    public sealed class RoutingSettingsDto
    {
        /// <summary>The active profile's name, or null when routing is off.</summary>
        public string? ActiveProfile { get; set; }

        /// <summary>The profiles from routing.json, in order.</summary>
        public List<RoutingProfile> Profiles { get; set; } = new List<RoutingProfile>();

        /// <summary>The configured endpoint names a rule can route to (read only).</summary>
        public List<string> Endpoints { get; set; } = new List<string>();

        /// <summary>The call kinds a rule's <c>callKind</c> can name (read only).</summary>
        public List<string> CallKinds { get; set; } = new List<string>();

        /// <summary>The spend caps from settings.json (read only here; change them through the settings routes).</summary>
        public LimitsSettings Limits { get; set; } = new LimitsSettings();

        /// <summary>Today's recorded spend in US dollars from usage telemetry (read only).</summary>
        public double SpendTodayUsd { get; set; }

        /// <summary>Rules after a catch-all, rules naming unconfigured endpoints, profiles without a catch-all.</summary>
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
