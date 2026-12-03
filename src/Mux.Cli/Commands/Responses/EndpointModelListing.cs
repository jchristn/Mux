namespace Mux.Cli.Commands
{
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Globalization;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// The models advertised by a single endpoint's backend, or the failure encountered while querying it.
    /// </summary>
    public class EndpointModelListing
    {
        /// <summary>
        /// Endpoint name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Adapter type.
        /// </summary>
        public string AdapterType { get; set; } = string.Empty;

        /// <summary>
        /// Base URL that was queried.
        /// </summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// The model currently configured for this endpoint.
        /// </summary>
        public string ConfiguredModel { get; set; } = string.Empty;

        /// <summary>
        /// Whether this is the default endpoint.
        /// </summary>
        public bool IsDefault { get; set; }

        /// <summary>
        /// Whether the backend was queried successfully.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// The discovered model ids, sorted case-insensitively.
        /// </summary>
        public List<string> Models { get; set; } = new List<string>();

        /// <summary>
        /// The number of discovered models.
        /// </summary>
        public int ModelCount { get; set; }

        /// <summary>
        /// Machine-readable error code when the query failed.
        /// </summary>
        public string ErrorCode { get; set; } = string.Empty;

        /// <summary>
        /// Human-readable error message when the query failed.
        /// </summary>
        public string ErrorMessage { get; set; } = string.Empty;
    }
}
