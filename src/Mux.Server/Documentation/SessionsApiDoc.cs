namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Sessions</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class SessionsApiDoc
    {
        /// <summary>Metadata for <c>POST /v3.0/api/sessions/{id}/compact</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SessionCompact = m => Sec(Init(m, ApiDocTags.Sessions,
            "Compact a saved conversation",
            "Summarizes the older turns of a saved conversation with the model (the `/compact` command) and saves the shorter history. The body is optional; `Endpoint` picks the model, else the session's endpoint, else the default. Returns 409 while a run for the session is in progress.",
            operationId: "compactSession"))
            .WithRequestBody(Body("SessionCompactRequest", "Optional: the endpoint that writes the summary."))
            .WithResponse(200, Ok("SessionCompactResult"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, RespJson("A run for the session is in progress.", Ref("ErrorResponse")))
            .WithResponse(502, RespJson("The model failed to write the summary.", Ref("ErrorResponse")));

        /// <summary>Metadata for <c>GET /v3.0/api/sessions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Sec(Init(m, ApiDocTags.Sessions,
            "List sessions",
            "Returns saved conversations as summaries, most-recently-updated first. Sessions are shared across the terminal UI, desktop app, web dashboard, and VS Code extension.",
            operationId: "listSessions"))
            .WithResponse(200, OkList("SessionSummary"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/workspaces</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> WorkspacesGet = m => Sec(Init(m, ApiDocTags.Sessions,
            "Suggest working directories",
            "Returns working-directory suggestions for a new conversation: the directories recent sessions ran in, most recently used first, then the user's home directory. Any existing directory may be passed as `WorkingDirectory` to `POST /v3.0/api/chat/stream`; these are only suggestions.",
            operationId: "listWorkspaces"))
            .WithResponse(200, OkList("WorkspaceDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/sessions/detail</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Detail = m => Sec(Init(m, ApiDocTags.Sessions,
            "Read a session transcript",
            "Returns the full transcript (oldest message first, tool-call structure preserved) of the session named by the `id` query parameter.",
            operationId: "getSession"))
            .WithParameter(Query("id", "The session id to read.", true))
            .WithResponse(200, Ok("SessionDetailDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/sessions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Sessions,
            "Create or update a session",
            "Upserts a saved conversation. When `Id` is empty a new session is created and its server-authored id is returned; otherwise the existing session is replaced. A blank `Title` is derived from the first user message.",
            operationId: "putSession"))
            .WithRequestBody(Body("SessionSaveRequest", "The conversation to persist."))
            .WithResponse(200, Ok("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/sessions/{id}/metadata</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Metadata = m => Sec(Init(m, ApiDocTags.Sessions,
            "Edit a session's labels and tags",
            "Incrementally edits the labels and tags of the session named by the `{id}` path segment: adds/removes labels and sets (upserts by key)/removes tags. Tag keys are normalized (lowercased and slugified); labels dedupe case-insensitively. Returns the updated session summary.",
            operationId: "patchSessionMetadata"))
            .WithRequestBody(Body("SessionMetadataPatch", "The label/tag edits to apply."))
            .WithResponse(200, Ok("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/sessions/export</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Export = m => Sec(Init(m, ApiDocTags.Sessions,
            "Export a session",
            "Renders the session named by `id` to a downloadable document. `format` is `md` (default) or `html`. Returns the rendered content and a suggested filename.",
            operationId: "exportSession"))
            .WithParameter(Query("id", "The session id to export.", true))
            .WithParameter(Query("format", "Export format: `md` (default) or `html`.", false, M.String()))
            .WithResponse(200, Ok("SessionExportDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/sessions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Sessions,
            "Delete a session",
            "Deletes the session named by the `id` query parameter.",
            operationId: "deleteSession"))
            .WithParameter(Query("id", "The session id to delete.", true))
            .WithResponse(200, OkList("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
