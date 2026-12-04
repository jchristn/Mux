/** One Server-Sent Event: its `event:` name and the joined `data:` lines. */
export interface SseMessage {
  /** The `event:` field, or `message` when absent. */
  event: string;
  /** The `data:` lines joined with newlines. */
  data: string;
  /** The `id:` field, when present. */
  id?: string;
}

/**
 * Incremental Server-Sent Events parser: feed decoded text chunks, get complete messages back. Handles `\n`, `\r\n`,
 * and `\r` line ends, comments, and messages split across chunks.
 */
export class SseParser {
  private buffer = "";
  private event = "";
  private data: string[] = [];
  private id: string | undefined;

  /** Add a chunk and return the messages it completed. */
  push(chunk: string): SseMessage[] {
    this.buffer += chunk;
    const out: SseMessage[] = [];
    for (;;) {
      const match = /\r\n|\r|\n/.exec(this.buffer);
      if (!match) break;
      // A lone \r at the end of the buffer may be the first half of \r\n: wait for more.
      if (match[0] === "\r" && match.index === this.buffer.length - 1) break;
      const line = this.buffer.slice(0, match.index);
      this.buffer = this.buffer.slice(match.index + match[0].length);
      const message = this.line(line);
      if (message) out.push(message);
    }
    return out;
  }

  /** Flush a final message that had no trailing blank line. */
  end(): SseMessage[] {
    const out: SseMessage[] = [];
    if (this.buffer.length > 0) {
      const message = this.line(this.buffer);
      this.buffer = "";
      if (message) out.push(message);
    }
    const last = this.line("");
    if (last) out.push(last);
    return out;
  }

  private line(line: string): SseMessage | undefined {
    if (line.length === 0) {
      if (this.data.length === 0 && this.event.length === 0) return undefined;
      const message: SseMessage = { event: this.event || "message", data: this.data.join("\n") };
      if (this.id !== undefined) message.id = this.id;
      this.event = "";
      this.data = [];
      return message;
    }
    if (line.startsWith(":")) return undefined;
    const colon = line.indexOf(":");
    const field = colon < 0 ? line : line.slice(0, colon);
    let value = colon < 0 ? "" : line.slice(colon + 1);
    if (value.startsWith(" ")) value = value.slice(1);
    if (field === "event") this.event = value;
    else if (field === "data") this.data.push(value);
    else if (field === "id") this.id = value;
    return undefined;
  }
}

/**
 * Read a `text/event-stream` response body as messages. Streams through `response.body` where the platform has it;
 * where it does not (React Native's `fetch`), reads the whole body and parses it at the end.
 */
export async function* readSse(response: Response): AsyncGenerator<SseMessage, void, undefined> {
  const parser = new SseParser();
  const body = response.body;
  if (!body || typeof body.getReader !== "function") {
    const text = await response.text();
    yield* parser.push(text);
    yield* parser.end();
    return;
  }
  const reader = body.getReader();
  const decoder = new TextDecoder();
  try {
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      yield* parser.push(decoder.decode(value, { stream: true }));
    }
    yield* parser.push(decoder.decode());
    yield* parser.end();
  } finally {
    reader.releaseLock();
  }
}
