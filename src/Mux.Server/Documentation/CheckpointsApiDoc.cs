namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Checkpoints</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class CheckpointsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/checkpoints</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Checkpoints,
            "Checkpoint availability",
            "Reports whether the working directory (given by the `workingDirectory` query parameter, or the server's directory) is a git repository and whether a turn's changes can currently be undone or redone.",
            operationId: "getCheckpointStatus"))
            .WithParameter(Query("workingDirectory", "The working directory to inspect. Defaults to the server's current directory.", false, M.String()))
            .WithResponse(200, Ok("CheckpointStatus"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/checkpoints/undo</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Undo = m => Sec(Init(m, ApiDocTags.Checkpoints,
            "Undo the last turn",
            "Restores the working tree to before the last chat turn's file changes, using git shadow refs only (your branch, history, and stash are untouched). Returns the new undo/redo availability.",
            operationId: "undoCheckpoint"))
            .WithRequestBody(Body("CheckpointActionRequest", "The working directory to act on."))
            .WithResponse(200, Ok("CheckpointActionResult"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/checkpoints/redo</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Redo = m => Sec(Init(m, ApiDocTags.Checkpoints,
            "Redo an undone turn",
            "Re-applies the file changes of a turn that was undone. Returns the new undo/redo availability.",
            operationId: "redoCheckpoint"))
            .WithRequestBody(Body("CheckpointActionRequest", "The working directory to act on."))
            .WithResponse(200, Ok("CheckpointActionResult"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
