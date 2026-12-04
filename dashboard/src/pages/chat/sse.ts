/**
 * A Server-Sent Events reader for `POST /v3.0/api/chat/stream` (EventSource cannot POST). Implements the parts of the
 * WHATWG event-stream format the server uses: `event:` and `data:` fields (multi-line data joined with newlines),
 * comments, and CR, LF, or CRLF line endings, with input arriving in arbitrary chunks.
 */

/** One dispatched event. `event` is `message` when the server named none. */
export interface SseMessage {
  event: string;
  data: string;
}

/** Incremental parser: feed text chunks, get complete events. */
export class SseParser {
  private buffer = '';
  private eventName = '';
  private data: string[] = [];
  private pendingCr = false;

  /** Parse a chunk and return the events it completed. */
  feed(chunk: string): SseMessage[] {
    let text = chunk;
    // A CR at the end of the previous chunk may be the first half of a CRLF.
    if (this.pendingCr && text.startsWith('\n')) text = text.slice(1);
    this.pendingCr = false;
    this.buffer += text;
    const out: SseMessage[] = [];
    for (;;) {
      const match = /\r\n|\r|\n/.exec(this.buffer);
      if (!match) break;
      if (match[0] === '\r' && match.index === this.buffer.length - 1) {
        // Cannot tell CR from CRLF yet; treat it as a line end and drop a following LF.
        this.pendingCr = true;
      }
      const line = this.buffer.slice(0, match.index);
      this.buffer = this.buffer.slice(match.index + match[0].length);
      const event = this.line(line);
      if (event) out.push(event);
    }
    return out;
  }

  /** Flush at end of stream: an event whose blank line never arrived is still dispatched. */
  end(): SseMessage[] {
    const out: SseMessage[] = [];
    if (this.buffer) {
      const event = this.line(this.buffer);
      this.buffer = '';
      if (event) out.push(event);
    }
    const last = this.dispatch();
    if (last) out.push(last);
    return out;
  }

  private line(line: string): SseMessage | null {
    if (line === '') return this.dispatch();
    if (line.startsWith(':')) return null;
    const colon = line.indexOf(':');
    const field = colon < 0 ? line : line.slice(0, colon);
    let value = colon < 0 ? '' : line.slice(colon + 1);
    if (value.startsWith(' ')) value = value.slice(1);
    if (field === 'event') this.eventName = value;
    else if (field === 'data') this.data.push(value);
    return null;
  }

  private dispatch(): SseMessage | null {
    if (!this.data.length) {
      this.eventName = '';
      return null;
    }
    const message = { event: this.eventName || 'message', data: this.data.join('\n') };
    this.eventName = '';
    this.data = [];
    return message;
  }
}

/** A parsed stream frame: the JSON payload with its `eventType` (from the payload, else the SSE event name). */
export interface StreamFrame {
  eventType: string;
  [key: string]: unknown;
}

/** Parse an event's JSON data into a frame. Data that is not a JSON object is ignored (returns null). */
export function toFrame(message: SseMessage): StreamFrame | null {
  try {
    const value: unknown = JSON.parse(message.data);
    if (!value || typeof value !== 'object' || Array.isArray(value)) return null;
    const record = value as Record<string, unknown>;
    const eventType = typeof record.eventType === 'string' && record.eventType ? record.eventType : message.event;
    return { ...record, eventType };
  } catch {
    return null;
  }
}

/** Read a streaming Response body to the end, calling `onFrame` for each JSON event. */
export async function readFrames(response: Response, onFrame: (frame: StreamFrame) => void): Promise<void> {
  const parser = new SseParser();
  const emit = (messages: SseMessage[]) => {
    for (const message of messages) {
      const frame = toFrame(message);
      if (frame) onFrame(frame);
    }
  };
  const reader = response.body?.getReader();
  if (!reader) {
    emit(parser.feed(await response.text()));
    emit(parser.end());
    return;
  }
  const decoder = new TextDecoder();
  for (;;) {
    const chunk = await reader.read();
    if (chunk.done) break;
    emit(parser.feed(decoder.decode(chunk.value, { stream: true })));
  }
  emit(parser.feed(decoder.decode()));
  emit(parser.end());
}
