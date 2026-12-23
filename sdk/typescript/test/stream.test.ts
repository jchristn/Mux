// Tests of the chat stream (Server-Sent Events) and the /v3.0/ws socket client, with a mock fetch and a fake
// WebSocket.
import { test } from "node:test";
import assert from "node:assert/strict";

import { ApiError, MuxClient, MuxSocket, SseParser, type SocketEvent, type WebSocketLike } from "../src/rest/index.ts";

function sseResponse(chunks: string[]): Response {
  const encoder = new TextEncoder();
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) controller.enqueue(encoder.encode(chunk));
      controller.close();
    },
  });
  return new Response(stream, { status: 200, headers: { "Content-Type": "text/event-stream" } });
}

test("SseParser handles CRLF, comments, multi-line data, and split chunks", () => {
  const parser = new SseParser();
  assert.deepEqual(parser.push(": keepalive\r\nevent: a\r\ndata: one\r\n"), []);
  assert.deepEqual(parser.push("data: two\r\n\r"), []);
  assert.deepEqual(parser.push("\nevent: b\ndata:x\n\n"), [
    { event: "a", data: "one\ntwo" },
    { event: "b", data: "x" },
  ]);
  assert.deepEqual(parser.push("data: tail"), []);
  assert.deepEqual(parser.end(), [{ event: "message", data: "tail" }]);
});

test("chatStream yields run events across chunk boundaries and stops at turn_completed", async () => {
  const frames = [
    'event: run_accepted\ndata: {"eventType":"run_accepted","runId":"r1","sessionId":"s1"}\n\n',
    'event: assistant_text\ndata: {"contractVersion":2,"eventType":"assistant_te',
    'xt","timestampUtc":"2026-12-03T00:00:00Z","text":"Hel"}\n\nevent: assistant_text\ndata: {"contractVersion":2,"eventType":"assistant_text","text":"lo"}\n\n',
    'event: turn_completed\ndata: {"eventType":"turn_completed","role":"assistant","id":"s1","content":"Hello"}\n\n',
    'event: ignored\ndata: {"eventType":"after_end"}\n\n',
  ];
  let seen: { url: string; init: RequestInit } | undefined;
  const client = new MuxClient({
    apiKey: "k",
    fetch: async (url, init) => {
      seen = { url, init };
      return sseResponse(frames);
    },
  });
  const events: string[] = [];
  let text = "";
  for await (const event of client.chatStream({ endpoint: "local", messages: [{ role: "user", content: "hi" }] })) {
    events.push(event.eventType);
    if (event.eventType === "assistant_text") text += (event as { text: string }).text;
  }
  assert.deepEqual(events, ["run_accepted", "assistant_text", "assistant_text", "turn_completed"]);
  assert.equal(text, "Hello");
  assert.equal(seen?.url, "http://127.0.0.1:8710/v3.0/api/chat/stream");
  assert.equal((seen?.init.headers as Record<string, string>)["Accept"], "text/event-stream");
});

test("chatStream ends on a terminal error but not on a run error envelope", async () => {
  const frames = [
    'event: error\ndata: {"contractVersion":2,"eventType":"error","code":"tool_failed","errorCode":"tool_failed","message":"x"}\n\n',
    'event: error\ndata: {"eventType":"error","code":"UpstreamError","message":"down","requestId":"req_1"}\n\n',
    'event: turn_completed\ndata: {"eventType":"turn_completed"}\n\n',
  ];
  const client = new MuxClient({ fetch: async () => sseResponse(frames) });
  const events: string[] = [];
  for await (const event of client.chatStream({})) events.push(event.eventType + ":" + String(event["code"]));
  assert.deepEqual(events, ["error:tool_failed", "error:UpstreamError"]);
});

test("chatStream works without a streaming body (React Native fetch)", async () => {
  const body = 'event: run_accepted\ndata: {"eventType":"run_accepted","runId":"r","sessionId":"s"}\n\nevent: run_canceled\ndata: {"eventType":"run_canceled","runId":"r","sessionId":"s"}\n\n';
  const response = { ok: true, status: 200, headers: new Headers(), body: null, text: async () => body } as unknown as Response;
  const client = new MuxClient({ fetch: async () => response });
  const events: string[] = [];
  for await (const event of client.chatStream({})) events.push(event.eventType);
  assert.deepEqual(events, ["run_accepted", "run_canceled"]);
});

test("chatStream throws ApiError when the server refuses the request", async () => {
  const client = new MuxClient({ fetch: async () => new Response(JSON.stringify({ code: "NotFound", message: "No endpoint." }), { status: 404 }) });
  await assert.rejects(async () => {
    for await (const _ of client.chatStream({ endpoint: "nope" })) {
      assert.fail("no events expected");
    }
  }, (err: unknown) => err instanceof ApiError && err.code === "NotFound");
});

class FakeSocket implements WebSocketLike {
  readyState = 0;
  sent: string[] = [];
  onopen: ((event: unknown) => void) | null = null;
  onmessage: ((event: { data: unknown }) => void) | null = null;
  onclose: ((event: { code: number; reason: string }) => void) | null = null;
  onerror: ((event: unknown) => void) | null = null;
  readonly url: string;
  readonly headers: Record<string, string> | undefined;

  constructor(url: string, headers?: Record<string, string>) {
    this.url = url;
    this.headers = headers;
    queueMicrotask(() => {
      this.readyState = 1;
      this.onopen?.({});
    });
  }

  send(data: string): void {
    this.sent.push(data);
  }

  close(code = 1000, reason = ""): void {
    this.readyState = 3;
    this.onclose?.({ code, reason });
  }

  emit(frame: unknown): void {
    this.onmessage?.({ data: typeof frame === "string" ? frame : JSON.stringify(frame) });
  }
}

test("socket URL keeps the scheme security and any relay prefix", () => {
  assert.equal(MuxSocket.urlFor("http://127.0.0.1:8710"), "ws://127.0.0.1:8710/v3.0/ws");
  assert.equal(MuxSocket.urlFor("https://cloud.example/relay/m/mch_1/"), "wss://cloud.example/relay/m/mch_1/v3.0/ws");
});

test("socket with a factory and a key authenticates with a bearer header and sends subscriptions", async () => {
  let fake: FakeSocket | undefined;
  const client = new MuxClient({ apiKey: "k", fetch: async () => assert.fail("no ticket needed") as never });
  const socket = await client.socket({ factory: (url, headers) => (fake = new FakeSocket(url, headers)), all: true, sessionId: "s1" });
  assert.equal(fake?.url, "ws://127.0.0.1:8710/v3.0/ws");
  assert.equal(fake?.headers?.["Authorization"], "Bearer k");
  assert.deepEqual(fake?.sent.map((s) => JSON.parse(s)), [
    { action: "subscribe", all: true },
    { action: "subscribe", sessionId: "s1" },
  ]);

  const changed: string[] = [];
  const all: string[] = [];
  socket.on("endpoints_changed", (e) => changed.push(String((e as { endpointIds: string[] }).endpointIds[0])));
  socket.on("*", (e) => all.push(e.eventType));
  fake?.emit({ eventType: "server_connected", product: "mux", version: "3.0.0" });
  fake?.emit({ eventType: "endpoints_changed", change: "changed", origin: "file", endpointIds: ["ep_1"] });
  fake?.emit({ eventType: "config_changed", change: "changed", section: "mcpServers", file: "mcp-servers.json", recordIds: ["mcp_1"] });
  fake?.emit("not json");
  fake?.emit({ action: "no eventType" });
  socket.approve("r1", "call_1", "always");
  socket.answer(undefined, "q1", { answers: ["Postgres"] });
  socket.approve("r1", "call_2", "always-tool");
  socket.approve("r1", "call_3", "always-pattern:dotnet test *");
  assert.deepEqual(changed, ["ep_1"]);
  assert.deepEqual(all, ["server_connected", "endpoints_changed", "config_changed"]);
  assert.deepEqual(JSON.parse(fake?.sent[2] ?? ""), { action: "approve", runId: "r1", toolCallId: "call_1", decision: "always" });
  assert.deepEqual(JSON.parse(fake?.sent[3] ?? ""), { action: "answer", questionId: "q1", answers: ["Postgres"] });
  assert.deepEqual(JSON.parse(fake?.sent[4] ?? ""), { action: "approve", runId: "r1", toolCallId: "call_2", decision: "always-tool" });
  assert.deepEqual(JSON.parse(fake?.sent[5] ?? ""), { action: "approve", runId: "r1", toolCallId: "call_3", decision: "always-pattern:dotnet test *" });

  const iterated: SocketEvent[] = [];
  const done = (async () => {
    for await (const event of socket) iterated.push(event);
  })();
  socket.close();
  await done;
  assert.deepEqual(iterated.map((e) => e.eventType), ["server_connected", "endpoints_changed", "config_changed"]);
  assert.deepEqual(await socket.closed, { code: 1000, reason: "" });
});

test("socket without bearer support fetches a ws ticket and puts it in the URL", async () => {
  const requests: string[] = [];
  let fake: FakeSocket | undefined;
  const client = new MuxClient({
    apiKey: "k",
    fetch: async (url, init) => {
      requests.push((init.method ?? "GET") + " " + url);
      return new Response(JSON.stringify({ ticket: "t/1", expiresUtc: "2026-12-03T00:00:30Z" }), { status: 201 });
    },
  });
  const socket = await client.socket({ auth: "ticket", factory: (url, headers) => (fake = new FakeSocket(url, headers)), runId: "r1" });
  assert.deepEqual(requests, ["POST http://127.0.0.1:8710/v3.0/api/ws-tickets"]);
  assert.equal(fake?.url, "ws://127.0.0.1:8710/v3.0/ws?ticket=t%2F1");
  assert.equal(fake?.headers, undefined);
  assert.deepEqual(JSON.parse(fake?.sent[0] ?? ""), { action: "subscribe", runId: "r1" });
  socket.close();
});
