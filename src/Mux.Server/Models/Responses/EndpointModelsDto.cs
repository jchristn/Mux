namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// The models an endpoint's backend advertises, from <c>GET /v3.0/api/endpoints/models</c>.
    /// </summary>
    public sealed class EndpointModelsDto
    {
        /// <summary>
        /// The endpoint name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The endpoint id, or null for an endpoint without one.</summary>
        public string? Id { get; set; }

        /// <summary>
        /// The endpoint's adapter (kebab-case).
        /// </summary>
        public string AdapterType { get; set; } = string.Empty;

        /// <summary>
        /// The model the endpoint is configured with.
        /// </summary>
        public string ConfiguredModel { get; set; } = string.Empty;

        /// <summary>
        /// True when the listing succeeded.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// The advertised model ids.
        /// </summary>
        public List<string> Models { get; set; } = new List<string>();

        /// <summary>
        /// A machine-readable failure code (for example <c>models_not_supported</c>), or null.
        /// </summary>
        public string? ErrorCode { get; set; }

        /// <summary>
        /// A human-readable failure message, or null.
        /// </summary>
        public string? ErrorMessage { get; set; }
    }
}
