import { act, renderHook } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

const retrySession = vi.fn();
const getSession = vi.fn();
const chatStream = vi.fn();

vi.mock('../../api', async () => {
  const sdk = await vi.importActual<typeof import('@mux/sdk/rest')>('@mux/sdk/rest');
  return {
    ApiError: sdk.ApiError,
    mux: {
      sessions: { retrySession, getSession },
      chatStream,
      runs: { cancelRun: vi.fn() },
      socketUrl: () => 'ws://127.0.0.1:1/v3.0/ws',
    },
  };
});

const sockets: FakeSocket[] = [];
class FakeSocket {
  constructor() {
    sockets.push(this);
  }
  readyState = 0;
  onopen: (() => void) | null = null;
  onmessage: ((e: { data: string }) => void) | null = null;
  onclose: (() => void) | null = null;
  onerror: (() => void) | null = null;
  send() {}
  close() {}
}
vi.stubGlobal('WebSocket', FakeSocket);

const { useChat } = await import('./useChat');
const { ApiError } = await import('@mux/sdk/rest');

const options = { endpoint: 'ep', workingDirectory: '', planMode: false, autoApprove: false };

async function* stream(sessionId: string, text: string) {
  yield { eventType: 'run_accepted', runId: 'r-' + text, sessionId };
  yield { eventType: 'assistant_text', text };
  yield { eventType: 'turn_completed' };
  yield { eventType: 'run_completed', runId: 'r-' + text, status: 'completed' };
}

afterEach(() => vi.clearAllMocks());

describe('useChat.retryTurn', () => {
  it('rewinds through the server, then sends the prompt with the shorter history', async () => {
    getSession.mockResolvedValue({
      id: 's1',
      title: 't',
      workingDirectory: '',
      endpointName: 'ep',
      messages: [
        { role: 'user', content: 'one' },
        { role: 'assistant', content: 'a1' },
        { role: 'user', content: 'two' },
        { role: 'assistant', content: 'a2' },
      ],
    });
    retrySession.mockResolvedValue({
      sessionId: 's1',
      prompt: 'two',
      originalPrompt: 'two',
      messagesBefore: 4,
      messagesAfter: 2,
      removedCount: 2,
      isRepository: false,
      filesRestored: false,
      filesSkipped: false,
      messages: [
        { role: 'user', content: 'one' },
        { role: 'assistant', content: 'a1' },
      ],
    });
    chatStream.mockImplementation(() => stream('s1', 'again'));
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.loadSession('s1');
    });
    let ok = false;
    await act(async () => {
      ok = await result.current.retryTurn('', options);
    });
    expect(ok).toBe(true);
    expect(retrySession).toHaveBeenCalledWith('s1', { prompt: null, restoreFiles: true });
    const body = chatStream.mock.calls[0][0];
    expect(body.id).toBe('s1');
    expect(body.messages).toEqual([
      { role: 'user', content: 'one' },
      { role: 'assistant', content: 'a1' },
      { role: 'user', content: 'two' },
    ]);
    const texts = result.current.state.items
      .filter((i) => i.kind === 'user')
      .map((i) => (i.kind === 'user' ? i.text : ''));
    expect(texts).toEqual(['one', 'two']);
    expect(
      result.current.state.items.some((i) => i.kind === 'notice' && i.text.key === 'chat.retryConversationOnly'),
    ).toBe(true);
  });

  it('sends edited text in place of the last prompt', async () => {
    getSession.mockResolvedValue({
      id: 's2',
      title: '',
      workingDirectory: '',
      endpointName: 'ep',
      messages: [
        { role: 'user', content: 'x' },
        { role: 'assistant', content: 'y' },
      ],
    });
    retrySession.mockResolvedValue({
      sessionId: 's2',
      prompt: 'better',
      originalPrompt: 'x',
      messagesBefore: 2,
      messagesAfter: 0,
      removedCount: 2,
      isRepository: true,
      filesRestored: true,
      filesSkipped: false,
      messages: [],
    });
    chatStream.mockImplementation(() => stream('s2', 'ok'));
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.loadSession('s2');
    });
    await act(async () => {
      await result.current.retryTurn('  better ', options);
    });
    expect(retrySession).toHaveBeenCalledWith('s2', { prompt: 'better', restoreFiles: true });
    expect(chatStream.mock.calls[0][0].messages).toEqual([{ role: 'user', content: 'better' }]);
    expect(result.current.state.items.some((i) => i.kind === 'notice' && i.text.key === 'chat.retryRestored')).toBe(
      true,
    );
  });

  it('resolves false when the server has no turn to retry', async () => {
    getSession.mockResolvedValue({ id: 's3', title: '', workingDirectory: '', endpointName: 'ep', messages: [] });
    retrySession.mockRejectedValue(
      new ApiError(409, { code: 'Conflict', message: 'This conversation has no turn to retry.' }),
    );
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.loadSession('s3');
    });
    let ok = true;
    await act(async () => {
      ok = await result.current.retryTurn('', options);
    });
    expect(ok).toBe(false);
    expect(chatStream).not.toHaveBeenCalled();
  });

  it('throws a run-in-progress conflict for the page to show', async () => {
    getSession.mockResolvedValue({ id: 's4', title: '', workingDirectory: '', endpointName: 'ep', messages: [] });
    retrySession.mockRejectedValue(
      new ApiError(409, { code: 'Conflict', message: 'A run is in progress for this conversation.' }),
    );
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.loadSession('s4');
    });
    await expect(result.current.retryTurn('', options)).rejects.toBeInstanceOf(ApiError);
  });

  it('rewinds an unsaved conversation locally and resends the last prompt', async () => {
    chatStream.mockImplementationOnce(async function* () {
      yield { eventType: 'run_accepted', runId: 'r1', sessionId: '' };
      throw new Error('offline');
    });
    chatStream.mockImplementationOnce(() => stream('', 'ok'));
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.send({ display: 'hello', prompt: 'hello' }, options);
    });
    await act(async () => {
      await result.current.retryTurn('', options);
    });
    expect(retrySession).not.toHaveBeenCalled();
    expect(chatStream).toHaveBeenCalledTimes(2);
    expect(chatStream.mock.calls[1][0].messages).toEqual([{ role: 'user', content: 'hello' }]);
    const users = result.current.state.items.filter((i) => i.kind === 'user');
    expect(users).toHaveLength(1);
  });

  it('has nothing to retry in an empty unsaved conversation', async () => {
    const { result } = renderHook(() => useChat());
    let ok = true;
    await act(async () => {
      ok = await result.current.retryTurn('', options);
    });
    expect(ok).toBe(false);
  });

  it('reloads the transcript when another surface rewinds the session', async () => {
    const full = [
      { role: 'user', content: 'one' },
      { role: 'assistant', content: 'a1' },
      { role: 'user', content: 'two' },
      { role: 'assistant', content: 'a2' },
    ];
    getSession.mockResolvedValueOnce({ id: 's5', title: '', workingDirectory: '', endpointName: 'ep', messages: full });
    getSession.mockResolvedValueOnce({
      id: 's5',
      title: '',
      workingDirectory: '',
      endpointName: 'ep',
      messages: full.slice(0, 2),
    });
    const { result } = renderHook(() => useChat());
    await act(async () => {
      await result.current.loadSession('s5');
    });
    expect(result.current.state.items.filter((i) => i.kind === 'user')).toHaveLength(2);
    const socket = sockets[sockets.length - 1];
    await act(async () => {
      socket.onmessage?.({
        data: JSON.stringify({
          eventType: 'session_rewound',
          sessionId: 's5',
          messageCount: 2,
          removedCount: 2,
          filesRestored: false,
        }),
      });
      await new Promise((r) => setTimeout(r, 0));
    });
    expect(getSession).toHaveBeenCalledTimes(2);
    expect(result.current.state.items.filter((i) => i.kind === 'user')).toHaveLength(1);
    expect(result.current.lastTurn.current).toBeNull();
  });
});
