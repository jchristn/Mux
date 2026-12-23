import { useCallback, useEffect, useRef, useState } from 'react';
import { mux, ApiError, type ChatMessage, type ChatStreamRequest } from '../../api';
import type { SocketLike } from '../../lib/muxSocket';
import { applyFrame, endRun, fromTranscript, initialState, nextId, setItem, type ChatItem, type ChatState } from './chatModel';
import { cutLastTurn, lastUserIndex, retryNoticeKey, retryPrompt } from './retry';
import { SessionSocket } from './sessionSocket';
import { classifySteerError, joinQueued, undeliveredTexts, type SteerOutcome } from './steering';
import type { StreamFrame } from './streamFrame';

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
  const history = useRef<ChatMessage[]>([]);
  const ownRuns = useRef(new Set<string>());
  const abort = useRef<AbortController | null>(null);
  const streaming = useRef(false);
  const lastTurn = useRef<{ prompt: Prompt; options: TurnOptions } | null>(null);
  const retrying = useRef(false);
  // "Send now" text the running turn could not take (it ended first): runs as the next prompt.
  const queuedSteering = useRef<string[]>([]);
  const sendRef = useRef<((prompt: Prompt, options: TurnOptions) => Promise<string>) | null>(null);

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
        const detail = await mux.sessions.getSession(id);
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
        for await (const event of mux.chatStream(body, { signal: controller.signal })) {
          const frame = event as unknown as StreamFrame;
          if (frame.eventType === 'run_accepted') {
            runId = typeof frame.runId === 'string' ? frame.runId : '';
            ownRuns.current.add(runId);
            if (typeof frame.sessionId === 'string' && frame.sessionId) {
              session = frame.sessionId;
              setSessionId(session);
            }
          }
          queuedSteering.current.push(...undeliveredTexts(frame));
          if (frame.eventType === 'turn_completed') completed = true;
          if (frame.eventType === 'run_canceled') canceled = true;
          setState((s) => applyFrame(s, frame, runId));
        }
      } catch (error) {
        if ((error as { name?: string } | null)?.name === 'AbortError') {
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
          const detail = await mux.sessions.getSession(session);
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
      const queued = joinQueued(queuedSteering.current.splice(0));
      if (queued && !canceled) {
        // Run what the turn could not take as the next prompt, once this turn's state has settled.
        setTimeout(() => void sendRef.current?.({ display: queued, prompt: queued }, options), 0);
      }
      return session;
    },
    [pushItem, sessionId, setState],
  );
  sendRef.current = send;

  /** "Send now": send text into the running turn. A turn that already ended takes it as the next prompt. */
  const steer = useCallback(
    async (text: string): Promise<SteerOutcome> => {
      const trimmed = text.trim();
      const run = stateRef.current.run;
      if (!trimmed || !run || run.mirrored) return 'failed';
      if (!run.runId) {
        queuedSteering.current.push(trimmed);
        pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.steerQueued' } });
        return 'queued';
      }
      try {
        await mux.chat.steerRun(run.runId, { text: trimmed });
        pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.steerSent' } });
        return 'sent';
      } catch (error) {
        const outcome = classifySteerError(error);
        if (outcome === 'queued') {
          if (streaming.current) queuedSteering.current.push(trimmed);
          else if (lastTurn.current) void send({ display: trimmed, prompt: trimmed }, lastTurn.current.options);
          pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.steerQueued' } });
        } else {
          const message = error instanceof Error ? error.message : String(error);
          pushItem({ kind: 'notice', id: nextId('n'), tone: 'warning', text: { key: 'chat.steerFailed', values: { message } } });
        }
        return outcome;
      }
    },
    [pushItem, send],
  );

  /**
   * Retry the last turn (`/retry [text]` and the Retry button): the server cuts it off the saved conversation and
   * restores its files in a git work tree, then the prompt (or `edited`) runs again. A conversation that was never
   * saved rewinds locally. Resolves false when there is no turn to retry.
   */
  const retryTurn = useCallback(
    async (edited: string, options: TurnOptions): Promise<boolean> => {
      if (streaming.current || retrying.current) return false;
      const last = lastTurn.current?.prompt ?? null;
      if (!sessionId) {
        const text = edited.trim();
        if (lastUserIndex(stateRef.current.items) < 0 || (!last && !text)) return false;
        setState((s) => ({ ...s, items: cutLastTurn(s.items) }));
        void send(text ? { display: text, prompt: text } : (last as Prompt), options);
        return true;
      }
      retrying.current = true;
      try {
        const result = await mux.sessions.retrySession(sessionId, { prompt: edited.trim() || null, restoreFiles: true });
        history.current = result.messages;
        setState((s) => ({ ...s, items: fromTranscript(result.messages) }));
        const notice = retryNoticeKey(result);
        if (notice) pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: notice } });
        void send(retryPrompt(result, edited, last), options);
        return true;
      } catch (error) {
        if (error instanceof ApiError && error.status === 409 && /no turn/i.test(error.message)) return false;
        throw error;
      } finally {
        retrying.current = false;
      }
    },
    [pushItem, send, sessionId, setState],
  );

  /** Stop the running turn: ask the server to cancel it, then stop reading if it does not end promptly. */
  const stop = useCallback(() => {
    const run = stateRef.current.run;
    const controller = abort.current;
    if (run?.runId) {
      void mux.runs.cancelRun(run.runId).catch(() => undefined);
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
      getUrl: () => mux.socketUrl(),
      socketFactory: (url) => new WebSocket(url) as unknown as SocketLike,
      onEvent: (event) => {
        if (event.eventType === 'transcript_changed' || event.eventType === 'session_rewound') {
          // A rewind elsewhere makes the page's last turn stale; this page's own retry is already redrawing.
          if (streaming.current || retrying.current || stateRef.current.run) return;
          if (event.eventType === 'session_rewound') lastTurn.current = null;
          void loadSession(sessionId, true);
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
    retryTurn,
    steer,
    stop,
    reset,
    loadSession,
    pushItem,
    update: (id: string, change: Partial<ChatItem>) => setState((s) => setItem(s, id, change)),
    setWorkingDirectory,
  };
}

/** True when two transcripts hold the same messages (role and content, in order). */
export function sameTranscript(a: ChatMessage[], b: ChatMessage[]): boolean {
  if (a.length !== b.length) return false;
  return a.every((m, i) => m.role === b[i].role && m.content === b[i].content);
}

function assistantText(items: ChatItem[], runId: string): ChatMessage[] {
  const text = items
    .filter((i) => i.kind === 'assistant' && i.runId === runId)
    .map((i) => (i.kind === 'assistant' ? i.text : ''))
    .join('');
  return text ? [{ role: 'assistant', content: text }] : [];
}
