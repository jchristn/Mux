import type { AskUserAnswer } from "./askUser.ts";
import type { MuxHttp } from "./http.ts";
import type { SocketEvent } from "./streamEvents.ts";

/** The subset of the WHATWG `WebSocket` the client uses; browsers, React Native, Node 22+, and the `ws` package fit. */
export interface WebSocketLike {
  readonly readyState: number;
  send(data: string): void;
  close(code?: number, reason?: string): void;
  onopen: ((event: unknown) => void) | null;
  onmessage: ((event: { data: unknown }) => void) | null;
  onclose: ((event: { code: number; reason: string }) => void) | null;
  onerror: ((event: unknown) => void) | null;
}

/**
 * Opens a socket. `headers` is set only for bearer authentication, which needs a factory that can send upgrade
 * headers (Node's `ws` package can; browsers cannot).
 */
export type WebSocketFactory = (url: string, headers?: Record<string, string>) => WebSocketLike;

/** How to open a {@link MuxSocket}. */
export interface MuxSocketOptions {
  /**
   * `ticket` (default without a factory) asks `POST /v3.0/api/ws-tickets` for a one-use ticket and puts it in the URL,
   * which works everywhere. `bearer` sends the API key as an `Authorization` upgrade header and needs a
   * {@link factory} that supports headers (the default with a factory and a key).
   */
  auth?: "ticket" | "bearer";
  /** Opens the socket. Default: the global `WebSocket`. */
  factory?: WebSocketFactory;
  /** Send `subscribe` with `all: true` once connected (list, endpoint, and config changes). */
  all?: boolean;
  /** Subscribe to one run once connected. */
  runId?: string;
  /** Subscribe to every run of one session once connected. */
  sessionId?: string;
}

/** Why a socket closed. */
export interface SocketClose {
  /** The WebSocket close code (1000 when a run-scoped subscription ends, 1008 when authentication failed). */
  code: number;
  /** The close reason, often empty. */
  reason: string;
}

type Handler = (event: SocketEvent) => void;

/** Events kept for the async iterator before the oldest is dropped (the server's own per-subscriber bound). */
const MAX_QUEUED = 1024;

/** A decision for {@link MuxSocket.approve}, as the server's `approve` action accepts it. */
export type ApprovalDecision = "y" | "always" | "always-tool" | "always-pattern" | `always-pattern:${string}` | "n";

/**
 * A connection to `/v3.0/ws`: server frames arrive as typed events (run envelopes, `sessions_changed`,
 * `transcript_changed`, `endpoints_changed`, `config_changed`, `error`), and the client frames are methods. Open one
 * with {@link MuxSocket.connect} or `MuxClient.socket()`.
 */
export class MuxSocket {
  /** Resolves when the socket closes. */
  readonly closed: Promise<SocketClose>;
  private readonly ws: WebSocketLike;
  private readonly handlers = new Map<string, Set<Handler>>();
  private readonly queue: SocketEvent[] = [];
  private readonly waiters: Array<(result: IteratorResult<SocketEvent>) => void> = [];
  private ended = false;

  private constructor(ws: WebSocketLike) {
    this.ws = ws;
    this.closed = new Promise<SocketClose>((resolveClosed) => {
      ws.onclose = (event) => {
        this.ended = true;
        for (const waiter of this.waiters.splice(0)) waiter({ done: true, value: undefined });
        resolveClosed({ code: event?.code ?? 1006, reason: event?.reason ?? "" });
      };
    });
    ws.onmessage = (message) => this.receive(message.data);
  }

  /** The socket URL for a base URL: `http` becomes `ws`, `https` becomes `wss`, and any path prefix is kept. */
  static urlFor(baseUrl: string): string {
    return baseUrl.replace(/^http(s?):\/\//i, (_m, s: string) => "ws" + s + "://").replace(/\/+$/, "") + "/v3.0/ws";
  }

  /**
   * A one-use ticketed `/v3.0/ws` URL (`POST /v3.0/api/ws-tickets`), for callers that open and reconnect the socket
   * themselves. Each URL authenticates one connection; ask again before reconnecting.
   */
  static async ticketUrl(http: MuxHttp): Promise<string> {
    const ticket = await http.request<{ ticket: string }>({ method: "POST", path: "/v3.0/api/ws-tickets" });
    return MuxSocket.urlFor(http.baseUrl) + "?ticket=" + encodeURIComponent(ticket.ticket);
  }

  /** Authenticate, open the socket, wait for it to open, and send the requested subscriptions. */
  static async connect(http: MuxHttp, options: MuxSocketOptions = {}): Promise<MuxSocket> {
    const factory = options.factory ?? defaultFactory();
    const key = await http.apiKey();
    const auth = options.auth ?? (options.factory && key ? "bearer" : "ticket");
    let url: string;
    let headers: Record<string, string> | undefined;
    if (auth === "bearer") {
      url = MuxSocket.urlFor(http.baseUrl);
      headers = await http.authHeaders();
    } else {
      url = await MuxSocket.ticketUrl(http);
    }
    const ws = factory(url, headers);
    const socket = new MuxSocket(ws);
    await new Promise<void>((resolveOpen, rejectOpen) => {
      ws.onopen = () => resolveOpen();
      ws.onerror = (err) => rejectOpen(err instanceof Error ? err : new Error("The /v3.0/ws connection failed."));
      socket.closed.then((c) => rejectOpen(new Error("The /v3.0/ws connection closed (" + c.code + ") before it opened.")));
    });
    ws.onerror = null;
    if (options.all) socket.subscribeAll();
    if (options.runId) socket.subscribeRun(options.runId);
    else if (options.sessionId) socket.subscribeSession(options.sessionId);
    return socket;
  }

  /** Call `handler` for every event of one `eventType`, or every event with `*`. Returns an unsubscribe function. */
  on(eventType: string, handler: Handler): () => void {
    let set = this.handlers.get(eventType);
    if (!set) {
      set = new Set();
      this.handlers.set(eventType, set);
    }
    set.add(handler);
    return () => set.delete(handler);
  }

  /** Iterate every event until the socket closes (events are buffered from the moment the socket opened). */
  [Symbol.asyncIterator](): AsyncIterator<SocketEvent> {
    return {
      next: () => {
        const value = this.queue.shift();
        if (value !== undefined) return Promise.resolve({ done: false, value });
        if (this.ended) return Promise.resolve({ done: true, value: undefined });
        return new Promise((resolveNext) => this.waiters.push(resolveNext));
      },
    };
  }

  /** Receive `sessions_changed`, `endpoints_changed`, and `config_changed` frames. */
  subscribeAll(): void {
    this.send({ action: "subscribe", all: true });
  }

  /** Replay and live-tail one run; the server closes the socket with 1000 when the run ends. */
  subscribeRun(runId: string): void {
    this.send({ action: "subscribe", runId });
  }

  /** Follow every run of a session, now and later, plus its `transcript_changed` frames. */
  subscribeSession(sessionId: string): void {
    this.send({ action: "subscribe", sessionId });
  }

  /**
   * Answer a tool approval: `y` approves once, `always` approves for the session, `always-tool` approves and saves an
   * allow rule for the tool, `always-pattern` (or `always-pattern:<glob>`) approves and saves an allow rule for the
   * frame's suggested pattern (or the glob given), and `n` denies.
   */
  approve(runId: string | undefined, toolCallId: string, decision: ApprovalDecision): void {
    this.send({ action: "approve", runId, toolCallId, decision });
  }

  /** Answer an `ask_user` question with choice labels, free text, or a skip. */
  answer(runId: string | undefined, questionId: string, answer: AskUserAnswer): void {
    this.send({ action: "answer", runId, questionId, ...answer });
  }

  /** Producer path: stream one serialized run envelope of a run this process drives into the hub. */
  publish(frame: { runId: string; sessionId?: string; endpointName?: string; model?: string; frame: string }): void {
    this.send({ action: "publish", ...frame });
  }

  /** Tell the hub the conversation list changed out of band. */
  notify(sessionId: string): void {
    this.send({ action: "notify", sessionId });
  }

  /** Tell the hub a session's transcript was persisted without a streamed run. */
  notifyTranscript(sessionId: string): void {
    this.send({ action: "notify_transcript", sessionId });
  }

  /** Send any client frame. */
  send(frame: { action: string } & Record<string, unknown>): void {
    this.ws.send(JSON.stringify(frame));
  }

  /** Close the socket. Closing never cancels a run. */
  close(code = 1000, reason = ""): void {
    this.ws.close(code, reason);
  }

  private receive(data: unknown): void {
    if (typeof data !== "string") return;
    let event: SocketEvent;
    try {
      const parsed: unknown = JSON.parse(data);
      if (!parsed || typeof parsed !== "object" || typeof (parsed as { eventType?: unknown }).eventType !== "string") return;
      event = parsed as SocketEvent;
    } catch {
      return;
    }
    for (const key of [event.eventType, "*"]) {
      for (const handler of this.handlers.get(key) ?? []) handler(event);
    }
    const waiter = this.waiters.shift();
    if (waiter) waiter({ done: false, value: event });
    else {
      this.queue.push(event);
      if (this.queue.length > MAX_QUEUED) this.queue.shift();
    }
  }
}

function defaultFactory(): WebSocketFactory {
  const ctor = (globalThis as { WebSocket?: new (url: string) => WebSocketLike }).WebSocket;
  if (!ctor) throw new Error("No global WebSocket: pass options.factory (for example one built on the ws package).");
  return (url: string) => new ctor(url);
}
