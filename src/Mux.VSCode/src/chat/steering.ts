/**
 * Steering for the chat panel: sending a message into the running turn (`POST /v3.0/api/runs/{runId}/steer`) and
 * turning what the run could not deliver into the next prompt. No `vscode` reference, so it is unit-tested directly.
 */

import { ApiError } from '@mux/sdk/rest';
import type { ChatStreamEvent } from '@mux/sdk/rest';

/** The one call steering needs from the API client. */
export interface SteerClient {
    steerRun(runId: string, text: string): Promise<unknown>;
}

/**
 * What happened to a "Send now" message: `sent` (the run took it), `queued` (the run had finished or has no id yet,
 * so the text should run as the next prompt), or `failed` (with the reason in `message`).
 */
export interface SteerResult {
    outcome: 'sent' | 'queued' | 'failed';
    message: string;
}

/**
 * Sends `text` into the run `runId`. A missing run id (the run has not been accepted yet) and a 409 `RunFinished`
 * answer are `queued`; any other error is `failed`. Never throws.
 */
export async function sendSteering(client: SteerClient | undefined, runId: string | undefined, text: string): Promise<SteerResult> {
    const trimmed = text.trim();
    if (!trimmed) return { outcome: 'failed', message: '' };
    if (!client || !runId) return { outcome: 'queued', message: '' };
    try {
        await client.steerRun(runId, trimmed);
        return { outcome: 'sent', message: '' };
    } catch (error) {
        if (error instanceof ApiError && error.status === 409 && error.detailCode === 'RunFinished') return { outcome: 'queued', message: error.message };
        return { outcome: 'failed', message: error instanceof Error ? error.message : String(error) };
    }
}

/** The text of a `run_steered` event, or undefined for any other event or a blank text. */
export function steeredText(event: ChatStreamEvent | Record<string, unknown>): string | undefined {
    const p = event as unknown as Record<string, unknown>;
    if (p.eventType !== 'run_steered' || typeof p.text !== 'string' || !p.text.trim()) return undefined;
    return p.text;
}

/** The texts a `steering_undelivered` event returns, oldest first; empty for any other event. */
export function undeliveredTexts(event: ChatStreamEvent | Record<string, unknown>): string[] {
    const p = event as unknown as Record<string, unknown>;
    if (p.eventType !== 'steering_undelivered' || !Array.isArray(p.messages)) return [];
    const texts: string[] = [];
    for (const m of p.messages as unknown[]) {
        const text = typeof m === 'object' && m !== null ? (m as Record<string, unknown>).text : undefined;
        if (typeof text === 'string' && text.trim()) texts.push(text);
    }
    return texts;
}

/** The one prompt that carries every queued steering text, oldest first, separated by a blank line. */
export function joinQueued(texts: string[]): string {
    return texts.map((t) => t.trim()).filter(Boolean).join('\n\n');
}
