namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Runs</c> operations.
    /// </summary>
    internal static class RunsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["RunTaskDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("The task id."),
                ["title"] = Pstr("The task title."),
                ["status"] = Pstr("Task status: `pending`, `in_progress`, `completed`, `failed`, `skipped`, or `blocked`.")
            }, new Dictionary<string, object?> { ["id"] = "t1", ["title"] = "Add the interface", ["status"] = "in_progress" });

            s["RunQuestionOptionDto"] = Obj(new Dictionary<string, M>
            {
                ["label"] = Pstr("The option label, sent back verbatim as the answer (`Yes` or `No` for a `confirm` question; never localized)."),
                ["description"] = Pstr("What choosing the option means, or empty.")
            }, new Dictionary<string, object?> { ["label"] = "Yes", ["description"] = "" });

            s["RunQuestionDto"] = Obj(new Dictionary<string, M>
            {
                ["questionId"] = Pstr("The question id for `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`."),
                ["question"] = Pstr("The question text."),
                ["kind"] = Pstr("`choice` (2 to 4 options, optionally multi-select) or `confirm` (a yes/no question whose options are always `Yes` and `No`)."),
                ["options"] = Parr(Ref("RunQuestionOptionDto"), "The options, in order."),
                ["multiSelect"] = Pbool("Whether several options may be chosen (always false for `confirm`).")
            }, new Dictionary<string, object?>
            {
                ["questionId"] = "q_3c1…", ["question"] = "Delete the build cache?", ["kind"] = "confirm",
                ["options"] = new List<object?> { new Dictionary<string, object?> { ["label"] = "Yes", ["description"] = "" }, new Dictionary<string, object?> { ["label"] = "No", ["description"] = "" } },
                ["multiSelect"] = false
            });

            s["RunSummaryDto"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run correlation id."),
                ["sessionId"] = Pstr("The session id the run belongs to (may be empty)."),
                ["endpointName"] = Pstr("The endpoint the run targets."),
                ["model"] = Pstr("The model the run targets."),
                ["status"] = Pstr("Lifecycle status: `running`, `awaiting_approval`, `completed`, `failed`, or `canceled`."),
                ["isTerminal"] = Pbool("Whether the run has reached a terminal status."),
                ["startedUtc"] = Pstr("When the run started (UTC).", "date-time"),
                ["completedUtc"] = new M { Type = "string", Format = "date-time", Nullable = true, Description = "When the run finished (UTC), or null while running." },
                ["pendingApprovalCount"] = Pint("Tool approvals waiting for a decision."),
                ["pendingQuestionCount"] = Pint("ask_user questions waiting for an answer."),
                ["pendingQuestions"] = Parr(Ref("RunQuestionDto"), "The pending ask_user questions, oldest first, each with its kind and options.")
            }, new Dictionary<string, object?>
            {
                ["runId"] = "8b2f…", ["sessionId"] = "9f1c…", ["endpointName"] = "openai-gpt4o", ["model"] = "gpt-4o",
                ["status"] = "running", ["isTerminal"] = false, ["startedUtc"] = "2026-09-15T12:00:00Z"
            });

            s["BackgroundProcessInfo"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Process id (mux's, not the OS pid)."),
                ["name"] = Pstr("Display name."),
                ["command"] = Pstr("Command line."),
                ["workingDirectory"] = Pstr("Directory it runs in."),
                ["processId"] = Pint("OS process id."),
                ["startedUtc"] = Pstr("Start time (UTC).", "date-time"),
                ["exitedUtc"] = PstrNullable("Exit time (UTC), or null while running."),
                ["running"] = Pbool("Whether it is running."),
                ["exitCode"] = PintNullable("Exit code once exited."),
                ["stoppedByUser"] = Pbool("Whether a user stopped it."),
                ["outputChars"] = Pint("Characters of output captured.", "int64"),
                ["unreadChars"] = Pint("Characters not yet read by the model.", "int64")
            }, new Dictionary<string, object?> { ["id"] = "p1", ["command"] = "npm run dev", ["running"] = true, ["processId"] = 4242 });

            s["ProcessOutputDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Process id."),
                ["command"] = Pstr("Command line."),
                ["text"] = Pstr("The most recent output."),
                ["running"] = Pbool("Whether it is running."),
                ["exitCode"] = PintNullable("Exit code once exited.")
            }, new Dictionary<string, object?> { ["id"] = "p1", ["command"] = "npm run dev", ["text"] = "ready on http://127.0.0.1:5173", ["running"] = true });

            s["BackgroundProcessOutput"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Process id."),
                ["text"] = Pstr("Output read."),
                ["droppedChars"] = Pint("Characters dropped because the buffer overflowed.", "int64"),
                ["running"] = Pbool("Whether it is running."),
                ["exitCode"] = PintNullable("Exit code once exited.")
            }, new Dictionary<string, object?> { ["id"] = "p1", ["running"] = false, ["exitCode"] = 0 });

            s["RunStateReply"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run correlation id."),
                ["sessionId"] = Pstr("The session id the run belongs to (may be empty)."),
                ["endpointName"] = Pstr("The endpoint the run targets."),
                ["model"] = Pstr("The model the run targets."),
                ["status"] = Pstr("Lifecycle status: `running`, `awaiting_approval`, `completed`, `failed`, or `canceled`."),
                ["isTerminal"] = Pbool("Whether the run has reached a terminal status."),
                ["startedUtc"] = Pstr("When the run started (UTC).", "date-time"),
                ["completedUtc"] = new M { Type = "string", Format = "date-time", Nullable = true, Description = "When the run finished (UTC), or null while running." },
                ["iterationsCompleted"] = Pint("Iterations completed (populated at run completion)."),
                ["toolCallCount"] = Pint("Tool calls handled (populated at run completion)."),
                ["errorCount"] = Pint("Error events observed during the run."),
                ["inputTokens"] = Pint("Provider-reported input tokens."),
                ["outputTokens"] = Pint("Provider-reported output tokens."),
                ["totalTokens"] = Pint("Provider-reported total tokens."),
                ["finalEstimatedTokens"] = Pint("Estimated final context tokens."),
                ["currentToolName"] = PstrNullable("The tool currently executing, or null."),
                ["lastError"] = PstrNullable("The most recent error message, or null."),
                ["totalTaskCount"] = Pint("Total tasks in the current task-plan snapshot."),
                ["completedTaskCount"] = Pint("Completed tasks in the current task-plan snapshot."),
                ["tasks"] = Parr(Ref("RunTaskDto"), "The current task-plan checklist (empty when the run has no plan)."),
                ["pendingApprovalCount"] = Pint("Tool approvals waiting for a decision."),
                ["pendingQuestionCount"] = Pint("ask_user questions waiting for an answer."),
                ["pendingQuestions"] = Parr(Ref("RunQuestionDto"), "The pending ask_user questions, oldest first, each with its kind and options.")
            }, new Dictionary<string, object?>
            {
                ["runId"] = "8b2f…", ["sessionId"] = "9f1c…", ["endpointName"] = "openai-gpt4o", ["model"] = "gpt-4o",
                ["status"] = "running", ["isTerminal"] = false, ["startedUtc"] = "2026-09-15T12:00:00Z",
                ["iterationsCompleted"] = 0, ["toolCallCount"] = 0, ["errorCount"] = 0, ["totalTaskCount"] = 3, ["completedTaskCount"] = 1
            });

            s["RunCancelReply"] = Obj(new Dictionary<string, M>
            {
                ["ok"] = Pbool("Always true on success."),
                ["runId"] = Pstr("The run id that was canceled."),
                ["status"] = Pstr("The resulting status (`canceled`).")
            }, new Dictionary<string, object?> { ["ok"] = true, ["runId"] = "8b2f…", ["status"] = "canceled" });
        }
    }
}
