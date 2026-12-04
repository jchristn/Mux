namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Health</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class HealthApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/health</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Init(m, ApiDocTags.Health,
            "Health and readiness",
            "Returns liveness, product and API versions, features, process id, and uptime. Unauthenticated so a supervisor can probe readiness. Clients check `apiVersion` (3) and look for optional capabilities in `features`.",
            operationId: "getHealth")
            .WithResponse(200, Ok("HealthResponse"));
    }
}
