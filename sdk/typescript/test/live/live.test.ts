// The REST client against a real `mux serve` on 127.0.0.1. Skipped unless one of these is set:
//   MUX_SDK_LIVE_CLI   path to a built Mux.Cli.dll; the test starts `dotnet <dll> serve` on a free port with a temporary
//                      config directory and stops it afterwards
//   MUX_SDK_LIVE_URL and MUX_SDK_LIVE_KEY   a server that is already running (use a throwaway config directory)
// Run with `npm run test:live`.
import { after, before, test } from "node:test";
import assert from "node:assert/strict";
import { spawn, execFileSync, type ChildProcess } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

import { ApiError, MuxClient, collectAll, type SocketEvent } from "../../src/rest/index.ts";

const cli = process.env.MUX_SDK_LIVE_CLI;
const skip = !cli && !(process.env.MUX_SDK_LIVE_URL && process.env.MUX_SDK_LIVE_KEY) ? "set MUX_SDK_LIVE_CLI or MUX_SDK_LIVE_URL and MUX_SDK_LIVE_KEY" : false;
let baseUrl = process.env.MUX_SDK_LIVE_URL ?? "";
let apiKey = process.env.MUX_SDK_LIVE_KEY ?? "";
let server: ChildProcess | undefined;
let configDir: string | undefined;

async function freePort(): Promise<number> {
  return await new Promise((resolve, reject) => {
    const probe = createServer();
    probe.once("error", reject);
    probe.listen(0, "127.0.0.1", () => {
      const address = probe.address();
      probe.close(() => resolve(typeof address === "object" && address ? address.port : 0));
    });
  });
}

before(async () => {
  if (skip || !cli) return;
  configDir = mkdtempSync(join(tmpdir(), "mux-sdk-live-"));
  const port = await freePort();
  apiKey = "sdk-live-" + port;
  baseUrl = "http://127.0.0.1:" + port;
  server = spawn("dotnet", [cli, "serve"], {
    env: { ...process.env, MUX_CONFIG_DIR: configDir, MUX_REST_HOST: "127.0.0.1", MUX_REST_PORT: String(port), MUX_REST_APIKEY: apiKey },
    stdio: "ignore",
  });
  for (let i = 0; i < 120; i++) {
    try {
      const res = await fetch(baseUrl + "/v3.0/api/health");
      if (res.ok) return;
    } catch {
      // not listening yet
    }
    await new Promise((r) => setTimeout(r, 250));
  }
  throw new Error("mux serve did not answer on " + baseUrl);
});

after(() => {
  server?.kill();
  if (configDir) rmSync(configDir, { recursive: true, force: true });
});

test("the generated client matches the server's OpenAPI document", { skip }, () => {
  const script = fileURLToPath(new URL("../../scripts/generate-rest.mjs", import.meta.url));
  const out = execFileSync(process.execPath, [script, "--check", baseUrl + "/openapi.json"], { encoding: "utf8" });
  assert.match(out, /is current/);
});

test("sessions: create, read, page, replace, label, export, and delete", { skip }, async () => {
  const mux = new MuxClient({ baseUrl, apiKey });
  const created = await mux.sessions.createSession({ title: "SDK live", messages: [{ role: "user", content: "hello from the sdk" }] });
  assert.match(created.id, /^ses_/);
  const detail = await mux.sessions.getSession(created.id);
  assert.equal(detail.messages[0].content, "hello from the sdk");
  const replaced = await mux.sessions.replaceSession(created.id, { title: "Renamed", messages: [{ role: "user", content: "a" }, { role: "assistant", content: "b" }] });
  assert.equal(replaced.messageCount, 2);
  await mux.sessions.updateSessionMetadata(created.id, { addLabels: ["sdk"] });
  const labeled = await mux.sessions.listSessions({ label: "sdk", pageSize: 5 });
  assert.equal(labeled.totalCount, 1);
  assert.equal(labeled.items[0].title, "Renamed");
  const all = await collectAll((pageNumber) => mux.sessions.listSessions({ pageNumber, pageSize: 1 }));
  assert.ok(all.some((s) => s.id === created.id));
  const markdown = await mux.sessions.exportSession(created.id, { format: "md" });
  assert.match(markdown, /Renamed/);
  await mux.sessions.deleteSession(created.id);
  const missing = await mux.sessions.getSession(created.id).catch((e: unknown) => e);
  assert.ok(missing instanceof ApiError);
  assert.equal(missing.code, "NotFound");
  assert.match(missing.requestId ?? "", /^req_/);
});

test("validation and authentication errors arrive as ApiError", { skip }, async () => {
  const mux = new MuxClient({ baseUrl, apiKey });
  const invalid = await mux.sessions.createSession({ messages: [] }).catch((e: unknown) => e);
  assert.ok(invalid instanceof ApiError);
  assert.equal(invalid.status, 400);
  assert.ok(invalid.errors.some((e) => e.field === "messages"), JSON.stringify(invalid.body));
  const anonymous = await new MuxClient({ baseUrl }).sessions.listSessions().catch((e: unknown) => e);
  assert.ok(anonymous instanceof ApiError && anonymous.isUnauthorized);
});

test("settings patch and the field catalog", { skip }, async () => {
  const mux = new MuxClient({ baseUrl, apiKey });
  const before = await mux.settings.getSettings();
  const result = await mux.settings.patchSettings({ maxAgentIterations: before.maxAgentIterations === 30 ? 31 : 30 });
  assert.ok(result.changed.includes("maxAgentIterations"), JSON.stringify(result));
  const fields = await mux.settings.getSettingsFields();
  assert.ok(fields.fields.length > 10);
});

test("the socket opens with a ticket and reports a session change", { skip: skip || (typeof WebSocket === "undefined" ? "no global WebSocket" : false) }, async () => {
  const mux = new MuxClient({ baseUrl, apiKey });
  const socket = await mux.socket({ all: true });
  const seen: SocketEvent[] = [];
  const changed = new Promise<void>((resolve) => {
    socket.on("sessions_changed", () => resolve());
  });
  socket.on("*", (e) => seen.push(e));
  await new Promise((r) => setTimeout(r, 200));
  const created = await mux.sessions.createSession({ messages: [{ role: "user", content: "ping" }] });
  await Promise.race([changed, new Promise((_, reject) => setTimeout(() => reject(new Error("no sessions_changed: " + JSON.stringify(seen))), 5000))]);
  assert.equal(seen[0].eventType, "server_connected");
  socket.close();
  await socket.closed;
  await mux.sessions.deleteSession(created.id);
});

test("the chat stream refuses an unknown endpoint", { skip }, async () => {
  const mux = new MuxClient({ baseUrl, apiKey });
  const events: string[] = [];
  const outcome = await (async () => {
    for await (const event of mux.chatStream({ endpoint: "no-such-endpoint", messages: [{ role: "user", content: "hi" }] })) events.push(event.eventType);
  })().catch((e: unknown) => e);
  if (outcome instanceof ApiError) assert.ok(outcome.status >= 400, String(outcome.status));
  else assert.equal(events[events.length - 1], "error", events.join(","));
});
