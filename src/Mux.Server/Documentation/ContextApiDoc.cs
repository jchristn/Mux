namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Context</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class ContextApiDoc
    {
        /// <summary>Metadata for <c>POST /v3.0/api/context/file</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> FilePost = m => Sec(Init(m, ApiDocTags.Context,
            "Build a file-context block",
            "Turns a file's contents into a model-context block. A file at or below the inline threshold is returned whole; a larger file is mapped (a structural outline with line ranges), summarized (an iterative map-reduce summary; the server runs the model call), or truncated, per the requested `mode` (default from settings). Lets a thin client offload mapping and summarizing to the server.",
            operationId: "buildFileContext"))
            .WithRequestBody(Body("FileContextRequestDto", "The file contents and optional mode/threshold overrides."))
            .WithResponse(200, Ok("FileContextResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/context/instructions</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> InstructionsGet = m => Sec(Init(m, ApiDocTags.Context,
            "List project instruction files",
            "Returns the project instruction files (`MUX.md`, `AGENTS.md`, or `CLAUDE.md` at each directory level up to the repository root, plus the user-level `MUX.md`) that a run in `workingDirectory` loads into its system prompt, in prompt order, with the combined text. Files beyond `projectInstructionsMaxBytes` are listed in `droppedSources`. Query: `workingDirectory` (optional; defaults to the server's current directory).",
            operationId: "getProjectInstructions"))
            .WithParameter(Query("workingDirectory", "The run's working directory; defaults to the server's current directory.", false))
            .WithResponse(200, Ok("ProjectInstructionsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/files/complete</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> FilesCompleteGet = m => Sec(Init(m, ApiDocTags.Context,
            "Complete @ file mentions",
            "Returns project paths that match `prefix` (the text typed after `@`), best first: exact path, file names that start with it, paths that start with it, names and paths that contain it, then fuzzy matches. Paths are relative to `workingDirectory` with forward slashes, and directories end with `/`. Dependency and build folders (`node_modules`, `.git`, `bin`, `obj`, and similar) are never offered. Query: `prefix` (optional; empty lists top-level entries), `workingDirectory` (optional; defaults to the server's current directory), `max` (1 to 100, default 20). Chat routes resolve `@path` mentions server-side, so a client only needs this for completion.",
            operationId: "completeFileMentions"))
            .WithParameter(Query("prefix", "The text typed after `@`; empty lists top-level entries.", false))
            .WithParameter(Query("workingDirectory", "The project directory; defaults to the server's current directory.", false))
            .WithParameter(Query("max", "Most paths to return, 1 to 100 (default 20).", false, M.Integer()))
            .WithResponse(200, Ok("FileCompletionDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
