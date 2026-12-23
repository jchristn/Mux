/**
 * Pure mappers from the chat stream's `/v3.0` events (as `@mux/sdk/rest` yields them) to the payloads the chat
 * webview renders. No `vscode` reference, so they are unit-tested directly.
 */

import type { ChatStreamEvent } from '@mux/sdk/rest';
import { ApprovalDecision, ChatApprovalRequest, ChatToolEvent } from '../api/types';

/** The tool row for `tool_call_proposed` (running) or `tool_call_completed` (ok or fail). */
export function toolRow(event: ChatStreamEvent): ChatToolEvent {
    const p = event as unknown as Record<string, unknown>;
    if (p.eventType === 'tool_call_proposed') {
        const call = record(p.toolCall);
        return { id: asText(call.id), name: asText(call.name), status: 'running', elapsedMs: 0 };
    }

    const status = record(p.result).success === true ? 'ok' : 'fail';
    return { id: asText(p.toolCallId), name: asText(p.toolName), status, elapsedMs: count(p.elapsedMs) };
}

/** The approval prompt for `approval_requested`; object arguments are shown as JSON. */
export function approvalRequest(event: ChatStreamEvent): ChatApprovalRequest {
    const p = event as unknown as Record<string, unknown>;
    const args = p.arguments;
    return {
        runId: asText(p.runId),
        toolCallId: asText(p.toolCallId),
        name: asText(p.toolName),
        arguments: typeof args === 'string' ? args : args === undefined || args === null ? '' : JSON.stringify(args),
        toolAutoApproveSeconds: count(p.toolAutoApproveSeconds),
        ...(typeof p.suggestedPattern === 'string' && p.suggestedPattern ? { suggestedPattern: p.suggestedPattern } : {}),
        ...(typeof p.matchedRule === 'string' && p.matchedRule ? { matchedRule: p.matchedRule } : {}),
    };
}

/**
 * Whether a webview message carries a decision the server understands. The webview is untrusted input: anything
 * else is answered as a denial.
 *
 * @param value The decision the webview sent.
 * @returns True for `y`, `always`, `always-tool`, `always-pattern`, `always-pattern:<glob>`, or `n`.
 */
export function isApprovalDecision(value: unknown): value is ApprovalDecision {
    if (typeof value !== 'string') return false;
    return value === 'y' || value === 'always' || value === 'always-tool' || value === 'n' || value === 'always-pattern' || (value.startsWith('always-pattern:') && value.length > 'always-pattern:'.length);
}

/** A string field, or empty when absent or not a string. */
export function asText(value: unknown): string {
    return typeof value === 'string' ? value : '';
}

function count(value: unknown): number {
    return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

function record(value: unknown): Record<string, unknown> {
    return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : {};
}

/** What a `verify_started` or `verify_completed` event says, for the chat view's notice line. */
export interface VerifyNotice {
    /** `started`, or the completed outcome: `passed`, `handed_back`, `limit_reached`, or `reported`. */
    kind: 'started' | 'passed' | 'handed_back' | 'limit_reached' | 'reported';
    command: string;
    attempt: number;
    exitCode: number;
    durationMs: number;
    /** True when the line should read as a warning (any failed verify). */
    warning: boolean;
}

/** The notice for a verify event, or undefined for any other event type. An unknown outcome reads as `reported`. */
export function verifyNotice(event: ChatStreamEvent): VerifyNotice | undefined {
    const p = event as unknown as Record<string, unknown>;
    const base = { command: asText(p.command), attempt: count(p.attempt), exitCode: count(p.exitCode), durationMs: count(p.durationMs) };
    if (p.eventType === 'verify_started') return { kind: 'started', warning: false, ...base };
    if (p.eventType !== 'verify_completed') return undefined;
    const outcome = asText(p.outcome);
    const kind = outcome === 'passed' || outcome === 'handed_back' || outcome === 'limit_reached' ? outcome : 'reported';
    return { kind, warning: kind !== 'passed', ...base };
}
