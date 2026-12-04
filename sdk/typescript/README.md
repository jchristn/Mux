# @mux/sdk

A thin TypeScript driver for the [mux](../../README.md) CLI. It does not reimplement the agent — it spawns
`mux print --output-format jsonl`, parses the newline-delimited event stream, and hands you typed events
plus an aggregated result. Because it wraps the CLI and its `contractVersion`-versioned JSONL contract, the
SDK stays backend-agnostic and in lockstep with mux itself.

## Requirements

- Node.js 20+
- The `mux` CLI installed and on `PATH` (or reachable via `muxPath` / `muxArgs`)

## Install

```bash
npm install @mux/sdk
```

## Quick start

Run a prompt to completion:

```ts
import { Mux } from "@mux/sdk";

const mux = new Mux({ yolo: true });
const result = await mux.run("summarize README.md");

console.log(result.text);        // the assistant's answer
console.log(result.status);      // "completed"
console.log(result.exitCode);    // 0
```

Stream events as they arrive:

```ts
for await (const event of mux.runStreamed("refactor AuthService")) {
  if (event.eventType === "assistant_text") process.stdout.write(event.text);
  if (event.eventType === "tool_call_completed") console.error(`[tool] ${event.toolName}`);
}
```

Hold a multi-turn conversation (threaded through a mux session, so turn N sees turns 1..N-1):

```ts
const thread = mux.startThread();
await thread.run("start a security review");
const followUp = await thread.run("now scan the dependencies");
console.log(followUp.text);

// Later, in another process, resume by id:
const resumed = mux.resumeThread(thread.id);
await resumed.run("summarize what you found");
```

Constrain, confine, and govern a run the same way the CLI does:

```ts
const mux = new Mux({
  yolo: true,
  sandbox: "workspace-write",
  addDir: ["../shared"],
  denyTools: ["run_process"],
  maxTurns: 8,
  maxTokenBudget: 200_000,
});
```

## Pointing at the binary

By default the SDK spawns `mux` from `PATH`. Override it when mux is elsewhere or launched indirectly:

```ts
// A specific binary:
new Mux({ muxPath: "/usr/local/bin/mux" });

// Run the built DLL directly (no global install):
new Mux({ muxPath: "dotnet", muxArgs: ["/path/to/Mux.Cli.dll"] });
```

## API

### `new Mux(options?: MuxOptions)`

Shared options applied to every call; any field is overridable per call.

| Option | Type | Maps to |
|---|---|---|
| `muxPath` | `string` | the executable (default `"mux"`) |
| `muxArgs` | `string[]` | args before `print` (e.g. a DLL path) |
| `endpoint` / `model` / `baseUrl` / `adapterType` | `string` | `--endpoint` / `--model` / `--base-url` / `--adapter-type` |
| `configDir` / `workingDirectory` | `string` | `--config-dir` / `--working-directory` |
| `temperature` / `maxTokens` | `number` | `--temperature` / `--max-tokens` |
| `maxTurns` / `maxTokenBudget` | `number` | `--max-turns` / `--max-token-budget` |
| `systemPrompt` / `appendSystemPrompt` | `string` | `--system-prompt` / `--append-system-prompt` |
| `yolo` | `boolean` | `--yolo` |
| `approvalPolicy` | `"auto" \| "deny"` | `--approval-policy` |
| `sandbox` | `"none" \| "read-only" \| "workspace-write"` | `--sandbox` |
| `allowTools` / `denyTools` | `string[]` | `--allow-tools` / `--deny-tools` (comma-joined) |
| `addDir` | `string[]` | repeated `--add-dir` |
| `mcpConfig` / `strictMcpConfig` | `string` / `boolean` | `--mcp-config` / `--strict-mcp-config` |
| `ignoreCertErrors` | `boolean` | `--ignore-cert-errors` |
| `env` | `Record<string,string>` | extra environment for the spawned process |

### `mux.run(prompt, overrides?): Promise<RunResult>`

Runs to completion and returns the aggregated result: `text`, `sessionId`, `status`, `exitCode`,
`iterationsCompleted`, `toolCallCount`, `errorCount`, `durationMs`, `finalEstimatedTokens`, `inputTokens`,
`outputTokens`, `totalTokens`, `stderr`, and the full ordered `events` array. The token fields come from the
`run_completed` event's `usage` block (provider-reported; `0` when the backend reports none).

### `mux.runStreamed(prompt, overrides?): AsyncGenerator<MuxEvent>`

Yields each event as it arrives. The process is spawned when iteration begins and torn down when it ends.

### `mux.startThread(sessionId?) / mux.resumeThread(sessionId): Thread`

A `Thread` runs every turn under one mux session id (`--session-id`), so history accumulates across turns
in mux's own session store. `Thread.run` / `Thread.runStreamed` mirror the client methods.

### `buildPrintArgs(options, sessionId, prompt): string[]`

Returns the exact `mux print` argv the SDK would spawn — handy for debugging or logging.

### Event types

`MuxEvent` is a discriminated union on `eventType`: `run_started`, `assistant_text`,
`tool_call_proposed`, `tool_call_approved`, `tool_call_completed`, `error`, `heartbeat`,
`run_completed`, and a permissive `UnknownEvent` fallback so new event types in a known contract version
don't break consumers. See [`src/index.ts`](src/index.ts) for the full shapes.

## REST client (`@mux/sdk/rest`)

`@mux/sdk/rest` is the typed client for a running `mux serve` (or the tray agent): every `/v3.0` REST route, the
`/v3.0/ws` socket, and the chat stream. It uses only `fetch` and `WebSocket`, so it runs in browsers, React Native,
VS Code, and Node. Operation groups are named after the OpenAPI tags and methods after their operationIds.

```ts
import { ApiError, MuxClient, collectAll } from "@mux/sdk/rest";

const mux = new MuxClient({ baseUrl: "http://127.0.0.1:8710", apiKey: process.env.MUX_API_KEY });

const page = await mux.sessions.listSessions({ pageSize: 50, sortBy: "updatedUtc", sortDir: "desc" });
const everything = await collectAll((pageNumber) => mux.endpoints.listEndpoints({ pageNumber, pageSize: 1000 }));
await mux.settings.patchSettings({ maxAgentIterations: 40 });

try {
  await mux.sessions.getSession("ses_missing");
} catch (err) {
  if (err instanceof ApiError) console.error(err.status, err.code, err.requestId, err.errors);
}

for await (const event of mux.chatStream({ endpoint: "local", messages: [{ role: "user", content: "hi" }] })) {
  if (event.eventType === "assistant_text") process.stdout.write(String(event.text));
}

const socket = await mux.socket({ all: true });
socket.on("endpoints_changed", () => refreshEndpoints());
socket.on("approval_requested", (e) => socket.approve(String(e.runId), String(e.toolCallId), "y"));
```

- **Authentication:** `apiKey` is sent as `Authorization: Bearer`. A browser signed in to the dashboard omits it and
  sets `credentials: "include"` when cross-origin. Sockets use a one-use ticket from `POST /v3.0/api/ws-tickets` by
  default; pass `factory` (for example one built on the `ws` package) to send the bearer header instead.
- **Errors:** every non-2xx answer throws `ApiError` (`status`, `code`, `message`, `requestId`, `errors`,
  `detailCode`); a request that never got an answer is `status` 0, `code` `NetworkError`.
- **Lists:** list routes return `Page<T>` (`items`, `pageNumber`, `pageSize`, `totalCount`, `totalPages`);
  `paginate` and `collectAll` walk the pages.
- **Questions:** send `askUser: true` with `chatStream` to receive `ask_user` events. `kind` is `choice` (pick
  from `options`, several when `multiSelect`) or `confirm` (yes/no). `askUserOptions(event)` lists what to show
  (`Yes` and `No` for `confirm`), and `mux.answerQuestion(event, answer)` answers with labels (`confirmAnswer(true)`
  sends the wire label `Yes`; show localized text, never send it), `{ other: text }`, or `{ skip: true }` to dismiss.
- **Relay:** behind Mux Cloud, `baseUrl` is the relay's machine prefix and `headers` carries the relay's own
  authorization; the socket URL keeps the prefix.

The operation groups and models in `src/rest/generated` come from the server's OpenAPI document. After changing a
route, regenerate from a running server and commit the result:

```bash
npm run generate -- http://127.0.0.1:8710/openapi.json
```

## Exit codes

`RunResult.exitCode` mirrors the CLI: `0` success, `1` error, `2` tool call denied. Governance and schema
refusals surface as `error` events (with codes like `tool_call_denied`, `budget_exceeded`,
`schema_validation_failed`) and the corresponding non-zero exit code.

## Development

```bash
npm install      # dev deps (typescript, @types/node)
npm run build    # tsc -> dist/esm (ES modules and types) and dist/cjs (CommonJS)
npm test         # node --test (hermetic; a fake mux and a mock fetch, no network or model)
MUX_SDK_LIVE_CLI=../../src/Mux.Cli/bin/Debug/net10.0/Mux.Cli.dll npm run test:live   # against a real mux serve
```

The test suite spawns a stand-in `mux` (`test/fake-mux.mjs`) that emits a canned event stream and records
its argv, so it verifies argument construction, event parsing, result aggregation, streaming, exit-code
handling, and thread session continuity without a real model or backend.

## License

[MIT](../../LICENSE.md)
