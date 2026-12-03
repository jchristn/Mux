namespace Mux.Server.Models
{
    /// <summary>
    /// A configured endpoint, projected for the API (never carries secrets).
    /// </summary>
    public class EndpointSummary
    {
        /// <summary>Endpoint name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Adapter type (kebab-case).</summary>
        public string AdapterType { get; set; } = string.Empty;

        /// <summary>Base URL, if set.</summary>
        public string? BaseUrl { get; set; } = null;

        /// <summary>Model identifier.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Whether this endpoint is the configured default.</summary>
        public bool IsDefault { get; set; } = false;
    }
}
