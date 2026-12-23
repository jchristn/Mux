/**
 * Steering helpers for the chat page: sending a message into the running turn (`POST /runs/{runId}/steer`) and
 * turning what the run could not deliver into the next prompt. Pure functions, unit-tested directly.
 */

import { ApiError } from '../../api';
import type { StreamFrame } from './streamFrame';

/** What happened to a "Send now" message. */
export type SteerOutcome = 'sent' | 'queued' | 'failed';

/**
 * How a steer request failed: `queued` when the run had already finished (409 `RunFinished`), so the text should run
 * as the next prompt; `failed` for anything else (a full inbox, a mirrored run, a network error).
 */
export function classifySteerError(error: unknown): Exclude<SteerOutcome, 'sent'> {
  if (error instanceof ApiError && error.status === 409 && error.detailCode === 'RunFinished') return 'queued';
  return 'failed';
}

/** The texts a `steering_undelivered` frame returns, oldest first; empty for any other frame. */
export function undeliveredTexts(frame: StreamFrame): string[] {
  if (frame.eventType !== 'steering_undelivered' || !Array.isArray(frame.messages)) return [];
  return (frame.messages as unknown[])
    .map((m) =>
      typeof m === 'object' && m !== null && typeof (m as { text?: unknown }).text === 'string'
        ? (m as { text: string }).text
        : '',
    )
    .filter((t) => t.trim().length > 0);
}

/** The one prompt that carries every queued steering text, oldest first, separated by a blank line. */
export function joinQueued(texts: string[]): string {
  return texts
    .map((t) => t.trim())
    .filter(Boolean)
    .join('\n\n');
}
