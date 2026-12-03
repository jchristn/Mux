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
                ["Id"] = Pstr("The task id."),
                ["Title"] = Pstr("The task title."),
                ["Status"] = Pstr("Task status: `pending`, `in_progress`, `completed`, `failed`, `skipped`, or `blocked`.")
            }, new Dictionary<string, object?> { ["Id"] = "t1", ["Title"] = "Add the interface", ["Status"] = "in_progress" });

            s["RunSummaryDto"] = Obj(new Dictionary<string, M>
            {
                ["RunId"] = Pstr("The run correlation id."),
                ["SessionId"] = Pstr("The session id the run belongs to (may be empty)."),
                ["EndpointName"] = Pstr("The endpoint the run targets."),
                ["Model"] = Pstr("The model the run targets."),
                ["Status"] = Pstr("Lifecycle status: `running`, `awaiting_approval`, `completed`, `failed`, or `canceled`."),
                ["IsTerminal"] = Pbool("Whether the run has reached a terminal status."),
                ["StartedUtc"] = Pstr("When the run started (UTC).", "date-time"),
                ["CompletedUtc"] = new M { Type = "string", Format = "date-time", Nullable = true, Description = "When the run finished (UTC), or null while running." },
                ["PendingApprovalCount"] = Pint("Tool approvals waiting for a decision."),
                ["PendingQuestionCount"] = Pint("ask_user questions waiting for an answer.")
            }, new Dictionary<string, object?>
            {
                ["RunId"] = "8b2f…", ["SessionId"] = "9f1c…", ["EndpointName"] = "openai-gpt4o", ["Model"] = "gpt-4o",
                ["Status"] = "running", ["IsTerminal"] = false, ["StartedUtc"] = "2026-09-15T12:00:00Z"
            });

            s["BackgroundProcessInfo"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Process id (mux's, not the OS pid)."),
                ["Name"] = Pstr("Display name."),
                ["Command"] = Pstr("Command line."),
                ["WorkingDirectory"] = Pstr("Directory it runs in."),
                ["ProcessId"] = Pint("OS process id."),
                ["StartedUtc"] = Pstr("Start time (UTC).", "date-time"),
                ["ExitedUtc"] = PstrNullable("Exit time (UTC), or null while running."),
                ["Running"] = Pbool("Whether it is running."),
                ["ExitCode"] = PintNullable("Exit code once exited."),
                ["StoppedByUser"] = Pbool("Whether a user stopped it."),
                ["OutputChars"] = Pint("Characters of output captured.", "int64"),
                ["UnreadChars"] = Pint("Characters not yet read by the model.", "int64")
            }, new Dictionary<string, object?> { ["Id"] = "p1", ["Command"] = "npm run dev", ["Running"] = true, ["ProcessId"] = 4242 });

            s["ProcessOutputDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Process id."),
                ["Command"] = Pstr("Command line."),
                ["Text"] = Pstr("The most recent output."),
                ["Running"] = Pbool("Whether it is running."),
                ["ExitCode"] = PintNullable("Exit code once exited.")
            }, new Dictionary<string, object?> { ["Id"] = "p1", ["Command"] = "npm run dev", ["Text"] = "ready on http://127.0.0.1:5173", ["Running"] = true });

            s["BackgroundProcessOutput"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Process id."),
                ["Text"] = Pstr("Output read."),
                ["DroppedChars"] = Pint("Characters dropped because the buffer overflowed.", "int64"),
                ["Running"] = Pbool("Whether it is running."),
                ["ExitCode"] = PintNullable("Exit code once exited.")
            }, new Dictionary<string, object?> { ["Id"] = "p1", ["Running"] = false, ["ExitCode"] = 0 });

            s["RunStateReply"] = Obj(new Dictionary<string, M>
            {
                ["RunId"] = Pstr("The run correlation id."),
                ["SessionId"] = Pstr("The session id the run belongs to (may be empty)."),
                ["EndpointName"] = Pstr("The endpoint the run targets."),
                ["Model"] = Pstr("The model the run targets."),
                ["Status"] = Pstr("Lifecycle status: `running`, `awaiting_approval`, `completed`, `failed`, or `canceled`."),
                ["IsTerminal"] = Pbool("Whether the run has reached a terminal status."),
                ["StartedUtc"] = Pstr("When the run started (UTC).", "date-time"),
                ["CompletedUtc"] = new M { Type = "string", Format = "date-time", Nullable = true, Description = "When the run finished (UTC), or null while running." },
                ["IterationsCompleted"] = Pint("Iterations completed (populated at run completion)."),
                ["ToolCallCount"] = Pint("Tool calls handled (populated at run completion)."),
                ["ErrorCount"] = Pint("Error events observed during the run."),
                ["InputTokens"] = Pint("Provider-reported input tokens."),
                ["OutputTokens"] = Pint("Provider-reported output tokens."),
                ["TotalTokens"] = Pint("Provider-reported total tokens."),
                ["FinalEstimatedTokens"] = Pint("Estimated final context tokens."),
                ["CurrentToolName"] = PstrNullable("The tool currently executing, or null."),
                ["LastError"] = PstrNullable("The most recent error message, or null."),
                ["TotalTaskCount"] = Pint("Total tasks in the current task-plan snapshot."),
                ["CompletedTaskCount"] = Pint("Completed tasks in the current task-plan snapshot."),
                ["Tasks"] = Parr(Ref("RunTaskDto"), "The current task-plan checklist (empty when the run has no plan)."),
                ["PendingApprovalCount"] = Pint("Tool approvals waiting for a decision."),
                ["PendingQuestionCount"] = Pint("ask_user questions waiting for an answer.")
            }, new Dictionary<string, object?>
            {
                ["RunId"] = "8b2f…", ["SessionId"] = "9f1c…", ["EndpointName"] = "openai-gpt4o", ["Model"] = "gpt-4o",
                ["Status"] = "running", ["IsTerminal"] = false, ["StartedUtc"] = "2026-09-15T12:00:00Z",
                ["IterationsCompleted"] = 0, ["ToolCallCount"] = 0, ["ErrorCount"] = 0, ["TotalTaskCount"] = 3, ["CompletedTaskCount"] = 1
            });

            s["RunCancelReply"] = Obj(new Dictionary<string, M>
            {
                ["Ok"] = Pbool("Always true on success."),
                ["RunId"] = Pstr("The run id that was canceled."),
                ["Status"] = Pstr("The resulting status (`canceled`).")
            }, new Dictionary<string, object?> { ["Ok"] = true, ["RunId"] = "8b2f…", ["Status"] = "canceled" });
        }
    }
}
