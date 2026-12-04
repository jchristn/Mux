namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Body of <c>POST /v3.0/api/endpoints/import</c>: add one endpoint per model, each a copy of the source endpoint
    /// (with its stored credentials) and its own model.
    /// </summary>
    public sealed class EndpointImportRequest
    {
        /// <summary>The source endpoint's id (a name is accepted too).</summary>
        public string? Source { get; set; }

        /// <summary>The models to add; at least one.</summary>
        public List<string>? Models { get; set; }
    }
}
