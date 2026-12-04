namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Memory</c> tag. Each field is passed to a route
    /// registration in <see cref="Mux.Server.Routes.MemoryRoutes"/>.
    /// </summary>
    public static class MemoryApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/memories</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Paged(Sec(Init(m, ApiDocTags.Memory,
            "List memories",
            "Returns a page of the memories visible from `workingDirectory`: its project's memories, then the global ones. `scope` keeps one scope; `q` searches the id, name, description, and content.",
            operationId: "listMemories")), "id, updatedUtc, createdUtc, scope")
            .WithParameter(WorkingDirectory())
            .WithParameter(ScopeParam())
            .WithResponse(200, OkList("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/memories/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Settings = m => Sec(Init(m, ApiDocTags.Memory,
            "Read memory settings",
            "Returns whether memory is enabled and the project key the working directory maps to.",
            operationId: "getMemorySettings"))
            .WithParameter(WorkingDirectory())
            .WithResponse(200, Ok("MemorySettingsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/memories/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Memory,
            "Read a memory",
            "Returns one memory. Without `scope`, the project scope is tried before the global one.",
            operationId: "getMemory"))
            .WithParameter(PathParam("id", "The memory id (its slug)."))
            .WithParameter(WorkingDirectory())
            .WithParameter(ScopeParam())
            .WithResponse(200, Ok("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/memories</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Memory,
            "Create a memory",
            "Creates a memory. `scope` is `project` (default) or `global`; `workingDirectory` selects the project. A name whose slug is already used in the scope answers 409.",
            operationId: "createMemory"))
            .WithRequestBody(Body("MemorySaveRequestDto", "The memory to create."))
            .WithResponse(201, Created("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>PUT /v3.0/api/memories/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Memory,
            "Replace a memory",
            "Replaces the description and content of one memory; its name and scope stay.",
            operationId: "replaceMemory"))
            .WithParameter(PathParam("id", "The memory id."))
            .WithParameter(WorkingDirectory())
            .WithParameter(ScopeParam())
            .WithRequestBody(Body("MemoryUpdateRequest", "The new description and content."))
            .WithResponse(200, Ok("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/memories/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Memory,
            "Delete a memory",
            "Deletes one memory and returns it. Without `scope`, the project scope is tried before the global one.",
            operationId: "deleteMemory"))
            .WithParameter(PathParam("id", "The memory id."))
            .WithParameter(WorkingDirectory())
            .WithParameter(ScopeParam())
            .WithResponse(200, Ok("MemoryDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        private static OpenApiParameterMetadata WorkingDirectory()
        {
            return Query("workingDirectory", "Selects the project scope. Defaults to the server's current directory.", false, M.String());
        }

        private static OpenApiParameterMetadata ScopeParam()
        {
            return Query("scope", "`project` or `global`.", false, M.String());
        }
    }
}
