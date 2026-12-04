namespace Mux.Server.Http
{
    using System.Collections.Generic;

    /// <summary>
    /// The API version and the optional features <c>GET /v3.0/api/health</c> advertises. Clients use the features for
    /// capability checks instead of version comparisons. A feature name never changes meaning once published.
    /// </summary>
    public static class ServerFeatures
    {
        #region Public-Members

        /// <summary>
        /// The API version: the major version of the <c>/v3.0</c> paths (D25).
        /// </summary>
        public const int ApiVersion = 3;

        /// <summary>
        /// Browser WebSockets authenticate with single-use tickets from <c>POST /v3.0/api/ws-tickets</c>.
        /// </summary>
        public const string WebSocketTickets = "ws-tickets";

        /// <summary>
        /// Every configuration type has per-record routes with ids; there is no whole-list <c>PUT</c>.
        /// </summary>
        public const string ConfigRecords = "config-records";

        /// <summary>
        /// <c>PATCH</c> and <c>DELETE</c> on an endpoint honor <c>If-Match</c> and answer a stale revision with
        /// <c>412</c>.
        /// </summary>
        public const string EndpointRevisions = "endpoint-revisions";

        /// <summary>
        /// <c>GET /v3.0/api/endpoints/export</c> (secrets masked) and <c>POST /v3.0/api/endpoints/export/unmasked</c>.
        /// </summary>
        public const string EndpointExport = "endpoint-export";

        /// <summary>
        /// The features every 3.0 server offers.
        /// </summary>
        public static readonly IReadOnlyList<string> All = new List<string> { WebSocketTickets, ConfigRecords, EndpointRevisions, EndpointExport };

        #endregion
    }
}
