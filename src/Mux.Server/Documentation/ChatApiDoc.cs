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
            "Runs a completion and streams the result as Server-Sent Events, named and shaped like the run's `/v3.0/ws` frames (see WEBSOCKETS_API.md). Every payload is camelCase JSON with `eventType` first. Chat events: `run_accepted` (the run and session ids, first), `attachments_resolved` (what `@path` mentions attached or skipped), `approval_requested` (a tool-approval prompt, only when interactive tools are enabled), `ask_user` (a question for the user when the request set `AskUser`), `plan_proposed` (a plan-mode proposal), `turn_completed` (terminal: the turn was saved; carries the reply and stats), `run_canceled` (terminal), and `error` (terminal, an `ErrorResponse`). Run envelopes, identical to the WebSocket frames: `run_started`, `assistant_text`, `assistant_thinking`, `tool_call_proposed`, `tool_call_approved`, `tool_call_completed`, `context_status`, `context_compacted`, `task_plan_updated`, `hook`, `heartbeat`, `error` (an agent error envelope; the run may continue), and `run_completed`. The request body is identical to `POST /v3.0/api/chat`. The response is `text/event-stream`, not JSON.",
            operationId: "chatStream"))
            .WithRequestBody(Body("ChatRequest", "The endpoint and conversation to run."))
            .WithResponse(200, new OpenApiResponseMetadata
            {
                Description = "An event stream. Each event is `event: <name>\\ndata: <json>\\n\\n`.",
                Content = new Dictionary<string, OpenApiMediaTypeMetadata>
                {
                    ["text/event-stream"] = new OpenApiMediaTypeMetadata { Schema = M.String(), Example = "event: assistant_text\ndata: {\"contractVersion\":2,\"eventType\":\"assistant_text\",\"timestampUtc\":\"2026-12-03T17:00:00Z\",\"text\":\"Hello\"}\n\nevent: turn_completed\ndata: {\"eventType\":\"turn_completed\",\"role\":\"assistant\",\"id\":\"…\",\"content\":\"Hello there.\",\"stats\":{\"totalMs\":812}}\n\n" }
                }
            })
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/chat/answer</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Answer = m => Sec(Init(m, ApiDocTags.Chat,
            "Answer an ask_user question",
            "Resolves an `ask_user` event raised during a streaming run started with `AskUser: true`: pick choice labels in `Answers`, give free text in `Other`, or set `Skip`. Unanswered questions time out after 15 minutes and the model continues with a default. Questions have no side effects, so they are answerable through Mux Cloud even when remote tool approval is off.",
            operationId: "chatAnswer"))
            .WithRequestBody(Body("ChatAnswerRequest", "The answer."))
            .WithResponse(200, RespJson("The answer was delivered.", Obj(new Dictionary<string, M> { ["ok"] = Pbool("Always true on success.") }, new Dictionary<string, object?> { ["ok"] = true })))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, RespJson("No pending question matched the run and question id.", Ref("ApiError")));

        /// <summary>Metadata for <c>POST /v3.0/api/chat/approve</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Approve = m => Sec(Init(m, ApiDocTags.Chat,
            "Answer a tool-approval prompt",
            "Resolves an `approval_requested` event raised during an interactive streaming run. `Decision` is `y` (approve once), `always` (approve and remember), or `n` (deny). Only meaningful when the server runs with interactive web tools enabled.",
            operationId: "chatApprove"))
            .WithRequestBody(Body("ChatApproveRequest", "The approval decision."))
            .WithResponse(200, RespJson("The decision was applied.", Obj(new Dictionary<string, M> { ["ok"] = Pbool("Always true on success.") }, new Dictionary<string, object?> { ["ok"] = true })))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, RespJson("No pending approval matched the run and tool-call id.", Ref("ApiError")));

        /// <summary>Metadata for <c>GET /v3.0/api/chat/capabilities</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CapabilitiesGet = m => Sec(Init(m, ApiDocTags.Chat,
            "Tool-approval capabilities for this caller",
            "Reports whether tool calls that need approval prompt this caller (`ToolApprovals`) and whether it may ask runs to auto-approve them (`AutoApproveTools`). A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false gets `false` for both with `Reason` `remote_approval_off`; a hub without interactive approvals reports `read_only`. Chat runs enforce the same rule.",
            operationId: "getChatCapabilities"))
            .WithResponse(200, Ok("ChatCapabilities"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/model/load</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ModelLoad = m => Sec(Init(m, ApiDocTags.Chat,
            "Warm (pre-load) a model",
            "Best-effort probe that asks the endpoint's model to load so the next chat's first token is fast. Reports whether the probe succeeded and whether the endpoint was reachable at all. Only `Endpoint` is read from the body.",
            operationId: "loadModel"))
            .WithRequestBody(Body("ChatRequest", "The endpoint to warm (only `Endpoint` is used)."))
            .WithResponse(200, Ok("ModelLoadReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
