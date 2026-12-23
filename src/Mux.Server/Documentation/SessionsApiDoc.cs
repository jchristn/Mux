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
            "Summarizes the older turns of a saved conversation with the model (the `/compact` command) and saves the shorter history. The body is optional; `endpoint` picks the model, else the session's endpoint, else the default. Returns 409 while a run for the session is in progress.",
            operationId: "compactSession"))
            .WithParameter(PathParam("id", "The session id."))
            .WithRequestBody(OptionalBody("SessionCompactRequest", "Optional: the endpoint that writes the summary."))
            .WithResponse(200, Ok("SessionCompactResult"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, RespJson("A run for the session is in progress.", Ref("ErrorResponse")))
            .WithResponse(502, RespJson("The model failed to write the summary.", Ref("ErrorResponse")));

        /// <summary>Metadata for <c>POST /v3.0/api/sessions/{id}/retry</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SessionRetry = m => Sec(Init(m, ApiDocTags.Sessions,
            "Rewind the last turn to retry it",
            "Prepares `/retry` for a saved conversation: cuts the last turn (from the last typed user message on) off the saved transcript, restores the files that turn changed when the session's working directory is a git work tree and the newest checkpoint belongs to that turn, and returns the prompt to run again (the body's `prompt` when given, else the original) with the shorter conversation. Send the returned `prompt` through `POST /v3.0/api/chat/stream` with the session id to run it. Viewers of the session get `session_rewound`, then `transcript_changed`. Returns 409 while a run for the session is in progress or when there is no turn to retry.",
            operationId: "retrySession"))
            .WithParameter(PathParam("id", "The session id."))
            .WithRequestBody(OptionalBody("SessionRetryRequest", "Optional: replacement prompt text, and whether to restore files."))
            .WithResponse(200, Ok("SessionRetryResult"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, RespJson("A run for the session is in progress, or there is no turn to retry.", Ref("ErrorResponse")));

        /// <summary>Metadata for <c>GET /v3.0/api/sessions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Paged(Sec(Init(m, ApiDocTags.Sessions,
            "List sessions",
            "Returns a page of saved conversations as summaries, most recently updated first unless `sortBy` is given. Sessions are shared across the terminal UI, desktop app, web dashboard, and VS Code extension. `fromUtc` and `toUtc` filter on the last update.",
            operationId: "listSessions")), "updatedUtc, createdUtc, title, messageCount")
            .WithParameter(Query("label", "Only sessions carrying this label.", false))
            .WithParameter(Query("tag", "Only sessions carrying this tag, as `key:value`.", false))
            .WithParameter(Query("workingDirectory", "Only sessions that ran in this directory.", false))
            .WithParameter(Query("fromUtc", "Updated at or after this ISO 8601 UTC time.", false))
            .WithParameter(Query("toUtc", "Updated before this ISO 8601 UTC time.", false))
            .WithResponse(200, OkList("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/workspaces</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> WorkspacesGet = m => Sec(Init(m, ApiDocTags.Sessions,
            "Suggest working directories",
            "Returns working-directory suggestions for a new conversation: the directories recent sessions ran in, most recently used first, then the user's home directory. Any existing directory may be passed as `workingDirectory` to `POST /v3.0/api/chat/stream`; these are only suggestions.",
            operationId: "listWorkspaces"))
            .WithResponse(200, OkList("WorkspaceDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/sessions/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Detail = m => Sec(Init(m, ApiDocTags.Sessions,
            "Read a session transcript",
            "Returns the full transcript (oldest message first, tool-call structure preserved) of one session.",
            operationId: "getSession"))
            .WithParameter(PathParam("id", "The session id (a `ses_` id or an older GUID id)."))
            .WithResponse(200, Ok("SessionDetailDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/sessions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Sessions,
            "Create a session",
            "Saves a new conversation. The server assigns a `ses_` id unless the body names a free `id` (409 when it is taken). A blank `title` is derived from the first user message; `labels` and `tags` are normalized.",
            operationId: "createSession"))
            .WithRequestBody(Body("SessionSaveRequest", "The conversation to persist."))
            .WithResponse(201, Created("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>PUT /v3.0/api/sessions/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Sessions,
            "Replace a session",
            "Replaces the messages, title, endpoint, and model of an existing conversation. Labels and tags in the body are added to the ones it has. A blank `title` is derived from the first user message.",
            operationId: "replaceSession"))
            .WithParameter(PathParam("id", "The session id."))
            .WithRequestBody(Body("SessionSaveRequest", "The conversation (`id` in the body is ignored)."))
            .WithResponse(200, Ok("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/sessions/{id}/metadata</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Metadata = m => Sec(Init(m, ApiDocTags.Sessions,
            "Edit a session's labels and tags",
            "Adds and removes labels and sets (by key) and removes tags on one session. Tag keys are normalized (lowercased and slugified); labels dedupe case-insensitively. Returns the updated summary.",
            operationId: "updateSessionMetadata"))
            .WithParameter(PathParam("id", "The session id."))
            .WithRequestBody(Body("SessionMetadataPatch", "The label and tag edits to apply."))
            .WithResponse(200, Ok("SessionSummary"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/sessions/{id}/export</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Export = m => Sec(Init(m, ApiDocTags.Sessions,
            "Export a session",
            "Returns the session rendered as a file: `text/markdown` for `format=md` (default) or `text/html` for `format=html`, with a `Content-Disposition` attachment filename.",
            operationId: "exportSession"))
            .WithParameter(PathParam("id", "The session id."))
            .WithParameter(Query("format", "Export format: `md` (default) or `html`.", false, M.String()))
            .WithResponse(200, new OpenApiResponseMetadata
            {
                Description = "The rendered document.",
                Content = new Dictionary<string, OpenApiMediaTypeMetadata>
                {
                    ["text/markdown"] = new OpenApiMediaTypeMetadata { Schema = M.String() },
                    ["text/html"] = new OpenApiMediaTypeMetadata { Schema = M.String() }
                }
            })
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/sessions/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Sessions,
            "Delete a session",
            "Deletes one session and returns its summary.",
            operationId: "deleteSession"))
            .WithParameter(PathParam("id", "The session id."))
            .WithResponse(200, Ok("SessionSummary"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/sessions/delete</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> BulkDelete = m => Sec(Init(m, ApiDocTags.Sessions,
            "Delete several sessions",
            "Deletes the sessions named in `ids` and returns how many were deleted. Ids that name no session are skipped.",
            operationId: "deleteSessions"))
            .WithRequestBody(Body("SessionDeleteRequest", "The ids to delete."))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
