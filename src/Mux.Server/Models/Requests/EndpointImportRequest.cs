namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Body of <c>POST /v3.0/api/endpoints/import</c>.
    /// </summary>
    public sealed class EndpointImportRequest
    {
        /// <summary>
        /// The endpoint whose settings the new endpoints copy.
        /// </summary>
        public string? Source { get; set; }

        /// <summary>
        /// The model ids to add, one endpoint each (already-configured models are skipped).
        /// </summary>
        public List<string>? Models { get; set; }
    }
}
