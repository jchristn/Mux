/**
 * One event of the chat stream (`POST /v3.0/api/chat/stream`, read by `@mux/sdk`'s `mux.chatStream`) as the chat model
 * consumes it: the JSON payload with its `eventType`.
 */
export interface StreamFrame {
  eventType: string;
  [key: string]: unknown;
}
