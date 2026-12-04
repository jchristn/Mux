import { describe, expect, it } from 'vitest';
import type { MuxEvent, SocketLike } from '../../lib/muxSocket';
import { SessionSocket } from './sessionSocket';

class FakeSocket implements SocketLike {
  onopen: ((event: unknown) => void) | null = null;
  onmessage: ((event: { data: unknown }) => void) | null = null;
  onclose: ((event: { code: number; reason?: string }) => void) | null = null;
  onerror: ((event: unknown) => void) | null = null;
  sent: string[] = [];
  closed = false;
  send(data: string) {
    this.sent.push(data);
  }
  close() {
    this.closed = true;
  }
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe('SessionSocket', () => {
  it('subscribes to the session, delivers frames, and reconnects with backoff after a drop', async () => {
    const sockets: FakeSocket[] = [];
    const timers: { fn: () => void; ms: number }[] = [];
    const events: MuxEvent[] = [];
    const client = new SessionSocket({
      sessionId: 'ses_1',
      getUrl: async () => 'ws://127.0.0.1/v3.0/ws?ticket=t',
      socketFactory: () => {
        const s = new FakeSocket();
        sockets.push(s);
        return s;
      },
      onEvent: (e) => events.push(e),
      setTimer: (fn, ms) => {
        timers.push({ fn, ms });
        return timers.length;
      },
      clearTimer: () => undefined,
    });
    client.start();
    await flush();
    sockets[0].onopen?.({});
    expect(JSON.parse(sockets[0].sent[0])).toEqual({ action: 'subscribe', sessionId: 'ses_1' });
    sockets[0].onmessage?.({ data: '{"eventType":"transcript_changed","sessionId":"ses_1"}' });
    sockets[0].onmessage?.({ data: 'garbage' });
    expect(events.map((e) => e.eventType)).toEqual(['transcript_changed']);

    sockets[0].onclose?.({ code: 1006 });
    expect(timers[0].ms).toBe(1000);
    timers[0].fn();
    await flush();
    expect(sockets).toHaveLength(2);
    sockets[1].onclose?.({ code: 1006 });
    expect(timers[1].ms).toBe(2000);

    client.stop();
    expect(sockets[1].closed).toBe(false);
  });

  it('closes the socket when stopped', async () => {
    const socket = new FakeSocket();
    const client = new SessionSocket({
      sessionId: 's',
      getUrl: async () => 'ws://127.0.0.1/',
      socketFactory: () => socket,
      onEvent: () => undefined,
    });
    client.start();
    await flush();
    client.stop();
    expect(socket.closed).toBe(true);
  });
});
