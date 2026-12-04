namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Runs</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class RunsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/processes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesList = m => Sec(Init(m, ApiDocTags.Runs,
            "List background processes",
            "The background processes the model started with `process_start` (dev servers, watchers), running and exited (the `/processes` command).",
            operationId: "listProcesses"))
            .WithResponse(200, OkList("BackgroundProcessInfo"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/processes/{id}/output</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesOutput = m => Sec(Init(m, ApiDocTags.Runs,
            "Read a background process's recent output",
            "The tail of the process's output buffer. `chars` (query, default 4000, at most 200000) limits the size.",
            operationId: "getProcessOutput"))
            .WithParameter(Query("chars", "How many trailing characters to return.", false, M.String()))
            .WithResponse(200, Ok("ProcessOutputDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/processes/{id}/stop</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesStop = m => Sec(Init(m, ApiDocTags.Runs,
            "Stop a background process",
            "Stops the process (its whole process tree) and returns its final output. The id `all` stops every running process and returns `{ \"Stopped\": n }`.",
            operationId: "stopProcess"))
            .WithResponse(200, Ok("BackgroundProcessOutput"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/processes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesClear = m => Sec(Init(m, ApiDocTags.Runs,
            "Clear exited background processes",
            "Removes processes that have exited from the list. Returns `{ \"Removed\": n }`.",
            operationId: "clearProcesses"))
            .WithResponse(200, RespJson("How many were removed.", Obj(new Dictionary<string, M> { ["Removed"] = Pint("Processes removed.") }, new Dictionary<string, object?> { ["Removed"] = 2 })))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/runs</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Sec(Init(m, ApiDocTags.Runs,
            "List runs",
            "Returns active and recently-finished runs as summaries, most-recently-started first. Terminal runs are retained briefly (a few minutes) for inspection, then evicted.",
            operationId: "listRuns"))
            .WithResponse(200, OkList("RunSummaryDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/runs/{runId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Runs,
            "Inspect a run",
            "Returns the full live state of a run: status, counters, the currently executing tool, the last error, and the current task-plan checklist. The `{runId}` path segment is the run id from the chat stream's `run` event.",
            operationId: "getRun"))
            .WithResponse(200, Ok("RunStateReply"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/runs/{runId}/cancel</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Cancel = m => Sec(Init(m, ApiDocTags.Runs,
            "Cancel a run",
            "Requests cooperative cancellation of an active run: the run's cancellation token is tripped so the agent loop and any in-flight tool stop at the next check, and a terminal `run_completed` (status `canceled`) is published to any stream subscribers. Returns 404 when the run is unknown or already finished.",
            operationId: "cancelRun"))
            .WithResponse(200, Ok("RunCancelReply"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, RespJson("No active run with that id.", Ref("ErrorResponse")));
    }
}
