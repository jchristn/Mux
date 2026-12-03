namespace Mux.Core.Endpoints
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The <c>endpoints.json</c> document: <c>{ "endpoints": [ ... ] }</c>.
    /// </summary>
    internal sealed class EndpointsFile
    {
        /// <summary>
        /// The endpoint configurations; null when the file has none.
        /// </summary>
        [JsonPropertyName("endpoints")]
        public List<EndpointConfig>? Endpoints { get; set; }
    }
}
