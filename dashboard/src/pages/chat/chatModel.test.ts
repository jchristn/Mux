import { describe, expect, it } from 'vitest';
import { applyFrame, endRun, fromTranscript, historyFromItems, initialState, verdictFor, type ChatState } from './chatModel';
import type { StreamFrame } from './streamFrame';

const run = (frames: StreamFrame[], start: ChatState = initialState) =>
  frames.reduce((state, frame) => applyFrame(state, frame, 'r1'), start);

describe('applyFrame', () => {
  it('records the run, streams text and thinking into one segment, and closes it on turn_completed', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'assistant_thinking', text: 'hmm ' },
      { eventType: 'assistant_text', text: 'Hel' },
      { eventType: 'assistant_text', text: 'lo' },
    ]);
    expect(state.run).toEqual({ runId: 'r1', sessionId: 's1', mirrored: false });
    expect(state.items).toHaveLength(1);
    expect(state.items[0]).toMatchObject({ kind: 'assistant', text: 'Hello', thinking: 'hmm ', streaming: true });
    const stats = { ttftMs: 5, streamingMs: 10, totalMs: 15, inputTokens: 1, outputTokens: 2, totalTokens: 3 };
    const done = applyFrame(
      state,
      { eventType: 'turn_completed', id: 's1', content: 'Hello', model: 'm', stats },
      'r1',
    );
    expect(done.run).toBeNull();
    expect(done.items[0]).toMatchObject({ streaming: false, model: 'm', stats });
    expect(done.lastStats).toEqual({ model: 'm', stats });
  });

  it('starts a new text segment after a tool call and fills in the tool result', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'assistant_text', text: 'Reading.' },
      { eventType: 'tool_call_proposed', toolCall: { id: 'c1', name: 'read_file', arguments: { path: 'a.txt' } } },
      { eventType: 'tool_call_approved', toolCallId: 'c1' },
      {
        eventType: 'tool_call_completed',
        toolCallId: 'c1',
        toolName: 'read_file',
        elapsedMs: 12,
        result: { success: true, content: 'data' },
      },
      { eventType: 'assistant_text', text: 'Done.' },
    ]);
    expect(state.items.map((i) => i.kind)).toEqual(['assistant', 'tool', 'assistant']);
    expect(state.items[0]).toMatchObject({ streaming: false });
    expect(state.items[1]).toMatchObject({
      status: 'succeeded',
      args: { path: 'a.txt' },
      result: 'data',
      elapsedMs: 12,
    });
    expect(state.items[2]).toMatchObject({ text: 'Done.' });
  });

  it('marks failed tool results and parses string arguments', () => {
    const state = run([
      { eventType: 'tool_call_proposed', toolCall: { id: 'c1', name: 'run', arguments: '{"command":"ls"}' } },
      { eventType: 'tool_call_completed', toolCallId: 'c1', result: { success: false, content: 'denied' } },
    ]);
    expect(state.items[0]).toMatchObject({ kind: 'tool', status: 'failed', args: { command: 'ls' } });
  });

  it('keeps the suggested pattern of an approval and sends it with an always-pattern answer', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'approval_requested', runId: 'r1', toolCallId: 'c1', toolName: 'run_process', arguments: '{}', suggestedPattern: 'dotnet test *', matchedRule: '#1 ask run_process (user)' },
      { eventType: 'approval_requested', runId: 'r1', toolCallId: 'c2', toolName: 'github.x', arguments: '{}', suggestedPattern: null },
    ]);
    expect(state.items[0]).toMatchObject({ suggestedPattern: 'dotnet test *', matchedRule: '#1 ask run_process (user)' });
    expect(state.items[1]).toMatchObject({ suggestedPattern: null, matchedRule: null });
    expect(verdictFor('always-pattern', 'dotnet test *')).toBe('always-pattern:dotnet test *');
    expect(verdictFor('always-pattern', null)).toBe('always-pattern');
    expect(verdictFor('always-tool', 'x')).toBe('always-tool');
    expect(verdictFor('y', 'x')).toBe('y');
  });

  it('adds approvals, questions, and plans, and closes pending ones when the run ends', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      {
        eventType: 'approval_requested',
        runId: 'r1',
        toolCallId: 'c1',
        toolName: 'write_file',
        arguments: '{}',
        toolAutoApproveSeconds: 10,
      },
      {
        eventType: 'ask_user',
        runId: 'r1',
        questionId: 'q1',
        question: 'Which?',
        options: [{ label: 'A', description: 'first' }],
        multiSelect: false,
      },
      { eventType: 'plan_proposed', plan: 'Do it', steps: ['one', 'two'], executionPrompt: 'Go' },
    ]);
    expect(state.items.map((i) => i.kind)).toEqual(['approval', 'question', 'plan']);
    expect(state.items[0]).toMatchObject({ toolName: 'write_file', seconds: 10, status: 'pending' });
    expect(state.items[1]).toMatchObject({
      options: [{ label: 'A', description: 'first' }],
      allowOther: true,
      allowSkip: true,
    });
    expect(state.items[2]).toMatchObject({ steps: ['one', 'two'], executionPrompt: 'Go', status: 'pending' });
    const ended = endRun(state, 'r1');
    expect(ended.run).toBeNull();
    expect(ended.items[0]).toMatchObject({ status: 'closed' });
    expect(ended.items[1]).toMatchObject({ status: 'closed' });
    expect(ended.items[2]).toMatchObject({ status: 'pending' });
  });

  it('keeps one task plan per run, updated in place', () => {
    const tasks = (status: string) => [{ id: 't1', title: 'Write tests', status }];
    const state = run([
      { eventType: 'task_plan_updated', runId: 'r1', tasks: tasks('pending'), completedCount: 0, totalCount: 1 },
      { eventType: 'task_plan_updated', runId: 'r1', tasks: tasks('completed'), completedCount: 1, totalCount: 1 },
    ]);
    expect(state.items).toHaveLength(1);
    expect(state.items[0]).toMatchObject({ kind: 'tasks', completed: 1, total: 1, tasks: [{ status: 'completed' }] });
  });

  it('records errors, cancellation, context, compaction, and attachments', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      {
        eventType: 'attachments_resolved',
        attached: [{ path: 'a.md', kind: 'file', bytes: 3 }],
        skipped: [{ path: 'b', reason: 'missing' }],
      },
      { eventType: 'context_status', remainingPercent: 42.5 },
      { eventType: 'context_compacted', messagesBefore: 10, messagesAfter: 3 },
      { eventType: 'error', code: 'UpstreamError', message: 'boom' },
      { eventType: 'run_canceled', runId: 'r1', sessionId: 's1' },
    ]);
    expect(state.contextRemainingPercent).toBe(42.5);
    expect(state.items.map((i) => i.kind)).toEqual(['attachments', 'notice', 'error', 'notice']);
    expect(state.items[2]).toMatchObject({ code: 'UpstreamError', message: 'boom' });
    expect(state.items[3]).toMatchObject({ text: { key: 'chat.stopped' } });
    expect(state.run).toBeNull();
  });

  it('shows each verify outcome as a notice with the right tone', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'verify_started', command: 'dotnet test', attempt: 1 },
      { eventType: 'verify_completed', command: 'dotnet test', attempt: 1, exitCode: 3, outcome: 'handed_back' },
      { eventType: 'verify_started', command: 'dotnet test', attempt: 2 },
      { eventType: 'verify_completed', command: 'dotnet test', attempt: 2, exitCode: 0, outcome: 'passed' },
      { eventType: 'verify_completed', command: 'make', attempt: 3, exitCode: 1, outcome: 'limit_reached' },
      { eventType: 'verify_completed', command: 'make', attempt: 1, exitCode: 2, outcome: 'reported' },
      { eventType: 'verify_completed', command: 'make', attempt: 1, exitCode: 2, outcome: 'something_new' },
    ]);
    const notices = state.items.filter((i) => i.kind === 'notice');
    expect(notices.map((n) => (n.kind === 'notice' ? n.text.key : ''))).toEqual([
      'chat.verifyStarted',
      'chat.verifyHandedBack',
      'chat.verifyStarted',
      'chat.verifyPassed',
      'chat.verifyLimitReached',
      'chat.verifyReported',
      'chat.verifyReported',
    ]);
    expect(notices.map((n) => (n.kind === 'notice' ? n.tone : ''))).toEqual([
      'info',
      'warning',
      'info',
      'info',
      'warning',
      'warning',
      'warning',
    ]);
    expect(notices[0]).toMatchObject({ text: { values: { command: 'dotnet test', attempt: 1 } } });
    expect(notices[1]).toMatchObject({ text: { values: { exitCode: 3 } } });
  });

  it('ignores frames it does not show', () => {
    expect(run([{ eventType: 'heartbeat', stepNumber: 1 }])).toEqual(initialState);
  });
});

describe('transcripts', () => {
  it('rebuilds turns, tool calls with their results, and display-only notes', () => {
    const items = fromTranscript([
      { role: 'system', content: 'You are mux.', displayOnly: false },
      { role: 'user', content: 'list files', displayOnly: false },
      {
        role: 'assistant',
        content: '',
        toolCalls: [{ id: 'c1', name: 'list', arguments: '{"path":"."}' }],
        displayOnly: false,
      },
      { role: 'tool', content: '{"files":["a"]}', toolCallId: 'c1', displayOnly: false },
      { role: 'assistant', content: 'One file.', reasoning: 'easy', model: 'm', displayOnly: false },
      { role: 'system', content: 'Switched model.', displayOnly: true },
    ]);
    expect(items.map((i) => i.kind)).toEqual(['user', 'tool', 'assistant', 'raw']);
    expect(items[1]).toMatchObject({ name: 'list', args: { path: '.' }, result: { files: ['a'] } });
    expect(items[2]).toMatchObject({ text: 'One file.', thinking: 'easy', model: 'm' });
  });

  it('builds a text history from the visible turns', () => {
    const items = fromTranscript([
      { role: 'user', content: 'hi', displayOnly: false },
      { role: 'assistant', content: 'hello', displayOnly: false },
    ]);
    expect(historyFromItems(items)).toEqual([
      { role: 'user', content: 'hi' },
      { role: 'assistant', content: 'hello' },
    ]);
  });
});

describe('errors', () => {
  it('replaces an agent error with the terminal error that repeats it', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'error', code: 'context_overflow', message: 'Too long.' },
      { eventType: 'error', code: 'UpstreamError', message: 'The model backend failed: Too long.' },
    ]);
    expect(state.items).toHaveLength(1);
    expect(state.items[0]).toMatchObject({ code: 'UpstreamError' });
  });

  it('turns errors of a turn that completed into warnings', () => {
    const state = run([
      { eventType: 'run_accepted', runId: 'r1', sessionId: 's1' },
      { eventType: 'error', code: 'tool_denied', message: 'Denied.' },
      { eventType: 'assistant_text', text: 'ok' },
      { eventType: 'turn_completed', content: 'ok' },
    ]);
    expect(state.items[0]).toMatchObject({ kind: 'error', retryable: false });
  });
});
