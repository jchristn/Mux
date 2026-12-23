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
            "Runs a completion against a configured endpoint and returns the assistant reply plus per-turn timing/token statistics. Pass the full conversation (including the new user turn) in `messages`. Supply `id` to associate the run with a session for telemetry; supply `workingDirectory` to resolve tool paths in a specific workspace.",
            operationId: "chat"))
            .WithRequestBody(Body("ChatRequest", "The endpoint and conversation to run."))
            .WithResponse(200, Ok("ChatReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/chat/stream</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Stream = m => Sec(Init(m, ApiDocTags.Chat,
            "Run a streaming chat completion (SSE)",
            "Runs a completion and streams the result as Server-Sent Events, named and shaped like the run's `/v3.0/ws` frames (see WEBSOCKETS_API.md). Every payload is camelCase JSON with `eventType` first. Chat events: `run_accepted` (the run and session ids, first), `attachments_resolved` (what `@path` mentions attached or skipped), `approval_requested` (a tool-approval prompt, only when interactive tools are enabled, answered with `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`), `ask_user` (a question for the user when the request set `askUser`; its `kind` is `choice` or `confirm`, a yes/no question whose options are `Yes` and `No`; answered with `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`), `plan_proposed` (a plan-mode proposal), `steering_undelivered` (steering the run ended before delivering, for the client to send as new prompts; see `POST /v3.0/api/runs/{runId}/steer`), `turn_completed` (terminal: the turn was saved; carries the reply and stats), `run_canceled` (terminal), and `error` (terminal, an `ErrorResponse`). Run envelopes, identical to the WebSocket frames: `run_started`, `assistant_text`, `assistant_thinking`, `tool_call_proposed`, `tool_call_approved`, `tool_call_completed`, `context_status`, `context_compacted`, `task_plan_updated`, `hook`, `verify_started`, `verify_completed`, `run_steered`, `heartbeat`, `error` (an agent error envelope; the run may continue), and `run_completed`. The request body is identical to `POST /v3.0/api/chat`. The response is `text/event-stream`, not JSON.",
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

        /// <summary>Metadata for <c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Answer = m => Sec(Init(m, ApiDocTags.Chat,
            "Answer an ask_user question",
            "Resolves an `ask_user` event raised during a streaming run started with `askUser: true`: pick choice labels in `answers` (`Yes` or `No` for a `confirm` question; these wire labels are never localized), give free text in `other`, or set `skip`. Unanswered questions time out after 15 minutes and the model continues with a default. Questions have no side effects, so they are answerable through Mux Cloud even when remote tool approval is off.",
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
            "Resolves an `approval_requested` event raised during an interactive run. `decision` is `y` (approve once), `always` (approve for the rest of the run), `always-tool` or `always-pattern[:<glob>]` (approve and save an allow rule to settings.json; the `approval_requested` frame's `suggestedPattern` is used when no glob is given), or `n` (deny); anything else denies. A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false is refused with 403 and the denial fields `reason: remote_tool_approval_disabled` and `requiredPermission: cloud.allowRemoteToolApproval`.",
            operationId: "decideRunApproval"))
            .WithParameter(PathParam("runId", "The run id."))
            .WithParameter(PathParam("toolCallId", "The tool call id from the `approval` event."))
            .WithRequestBody(Body("ChatApproveRequest", "The decision (`runId` and `toolCallId` in the body are ignored)."))
            .WithResponse(200, Ok("RunPromptReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(403, Forbidden())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/runs/{runId}/steer</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Steer = m => Sec(Init(m, ApiDocTags.Chat,
            "Steer a running turn",
            "Sends a message into a run started by `POST /v3.0/api/chat/stream` while it is busy. The message is added to the conversation as a user message before the run's next model call, never during a tool call, and a `run_steered` event (with the returned `steeringId`) reports the delivery. A message that arrives while the model writes its final answer keeps the run going so the model answers it. Answers 202. A finished run answers 409 with `detailCode: RunFinished`, a run mirrored from a terminal or desktop process answers 409 with `RunNotSteerable`, and more than 32 waiting messages answer 409 with `SteeringFull`: send the text as a new prompt instead. Messages the run ends before delivering come back in a `steering_undelivered` event on the run's stream. Steering only adds words, so it is allowed through Mux Cloud whatever `cloud.allowRemoteToolApproval` says.",
            operationId: "steerRun"))
            .WithParameter(PathParam("runId", "The run id from `run_accepted`."))
            .WithRequestBody(Body("RunSteerRequest", "The message."))
            .WithResponse(202, Ok("RunSteerReply"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>GET /v3.0/api/chat/capabilities</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CapabilitiesGet = m => Sec(Init(m, ApiDocTags.Chat,
            "Tool-approval capabilities for this caller",
            "Reports whether tool calls that need approval prompt this caller (`toolApprovals`) and whether it may ask runs to auto-approve them (`autoApproveTools`). A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false gets `false` for both with `reason` `remote_approval_off`; a hub without interactive approvals reports `read_only`. Chat runs enforce the same rule.",
            operationId: "getChatCapabilities"))
            .WithResponse(200, Ok("ChatCapabilities"))
            .WithResponse(401, Unauthorized());
    }
}
