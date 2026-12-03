namespace Mux.Cli.Commands
{
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Globalization;
    using Mux.Core.Settings;

    /// <summary>
    /// Machine-readable payload enumerating the models advertised by each endpoint's backend.
    /// </summary>
    public class EndpointModelsResult
    {
        /// <summary>
        /// Whether every enumerated endpoint was queried successfully.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// The effective config directory used for the enumeration.
        /// </summary>
        public string ConfigDirectory { get; set; } = string.Empty;

        /// <summary>
        /// The per-endpoint model listings.
        /// </summary>
        public List<EndpointModelListing> Endpoints { get; set; } = new List<EndpointModelListing>();
    }
}
