// Retry the last turn in the chat panel (`/retry [text]` and the Retry button): the server rewinds a saved
// conversation (`POST /v3.0/api/sessions/{id}/retry`) and restores the turn's files in a git work tree; an
// unsaved conversation rewinds locally. The panel then runs the returned text as a new turn.

import { ApiError } from '@mux/sdk/rest';
import type { HistoryMessage, SessionDetail, SessionRetryResult } from '../api/types';

/** What the panel typed for its last turn and the prompt it composed from it (with attached context). */
export interface TypedTurn {
    text: string;
    composed: string;
}

/** What happened to the files, for the notice. */
export type RetryFiles = 'restored' | 'conversationOnly' | 'skipped' | 'none';

/** A rewind ready to run: the conversation to show and send, and the text for the new turn. */
export interface RetryOutcome {
    history: HistoryMessage[];
    text: string;
    files: RetryFiles;
}

/** The part of the API client a retry needs. */
export interface RetryClient {
    retrySession(id: string, prompt: string, signal?: AbortSignal): Promise<SessionRetryResult>;
}

/** The transcript messages the panel keeps from a saved conversation (as loading a session does). */
export function historyFromMessages(messages: SessionDetail['messages']): HistoryMessage[] {
    return messages
        .filter((m) => m.displayOnly || m.role === 'user' || m.role === 'assistant')
        .map((m) => ({ role: m.role, content: m.content, reasoning: m.reasoning ?? null, providerState: m.providerState, toolCalls: m.toolCalls, toolCallId: m.toolCallId, displayOnly: !!m.displayOnly, origin: m.origin ?? null }));
}

/** The index of the last typed user message (not a notice, not one mux added inside a turn), or -1. */
export function lastTurnStart(history: HistoryMessage[]): number {
    for (let i = history.length - 1; i >= 0; i--) {
        const m = history[i];
        if (m.role === 'user' && !m.displayOnly && !m.origin) return i;
    }
    return -1;
}

/**
 * The text for the new turn. Edited text wins. Otherwise the panel's own typed text when the saved prompt is the
 * one it composed (so context is attached fresh, not twice), else the saved prompt as it was sent.
 */
export function retryText(saved: string, edited: string, last: TypedTurn | undefined): string {
    const text = edited.trim();
    if (text) return text;
    if (last && last.composed === saved) return last.text;
    return saved;
}

/** What happened to the files, from the server's answer. */
export function retryFiles(result: Pick<SessionRetryResult, 'isRepository' | 'filesRestored' | 'filesSkipped'>): RetryFiles {
    if (!result.isRepository) return 'conversationOnly';
    if (result.filesRestored) return 'restored';
    if (result.filesSkipped) return 'skipped';
    return 'none';
}

/**
 * Rewinds the last turn: through the server for a saved conversation, locally otherwise. Resolves undefined when
 * there is no turn to retry; rethrows any other failure (for example 409 while a run is in progress).
 */
export async function prepareRetry(client: RetryClient, sessionId: string, history: HistoryMessage[], edited: string, last: TypedTurn | undefined): Promise<RetryOutcome | undefined> {
    if (!sessionId) {
        const start = lastTurnStart(history);
        if (start < 0) return undefined;
        const text = retryText(history[start].content, edited, last);
        return { history: history.slice(0, start), text, files: 'conversationOnly' };
    }

    try {
        const result = await client.retrySession(sessionId, edited);
        return { history: historyFromMessages(result.messages), text: retryText(result.originalPrompt, edited, last), files: retryFiles(result) };
    } catch (error) {
        if (error instanceof ApiError && error.status === 409 && /no turn/i.test(error.message)) return undefined;
        throw error;
    }
}
