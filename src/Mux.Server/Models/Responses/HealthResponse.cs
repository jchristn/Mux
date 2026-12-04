namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Health/status response for <c>GET /v3.0/api/health</c>.
    /// </summary>
    public class HealthResponse
    {
        /// <summary>Fixed status literal.</summary>
        public string Status { get; set; } = "healthy";

        /// <summary>Product name.</summary>
        public string Product { get; set; } = "mux";

        /// <summary>Product version.</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>
        /// The API version clients negotiate against: the major version of the <c>/v3.0</c> paths (D25). A client
        /// refuses a server whose value it does not support instead of failing mid-run.
        /// </summary>
        public int ApiVersion { get; set; } = Http.ServerFeatures.ApiVersion;

        /// <summary>
        /// Optional capabilities this server offers, from <see cref="Http.ServerFeatures"/>. Clients check for a feature
        /// instead of comparing versions. Never null.
        /// </summary>
        public List<string> Features { get; set; } = new List<string>(Http.ServerFeatures.All);

        /// <summary>Process id hosting the server.</summary>
        public int Pid { get; set; } = 0;

        /// <summary>UTC time the server started.</summary>
        public DateTime StartedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Server uptime, formatted d.hh:mm:ss.</summary>
        public string Uptime { get; set; } = string.Empty;

        /// <summary>UTC time this response was produced.</summary>
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    }
}
