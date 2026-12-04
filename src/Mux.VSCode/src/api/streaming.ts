/**
 * Pure parsing of the mux server's Server-Sent Events stream. Kept free of `vscode` and `fetch` so the
 * event-shaping logic is unit-testable in plain Node. {@link ApiClient} owns the transport and feeds raw
 * blocks through here.
 */

import { ChatRunEvent, StreamEvent } from './types';

/** A raw SSE block split into its `event` name and concatenated `data` payload. */
export interface RawSseBlock {
    event: string;
    data: string;
}

/**
 * Parses one raw SSE block (the text between two blank-line separators) into its event name and data. Lines
 * beginning `event:` set the event name; `data:` lines are concatenated with newlines, matching the SSE
 * spec. Returns null when the block carries no data.
 *
 * @param block The raw block text.
 * @returns The parsed block, or null when there is nothing to dispatch.
 */
export function parseSseBlock(block: string): RawSseBlock | null {
    let event = 'message';
    let data = '';
    for (const rawLine of block.split('\n')) {
        const line = rawLine.replace(/\r$/, '');
        if (line.startsWith('event:')) {
            event = line.slice('event:'.length).trim();
        } else if (line.startsWith('data:')) {
            const piece = line.slice('data:'.length).replace(/^ /, '');
            data = data ? `${data}\n${piece}` : piece;
        }
    }

    if (!data) {
        return null;
    }

    return { event, data };
}

/**
 * Maps a raw block to a typed {@link StreamEvent}. The server names each event like the run's `/v3.0/ws` frame and
 * sends camelCase JSON: run envelopes (`assistant_text`, `assistant_thinking`, `tool_call_proposed`,
 * `tool_call_completed`, ...) and chat events (`run_accepted`, `approval_requested`, `turn_completed`,
 * `run_canceled`, `error`). This maps the ones the chat view renders onto its {@link StreamEvent} shapes. Returns null
 * for other events, for a run's non-terminal error envelope (it carries `contractVersion`), and for a payload that does
 * not parse, so a malformed frame is skipped rather than throwing mid-stream.
 *
 * @param block The raw parsed block.
 * @returns The typed event, or null when it cannot be mapped.
 */
export function toStreamEvent(block: RawSseBlock): StreamEvent | null {
    let parsed: unknown;
    try {
        parsed = JSON.parse(block.data);
    } catch {
        return null;
    }

    if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
        return null;
    }

    const p = parsed as Record<string, unknown>;
    switch (block.event) {
        case 'run_accepted':
            return { event: 'run', data: runEvent(p) };
        case 'run_canceled':
            return { event: 'canceled', data: runEvent(p) };
        case 'assistant_text':
            return typeof p.text === 'string' ? { event: 'token', data: p.text } : null;
        case 'assistant_thinking':
            return typeof p.text === 'string' ? { event: 'thinking', data: p.text } : null;
        case 'tool_call_proposed': {
            const call = record(p.toolCall);
            return { event: 'tool', data: { Id: text(call.id), Name: text(call.name), Status: 'running', ElapsedMs: 0 } };
        }
        case 'tool_call_completed': {
            const status = record(p.result).success === true ? 'ok' : 'fail';
            return { event: 'tool', data: { Id: text(p.toolCallId), Name: text(p.toolName), Status: status, ElapsedMs: count(p.elapsedMs) } };
        }
        case 'approval_requested':
            return {
                event: 'approval',
                data: {
                    RunId: text(p.runId),
                    ToolCallId: text(p.toolCallId),
                    Name: text(p.toolName),
                    Arguments: text(p.arguments),
                    ToolAutoApproveSeconds: count(p.toolAutoApproveSeconds)
                }
            };
        case 'turn_completed': {
            const stats = record(p.stats);
            return {
                event: 'done',
                data: {
                    Id: text(p.id),
                    Content: text(p.content),
                    Model: text(p.model),
                    Stats: {
                        TtftMs: count(stats.ttftMs),
                        StreamingMs: count(stats.streamingMs),
                        TotalMs: count(stats.totalMs),
                        InputTokens: count(stats.inputTokens),
                        OutputTokens: count(stats.outputTokens),
                        TotalTokens: count(stats.totalTokens)
                    }
                }
            };
        }
        case 'error':
            return 'contractVersion' in p ? null : { event: 'error', data: text(p.message) };
        default:
            return null;
    }
}

function runEvent(p: Record<string, unknown>): ChatRunEvent {
    return { RunId: text(p.runId), SessionId: text(p.sessionId) };
}

function record(value: unknown): Record<string, unknown> {
    return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {};
}

function text(value: unknown): string {
    return typeof value === 'string' ? value : '';
}

function count(value: unknown): number {
    return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

/**
 * Splits a growing buffer into complete SSE blocks, returning the typed events and the unconsumed remainder.
 * A stream reader calls this on each chunk, dispatching the returned events and carrying `rest` forward.
 *
 * @param buffer The accumulated, not-yet-fully-consumed text.
 * @returns The events parsed from complete blocks, plus the trailing partial block to keep.
 */
export function drainBuffer(buffer: string): { events: StreamEvent[]; rest: string } {
    const events: StreamEvent[] = [];
    let rest = buffer;
    let separator = rest.indexOf('\n\n');
    while (separator >= 0) {
        const block = rest.slice(0, separator);
        rest = rest.slice(separator + 2);
        const raw = parseSseBlock(block);
        if (raw) {
            const event = toStreamEvent(raw);
            if (event) {
                events.push(event);
            }
        }
        separator = rest.indexOf('\n\n');
    }

    return { events, rest };
}
