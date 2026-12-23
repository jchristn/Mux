import type { MuxEvent } from "../events.ts";

/**
 * Event shapes of the chat stream (`POST /v3.0/api/chat/stream`) and the `/v3.0/ws` socket beyond the run envelopes
 * in `../events.ts`. Every payload carries `eventType`; receivers ignore unknown fields and unknown event types.
 */

/** Fields every stream or socket event has. */
export interface StreamEventBase {
  /** The event name, snake_case. */
  eventType: string;
  /** Any field this version does not type. */
  [key: string]: unknown;
}

/** `run_accepted`: the first chat-stream event, addressing the run. */
export interface RunAcceptedEvent extends StreamEventBase {
  eventType: "run_accepted";
  runId: string;
  sessionId: string;
}

/** `approval_requested`: a tool call waits for a decision. */
export interface ApprovalRequestedEvent extends StreamEventBase {
  eventType: "approval_requested";
  runId: string;
  sessionId: string;
  toolCallId: string;
  toolName: string;
  arguments: unknown;
  toolAutoApproveSeconds?: number;
  /** The approval-rule pattern an `always-pattern` answer saves, or null when the tool has none (MCP tools). */
  suggestedPattern?: string | null;
  /** The approval rule that asked for this prompt (`#2 ask read_file ".env*" (user)`), or null when none did. */
  matchedRule?: string | null;
}

/** `approval_resolved`: the pending approval was decided (`y`, `always`, `always-tool`, `always-pattern[:<glob>]`, or `n`). */
export interface ApprovalResolvedEvent extends StreamEventBase {
  eventType: "approval_resolved";
  runId: string;
  sessionId: string;
  toolCallId: string;
  decision: string;
}

/** One choice of an `ask_user` question. */
export interface AskUserOption {
  label: string;
  description?: string;
}

/**
 * What an `ask_user` question asks for: `choice` (the default; pick among the options, several when `multiSelect`)
 * or `confirm` (a yes/no question; the server supplies the options `Yes` and `No`, and `multiSelect` is false).
 */
export type AskUserKind = "choice" | "confirm";

/** `ask_user`: the model asked the user a question and the run waits. */
export interface AskUserEvent extends StreamEventBase {
  eventType: "ask_user";
  runId: string;
  sessionId: string;
  questionId: string;
  question: string;
  /** Absent from servers older than 3.0; treat that as `choice`. */
  kind?: AskUserKind;
  options: AskUserOption[];
  multiSelect: boolean;
  allowOther: boolean;
  allowSkip: boolean;
  timeoutSeconds: number;
}

/** `turn_completed`: terminal chat-stream event; the turn was saved to the session. */
export interface TurnCompletedEvent extends StreamEventBase {
  eventType: "turn_completed";
  role: string;
  /** The session id. */
  id: string;
  content: string;
  endpoint?: string;
  model?: string;
  stats?: { ttftMs?: number; streamingMs?: number; totalMs?: number; inputTokens?: number; outputTokens?: number; totalTokens?: number };
}

/** `run_canceled`: terminal chat-stream event. */
export interface RunCanceledEvent extends StreamEventBase {
  eventType: "run_canceled";
  runId: string;
  sessionId: string;
}

/** `server_connected`: sent once after a socket authenticates. */
export interface ServerConnectedEvent extends StreamEventBase {
  eventType: "server_connected";
  product: string;
  version: string;
}

/** `sessions_changed`: the conversation list changed (socket, `all` subscription). */
export interface SessionsChangedEvent extends StreamEventBase {
  eventType: "sessions_changed";
  sessionId: string;
}

/** `transcript_changed`: a session's transcript changed outside a streamed run (socket, session subscription). */
export interface TranscriptChangedEvent extends StreamEventBase {
  eventType: "transcript_changed";
  sessionId: string;
}

/** `endpoints_changed`: `endpoints.json` changed on disk (socket, `all` subscription). Never carries values. */
export interface EndpointsChangedEvent extends StreamEventBase {
  eventType: "endpoints_changed";
  /** `changed`, `removed`, or `invalid`. */
  change: string;
  /** Always `file` for now. */
  origin: string;
  endpointIds: string[];
}

/** `config_changed`: another configuration file changed on disk (socket, `all` subscription). */
export interface ConfigChangedEvent extends StreamEventBase {
  eventType: "config_changed";
  /** `changed` or `removed`. */
  change: string;
  /** `settings`, `mcpServers`, `prompts`, `subagents`, `hooks`, `keybindings`, `pricing`, or `skills`. */
  section: string;
  file: string;
  recordIds?: string[];
}

/**
 * An `error` that is not a run envelope: a terminal chat-stream failure or a socket error frame. Run error envelopes
 * carry `contractVersion` and `errorCode` instead, and the run may continue after one.
 */
export interface StreamErrorEvent extends StreamEventBase {
  eventType: "error";
  code: string;
  message: string;
  requestId?: string;
  reason?: string;
}

/** Anything the chat stream emits. */
export type ChatStreamEvent =
  | MuxEvent
  | RunAcceptedEvent
  | ApprovalRequestedEvent
  | AskUserEvent
  | TurnCompletedEvent
  | RunCanceledEvent
  | StreamErrorEvent
  | StreamEventBase;

/** Anything the `/v3.0/ws` socket sends. */
export type SocketEvent =
  | MuxEvent
  | ServerConnectedEvent
  | SessionsChangedEvent
  | TranscriptChangedEvent
  | EndpointsChangedEvent
  | ConfigChangedEvent
  | ApprovalRequestedEvent
  | ApprovalResolvedEvent
  | AskUserEvent
  | StreamErrorEvent
  | StreamEventBase;

/** True for the events that end a chat stream. */
export function isTerminalChatEvent(event: { eventType: string; contractVersion?: unknown }): boolean {
  return event.eventType === "turn_completed" || event.eventType === "run_canceled" || (event.eventType === "error" && event.contractVersion === undefined);
}
