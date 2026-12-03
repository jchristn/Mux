namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Overview</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class OverviewApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/overview</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Overview,
            "Home overview aggregate",
            "Returns counts (endpoints, sessions, skills, hooks, …), the default endpoint, environment facts, recent sessions, and derived notices: everything a home screen needs in one call. Computed from config files, health, and the session store; no telemetry.",
            operationId: "getOverview"))
            .WithResponse(200, Ok("OverviewDto"))
            .WithResponse(401, Unauthorized());
    }
}
