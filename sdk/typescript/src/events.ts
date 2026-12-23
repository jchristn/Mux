/**
 * The canonical run event envelopes mux emits: one line of `mux print --output-format jsonl`, one frame of a run on
 * the `/v3.0/ws` socket, and one run event of the `/v3.0/api/chat/stream` Server-Sent Events stream share these
 * shapes byte for byte. Shared by the JSONL driver and the REST client; no runtime code.
 */
/** Common fields present on every JSONL event. */
export interface MuxEventBase {
  contractVersion: number;
  eventType: string;
  timestampUtc: string;
}

/** The `run_started` event: effective runtime and capability metadata for the run. */
export interface RunStartedEvent extends MuxEventBase {
  eventType: "run_started";
  runId: string;
  sessionId: string;
  endpointName: string;
  adapterType: string;
  baseUrl: string;
  model: string;
  commandName: string;
  approvalPolicy: string;
  workingDirectory: string;
  maxIterations: number;
  toolsEnabled: boolean;
  sandboxPosture: string;
  mcp: { supported: boolean; configured: boolean; serverCount: number };
}

/** A chunk of assistant-visible text. */
export interface AssistantTextEvent extends MuxEventBase {
  eventType: "assistant_text";
  text: string;
}

/** A tool call proposed by the model. */
export interface ToolCallProposedEvent extends MuxEventBase {
  eventType: "tool_call_proposed";
  toolCall: { id: string; name: string; arguments: unknown };
}

/** A tool call approved for execution. */
export interface ToolCallApprovedEvent extends MuxEventBase {
  eventType: "tool_call_approved";
  toolCallId: string;
  /** The approval rule that decided the call, for example `#2 allow run_process "dotnet test *" (user)`; absent when none did. */
  matchedRule?: string;
  /** The allow rule an "always allow this tool" or "always allow this pattern" answer saved; absent otherwise. */
  savedRule?: string;
  /** Why saving that rule failed (the call was still approved once); absent otherwise. */
  saveError?: string;
}

/** A completed tool call and its result. */
export interface ToolCallCompletedEvent extends MuxEventBase {
  eventType: "tool_call_completed";
  toolCallId: string;
  toolName: string;
  elapsedMs: number;
  result: { toolCallId: string; success: boolean; content: unknown };
}

/** A structured error, with a stable code and failure classification. */
export interface ErrorEvent extends MuxEventBase {
  eventType: "error";
  code: string;
  errorCode: string;
  message: string;
  failureCategory?: string;
}

/** A periodic progress heartbeat carrying the current step number. */
export interface HeartbeatEvent extends MuxEventBase {
  eventType: "heartbeat";
  stepNumber: number;
}

/** Provider-reported token usage for a run (present on `run_completed` unless `--no-stats` was used). */
export interface MuxUsage {
  /** Prompt/input tokens consumed. */
  inputTokens: number;
  /** Completion/output tokens generated. */
  outputTokens: number;
  /** Total tokens as reported by the provider. */
  totalTokens: number;
  /** mux's own heuristic estimate of the final context size. */
  estimatedTokens: number;
}

/** The terminal event summarizing the run. */
export interface RunCompletedEvent extends MuxEventBase {
  eventType: "run_completed";
  runId: string;
  sessionId: string;
  status: string;
  iterationsCompleted: number;
  toolCallCount: number;
  errorCount: number;
  assistantTextChars: number;
  durationMs: number;
  finalEstimatedTokens: number;
  compactionCount: number;
  /** Token usage; omitted when the run used `--no-stats`. */
  usage?: MuxUsage;
}

/** Any event not otherwise typed (forward-compatible with new event types in a known contract version). */
export interface UnknownEvent extends MuxEventBase {
  [key: string]: unknown;
}

/** The discriminated union of all events mux emits in `jsonl` mode. */
export type MuxEvent =
  | RunStartedEvent
  | AssistantTextEvent
  | ToolCallProposedEvent
  | ToolCallApprovedEvent
  | ToolCallCompletedEvent
  | ErrorEvent
  | HeartbeatEvent
  | RunCompletedEvent
  | UnknownEvent;
