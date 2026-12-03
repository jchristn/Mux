namespace Mux.Core.Endpoints
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The <c>endpoints.ids.json</c> document: the id of every endpoint by lowercase name, as of the last save by this
    /// version. When an older mux rewrites <c>endpoints.json</c> without ids, the next load gives each endpoint the id
    /// its name had, so its identity (and its sync record) survives the downgrade.
    /// </summary>
    internal sealed class EndpointIdIndexFile
    {
        /// <summary>
        /// Endpoint ids keyed by lowercase name.
        /// </summary>
        [JsonPropertyName("ids")]
        public Dictionary<string, string>? Ids { get; set; }
    }
}
