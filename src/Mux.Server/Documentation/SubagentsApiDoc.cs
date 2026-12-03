namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Subagents</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class SubagentsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/subagents</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Subagents,
            "List subagents",
            "Returns all subagent definitions.",
            operationId: "listSubagents"))
            .WithResponse(200, OkList("SubagentDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/subagents</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Subagents,
            "Replace subagents",
            "Replaces the subagent set with the supplied list. `EndpointName` null inherits the active endpoint; `AllowedTools` limits the child to matching tool-name globs; `MaxIterations` null inherits the global cap; `Isolation` `worktree` runs the subagent in its own git worktree.",
            operationId: "putSubagents"))
            .WithRequestBody(BodyList("SubagentDto", "The complete desired subagent set."))
            .WithResponse(200, OkList("SubagentDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
