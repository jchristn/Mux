import assert from 'node:assert/strict';
import { test } from 'node:test';
import { drainBuffer, parseSseBlock, toStreamEvent } from '../../src/api/streaming';

test('parseSseBlock reads event name and concatenated data', () => {
    const block = parseSseBlock('event: assistant_text\ndata: {"text":"hello"}');
    assert.ok(block);
    assert.equal(block?.event, 'assistant_text');
    assert.equal(block?.data, '{"text":"hello"}');
});

test('parseSseBlock returns null for a block with no data', () => {
    assert.equal(parseSseBlock('event: ping'), null);
});

test('toStreamEvent maps an assistant_text envelope to a token', () => {
    const event = toStreamEvent({ event: 'assistant_text', data: '{"contractVersion":2,"eventType":"assistant_text","text":"partial answer"}' });
    assert.deepEqual(event, { event: 'token', data: 'partial answer' });
});

test('toStreamEvent maps tool_call_proposed and tool_call_completed envelopes', () => {
    const proposed = toStreamEvent({ event: 'tool_call_proposed', data: '{"eventType":"tool_call_proposed","toolCall":{"id":"t1","name":"glob","arguments":"{}"}}' });
    assert.deepEqual(proposed, { event: 'tool', data: { Id: 't1', Name: 'glob', Status: 'running', ElapsedMs: 0 } });
    const completed = toStreamEvent({ event: 'tool_call_completed', data: '{"eventType":"tool_call_completed","toolCallId":"t1","toolName":"glob","elapsedMs":12,"result":{"success":true}}' });
    assert.deepEqual(completed, { event: 'tool', data: { Id: 't1', Name: 'glob', Status: 'ok', ElapsedMs: 12 } });
    const failed = toStreamEvent({ event: 'tool_call_completed', data: '{"toolCallId":"t2","toolName":"run","result":{"success":false}}' });
    assert.equal(failed?.event === 'tool' ? failed.data.Status : '', 'fail');
});

test('toStreamEvent skips a run error envelope but maps the terminal ErrorResponse', () => {
    assert.equal(toStreamEvent({ event: 'error', data: '{"contractVersion":2,"eventType":"error","code":"llm_error","message":"x"}' }), null);
    assert.deepEqual(toStreamEvent({ event: 'error', data: '{"eventType":"error","code":"UpstreamError","message":"The model backend failed: x"}' }), { event: 'error', data: 'The model backend failed: x' });
});

test('toStreamEvent maps turn_completed to done with stats', () => {
    const event = toStreamEvent({ event: 'turn_completed', data: '{"eventType":"turn_completed","id":"s1","content":"Hi","model":"m","stats":{"ttftMs":5,"streamingMs":6,"totalMs":11,"inputTokens":1,"outputTokens":2,"totalTokens":3}}' });
    assert.deepEqual(event, { event: 'done', data: { Id: 's1', Content: 'Hi', Model: 'm', Stats: { TtftMs: 5, StreamingMs: 6, TotalMs: 11, InputTokens: 1, OutputTokens: 2, TotalTokens: 3 } } });
});

test('toStreamEvent returns null for an unknown event', () => {
    assert.equal(toStreamEvent({ event: 'mystery', data: '"x"' }), null);
});

test('toStreamEvent returns null for a malformed payload', () => {
    assert.equal(toStreamEvent({ event: 'turn_completed', data: 'not json' }), null);
    assert.equal(toStreamEvent({ event: 'assistant_text', data: '"a bare string"' }), null);
});

test('drainBuffer splits complete blocks and keeps the partial remainder', () => {
    const buffer = 'event: assistant_text\ndata: {"text":"a"}\n\nevent: assistant_text\ndata: {"text":"b"}\n\nevent: assistant_text\ndata: {"text":"c"}';
    const drained = drainBuffer(buffer);
    assert.equal(drained.events.length, 2);
    assert.deepEqual(drained.events[0], { event: 'token', data: 'a' });
    assert.deepEqual(drained.events[1], { event: 'token', data: 'b' });
    assert.equal(drained.rest, 'event: assistant_text\ndata: {"text":"c"}');
});

test('drainBuffer decodes an approval event', () => {
    const buffer = 'event: approval_requested\ndata: {"eventType":"approval_requested","runId":"r1","toolCallId":"tc1","toolName":"write_file","arguments":"{}","toolAutoApproveSeconds":10}\n\n';
    const drained = drainBuffer(buffer);
    assert.equal(drained.events.length, 1);
    assert.deepEqual(drained.events[0], { event: 'approval', data: { RunId: 'r1', ToolCallId: 'tc1', Name: 'write_file', Arguments: '{}', ToolAutoApproveSeconds: 10 } });
});

test('toStreamEvent decodes the run announcement carrying the run and session ids', () => {
    const event = toStreamEvent({ event: 'run_accepted', data: '{"eventType":"run_accepted","runId":"r1","sessionId":"s1"}' });
    assert.equal(event?.event, 'run');
    if (event?.event === 'run') {
        assert.equal(event.data.RunId, 'r1');
        assert.equal(event.data.SessionId, 's1');
    }
});

test('toStreamEvent decodes a canceled terminal event', () => {
    const event = toStreamEvent({ event: 'run_canceled', data: '{"eventType":"run_canceled","runId":"r1","sessionId":"s1"}' });
    assert.equal(event?.event, 'canceled');
});
