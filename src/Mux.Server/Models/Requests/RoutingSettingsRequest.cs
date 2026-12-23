namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// Body of <c>PUT /v3.0/api/settings/routing</c>: the whole routing.json.
    /// </summary>
    public sealed class RoutingSettingsRequest
    {
        /// <summary>The profile to make active, or null to turn routing off.</summary>
        public string? ActiveProfile { get; set; }

        /// <summary>The profiles, in order. Required: null answers 400; an empty list removes every profile.</summary>
        public List<RoutingProfile>? Profiles { get; set; }
    }
}
