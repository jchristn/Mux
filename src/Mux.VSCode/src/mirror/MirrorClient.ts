/**
 * A WebSocket client that live-mirrors a run happening on a mux server (started by another surface: the
 * desktop app's embedded server, the web dashboard, or a `mux serve`) into the editor. It connects to the
 * server's `/v3.0/ws` bridge through the SDK's `MuxSocket`, subscribes by session id, and translates each
 * canonical envelope frame into a {@link MirrorEvent} via the pure {@link mirrorEventFromEnvelope} mapper. Uses
 * the `ws` package because the VS Code extension host's Node runtime has no stable global WebSocket.
 */

import { MuxHttp, MuxSocket, type SocketEvent, type WebSocketFactory, type WebSocketLike } from '@mux/sdk/rest';
import type WebSocket from 'ws';
import { ConfigChangeEvent, configChangeFromFrame } from '../api/configEvents';
import { MirrorEvent, mirrorEventFromEnvelope } from '../api/mirror';

/** Callbacks for a mirror session. */
export interface MirrorHandlers {
    /** A render event arrived. */
    onEvent: (event: MirrorEvent) => void;

    /** A transport or server error occurred (the session ends after this). */
    onError: (message: string) => void;

    /** The socket closed (run ended, server closed, or {@link MirrorClient.stop} was called). */
    onClose: () => void;

    /** The hub reported a conversation-list change (only in `all` mode). Refresh the list. */
    onSessionsChanged?: (sessionId: string) => void;

    /** The subscribed session's persisted transcript changed (a turn was appended by any surface, including
     * one that did not stream a run through this hub). Reload the open transcript. */
    onTranscriptChanged?: () => void;

    /** The subscribed session's conversation was cut back by a rewind (`session_rewound`: `/retry` or
     * `/undo --conversation` on any surface). Replace the open transcript. */
    onSessionRewound?: () => void;

    /** The hub reported a configuration change (`endpoints_changed` or `config_changed`; only in `all` mode).
     * Reload what shows that configuration. */
    onConfigChanged?: (event: ConfigChangeEvent) => void;
}

/** Live-mirrors a session's run over the mux WebSocket bridge. */
export class MirrorClient {
    private readonly baseUrl: string;
    private readonly apiKey: string | null;
    private socket: MuxSocket | undefined;
    private stopped = false;
    private sessionId = '';
    private all = false;
    private handlers: MirrorHandlers | undefined;

    /**
     * Creates a mirror client.
     *
     * @param baseUrl The server base URL (for example `http://127.0.0.1:8710`).
     * @param apiKey The bearer API key, or null when the server runs without one.
     */
    public constructor(baseUrl: string, apiKey: string | null) {
        this.baseUrl = baseUrl.replace(/\/+$/, '');
        this.apiKey = apiKey;
    }

    /**
     * Opens the socket and subscribes to a session's live run, reconnecting automatically if the hub is not
     * yet listening or the socket drops. Call once per client; {@link stop} ends it for good.
     *
     * @param sessionId The session to mirror.
     * @param handlers Event/error/close callbacks. `onClose` fires only when finally stopped, not on a
     * transient reconnect.
     */
    public start(sessionId: string, handlers: MirrorHandlers): void {
        this.stopped = false;
        this.all = false;
        this.sessionId = sessionId;
        this.handlers = handlers;
        this.connect();
    }

    /**
     * Subscribes to global conversation-list changes (reconnecting like {@link start}). `handlers.onSessionsChanged`
     * fires whenever the hub reports a list change so the caller can refresh its session list.
     *
     * @param handlers Callbacks; only `onSessionsChanged` and `onConfigChanged` are used in this mode.
     */
    public startAll(handlers: MirrorHandlers): void {
        this.stopped = false;
        this.all = true;
        this.handlers = handlers;
        this.connect();
    }

    private connect(): void {
        if (this.stopped) {
            return;
        }

        // Load `ws` lazily and defensively: it is an optional runtime dependency, so a missing/unbundled copy
        // must degrade to "mirroring unavailable" rather than throw where it could disrupt the caller.
        let WebSocketImpl: typeof WebSocket;
        try {
            // eslint-disable-next-line @typescript-eslint/no-var-requires
            WebSocketImpl = require('ws') as typeof WebSocket;
        } catch {
            this.handlers?.onError('Live mirroring is unavailable (the ws module could not be loaded).');
            this.handlers?.onClose();
            return;
        }

        // The SDK socket authenticates with the key as an upgrade header (never in the URL, where proxies and
        // request logs would record it) and sends the subscription once open.
        const factory: WebSocketFactory = (url, headers) => new WebSocketImpl(url, { headers }) as unknown as WebSocketLike;
        const http = new MuxHttp({ baseUrl: this.baseUrl, apiKey: this.apiKey ?? undefined });
        MuxSocket.connect(http, { auth: 'bearer', factory, all: this.all, sessionId: this.all ? undefined : this.sessionId })
            .then((socket) => {
                if (this.stopped) {
                    socket.close();
                    return;
                }

                this.socket = socket;
                socket.on('*', (event) => this.dispatch(event));
                void socket.closed.then(() => this.reconnectOrClose());
            })
            .catch(() => this.reconnectOrClose());
    }

    private reconnectOrClose(): void {
        this.socket = undefined;
        if (this.stopped) {
            this.handlers?.onClose();
        } else {
            // Hub not ready yet, or the socket dropped: retry so the subscription self-heals.
            setTimeout(() => this.connect(), 2000);
        }
    }

    private dispatch(event: SocketEvent): void {
        const obj = event as Record<string, unknown>;
        if (obj.eventType === 'error') {
            this.handlers?.onError(typeof obj.message === 'string' ? obj.message : 'The mirror subscription was rejected.');
            return;
        }

        if (obj.eventType === 'sessions_changed') {
            this.handlers?.onSessionsChanged?.(typeof obj.sessionId === 'string' ? obj.sessionId : '');
            return;
        }

        if (obj.eventType === 'session_rewound') {
            this.handlers?.onSessionRewound?.();
            return;
        }

        if (obj.eventType === 'transcript_changed') {
            this.handlers?.onTranscriptChanged?.();
            return;
        }

        const configChange = configChangeFromFrame(obj);
        if (configChange) {
            this.handlers?.onConfigChanged?.(configChange);
            return;
        }

        const mirrored = mirrorEventFromEnvelope(event);
        if (mirrored) {
            this.handlers?.onEvent(mirrored);
        }
    }

    /** Closes the socket and stops reconnecting. Idempotent. */
    public stop(): void {
        this.stopped = true;
        try {
            this.socket?.close();
        } catch {
            // Best-effort.
        }
        this.socket = undefined;
    }
}
