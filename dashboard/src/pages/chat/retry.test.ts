import { describe, expect, it } from 'vitest';
import type { ChatItem } from './chatModel';
import { cutLastTurn, lastUserIndex, retryNoticeKey, retryPrompt } from './retry';
import { BUILTIN_ACTIONS, builtinEntries, parseCommand } from './slash';

const user = (id: string, text: string): ChatItem => ({ kind: 'user', id, text });
const reply = (id: string, text: string): ChatItem =>
  ({ kind: 'assistant', id, runId: 'r', text, thinking: '', streaming: false }) as ChatItem;
const note = (id: string): ChatItem => ({ kind: 'notice', id, tone: 'info', text: { key: 'chat.stopped' } });

describe('lastUserIndex', () => {
  it('finds the last user turn', () => {
    expect(lastUserIndex([user('u1', 'one'), reply('a1', 'x'), user('u2', 'two'), reply('a2', 'y')])).toBe(2);
  });
  it('is -1 with no user turn', () => {
    expect(lastUserIndex([])).toBe(-1);
    expect(lastUserIndex([reply('a', 'x'), note('n')])).toBe(-1);
  });
  it('counts a trailing user turn with no reply yet', () => {
    expect(lastUserIndex([user('u1', 'one'), reply('a1', 'x'), user('u2', 'cancelled')])).toBe(2);
  });
});

describe('cutLastTurn', () => {
  it('drops the last user turn and everything after it', () => {
    const items = [user('u1', 'one'), reply('a1', 'x'), user('u2', 'two'), reply('a2', 'y'), note('n')];
    expect(cutLastTurn(items).map((i) => i.id)).toEqual(['u1', 'a1']);
  });
  it('leaves a transcript without user turns alone', () => {
    const items = [note('n')];
    expect(cutLastTurn(items)).toBe(items);
  });
  it('does not modify the input', () => {
    const items = [user('u1', 'one'), reply('a1', 'x')];
    cutLastTurn(items);
    expect(items).toHaveLength(2);
  });
});

describe('retryPrompt', () => {
  const result = { prompt: '--- a.txt ---\nbody\n\nfix it', originalPrompt: '--- a.txt ---\nbody\n\nfix it' };
  it('uses edited text for both the bubble and the prompt, trimmed', () => {
    expect(retryPrompt(result, '  do better  ', null)).toEqual({ display: 'do better', prompt: 'do better' });
  });
  it("keeps the page's typed text in the bubble when the prompt matches its last turn", () => {
    const last = { display: 'fix it', prompt: result.prompt };
    expect(retryPrompt(result, '', last)).toBe(last);
  });
  it("shows the server's prompt when the page has no matching last turn", () => {
    expect(retryPrompt(result, '', { display: 'other', prompt: 'other' })).toEqual({
      display: result.prompt,
      prompt: result.prompt,
    });
    expect(retryPrompt(result, '   ', null)).toEqual({ display: result.prompt, prompt: result.prompt });
  });
});

describe('retryNoticeKey', () => {
  it('says conversation only outside git', () => {
    expect(retryNoticeKey({ isRepository: false, filesRestored: false, filesSkipped: false })).toBe(
      'chat.retryConversationOnly',
    );
  });
  it('says restored when the files came back', () => {
    expect(retryNoticeKey({ isRepository: true, filesRestored: true, filesSkipped: false })).toBe('chat.retryRestored');
  });
  it('says skipped when the checkpoint was from another turn', () => {
    expect(retryNoticeKey({ isRepository: true, filesRestored: false, filesSkipped: true })).toBe(
      'chat.retryFilesSkipped',
    );
  });
  it('says nothing in git with no checkpoint', () => {
    expect(retryNoticeKey({ isRepository: true, filesRestored: false, filesSkipped: false })).toBe('');
  });
});

describe('/retry', () => {
  it('is a built-in action offered in completion', () => {
    expect(BUILTIN_ACTIONS.retry).toBe('retry');
    expect(builtinEntries().some((e) => e.name === 'retry')).toBe(true);
  });
  it('passes edited text as the argument', () => {
    expect(parseCommand('/retry  make it shorter ')).toEqual({ name: 'retry', arg: 'make it shorter' });
    expect(parseCommand('/RETRY')).toEqual({ name: 'retry', arg: '' });
  });
});
