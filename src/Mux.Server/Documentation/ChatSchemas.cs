namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Chat</c> operations.
    /// </summary>
    internal static class ChatSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["ChatToolCallDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Tool-call id (correlates the call with its result)."),
                ["Name"] = Pstr("Tool name."),
                ["Arguments"] = Pstr("Raw JSON arguments string."),
                ["ThoughtSignature"] = PstrNullable("Opaque provider thought signature (Gemini 3) replayed with the call, or null.")
            }, new Dictionary<string, object?> { ["Id"] = "call_1", ["Name"] = "read_file", ["Arguments"] = "{\"path\":\"README.md\"}" });

            s["ChatMessageDto"] = Obj(new Dictionary<string, M>
            {
                ["Role"] = Pstr("Role: `user`, `assistant`, `system`, or `tool`."),
                ["Content"] = Pstr("Message content."),
                ["Reasoning"] = PstrNullable("The assistant's reasoning (\"thinking\") for this message, or null. Persisted with the conversation so every surface can show it; never sent back to the model."),
                ["ToolCalls"] = new M { Type = "array", Items = Ref("ChatToolCallDto"), Nullable = true, Description = "Tool calls requested by the assistant, or null." },
                ["ToolCallId"] = PstrNullable("The id of the tool call this message answers, or null.")
            }, new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Explain this function." },
               new List<string> { "Role", "Content" }, "A single chat message. Tool-call structure is preserved across surfaces.");

            s["ChatCapabilities"] = Obj(new Dictionary<string, M>
            {
                ["ToolApprovals"] = Pbool("Whether tool calls that need approval prompt this caller."),
                ["AutoApproveTools"] = Pbool("Whether this caller may set `AutoApproveTools` on a chat run."),
                ["Relayed"] = Pbool("Whether the request came through the Mux Cloud relay."),
                ["Reason"] = Pstr("`remote_approval_off`, `read_only`, or empty when approvals are available.")
            }, new Dictionary<string, object?> { ["ToolApprovals"] = true, ["AutoApproveTools"] = true, ["Relayed"] = false, ["Reason"] = "" });

            s["ChatRequest"] = Obj(new Dictionary<string, M>
            {
                ["Endpoint"] = Pstr("Configured endpoint name to run against."),
                ["Id"] = PstrNullable("Optional conversation/session id, used to tag usage telemetry."),
                ["WorkingDirectory"] = PstrNullable("Optional working directory the run's tools resolve paths against. Must exist when set."),
                ["Messages"] = Parr(Ref("ChatMessageDto"), "The conversation so far, including the new user turn."),
                ["PlanMode"] = Pbool("Run the turn in plan mode (read-only tools, ending with a plan)."),
                ["AutoApproveTools"] = Pbool("Run tools that would prompt for approval without asking. Honored only when this caller may approve tools (see `GET /v3.0/api/chat/capabilities`)."),
                ["AskUser"] = Pbool("The client can answer `ask_user` questions: the run streams `ask_user` events and waits for `POST /v3.0/api/chat/answer`. Without it the model is told no user is available.")
            }, new Dictionary<string, object?>
            {
                ["Endpoint"] = "openai-gpt4o",
                ["Id"] = "9f1c…",
                ["WorkingDirectory"] = "C:/Code/Mux",
                ["Messages"] = new object[]
                {
                    new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Summarize the README." }
                }
            }, new List<string> { "Endpoint", "Messages" }, "Run a completion against a configured endpoint.");

            s["ChatStats"] = Obj(new Dictionary<string, M>
            {
                ["TtftMs"] = Pint("Milliseconds to the first streamed token (−1 when none streamed).", "int64"),
                ["StreamingMs"] = Pint("Milliseconds spent streaming.", "int64"),
                ["TotalMs"] = Pint("Total wall-clock milliseconds.", "int64"),
                ["InputTokens"] = Pint("Provider-reported prompt tokens (0 when unreported)."),
                ["OutputTokens"] = Pint("Provider-reported completion tokens (0 when unreported)."),
                ["TotalTokens"] = Pint("Provider-reported total tokens (0 when unreported).")
            }, new Dictionary<string, object?> { ["TtftMs"] = 240, ["StreamingMs"] = 572, ["TotalMs"] = 812, ["InputTokens"] = 1200, ["OutputTokens"] = 320, ["TotalTokens"] = 1520 });

            s["ChatReply"] = Obj(new Dictionary<string, M>
            {
                ["Role"] = Pstr("Always `assistant`."),
                ["Id"] = Pstr("The session id the turn was persisted under."),
                ["Content"] = Pstr("Assistant text."),
                ["Endpoint"] = Pstr("Endpoint the reply came from."),
                ["Model"] = Pstr("Model the reply came from."),
                ["Stats"] = Ref("ChatStats")
            }, new Dictionary<string, object?>
            {
                ["Role"] = "assistant", ["Id"] = "9f1c…", ["Content"] = "The README documents…",
                ["Endpoint"] = "openai-gpt4o", ["Model"] = "gpt-4o"
            });

            s["ChatApproveRequest"] = Obj(new Dictionary<string, M>
            {
                ["RunId"] = Pstr("The run id from the approval prompt."),
                ["ToolCallId"] = Pstr("The tool-call id from the approval prompt."),
                ["Decision"] = Pstr("`y` (approve once), `always` (approve and remember), or `n` (deny).")
            }, new Dictionary<string, object?> { ["RunId"] = "run_7", ["ToolCallId"] = "call_1", ["Decision"] = "y" },
               new List<string> { "RunId", "ToolCallId", "Decision" }, "A decision answering a tool-approval prompt.");

            s["RunPromptReply"] = Obj(new Dictionary<string, M>
            {
                ["RunId"] = Pstr("The run id."),
                ["QuestionId"] = PstrNullable("The question id, for an answer."),
                ["ToolCallId"] = PstrNullable("The tool call id, for an approval."),
                ["Decision"] = PstrNullable("The recorded decision for an approval: `y`, `n`, or `always`."),
                ["Accepted"] = Pbool("Always true; an unknown prompt answers 404.")
            }, new Dictionary<string, object?> { ["RunId"] = "run_9c2f", ["ToolCallId"] = "call_1", ["Decision"] = "y", ["Accepted"] = true });

            s["ModelLoadReply"] = Obj(new Dictionary<string, M>
            {
                ["Ok"] = Pbool("Whether the model responded to the warm probe."),
                ["Reachable"] = Pbool("Whether the endpoint was reachable at all."),
                ["Error"] = PstrNullable("Error detail when the probe did not succeed, or null.")
            }, new Dictionary<string, object?> { ["Ok"] = true, ["Reachable"] = true });

            s["ChatAnswerRequest"] = Obj(new Dictionary<string, M>
            {
                ["RunId"] = Pstr("The run id from the `ask_user` event."),
                ["QuestionId"] = Pstr("The question id from the `ask_user` event."),
                ["Answers"] = Parr(Pstr("A choice label."), "The selected choice labels."),
                ["Other"] = PstrNullable("A free-text answer."),
                ["Skip"] = Pbool("True to skip the question.")
            }, new Dictionary<string, object?> { ["RunId"] = "run_7", ["QuestionId"] = "q_1", ["Answers"] = new List<string> { "Postgres" } },
               new List<string> { "RunId", "QuestionId" }, "An answer to an ask_user question.");
        }
    }
}
