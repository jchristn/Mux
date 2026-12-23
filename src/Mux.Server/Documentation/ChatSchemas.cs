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
                ["id"] = Pstr("Tool-call id (correlates the call with its result)."),
                ["name"] = Pstr("Tool name."),
                ["arguments"] = Pstr("Raw JSON arguments string."),
                ["thoughtSignature"] = PstrNullable("Opaque provider thought signature (Gemini 3) replayed with the call, or null.")
            }, new Dictionary<string, object?> { ["id"] = "call_1", ["name"] = "read_file", ["arguments"] = "{\"path\":\"README.md\"}" });

            s["ChatMessageDto"] = Obj(new Dictionary<string, M>
            {
                ["role"] = Pstr("Role: `user`, `assistant`, `system`, or `tool`."),
                ["content"] = Pstr("Message content."),
                ["reasoning"] = PstrNullable("The assistant's reasoning (\"thinking\") for this message, or null. Persisted with the conversation so every surface can show it; never sent back to the model."),
                ["toolCalls"] = new M { Type = "array", Items = Ref("ChatToolCallDto"), Nullable = true, Description = "Tool calls requested by the assistant, or null." },
                ["toolCallId"] = PstrNullable("The id of the tool call this message answers, or null."),
                ["providerState"] = AnyObject("Opaque provider continuation state, retained for resumed tool conversations; send it back unchanged.", true),
                ["displayOnly"] = Pbool("A transcript-only notice, never included in model context."),
                ["origin"] = PstrNullable("For a user message mux added inside a turn, where it came from: `verify`, `stop_hook`, or `steering`. Omitted for a typed prompt and for other roles. A rewind starts the last turn at the last user message without one."),
                ["steering"] = new M { Type = "boolean", Nullable = true, Description = "True for a user message sent into a running turn (steering) rather than as a new prompt; null or absent otherwise." },
                ["model"] = PstrNullable("The model that produced this message, when known."),
                ["stats"] = Ref("ChatStats")
            }, new Dictionary<string, object?> { ["role"] = "user", ["content"] = "Explain this function." },
               new List<string> { "role", "content" }, "A single chat message. Tool-call structure is preserved across surfaces.");

            s["ChatCapabilities"] = Obj(new Dictionary<string, M>
            {
                ["toolApprovals"] = Pbool("Whether tool calls that need approval prompt this caller."),
                ["autoApproveTools"] = Pbool("Whether this caller may set `autoApproveTools` on a chat run."),
                ["relayed"] = Pbool("Whether the request came through the Mux Cloud relay."),
                ["reason"] = Pstr("`remote_approval_off`, `read_only`, or empty when approvals are available.")
            }, new Dictionary<string, object?> { ["toolApprovals"] = true, ["autoApproveTools"] = true, ["relayed"] = false, ["reason"] = "" });

            s["ChatRequest"] = Obj(new Dictionary<string, M>
            {
                ["endpoint"] = Pstr("Configured endpoint name to run against."),
                ["id"] = PstrNullable("Optional conversation/session id. `POST /v3.0/api/chat` records usage telemetry for the call under it, and records none without it."),
                ["workingDirectory"] = PstrNullable("Optional working directory the run's tools resolve paths against. Must exist when set."),
                ["messages"] = Parr(Ref("ChatMessageDto"), "The conversation so far, including the new user turn."),
                ["planMode"] = Pbool("Run the turn in plan mode (read-only tools, ending with a plan)."),
                ["autoApproveTools"] = Pbool("Run tools that would prompt for approval without asking. Honored only when this caller may approve tools (see `GET /v3.0/api/chat/capabilities`)."),
                ["askUser"] = Pbool("The client can answer `ask_user` questions: the run streams `ask_user` events and waits for `POST /v3.0/api/chat/answer`. Without it the model is told no user is available.")
            }, new Dictionary<string, object?>
            {
                ["endpoint"] = "openai-gpt4o",
                ["id"] = "9f1c…",
                ["workingDirectory"] = "C:/Code/Mux",
                ["messages"] = new object[]
                {
                    new Dictionary<string, object?> { ["role"] = "user", ["content"] = "Summarize the README." }
                }
            }, new List<string> { "endpoint", "messages" }, "Run a completion against a configured endpoint.");

            s["ChatStats"] = Obj(new Dictionary<string, M>
            {
                ["ttftMs"] = Pint("Milliseconds to the first streamed token (−1 when none streamed).", "int64"),
                ["streamingMs"] = Pint("Milliseconds spent streaming.", "int64"),
                ["totalMs"] = Pint("Total wall-clock milliseconds.", "int64"),
                ["inputTokens"] = Pint("Provider-reported prompt tokens (0 when unreported)."),
                ["outputTokens"] = Pint("Provider-reported completion tokens (0 when unreported)."),
                ["totalTokens"] = Pint("Provider-reported total tokens (0 when unreported).")
            }, new Dictionary<string, object?> { ["ttftMs"] = 240, ["streamingMs"] = 572, ["totalMs"] = 812, ["inputTokens"] = 1200, ["outputTokens"] = 320, ["totalTokens"] = 1520 });

            s["ChatReply"] = Obj(new Dictionary<string, M>
            {
                ["role"] = Pstr("Always `assistant`."),
                ["id"] = Pstr("The session id the turn was persisted under."),
                ["content"] = Pstr("Assistant text."),
                ["endpoint"] = Pstr("Endpoint the reply came from."),
                ["model"] = Pstr("Model the reply came from."),
                ["stats"] = Ref("ChatStats")
            }, new Dictionary<string, object?>
            {
                ["role"] = "assistant", ["id"] = "9f1c…", ["content"] = "The README documents…",
                ["endpoint"] = "openai-gpt4o", ["model"] = "gpt-4o"
            });

            s["ChatApproveRequest"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run id from the approval prompt."),
                ["toolCallId"] = Pstr("The tool-call id from the approval prompt."),
                ["decision"] = Pstr("`y` (approve once), `always` (approve for the rest of the run), `always-tool` or `always-pattern[:<glob>]` (approve and save an allow rule to settings.json; without a glob the suggested pattern is used), or `n` (deny). Anything else denies.")
            }, new Dictionary<string, object?> { ["runId"] = "run_7", ["toolCallId"] = "call_1", ["decision"] = "y" },
               new List<string> { "runId", "toolCallId", "decision" }, "A decision answering a tool-approval prompt.");

            s["RunPromptReply"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run id."),
                ["questionId"] = PstrNullable("The question id, for an answer."),
                ["toolCallId"] = PstrNullable("The tool call id, for an approval."),
                ["decision"] = PstrNullable("The recorded decision for an approval: `y`, `n`, `always`, `always-tool`, or `always-pattern[:<glob>]`."),
                ["accepted"] = Pbool("Always true; an unknown prompt answers 404.")
            }, new Dictionary<string, object?> { ["runId"] = "run_9c2f", ["toolCallId"] = "call_1", ["decision"] = "y", ["accepted"] = true });

            s["RunSteerRequest"] = Obj(new Dictionary<string, M>
            {
                ["text"] = Pstr("The message for the running turn; trimmed; at most 32768 characters.")
            }, new Dictionary<string, object?> { ["text"] = "Use the v2 client instead." },
               new List<string> { "text" }, "A message sent into a running turn.");

            s["RunSteerReply"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run id."),
                ["steeringId"] = Pstr("The steering message id; the matching `run_steered` event carries it."),
                ["text"] = Pstr("The message, trimmed."),
                ["pending"] = Pint("How many messages wait for delivery, including this one."),
                ["receivedUtc"] = Pstr("When the run accepted the message.", "date-time")
            }, new Dictionary<string, object?> { ["runId"] = "run_9c2f", ["steeringId"] = "str_5b1e", ["text"] = "Use the v2 client instead.", ["pending"] = 1, ["receivedUtc"] = "2026-12-22T10:00:00Z" });

            s["ModelLoadReply"] = Obj(new Dictionary<string, M>
            {
                ["ok"] = Pbool("Whether the model responded to the warm probe."),
                ["reachable"] = Pbool("Whether the endpoint was reachable at all."),
                ["error"] = PstrNullable("Error detail when the probe did not succeed, or null.")
            }, new Dictionary<string, object?> { ["ok"] = true, ["reachable"] = true });

            s["ChatAnswerRequest"] = Obj(new Dictionary<string, M>
            {
                ["runId"] = Pstr("The run id from the `ask_user` event."),
                ["questionId"] = Pstr("The question id from the `ask_user` event."),
                ["answers"] = Parr(Pstr("A choice label."), "The selected choice labels, verbatim from the question's options (`Yes` or `No` for a `confirm` question; never localized)."),
                ["other"] = PstrNullable("A free-text answer."),
                ["skip"] = Pbool("True to skip the question.")
            }, new Dictionary<string, object?> { ["runId"] = "run_7", ["questionId"] = "q_1", ["answers"] = new List<string> { "postgres" } },
               new List<string> { "runId", "questionId" }, "An answer to an ask_user question.");
        }
    }
}
