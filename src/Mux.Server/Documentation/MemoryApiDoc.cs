namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Memory</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class MemoryApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/memory</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Memory,
            "List or search memories",
            "Returns the memories visible from `workingDirectory`: its project's memories, then the global ones, newest first within each. `query` keeps only memories whose name, description, or content contains every word; `name` returns just that memory (404 when there is none).",
            operationId: "listMemories"))
            .WithParameter(Query("workingDirectory", "Selects the project scope. Defaults to the server's current directory.", false, M.String()))
            .WithParameter(Query("query", "Words that must all appear (case-insensitive).", false, M.String()))
            .WithParameter(Query("name", "Return only this memory.", false, M.String()))
            .WithResponse(200, Ok("MemoryListDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/memory</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Post = m => Sec(Init(m, ApiDocTags.Memory,
            "Save a memory",
            "Creates a memory (201) or updates the one whose name slugs the same (200). `Scope` is `project` (default) or `global`; `WorkingDirectory` selects the project.",
            operationId: "saveMemory"))
            .WithRequestBody(Body("MemorySaveRequestDto", "The memory to save."))
            .WithResponse(200, Ok("MemoryDto"))
            .WithResponse(201, Ok("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/memory</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Memory,
            "Delete a memory",
            "Deletes a memory by `name`. Without `scope`, the project scope is tried before the global one. Returns the deleted memory.",
            operationId: "deleteMemory"))
            .WithParameter(Query("name", "The memory's name.", true))
            .WithParameter(Query("scope", "`project` or `global`.", false, M.String()))
            .WithParameter(Query("workingDirectory", "Selects the project scope.", false, M.String()))
            .WithResponse(200, Ok("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
