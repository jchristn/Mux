/**
 * The chat transcript as the page shows it, and the pure reducer that folds stream frames into it. Frames come from
 * the chat stream (SSE) and, for runs started elsewhere, from the session WebSocket; both carry the same envelopes.
 */
import type { ChatMessage, ChatMessageDto, ChatStats } from '../../api';
import { parseQuestion, type QuestionKind } from './askModel';
import type { StreamFrame } from './streamFrame';

/** A translated notice: a catalog key under `chat.` plus values. */
export interface NoticeText {
  key: string;
  values?: Record<string, string | number>;
}

export interface TaskItem {
  id: string;
  title: string;
  status: string;
  note?: string | null;
  failureMessage?: string | null;
}

export interface AskOption {
  label: string;
  description: string;
}

export interface Attachment {
  path: string;
  kind: string;
  bytes?: number;
  lines?: number;
  inlined?: boolean;
}

export type ChatItem =
  | { kind: 'user'; id: string; text: string; files?: string[]; steering?: boolean }
  | {
      kind: 'assistant';
      id: string;
      runId: string;
      text: string;
      thinking: string;
      streaming: boolean;
      model?: string;
      stats?: ChatStats | null;
    }
  | {
      kind: 'tool';
      id: string;
      runId: string;
      name: string;
      args: unknown;
      status: 'proposed' | 'running' | 'succeeded' | 'failed';
      result?: unknown;
      elapsedMs?: number;
    }
  | {
      kind: 'approval';
      id: string;
      runId: string;
      toolCallId: string;
      toolName: string;
      args: string;
      seconds: number;
      /** The approval-rule pattern an "always allow this pattern" answer saves, or null when the tool has none. */
      suggestedPattern: string | null;
      /** The approval rule that asked for this prompt, for example `#2 ask read_file ".env*" (user)`, or null. */
      matchedRule: string | null;
      status: 'pending' | 'y' | 'always' | 'always-tool' | 'always-pattern' | 'n' | 'closed';
    }
  | {
      kind: 'question';
      id: string;
      runId: string;
      questionId: string;
      question: string;
      questionKind: QuestionKind;
      options: AskOption[];
      multiSelect: boolean;
      allowOther: boolean;
      allowSkip: boolean;
      status: 'pending' | 'answered' | 'skipped' | 'closed';
      answer?: string;
    }
  | {
      kind: 'plan';
      id: string;
      runId: string;
      plan: string;
      steps: string[];
      executionPrompt: string;
      status: 'pending' | 'accepted' | 'rejected';
    }
  | { kind: 'tasks'; id: string; runId: string; tasks: TaskItem[]; completed: number; total: number }
  | {
      kind: 'attachments';
      id: string;
      runId: string;
      attached: Attachment[];
      skipped: { path: string; reason: string }[];
    }
  | { kind: 'notice'; id: string; tone: 'info' | 'warning'; text: NoticeText }
  | { kind: 'raw'; id: string; text: string }
  | { kind: 'error'; id: string; runId: string; code: string; message: string; retryable: boolean };

/** What the page knows about the active run. */
export interface RunInfo {
  runId: string;
  sessionId: string;
  /** True for a run another surface started (mirrored read-only from the session socket). */
  mirrored: boolean;
}

export interface ChatState {
  items: ChatItem[];
  run: RunInfo | null;
  /** Context window use from the latest `context_status` frame, 0 to 100, or null. */
  contextRemainingPercent: number | null;
  /** The completed reply of the latest `turn_completed`, for the stats command. */
  lastStats: { model: string; stats: ChatStats } | null;
}

export const initialState: ChatState = { items: [], run: null, contextRemainingPercent: null, lastStats: null };

let counter = 0;
/** A local item id. */
export function nextId(prefix: string): string {
  counter++;
  return prefix + '-' + Date.now().toString(36) + '-' + counter;
}

const str = (value: unknown): string => (typeof value === 'string' ? value : '');
const num = (value: unknown): number => (typeof value === 'number' && Number.isFinite(value) ? value : 0);
const bool = (value: unknown): boolean => value === true;

/** Parse JSON tool arguments for display; text that is not JSON is kept as text. */
export function parseArgs(value: unknown): unknown {
  if (typeof value !== 'string') return value;
  try {
    return JSON.parse(value);
  } catch {
    return value;
  }
}

function update<K extends ChatItem['kind']>(
  items: ChatItem[],
  kind: K,
  match: (item: Extract<ChatItem, { kind: K }>) => boolean,
  change: (item: Extract<ChatItem, { kind: K }>) => Extract<ChatItem, { kind: K }>,
): ChatItem[] | null {
  for (let i = items.length - 1; i >= 0; i--) {
    const item = items[i];
    if (item.kind === kind && match(item as Extract<ChatItem, { kind: K }>)) {
      const next = items.slice();
      next[i] = change(item as Extract<ChatItem, { kind: K }>);
      return next;
    }
  }
  return null;
}

/** Append streamed text or thinking to the run's open assistant segment, or start a new one. */
function appendAssistant(items: ChatItem[], runId: string, text: string, thinking: string): ChatItem[] {
  const last = items[items.length - 1];
  if (last && last.kind === 'assistant' && last.runId === runId && last.streaming) {
    const next = items.slice();
    next[next.length - 1] = { ...last, text: last.text + text, thinking: last.thinking + thinking };
    return next;
  }
  return [...items, { kind: 'assistant', id: nextId('a'), runId, text, thinking, streaming: true }];
}

/** Close every open interactive item of a run (pending approvals and questions can no longer be answered). */
function closeRun(items: ChatItem[], runId: string): ChatItem[] {
  return items.map((item) => {
    if (!('runId' in item) || item.runId !== runId) return item;
    if (item.kind === 'assistant' && item.streaming) return { ...item, streaming: false };
    if (item.kind === 'approval' && item.status === 'pending') return { ...item, status: 'closed' };
    if (item.kind === 'question' && item.status === 'pending') return { ...item, status: 'closed' };
    if (item.kind === 'tool' && (item.status === 'proposed' || item.status === 'running'))
      return { ...item, status: 'failed' };
    return item;
  });
}

/** Fold one stream frame into the state. `runId` is the run the frame belongs to when the frame does not say. */
export function applyFrame(state: ChatState, frame: StreamFrame, fallbackRunId: string): ChatState {
  const runId = str(frame.runId) || state.run?.runId || fallbackRunId;
  const items = state.items;
  switch (frame.eventType) {
    case 'run_accepted':
      return { ...state, run: { runId: str(frame.runId), sessionId: str(frame.sessionId), mirrored: false } };
    case 'assistant_text':
      return str(frame.text) ? { ...state, items: appendAssistant(items, runId, str(frame.text), '') } : state;
    case 'assistant_thinking':
      return str(frame.text) ? { ...state, items: appendAssistant(items, runId, '', str(frame.text)) } : state;
    case 'tool_call_proposed': {
      const call = (frame.toolCall ?? {}) as Record<string, unknown>;
      const id = str(call.id) || nextId('t');
      const closed = update(
        items,
        'assistant',
        (a) => a.runId === runId && a.streaming,
        (a) => ({ ...a, streaming: false }),
      );
      const base = closed ?? items;
      if (base.some((i) => i.kind === 'tool' && i.id === id)) return { ...state, items: base };
      return {
        ...state,
        items: [
          ...base,
          { kind: 'tool', id, runId, name: str(call.name), args: parseArgs(call.arguments), status: 'proposed' },
        ],
      };
    }
    case 'tool_call_approved': {
      const next = update(
        items,
        'tool',
        (t) => t.id === str(frame.toolCallId),
        (t) => ({ ...t, status: 'running' }),
      );
      return next ? { ...state, items: next } : state;
    }
    case 'tool_call_completed': {
      const result = (frame.result ?? {}) as Record<string, unknown>;
      const status = result.success === false ? 'failed' : 'succeeded';
      const id = str(frame.toolCallId);
      const next = update(
        items,
        'tool',
        (t) => t.id === id,
        (t) => ({
          ...t,
          status,
          result: result.content,
          elapsedMs: num(frame.elapsedMs),
        }),
      );
      const done = next ?? [
        ...items,
        {
          kind: 'tool',
          id,
          runId,
          name: str(frame.toolName),
          args: null,
          status,
          result: result.content,
          elapsedMs: num(frame.elapsedMs),
        },
      ];
      const settled = update(
        done,
        'approval',
        (a) => a.toolCallId === id && a.status === 'pending',
        (a) => ({ ...a, status: 'closed' }),
      );
      return { ...state, items: settled ?? done };
    }
    case 'approval_requested':
      return {
        ...state,
        items: [
          ...items,
          {
            kind: 'approval',
            id: nextId('ap'),
            runId,
            toolCallId: str(frame.toolCallId),
            toolName: str(frame.toolName),
            args: str(frame.arguments),
            seconds: num(frame.toolAutoApproveSeconds),
            suggestedPattern: typeof frame.suggestedPattern === 'string' && frame.suggestedPattern ? frame.suggestedPattern : null,
            matchedRule: typeof frame.matchedRule === 'string' && frame.matchedRule ? frame.matchedRule : null,
            status: 'pending',
          },
        ],
      };
    case 'ask_user': {
      const parsed = parseQuestion(frame);
      return {
        ...state,
        items: [
          ...items,
          {
            kind: 'question',
            id: nextId('q'),
            runId,
            questionId: str(frame.questionId),
            question: str(frame.question),
            questionKind: parsed.questionKind,
            options: parsed.options,
            multiSelect: parsed.multiSelect,
            allowOther: frame.allowOther !== false,
            allowSkip: frame.allowSkip !== false,
            status: 'pending',
          },
        ],
      };
    }
    case 'plan_proposed':
      return {
        ...state,
        items: [
          ...items,
          {
            kind: 'plan',
            id: nextId('p'),
            runId,
            plan: str(frame.plan) || str(frame.text),
            steps: Array.isArray(frame.steps) ? (frame.steps as unknown[]).map(str) : [],
            executionPrompt: str(frame.executionPrompt) || str(frame.text),
            status: 'pending',
          },
        ],
      };
    case 'task_plan_updated': {
      const tasks = Array.isArray(frame.tasks)
        ? (frame.tasks as Record<string, unknown>[]).map((task) => ({
            id: str(task.id),
            title: str(task.title),
            status: str(task.status),
            note: typeof task.note === 'string' ? task.note : null,
            failureMessage: typeof task.failureMessage === 'string' ? task.failureMessage : null,
          }))
        : [];
      const change = { tasks, completed: num(frame.completedCount), total: num(frame.totalCount) };
      const next = update(
        items,
        'tasks',
        (t) => t.runId === runId,
        (t) => ({ ...t, ...change }),
      );
      return { ...state, items: next ?? [...items, { kind: 'tasks', id: nextId('tp'), runId, ...change }] };
    }
    case 'attachments_resolved': {
      const attached = Array.isArray(frame.attached)
        ? (frame.attached as Record<string, unknown>[]).map((a) => ({
            path: str(a.path),
            kind: str(a.kind),
            bytes: num(a.bytes),
            lines: num(a.lines),
            inlined: bool(a.inlined),
          }))
        : [];
      const skipped = Array.isArray(frame.skipped)
        ? (frame.skipped as Record<string, unknown>[]).map((s) => ({ path: str(s.path), reason: str(s.reason) }))
        : [];
      return { ...state, items: [...items, { kind: 'attachments', id: nextId('at'), runId, attached, skipped }] };
    }
    case 'context_status':
      return { ...state, contextRemainingPercent: Math.max(0, Math.min(100, num(frame.remainingPercent))) };
    case 'context_compacted':
      return {
        ...state,
        items: [
          ...items,
          {
            kind: 'notice',
            id: nextId('n'),
            tone: 'info',
            text: {
              key: 'chat.compacted',
              values: { before: num(frame.messagesBefore), after: num(frame.messagesAfter) },
            },
          },
        ],
      };
    case 'run_steered':
      // A message sent into the running turn reached the model: show it where the model read it.
      return { ...state, items: [...items, { kind: 'user', id: nextId('u'), text: str(frame.text), steering: true }] };
    case 'verify_started':
      return {
        ...state,
        items: [
          ...items,
          {
            kind: 'notice',
            id: nextId('n'),
            tone: 'info',
            text: { key: 'chat.verifyStarted', values: { command: str(frame.command), attempt: num(frame.attempt) } },
          },
        ],
      };
    case 'verify_completed': {
      const outcome = str(frame.outcome);
      const key =
        outcome === 'passed'
          ? 'chat.verifyPassed'
          : outcome === 'handed_back'
            ? 'chat.verifyHandedBack'
            : outcome === 'limit_reached'
              ? 'chat.verifyLimitReached'
              : 'chat.verifyReported';
      const values = { command: str(frame.command), exitCode: num(frame.exitCode), attempt: num(frame.attempt) };
      return {
        ...state,
        items: [
          ...items,
          { kind: 'notice', id: nextId('n'), tone: outcome === 'passed' ? 'info' : 'warning', text: { key, values } },
        ],
      };
    }
    case 'error': {
      const code = str(frame.code) || str(frame.errorCode) || 'UpstreamError';
      const message = str(frame.message);
      const item: ChatItem = { kind: 'error', id: nextId('e'), runId, code, message, retryable: true };
      // The stream repeats a failed run's agent error as its terminal error ("The model backend failed: ...").
      const repeat = items.findIndex(
        (i) => i.kind === 'error' && i.runId === runId && !!i.message && message.endsWith(i.message),
      );
      if (repeat >= 0) {
        const next = items.slice();
        next[repeat] = item;
        return { ...state, items: next };
      }
      return { ...state, items: [...items, item] };
    }
    case 'turn_completed': {
      const stats = (frame.stats ?? null) as ChatStats | null;
      const model = str(frame.model);
      // Errors inside a turn that still completed (a denied tool, a failed call the model recovered from) are warnings.
      let closed = closeRun(items, runId).map((i) =>
        i.kind === 'error' && i.runId === runId ? { ...i, retryable: false } : i,
      );
      const withStats = update(
        closed,
        'assistant',
        (a) => a.runId === runId,
        (a) => ({ ...a, model, stats }),
      );
      if (withStats) closed = withStats;
      else if (str(frame.content)) {
        closed = [
          ...closed,
          {
            kind: 'assistant',
            id: nextId('a'),
            runId,
            text: str(frame.content),
            thinking: '',
            streaming: false,
            model,
            stats,
          },
        ];
      }
      return { ...state, items: closed, run: null, lastStats: stats ? { model, stats } : state.lastStats };
    }
    case 'run_completed': {
      if (str(frame.status) === 'canceled') return { ...state, items: closeRun(items, runId), run: null };
      return state.run?.mirrored ? { ...state, items: closeRun(items, runId), run: null } : state;
    }
    case 'run_canceled':
      return {
        ...state,
        items: [
          ...closeRun(items, runId),
          { kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.stopped' } },
        ],
        run: null,
      };
    case 'run_started':
      if (!state.run) return { ...state, run: { runId, sessionId: str(frame.sessionId), mirrored: true } };
      return state;
    default:
      return state;
  }
}

/** Mark a run finished when its stream ends without a terminal frame. */
export function endRun(state: ChatState, runId: string): ChatState {
  if (!runId) return { ...state, run: null };
  return { ...state, items: closeRun(state.items, runId), run: state.run?.runId === runId ? null : state.run };
}

/** Set an item's status (approval decided, question answered, plan accepted). */
export function setItem(state: ChatState, id: string, change: Partial<ChatItem>): ChatState {
  return { ...state, items: state.items.map((item) => (item.id === id ? ({ ...item, ...change } as ChatItem) : item)) };
}

/** Rebuild the visible transcript from saved messages (`GET /sessions/{id}`). */
export function fromTranscript(messages: ChatMessageDto[]): ChatItem[] {
  const items: ChatItem[] = [];
  const tools = new Map<string, number>();
  for (const m of messages) {
    const role = (m.role || '').toLowerCase();
    if (role === 'user') {
      items.push(m.steering ? { kind: 'user', id: nextId('u'), text: m.content, steering: true } : { kind: 'user', id: nextId('u'), text: m.content });
    } else if (role === 'assistant') {
      if (m.content || m.reasoning) {
        items.push({
          kind: 'assistant',
          id: nextId('a'),
          runId: '',
          text: m.content,
          thinking: m.reasoning ?? '',
          streaming: false,
          model: m.model ?? undefined,
          stats: m.stats ?? null,
        });
      }
      for (const call of m.toolCalls ?? []) {
        tools.set(call.id, items.length);
        items.push({
          kind: 'tool',
          id: call.id,
          runId: '',
          name: call.name,
          args: parseArgs(call.arguments),
          status: 'succeeded',
        });
      }
    } else if (role === 'tool') {
      const index = m.toolCallId ? tools.get(m.toolCallId) : undefined;
      const item = index === undefined ? undefined : items[index];
      if (item && item.kind === 'tool') items[index!] = { ...item, result: parseArgs(m.content) };
    } else if (m.displayOnly && m.content) {
      items.push({ kind: 'raw', id: nextId('r'), text: m.content });
    }
  }
  return items;
}

/** The history to send with the next prompt: the saved transcript when there is one, else the visible turns. */
export function historyFromItems(items: ChatItem[]): ChatMessage[] {
  const out: ChatMessage[] = [];
  for (const item of items) {
    if (item.kind === 'user') out.push({ role: 'user', content: item.text });
    else if (item.kind === 'assistant' && item.text) out.push({ role: 'assistant', content: item.text });
  }
  return out;
}

/** A decision on an approval card: once, for the run, save a tool rule, save a pattern rule, or deny. */
export type Decision = 'y' | 'always' | 'always-tool' | 'always-pattern' | 'n';

/** The verdict a decision sends: `always-pattern` carries the suggested pattern so the machine saves exactly what was shown. */
export function verdictFor(decision: Decision, suggestedPattern: string | null): string {
  return decision === 'always-pattern' && suggestedPattern ? 'always-pattern:' + suggestedPattern : decision;
}
