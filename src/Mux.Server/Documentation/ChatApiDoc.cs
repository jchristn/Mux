namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Chat</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class ChatApiDoc
    {
        /// <summary>Metadata for <c>POST /v3.0/api/chat</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Post = m => Sec(Init(m, ApiDocTags.Chat,
            "Run a chat completion",
            "Runs a completion against a configured endpoint and returns the assistant reply plus per-turn timing/token statistics. Pass the full conversation (including the new user turn) in `Messages`. Supply `Id` to associate the run with a session for telemetry; supply `WorkingDirectory` to resolve tool paths in a specific workspace.",
            operationId: "chat"))
            .WithRequestBody(Body("ChatRequest", "The endpoint and conversation to run."))
            .WithResponse(200, Ok("ChatReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/chat/stream</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Stream = m => Sec(Init(m, ApiDocTags.Chat,
            "Run a streaming chat completion (SSE)",
            "Runs a completion and streams the result as Server-Sent Events. Event names: `run` (the run and session ids, first), `token` (a text delta), `thinking` (a reasoning delta), `tool` (a tool lifecycle event; `Arguments` on `running`, the truncated `Result` when finished), `attachments` (what `@path` mentions attached or skipped), `compacted` (the context was compacted), `approval` (a tool-approval prompt, only when interactive tools are enabled), `ask_user` (a question for the user when the request set `AskUser`, answered with `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`), `plan` (a plan-mode proposal), `done` (terminal, carries the final content and stats), `canceled`, and `error`. The request body is identical to `POST /v3.0/api/chat`. The response is `text/event-stream`, not JSON.",
            operationId: "chatStream"))
            .WithRequestBody(Body("ChatRequest", "The endpoint and conversation to run."))
            .WithResponse(200, new OpenApiResponseMetadata
            {
                Description = "An event stream. Each event is `event: <name>\\ndata: <json>\\n\\n`.",
                Content = new Dictionary<string, OpenApiMediaTypeMetadata>
                {
                    ["text/event-stream"] = new OpenApiMediaTypeMetadata { Schema = M.String(), Example = "event: token\ndata: \"Hello\"\n\nevent: done\ndata: {\"Id\":\"…\",\"Content\":\"Hello there.\",\"Stats\":{\"TotalMs\":812}}\n\n" }
                }
            })
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Answer = m => Sec(Init(m, ApiDocTags.Chat,
            "Answer an ask_user question",
            "Resolves an `ask_user` event raised during a streaming run started with `askUser: true`: pick choice labels in `answers`, give free text in `other`, or set `skip`. Unanswered questions time out after 15 minutes and the model continues with a default. Questions have no side effects, so they are answerable through Mux Cloud even when remote tool approval is off.",
            operationId: "answerRunQuestion"))
            .WithParameter(PathParam("runId", "The run id."))
            .WithParameter(PathParam("questionId", "The question id from the `ask_user` event."))
            .WithRequestBody(Body("ChatAnswerRequest", "The answer (`runId` and `questionId` in the body are ignored)."))
            .WithResponse(200, Ok("RunPromptReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/runs/{runId}/approvals/{toolCallId}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Approve = m => Sec(Init(m, ApiDocTags.Chat,
            "Decide a tool-approval prompt",
            "Resolves an `approval` event raised during an interactive run. `decision` is `y` (approve once), `always` (approve and remember), or `n` (deny). A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false is refused with 403 and the denial fields `reason: remote_tool_approval_disabled` and `requiredPermission: cloud.allowRemoteToolApproval`.",
            operationId: "decideRunApproval"))
            .WithParameter(PathParam("runId", "The run id."))
            .WithParameter(PathParam("toolCallId", "The tool call id from the `approval` event."))
            .WithRequestBody(Body("ChatApproveRequest", "The decision (`runId` and `toolCallId` in the body are ignored)."))
            .WithResponse(200, Ok("RunPromptReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(403, Forbidden())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/chat/capabilities</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CapabilitiesGet = m => Sec(Init(m, ApiDocTags.Chat,
            "Tool-approval capabilities for this caller",
            "Reports whether tool calls that need approval prompt this caller (`ToolApprovals`) and whether it may ask runs to auto-approve them (`AutoApproveTools`). A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false gets `false` for both with `Reason` `remote_approval_off`; a hub without interactive approvals reports `read_only`. Chat runs enforce the same rule.",
            operationId: "getChatCapabilities"))
            .WithResponse(200, Ok("ChatCapabilities"))
            .WithResponse(401, Unauthorized());
    }
}
