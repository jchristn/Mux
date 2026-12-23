import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { ChatStreamEvent } from '@mux/sdk/rest';
import { verifyNotice } from '../../src/chat/chatEvents';

const ev = (fields: Record<string, unknown>): ChatStreamEvent => fields as unknown as ChatStreamEvent;

test('verify_started maps to a started notice with the command and attempt', () => {
    const notice = verifyNotice(ev({ eventType: 'verify_started', command: 'npm test', attempt: 2 }));
    assert.deepEqual(notice, { kind: 'started', warning: false, command: 'npm test', attempt: 2, exitCode: 0, durationMs: 0 });
});

test('verify_completed maps each known outcome, and only passed is not a warning', () => {
    for (const outcome of ['passed', 'handed_back', 'limit_reached', 'reported']) {
        const notice = verifyNotice(ev({ eventType: 'verify_completed', command: 'make', attempt: 1, exitCode: 3, durationMs: 40, outcome }));
        assert.equal(notice?.kind, outcome);
        assert.equal(notice?.warning, outcome !== 'passed');
        assert.equal(notice?.exitCode, 3);
        assert.equal(notice?.durationMs, 40);
    }
});

test('an unknown outcome reads as reported, and bad field types fall back to defaults', () => {
    const notice = verifyNotice(ev({ eventType: 'verify_completed', command: 7, exitCode: 'x', outcome: 'future_value' }));
    assert.equal(notice?.kind, 'reported');
    assert.equal(notice?.command, '');
    assert.equal(notice?.exitCode, 0);
});

test('other event types give no verify notice', () => {
    assert.equal(verifyNotice(ev({ eventType: 'assistant_text', text: 'hi' })), undefined);
    assert.equal(verifyNotice(ev({ eventType: 'tool_call_completed' })), undefined);
});
