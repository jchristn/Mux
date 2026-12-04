import { describe, expect, it, vi } from 'vitest';
import { MuxSocket, parseMuxEvent, type SocketLike } from './muxSocket';

function fakeSocket(): SocketLike & { sent: string[] } {
  return {
    sent: [],
    onopen: null,
    onmessage: null,
    onclose: null,
    onerror: null,
    close: vi.fn(),
    send(data: string) {
      this.sent.push(data);
    },
  };
}

describe('MuxSocket', () => {
  it('subscribes to every list change once open and forwards frames', async () => {
    const socket = fakeSocket();
    const events: string[] = [];
    const states: string[] = [];
    const client = new MuxSocket({
      getUrl: async () => 'ws://127.0.0.1:8710/v3.0/ws?ticket=t',
      socketFactory: () => socket,
      onEvent: (e) => events.push(e.eventType + ':' + (e.section ?? '')),
      onStateChange: (s) => states.push(s),
    });
    client.start();
    await Promise.resolve();
    await Promise.resolve();
    socket.onopen?.({});
    expect(socket.sent).toEqual([JSON.stringify({ action: 'subscribe', all: true })]);
    socket.onmessage?.({ data: JSON.stringify({ eventType: 'config_changed', section: 'prompts' }) });
    socket.onmessage?.({ data: 'not json' });
    expect(events).toEqual(['config_changed:prompts']);
    expect(states).toEqual(['connecting', 'open']);
    client.stop();
    expect(client.connectionState).toBe('closed');
  });

  it('reports a refused upgrade and schedules a reconnect with backoff', async () => {
    const socket = fakeSocket();
    const timers: number[] = [];
    const onRefused = vi.fn();
    const client = new MuxSocket({
      getUrl: async () => 'ws://x',
      socketFactory: () => socket,
      onEvent: () => undefined,
      onRefused,
      setTimer: (_fn, ms) => {
        timers.push(ms);
        return 1;
      },
      clearTimer: () => undefined,
    });
    client.start();
    await Promise.resolve();
    await Promise.resolve();
    socket.onclose?.({ code: 1008 });
    expect(onRefused).toHaveBeenCalledOnce();
    expect(timers).toEqual([1000]);
  });

  it('parses only objects with an eventType', () => {
    expect(parseMuxEvent('{"eventType":"sessions_changed"}')?.eventType).toBe('sessions_changed');
    expect(parseMuxEvent('{"type":"x"}')).toBeNull();
    expect(parseMuxEvent(42)).toBeNull();
  });
});
