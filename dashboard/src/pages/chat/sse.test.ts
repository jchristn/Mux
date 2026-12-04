import { describe, expect, it } from 'vitest';
import { readFrames, SseParser, toFrame } from './sse';

describe('SseParser', () => {
  it('parses named events with JSON data', () => {
    const parser = new SseParser();
    const events = parser.feed('event: run_accepted\ndata: {"runId":"r1"}\n\n');
    expect(events).toEqual([{ event: 'run_accepted', data: '{"runId":"r1"}' }]);
  });

  it('joins events split across arbitrary chunks', () => {
    const parser = new SseParser();
    const text = 'event: assistant_text\ndata: {"text":"Hel"}\n\nevent: assistant_text\ndata: {"text":"lo"}\n\n';
    const out = [];
    for (const ch of text) out.push(...parser.feed(ch));
    expect(out.map((e) => JSON.parse(e.data).text)).toEqual(['Hel', 'lo']);
  });

  it('handles CRLF and CR line endings, including a CRLF split between chunks', () => {
    const parser = new SseParser();
    const a = parser.feed('event: x\r\ndata: 1\r');
    const b = parser.feed('\n\r\nevent: y\rdata: 2\r\r');
    expect([...a, ...b]).toEqual([
      { event: 'x', data: '1' },
      { event: 'y', data: '2' },
    ]);
  });

  it('joins multi-line data, skips comments, defaults the event name, and ignores empty events', () => {
    const parser = new SseParser();
    const events = parser.feed(': keep-alive\n\ndata: a\ndata: b\n\nevent: lonely\n\n');
    expect(events).toEqual([{ event: 'message', data: 'a\nb' }]);
  });

  it('flushes an event without its closing blank line at the end', () => {
    const parser = new SseParser();
    expect(parser.feed('event: turn_completed\ndata: {"id":"s"}')).toEqual([]);
    expect(parser.end()).toEqual([{ event: 'turn_completed', data: '{"id":"s"}' }]);
  });
});

describe('toFrame', () => {
  it('prefers the payload eventType and falls back to the event name', () => {
    expect(toFrame({ event: 'x', data: '{"eventType":"assistant_text","text":"a"}' })?.eventType).toBe('assistant_text');
    expect(toFrame({ event: 'approval_requested', data: '{"toolCallId":"c"}' })?.eventType).toBe('approval_requested');
  });

  it('ignores data that is not a JSON object', () => {
    expect(toFrame({ event: 'x', data: 'not json' })).toBeNull();
    expect(toFrame({ event: 'x', data: '[1]' })).toBeNull();
  });
});

describe('readFrames', () => {
  it('reads a streaming body to the end', async () => {
    const encoder = new TextEncoder();
    const body = new ReadableStream<Uint8Array>({
      start(controller) {
        controller.enqueue(encoder.encode('event: run_accepted\ndata: {"runId":"r'));
        controller.enqueue(encoder.encode('1"}\n\nevent: turn_completed\ndata: {"content":"ok"}\n\n'));
        controller.close();
      },
    });
    const frames: string[] = [];
    await readFrames(new Response(body), (f) => frames.push(f.eventType));
    expect(frames).toEqual(['run_accepted', 'turn_completed']);
  });
});
