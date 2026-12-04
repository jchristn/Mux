import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, api, chatApi, sessionApi, type ChatMessageDto, type ChatStreamRequest } from '../../api';
import type { SocketLike } from '../../lib/muxSocket';
import { applyFrame, endRun, fromTranscript, initialState, nextId, setItem, type ChatItem, type ChatState } from './chatModel';
import { SessionSocket } from './sessionSocket';
import { readFrames, type StreamFrame } from './sse';

/** What a turn sends besides the typed text. */
export interface TurnOptions {
  endpoint: string;
  workingDirectory: string;
  planMode: boolean;
  autoApprove: boolean;
  /** Names of files attached from this computer, shown on the user's bubble. */
  files?: string[];
}

/** The text a user turn shows (`display`) and the prompt it sends (`prompt`, with attached file blocks). */
export interface Prompt {
  display: string;
  prompt: string;
}

/**
 * The chat page's run controller: the transcript state, the open session, streaming a turn, stopping it, and
 * mirroring runs other surfaces start in the same session (session WebSocket).
 */
export function useChat() {
  const [state, setStateRaw] = useState<ChatState>(initialState);
  const [sessionId, setSessionId] = useState('');
  const [workingDirectory, setWorkingDirectory] = useState('');
  const [title, setTitle] = useState('');
  const [loadingSession, setLoadingSession] = useState(false);
  const [sessionError, setSessionError] = useState<unknown>(null);
  const stateRef = useRef(state);
  const history = useRef<ChatMessageDto[]>([]);
  const ownRuns = useRef(new Set<string>());
  const abort = useRef<AbortController | null>(null);
  const streaming = useRef(false);
  const lastTurn = useRef<{ prompt: Prompt; options: TurnOptions } | null>(null);

  const setState = useCallback((change: (s: ChatState) => ChatState) => {
    setStateRaw((previous) => {
      const next = change(previous);
      stateRef.current = next;
      return next;
    });
  }, []);

  /** Load a saved conversation's transcript; it becomes the history the next turn sends. */
  const loadSession = useCallback(
    async (id: string, quiet = false) => {
      if (!quiet) {
        setLoadingSession(true);
        setSessionError(null);
      }
      try {
        const detail = await chatApi.session(api, id);
        // A quiet reload (another surface saved a turn) redraws only when the saved transcript changed, so the
        // page's own just-saved turn keeps its local notes and card states.
        const unchanged = quiet && sameTranscript(history.current, detail.messages);
        history.current = detail.messages;
        setSessionId(detail.id);
        setWorkingDirectory(detail.workingDirectory || '');
        setTitle(detail.title || '');
        if (!unchanged) setState((s) => ({ ...s, items: fromTranscript(detail.messages) }));
        return detail;
      } catch (error) {
        if (!quiet) setSessionError(error);
        return null;
      } finally {
        if (!quiet) setLoadingSession(false);
      }
    },
    [setState],
  );

  /** Start an empty conversation. */
  const reset = useCallback(() => {
    history.current = [];
    lastTurn.current = null;
    setSessionId('');
    setWorkingDirectory('');
    setTitle('');
    setSessionError(null);
    setState(() => initialState);
  }, [setState]);

  const pushItem = useCallback((item: ChatItem) => setState((s) => ({ ...s, items: [...s.items, item] })), [setState]);

  /** Stream one turn. Resolves when the stream ends; returns the session id the server used. */
  const send = useCallback(
    async (prompt: Prompt, options: TurnOptions): Promise<string> => {
      if (streaming.current) return sessionId;
      streaming.current = true;
      lastTurn.current = { prompt, options };
      const controller = new AbortController();
      abort.current = controller;
      pushItem({ kind: 'user', id: nextId('u'), text: prompt.display, files: options.files });
      setState((s) => ({ ...s, run: { runId: '', sessionId, mirrored: false } }));
      const body: ChatStreamRequest = {
        endpoint: options.endpoint,
        id: sessionId || undefined,
        workingDirectory: sessionId ? undefined : options.workingDirectory.trim() || undefined,
        messages: [...history.current, { role: 'user', content: prompt.prompt }],
        planMode: options.planMode,
        autoApproveTools: options.autoApprove,
        askUser: true,
      };
      let runId = '';
      let session = sessionId;
      let completed = false;
      let canceled = false;
      try {
        const response = await chatApi.stream(api, body, controller.signal);
        if (!response.ok) {
          const error = await toApiError(response);
          pushItem({ kind: 'error', id: nextId('e'), runId: '', code: error.code, message: error.message, retryable: true });
          return session;
        }
        await readFrames(response, (frame: StreamFrame) => {
          if (frame.eventType === 'run_accepted') {
            runId = typeof frame.runId === 'string' ? frame.runId : '';
            ownRuns.current.add(runId);
            if (typeof frame.sessionId === 'string' && frame.sessionId) {
              session = frame.sessionId;
              setSessionId(session);
            }
          }
          if (frame.eventType === 'turn_completed') completed = true;
          if (frame.eventType === 'run_canceled') canceled = true;
          setState((s) => applyFrame(s, frame, runId));
        });
      } catch (error) {
        const aborted = error instanceof ApiError && error.code === 'Aborted';
        const name = (error as { name?: string } | null)?.name;
        if (aborted || name === 'AbortError') {
          if (!canceled) pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.stopped' } });
        } else {
          const e = error instanceof ApiError ? error : null;
          pushItem({
            kind: 'error',
            id: nextId('e'),
            runId,
            code: e?.code ?? 'NetworkError',
            message: e?.message ?? String(error),
            retryable: true,
          });
        }
      } finally {
        abort.current = null;
        streaming.current = false;
        setState((s) => endRun(s, runId));
      }
      if (completed && session) {
        // The server saved the turn with its tool calls; resend that history next time, not the visible text.
        try {
          const detail = await chatApi.session(api, session);
          history.current = detail.messages;
          setWorkingDirectory(detail.workingDirectory || '');
          setTitle(detail.title || '');
        } catch {
          history.current = [
            ...history.current,
            { role: 'user', content: prompt.prompt },
            ...assistantText(stateRef.current.items, runId),
          ];
        }
      }
      return session;
    },
    [pushItem, sessionId, setState],
  );

  /** Stop the running turn: ask the server to cancel it, then stop reading if it does not end promptly. */
  const stop = useCallback(() => {
    const run = stateRef.current.run;
    const controller = abort.current;
    if (run?.runId) {
      void chatApi.cancel(api, run.runId).catch(() => undefined);
      if (controller) setTimeout(() => controller.abort(), 2000);
    } else {
      controller?.abort();
    }
  }, []);

  // Mirror the open conversation: runs started on other surfaces, and transcripts saved elsewhere.
  useEffect(() => {
    if (!sessionId) return;
    const socket = new SessionSocket({
      sessionId,
      getUrl: async () => {
        const ticket = await sessionApi.wsTicket(api);
        return api.wsUrl('/v3.0/ws', { ticket: ticket.ticket }, window.location.origin);
      },
      socketFactory: (url) => new WebSocket(url) as unknown as SocketLike,
      onEvent: (event) => {
        if (event.eventType === 'transcript_changed') {
          if (!streaming.current && !stateRef.current.run) void loadSession(sessionId, true);
          return;
        }
        const runId = typeof event.runId === 'string' ? event.runId : '';
        if (!runId || ownRuns.current.has(runId) || streaming.current) return;
        const current = stateRef.current.run;
        if (current && current.runId && current.runId !== runId) return;
        const frame = event as StreamFrame;
        setState((s) => {
          const base = s.run ? s : { ...s, run: { runId, sessionId, mirrored: true } };
          return applyFrame(base, frame, runId);
        });
        if (event.eventType === 'run_completed') {
          setState((s) => endRun(s, runId));
          void loadSession(sessionId, true);
        }
      },
    });
    socket.start();
    return () => socket.stop();
  }, [sessionId, loadSession, setState]);

  return {
    state,
    sessionId,
    title,
    workingDirectory,
    loadingSession,
    sessionError,
    busy: state.run !== null,
    lastTurn,
    send,
    stop,
    reset,
    loadSession,
    pushItem,
    update: (id: string, change: Partial<ChatItem>) => setState((s) => setItem(s, id, change)),
    setWorkingDirectory,
  };
}

/** True when two transcripts hold the same messages (role and content, in order). */
export function sameTranscript(a: ChatMessageDto[], b: ChatMessageDto[]): boolean {
  if (a.length !== b.length) return false;
  return a.every((m, i) => m.role === b[i].role && m.content === b[i].content);
}

function assistantText(items: ChatItem[], runId: string): ChatMessageDto[] {
  const text = items
    .filter((i) => i.kind === 'assistant' && i.runId === runId)
    .map((i) => (i.kind === 'assistant' ? i.text : ''))
    .join('');
  return text ? [{ role: 'assistant', content: text }] : [];
}

async function toApiError(response: Response): Promise<ApiError> {
  let code = 'HttpError' + response.status;
  let message = response.statusText;
  let body: unknown = null;
  try {
    body = JSON.parse(await response.text());
    const parsed = body as { code?: unknown; message?: unknown };
    if (typeof parsed.code === 'string') code = parsed.code;
    if (typeof parsed.message === 'string') message = parsed.message;
  } catch {
    // Not JSON.
  }
  return new ApiError(response.status, code, message, null, body, response.headers.get('X-Request-Id'));
}
