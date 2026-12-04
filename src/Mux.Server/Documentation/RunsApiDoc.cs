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
        public static readonly Action<OpenApiRouteMetadata> ProcessesList = m => Paged(Sec(Init(m, ApiDocTags.Runs,
            "List background processes",
            "Returns a page of the background processes the model started with `process_start` (dev servers, watchers), running and exited (the `/processes` command). `running` filters by state; `fromUtc` and `toUtc` filter on the start time.",
            operationId: "listProcesses")), "startedUtc, name, id")
            .WithParameter(Query("running", "`true` for running processes only, `false` for exited ones.", false, M.Boolean()))
            .WithResponse(200, OkList("ProcessDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/processes/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesGet = m => Sec(Init(m, ApiDocTags.Runs,
            "Read a background process",
            "Returns one background process.",
            operationId: "getProcess"))
            .WithParameter(PathParam("id", "The process id, such as `p1`."))
            .WithResponse(200, Ok("ProcessDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/processes/{id}/output</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesOutput = m => Sec(Init(m, ApiDocTags.Runs,
            "Read a background process's recent output",
            "The tail of the process's output buffer. `chars` (default 4000, 1 to 200000) limits the size.",
            operationId: "getProcessOutput"))
            .WithParameter(PathParam("id", "The process id."))
            .WithParameter(Query("chars", "How many trailing characters to return.", false, M.Integer()))
            .WithResponse(200, Ok("ProcessOutputDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/processes/{id}/stop</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesStop = m => Sec(Init(m, ApiDocTags.Runs,
            "Stop a background process",
            "Stops the process (its whole process tree) and returns its final unread output.",
            operationId: "stopProcess"))
            .WithParameter(PathParam("id", "The process id."))
            .WithResponse(200, Ok("ProcessOutputDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/processes/stop-all</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesStopAll = m => Sec(Init(m, ApiDocTags.Runs,
            "Stop every background process",
            "Stops every running background process and returns how many were stopped.",
            operationId: "stopAllProcesses"))
            .WithResponse(200, Ok("ProcessStopAllResponse"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/processes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ProcessesClear = m => Sec(Init(m, ApiDocTags.Runs,
            "Clear exited background processes",
            "Removes processes that have exited from the list and returns how many were removed. `state` must be `exited` (the default).",
            operationId: "clearProcesses"))
            .WithParameter(Query("state", "`exited` (the only accepted value).", false))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/runs</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Sec(Init(m, ApiDocTags.Runs,
            "List runs",
            "Returns active and recently-finished runs as summaries, most-recently-started first. Terminal runs are retained briefly (a few minutes) for inspection, then evicted.",
            operationId: "listRuns"))
            .WithParameter(Query("pageNumber", "One-based page number (default 1).", false, M.Integer()))
            .WithParameter(Query("pageSize", "Page size, 1 to 1000 (default 25).", false, M.Integer()))
            .WithResponse(200, OkList("RunSummaryDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/runs/{runId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Runs,
            "Inspect a run",
            "Returns the full live state of a run: status, counters, the currently executing tool, the last error, and the current task-plan checklist. The `{runId}` path segment is the run's id: the `runId` of the chat stream's `run_accepted` event, which every frame of the run also carries.",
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
