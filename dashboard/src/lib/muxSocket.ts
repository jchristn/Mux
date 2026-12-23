/**
 * The dashboard's live-update socket (`WEBSOCKETS_API.md`): one `/v3.0/ws` connection per tab, opened with a
 * single-use ticket and subscribed with `all: true`, so configuration, endpoint, and session list changes arrive as
 * they happen. Reconnects with exponential backoff; host agnostic (the socket factory is injected).
 */

/** The subset of WebSocket the client needs, so tests can supply one. */
export interface SocketLike {
  onopen: ((event: unknown) => void) | null;
  onmessage: ((event: { data: unknown }) => void) | null;
  onclose: ((event: { code: number; reason?: string }) => void) | null;
  onerror: ((event: unknown) => void) | null;
  close(code?: number, reason?: string): void;
  send(data: string): void;
}

export type SocketState = 'connecting' | 'open' | 'closed';

/** A server frame the dashboard reacts to. */
export interface MuxEvent {
  eventType: string;
  /** `config_changed`: the settings area (`settings`, `mcpServers`, `prompts`, ...). */
  section?: string;
  file?: string;
  change?: string;
  sessionId?: string;
  recordIds?: string[];
  endpointIds?: string[];
  [key: string]: unknown;
}

export interface MuxSocketOptions {
  /** The URL to connect to, with a fresh ticket. */
  getUrl: () => Promise<string>;
  socketFactory: (url: string) => SocketLike;
  onEvent: (event: MuxEvent) => void;
  onStateChange?: (state: SocketState) => void;
  /** A refused upgrade (close 1008): the session may have ended. Reconnecting continues. */
  onRefused?: () => void;
  setTimer?: (fn: () => void, ms: number) => unknown;
  clearTimer?: (handle: unknown) => void;
  /** Reconnect backoff cap in milliseconds. Default 30000. */
  maxDelayMs?: number;
}

/** Frames that change what a list shows. */
export const LIST_EVENTS = new Set(['config_changed', 'endpoints_changed', 'sessions_changed', 'transcript_changed']);

export class MuxSocket {
  private readonly options: MuxSocketOptions;
  private socket: SocketLike | null = null;
  private attempt = 0;
  private timer: unknown = null;
  private stopped = true;
  private state: SocketState = 'closed';

  constructor(options: MuxSocketOptions) {
    this.options = options;
  }

  get connectionState(): SocketState {
    return this.state;
  }

  start(): void {
    if (!this.stopped) return;
    this.stopped = false;
    void this.connect();
  }

  stop(): void {
    this.stopped = true;
    if (this.timer !== null) {
      (this.options.clearTimer ?? ((h) => clearTimeout(h as ReturnType<typeof setTimeout>)))(this.timer);
      this.timer = null;
    }
    const socket = this.socket;
    this.socket = null;
    if (socket) {
      socket.onclose = null;
      socket.close(1000, 'client stopped');
    }
    this.setState('closed');
  }

  private setState(state: SocketState): void {
    if (this.state === state) return;
    this.state = state;
    this.options.onStateChange?.(state);
  }

  private async connect(): Promise<void> {
    if (this.stopped) return;
    this.setState('connecting');
    let socket: SocketLike;
    try {
      const url = await this.options.getUrl();
      if (this.stopped) return;
      socket = this.options.socketFactory(url);
    } catch {
      this.scheduleReconnect();
      return;
    }
    this.socket = socket;
    socket.onopen = () => {
      this.setState('open');
      try {
        socket.send(JSON.stringify({ action: 'subscribe', all: true }));
      } catch {
        // The close handler reconnects.
      }
    };
    socket.onmessage = (message) => {
      // An upgrade can succeed and still be refused by a close right after it, so the first accepted frame, not the
      // open, ends the backoff.
      if (isAcceptedFrame(message.data)) this.attempt = 0;
      const event = parseMuxEvent(message.data);
      if (event) this.options.onEvent(event);
    };
    socket.onerror = () => {
      // The close event follows and drives reconnection.
    };
    socket.onclose = (event) => {
      if (this.socket !== socket) return;
      this.socket = null;
      this.setState('closed');
      if (event.code === 1008) this.options.onRefused?.();
      this.scheduleReconnect();
    };
  }

  private scheduleReconnect(): void {
    if (this.stopped) return;
    this.attempt++;
    const delay = Math.min(this.options.maxDelayMs ?? 30_000, 1000 * Math.pow(2, Math.min(this.attempt - 1, 10)));
    const setTimer = this.options.setTimer ?? ((fn, ms) => setTimeout(fn, ms));
    this.timer = setTimer(() => {
      this.timer = null;
      void this.connect();
    }, delay);
  }
}

/** True for any JSON object frame except an `error`: the server (`server_connected` first) accepted the socket. */
export function isAcceptedFrame(data: unknown): boolean {
  if (typeof data !== 'string') return false;
  try {
    const parsed = JSON.parse(data) as { eventType?: unknown } | null;
    return !!parsed && typeof parsed === 'object' && parsed.eventType !== 'error';
  } catch {
    return false;
  }
}

/** Parse one frame; anything that is not a JSON object with an `eventType` returns null. */
export function parseMuxEvent(data: unknown): MuxEvent | null {
  if (typeof data !== 'string') return null;
  try {
    const parsed = JSON.parse(data) as { eventType?: unknown } | null;
    if (!parsed || typeof parsed !== 'object' || typeof parsed.eventType !== 'string') return null;
    return parsed as MuxEvent;
  } catch {
    return null;
  }
}
