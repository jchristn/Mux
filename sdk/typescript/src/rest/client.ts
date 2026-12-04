import { type AskUserAnswer, askUserAnswerBody } from "./askUser.ts";
import { MuxApis } from "./generated/apis.ts";
import type { ChatRequest, RunPromptReply } from "./generated/index.ts";
import { MuxHttp, type MuxHttpOptions, type RequestBody, type RequestOptions } from "./http.ts";
import { MuxSocket, type MuxSocketOptions } from "./socket.ts";
import { readSse } from "./sse.ts";
import { type AskUserEvent, type ChatStreamEvent, isTerminalChatEvent } from "./streamEvents.ts";

/**
 * The typed client for the mux `/v3.0` REST API, WebSocket, and chat stream. Operation groups are properties named
 * after the OpenAPI tags (`client.sessions.listSessions()`, `client.endpoints.patchEndpoint(id, body)`), each method
 * named by its operationId. Uses only `fetch` and `WebSocket`, so it runs in browsers, React Native, VS Code, and
 * Node.
 *
 * ```ts
 * const mux = new MuxClient({ baseUrl: "http://127.0.0.1:8710", apiKey: "mux_..." });
 * const page = await mux.sessions.listSessions({ pageSize: 50, sortBy: "updatedUtc", sortDir: "desc" });
 * for await (const event of mux.chatStream({ endpoint: "local", messages: [{ role: "user", content: "hi" }] })) { ... }
 * ```
 */
export class MuxClient extends MuxApis {
  /** The transport, for calls the generated groups do not cover. */
  readonly http: MuxHttp;

  /** Bind to one server. */
  constructor(options: MuxHttpOptions = {}) {
    const http = new MuxHttp(options);
    super(http);
    this.http = http;
  }

  /**
   * Run a chat turn and stream its events (`POST /v3.0/api/chat/stream`): `run_accepted` first, then the run
   * envelopes, `approval_requested` and `ask_user` prompts, and a terminal `turn_completed`, `run_canceled`, or
   * `error`. Aborting `options.signal` stops reading; cancel the run itself with `runs.cancelRun(runId)`. A request
   * the server refuses throws {@link ApiError} before the first event.
   */
  async *chatStream(body: RequestBody<ChatRequest>, options?: RequestOptions): AsyncGenerator<ChatStreamEvent, void, undefined> {
    const response = await this.http.send({ method: "POST", path: "/v3.0/api/chat/stream", body, accept: "text/event-stream" }, options);
    for await (const message of readSse(response)) {
      if (message.data.length === 0) continue;
      let event: ChatStreamEvent;
      try {
        event = JSON.parse(message.data) as ChatStreamEvent;
      } catch {
        continue;
      }
      if (typeof event !== "object" || event === null) continue;
      if (typeof event.eventType !== "string") event = { ...(event as object), eventType: message.event } as ChatStreamEvent;
      yield event;
      if (isTerminalChatEvent(event as { eventType: string; contractVersion?: unknown })) return;
    }
  }

  /**
   * Answer an `ask_user` question from the chat stream or the socket
   * (`POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`): option labels, free text, or `{ skip: true }` to
   * dismiss. For a `confirm` question send {@link confirmAnswer} (the wire labels `Yes` and `No`).
   */
  answerQuestion(event: Pick<AskUserEvent, "runId" | "questionId">, answer: AskUserAnswer, options?: RequestOptions): Promise<RunPromptReply> {
    return this.chat.answerRunQuestion(event.runId, event.questionId, askUserAnswerBody(event, answer), options);
  }

  /**
   * The server's OpenAPI 3.1 document (`GET /openapi.json`, which needs no key), as parsed JSON. The operation groups
   * are generated from it; an API explorer reads it to list the routes.
   */
  openApiDocument(options?: RequestOptions): Promise<Record<string, unknown>> {
    return this.http.request<Record<string, unknown>>({ method: "GET", path: "/openapi.json" }, options);
  }

  /** A one-use ticketed `/v3.0/ws` URL for a caller that opens and reconnects the socket itself (see {@link MuxSocket.ticketUrl}). */
  socketUrl(): Promise<string> {
    return MuxSocket.ticketUrl(this.http);
  }

  /** Open `/v3.0/ws` (see {@link MuxSocketOptions} for authentication and subscriptions). */
  socket(options?: MuxSocketOptions): Promise<MuxSocket> {
    return MuxSocket.connect(this.http, options);
  }
}
