import { describe, expect, it, vi } from 'vitest';
import { isAcceptedFrame, MuxSocket, parseMuxEvent, type SocketLike } from './muxSocket';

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

  it('keeps backing off when sockets open but are closed before a frame, and resets after one', async () => {
    const sockets: ReturnType<typeof fakeSocket>[] = [];
    const timers: { fn: () => void; ms: number }[] = [];
    const client = new MuxSocket({
      getUrl: async () => 'ws://x',
      socketFactory: () => {
        const socket = fakeSocket();
        sockets.push(socket);
        return socket;
      },
      onEvent: () => undefined,
      setTimer: (fn, ms) => timers.push({ fn, ms }),
      clearTimer: () => undefined,
    });
    client.start();
    for (let i = 0; i < 3; i++) {
      await Promise.resolve();
      await Promise.resolve();
      sockets[i].onopen?.({});
      sockets[i].onclose?.({ code: 4401 });
      timers[i].fn();
    }
    expect(timers.map((t) => t.ms)).toEqual([1000, 2000, 4000]);
    await Promise.resolve();
    await Promise.resolve();
    sockets[3].onopen?.({});
    sockets[3].onmessage?.({ data: '{"type":"server_connected"}' });
    sockets[3].onclose?.({ code: 1006 });
    expect(timers[3].ms).toBe(1000);
    client.stop();
  });

  it('counts any frame but an error as accepted', () => {
    expect(isAcceptedFrame('{"type":"server_connected"}')).toBe(true);
    expect(isAcceptedFrame('{"eventType":"error","code":"Unauthorized"}')).toBe(false);
    expect(isAcceptedFrame('not json')).toBe(false);
  });

  it('parses only objects with an eventType', () => {
    expect(parseMuxEvent('{"eventType":"sessions_changed"}')?.eventType).toBe('sessions_changed');
    expect(parseMuxEvent('{"type":"x"}')).toBeNull();
    expect(parseMuxEvent(42)).toBeNull();
  });
});
