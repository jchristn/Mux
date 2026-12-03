namespace Mux.Server.Models
{
    using System;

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
        /// The API contract version clients negotiate against. Bumped when a breaking change lands in the
        /// REST/SSE surface so a client (for example the VS Code extension) can refuse an incompatible server
        /// instead of failing mid-run. Independent of the product version.
        /// </summary>
        public string ContractVersion { get; set; } = "1.0";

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
