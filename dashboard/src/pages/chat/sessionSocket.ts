/**
 * A session-scoped event socket (`{ action: "subscribe", sessionId }`, WEBSOCKETS_API.md section 5): every run of
 * the open conversation, whichever surface started it, plus `transcript_changed` when another surface saves a turn.
 * The app-wide socket (EventsContext) subscribes with `all: true` only, so the chat page keeps its own.
 */
import { isAcceptedFrame, parseMuxEvent, type MuxEvent, type SocketLike } from '../../lib/muxSocket';

export interface SessionSocketOptions {
  sessionId: string;
  getUrl: () => Promise<string>;
  socketFactory: (url: string) => SocketLike;
  onEvent: (event: MuxEvent) => void;
  setTimer?: (fn: () => void, ms: number) => unknown;
  clearTimer?: (handle: unknown) => void;
}

/** Connects, subscribes to one session, and reconnects with backoff (1 s doubling to 30 s) until stopped. */
export class SessionSocket {
  private readonly options: SessionSocketOptions;
  private socket: SocketLike | null = null;
  private timer: unknown = null;
  private attempt = 0;
  private stopped = false;

  constructor(options: SessionSocketOptions) {
    this.options = options;
  }

  start(): void {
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
  }

  private async connect(): Promise<void> {
    if (this.stopped) return;
    let socket: SocketLike;
    try {
      const url = await this.options.getUrl();
      if (this.stopped) return;
      socket = this.options.socketFactory(url);
    } catch {
      this.retry();
      return;
    }
    this.socket = socket;
    socket.onopen = () => {
      try {
        socket.send(JSON.stringify({ action: 'subscribe', sessionId: this.options.sessionId }));
      } catch {
        // The close handler reconnects.
      }
    };
    socket.onmessage = (message) => {
      if (isAcceptedFrame(message.data)) this.attempt = 0;
      const event = parseMuxEvent(message.data);
      if (event) this.options.onEvent(event);
    };
    socket.onerror = () => {
      // The close event follows.
    };
    socket.onclose = () => {
      if (this.socket !== socket) return;
      this.socket = null;
      this.retry();
    };
  }

  private retry(): void {
    if (this.stopped) return;
    this.attempt++;
    const delay = Math.min(30_000, 1000 * Math.pow(2, Math.min(this.attempt - 1, 10)));
    const setTimer = this.options.setTimer ?? ((fn, ms) => setTimeout(fn, ms));
    this.timer = setTimer(() => {
      this.timer = null;
      void this.connect();
    }, delay);
  }
}
