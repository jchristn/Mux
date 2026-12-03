namespace Mux.Core.Endpoints
{
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The <c>endpoints.json</c> document: <c>{ "endpoints": [ ... ] }</c>. Top-level properties this version does not
    /// know are kept through a save.
    /// </summary>
    internal sealed class EndpointsFile
    {
        /// <summary>
        /// The endpoint configurations; null when the file has none.
        /// </summary>
        [JsonPropertyName("endpoints")]
        public List<EndpointConfig>? Endpoints { get; set; }

        /// <summary>
        /// Top-level properties written by another version of mux.
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; set; }
    }
}
