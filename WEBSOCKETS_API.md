# mux WebSockets API

`mux serve` and the tray agent host one WebSocket endpoint, `/v3.0/ws`, on the same port as the REST API. Every mux
surface uses it: the web dashboard and VS Code watch runs and answer tool approvals over it, and the terminal and
desktop app publish the runs they drive in their own process into it so the other surfaces can mirror them. Mux
Cloud relays the same socket to the cloud dashboard and the mobile app (section 9).

This document covers the full message surface of `/v3.0/ws` and the chat stream's Server-Sent Events. The REST API is
in [docs/REST_API.md](docs/REST_API.md) and the MCP server (`mux mcp serve`) in [MCP_API.md](MCP_API.md). What changed
from 2.x (the socket path, `?apiKey=`, `server.connected`, `notify-transcript`, the 2.x chat stream events) is in
[docs/MIGRATING_TO_3.0.md](docs/MIGRATING_TO_3.0.md).

## 1. Protocol summary

- URL: `ws://127.0.0.1:<port>/v3.0/ws` (default port 8710). `wss://` when the server runs with `rest.ssl`.
- Every message is one JSON text frame. Binary frames are ignored.
- Server frames carry an `eventType` discriminator. Client frames carry an `action` discriminator.
- Run event frames are the **canonical event envelope**: byte for byte the shape `mux print --output-format jsonl`
  emits, including `contractVersion` (currently `2`), `eventType`, and `timestampUtc`.
- Field names are camelCase. `eventType` values and client `action` values are snake_case. Receivers ignore unknown
  fields and unknown `eventType` values.
- Error frames carry an `ErrorResponse` (section 8) with the same PascalCase codes as the REST API.
- Timestamps are UTC ISO 8601.

## 2. Authentication

The upgrade must carry exactly one credential (the server always has a key, `rest.apiKey`):

| Carrier | Example | Notes |
| --- | --- | --- |
| `Authorization` header | `Authorization: Bearer mux_...` | Native clients, VS Code, the Mux Cloud tunnel forwarder |
| `ticket` query parameter | `/v3.0/ws?ticket=...` | Browsers, which cannot set upgrade headers. Get one from `POST /v3.0/api/ws-tickets` (authenticated with the dashboard session cookie or the bearer key); each ticket opens one connection and expires after 30 seconds. |

The key is never accepted in the URL: `?apiKey=` was removed in 3.0, because URLs land in proxy and request logs.
When an `Authorization` header is present it alone decides. The session cookie does not open a WebSocket. A ticket
upgrade whose `Origin` is neither the server's own origin nor listed in `rest.allowedOrigins` is refused, and the
upgrade's `Host` must name the server (see `docs/REST_API.md`, Authentication). Repeated failures from one address
are refused with HTTP `429` and `Retry-After` before the upgrade.

A failed check sends one `error` frame and then closes the socket with status `1008` (policy violation). The refusal
is recorded in the audit log as `auth.websocket_denied` (`GET /v3.0/api/audit`), with reason `missing_credential` or
`invalid_credential`; the credential itself is never recorded.

```json
{ "eventType": "error", "code": "Unauthorized", "message": "Authentication required.", "requestId": "req_9f2c4b7a1d3e5f60" }
```

The relayed dashboard behind Mux Cloud also requests a ticket and connects with it; the tunnel forwarder adds the
machine's bearer key, which decides.

## 3. Connection lifecycle

1. Connect with the key as a bearer header, or with a ticket.
2. The server sends `server_connected`.
3. Optionally send `subscribe` with `all: true` to receive conversation-list changes.
4. Send at most one run or session `subscribe`.
5. The server replays the frames the run has already emitted (up to 512 per run), then streams new frames live.
6. A run-scoped subscription closes the socket with `1000` when the run ends. A session-scoped subscription stays
   open across runs.
7. Send `approve` frames to answer tool approvals at any time.
8. Close the socket when done. Closing never cancels a run. Cancel a run with `POST /v3.0/api/runs/{runId}/cancel`.

## 4. Server-to-client frames

### `server_connected`

Sent once after authentication.

| Field | Type | Description |
| --- | --- | --- |
| `eventType` | string | `server_connected` |
| `product` | string | `mux` |
| `version` | string | Server version |

```json
{ "eventType": "server_connected", "product": "mux", "version": "3.0.0" }
```

### `sessions_changed`

The conversation list changed (a run finished, a session was saved, renamed, tagged, or deleted). Sent to
sockets that subscribed with `all: true`. Refresh the list with `GET /v3.0/api/sessions`.

| Field | Type | Description |
| --- | --- | --- |
| `sessionId` | string | The session that changed, or empty when unknown |

### `transcript_changed`

A session's transcript changed without a run streaming through this hub (a turn persisted by the terminal or
desktop app, a `POST /v3.0/api/sessions` or `PUT /v3.0/api/sessions/{id}` write, or a session file changed on disk).
Sent to sockets subscribed to that session. Reload with `GET /v3.0/api/sessions/{id}`.

| Field | Type | Description |
| --- | --- | --- |
| `sessionId` | string | The session |

### `session_rewound`

A session's conversation was cut back by a rewind: `/retry` or `/undo --conversation` on any surface, or
`POST /v3.0/api/sessions/{id}/retry`. Sent to sockets subscribed to that session, just before the
`transcript_changed` that follows every rewind. Replace the shown transcript with `GET /v3.0/api/sessions/{id}`: the
saved conversation is now shorter than what the client shows, so a client that only appends must drop the cut turn.

| Field | Type | Description |
| --- | --- | --- |
| `sessionId` | string | The session |
| `messageCount` | int | Messages in the conversation after the rewind |
| `removedCount` | int | Messages the rewind cut |
| `filesRestored` | bool | Whether the files were restored to the state before the cut turn (git work trees only) |

```json
{ "eventType": "session_rewound", "sessionId": "9f1c...", "messageCount": 4, "removedCount": 2, "filesRestored": true }
```

### `endpoints_changed`

The endpoint list in `endpoints.json` changed on disk, whoever changed it: a REST call, the terminal or desktop app,
another process, or a hand edit. Sent to sockets that subscribed with `all: true`. The server watches the file
(native file events with a one-second poll fallback, debounced by 150 ms), so a burst of writes yields one frame, and
a write that leaves the list as it was yields none. Reload with `GET /v3.0/api/endpoints`. The frame never carries
endpoint values or secrets.

| Field | Type | Description |
| --- | --- | --- |
| `change` | string | `changed`, `removed` (the file was deleted), or `invalid` (the file no longer parses; the server keeps serving the last good list until it is fixed) |
| `origin` | string | Always `file` for now: the watcher cannot tell writers apart |
| `endpointIds` | string[] | Ids of the endpoints added, changed, or removed since the previous frame. Empty for `invalid`. Endpoints a hand edit left without an id are not listed; the next read assigns one and a second frame follows |

```json
{ "eventType": "endpoints_changed", "change": "changed", "origin": "file", "endpointIds": ["ep_01J..."] }
```

### `config_changed`

Another configuration file changed on disk. Sent to sockets that subscribed with `all: true`, once per file, with the
same watching and debounce as `endpoints_changed`. For a file whose records carry ids (`mcp-servers.json`,
`prompts.json`, `subagents.json`, `hooks.json`) the frame names the records that changed; other files are not parsed,
so a write that leaves their content as it was can still produce a frame. Reloading is always safe. Reload the
matching resource.

| Field | Type | Description |
| --- | --- | --- |
| `change` | string | `changed` or `removed` |
| `section` | string | `settings`, `mcpServers`, `prompts`, `subagents`, `hooks` (hooks and commands), `keybindings`, `pricing`, `skills`, or `routing` |
| `file` | string | The file name: `settings.json`, `mcp-servers.json`, `prompts.json`, `system-prompt.md`, `subagents.json`, `hooks.json`, `keybindings.json`, `pricing.json`, or `skills.json` |
| `recordIds` | string[] | Present only for the files with record ids: the ids of the records added, changed, or removed since the previous frame (compared against a snapshot taken when the first `all` subscriber connected). Empty when the file does not parse or nothing changed. Never carries values |

```json
{ "eventType": "config_changed", "change": "changed", "section": "mcpServers", "file": "mcp-servers.json", "recordIds": ["mcp_01J..."] }
```

### `pricing_refreshed`

A pricing refresh finished in the server process: an on-demand `POST /v3.0/api/pricing/refresh`, a switch through
`PUT /v3.0/api/pricing/source`, or a background refresh of stale provider prices. Sent to sockets that subscribed with
`all: true`, on success and on failure. The frame carries the outcome only, never prices: reload
`GET /v3.0/api/pricing/source` and `GET /v3.0/api/pricing/models`.

| Field | Type | Description |
| --- | --- | --- |
| `source` | string | The pricing source that was refreshed, for example `weathertop` |
| `success` | boolean | Whether new prices were fetched and cached; on failure the last good prices stay in use |
| `modelCount` | integer | How many models the new snapshot prices; 0 on failure |
| `fetchedUtc` | string or null | When the new snapshot was fetched (ISO 8601 UTC); null on failure |
| `errorCode` | string or null | On failure: `network`, `timeout`, `rate_limited`, `malformed`, `empty`, `http_error`, `io`, `unknown_source`, or a Weathertop code such as `not_ready` |

```json
{ "eventType": "pricing_refreshed", "source": "weathertop", "success": true, "modelCount": 190, "fetchedUtc": "2026-12-22T09:00:00.0000000Z", "errorCode": null }
```

### `error`

An `ErrorResponse` with `eventType: "error"`.

| Field | Type | Description |
| --- | --- | --- |
| `code` | string | `Unauthorized` (refused upgrade; the socket then closes with `1008`), `BadRequest` (a frame that is not a JSON object with an `action`, or an unknown action), `NotFound` (subscribe to an unknown run id), or `Forbidden` (an `approve` relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false) |
| `message` | string | English description; clients localize by `code` |
| `requestId` | string | The id of the upgrade request, also in its `X-Request-Id` header |
| `reason` | string | Present with `Forbidden`: `remote_approval_off` |

```json
{ "eventType": "error", "code": "NotFound", "message": "No run matched the subscription.", "requestId": "req_9f2c4b7a1d3e5f60" }
```

Run error envelopes (below) also use `eventType: "error"`. They carry `contractVersion` and a snake_case `errorCode`,
and the run may continue after one.

### Run event envelopes

Every frame of a subscribed run. Common fields: `contractVersion`, `eventType`, `timestampUtc`. A run has one id:
the `runId` on every frame below is the id the run routes (`/v3.0/api/runs/{runId}`), the `subscribe`, `approve`, and
`answer` actions, and `pendingQuestions` use, whichever surface started the run.

| `eventType` | Key fields | Meaning |
| --- | --- | --- |
| `run_started` | `runId`, `sessionId`, `endpointName`, `model`, `approvalPolicy`, `workingDirectory`, `maxIterations`, `toolsEnabled`, context window fields | The run began |
| `assistant_text` | `text` | A token delta of the reply |
| `assistant_thinking` | `text` | A reasoning delta, when the model streams reasoning |
| `tool_call_proposed` | `toolCall: { id, name, arguments }` | The model proposed a tool call |
| `approval_requested` | `runId`, `sessionId`, `toolCallId`, `toolName`, `arguments`, `toolAutoApproveSeconds`, `suggestedPattern`, `matchedRule` | The run is waiting for a decision on a tool call (section 6). `suggestedPattern` is the approval-rule pattern an "always allow this pattern" answer saves, or null; `matchedRule` names the ask rule that asked (`#2 ask read_file ".env*" (user)`), or null |
| `approval_resolved` | `runId`, `sessionId`, `toolCallId`, `decision` | The pending approval was decided: `y`, `always`, `always-tool`, `always-pattern[:<glob>]`, or `n` |
| `ask_user` | `runId`, `sessionId`, `questionId`, `question`, `kind` (`choice` or `confirm`), `options: [ { label, description } ]`, `multiSelect`, `allowOther`, `allowSkip`, `timeoutSeconds` | The model asked the user a question and the run is waiting (section 6a) |
| `ask_user_resolved` | `runId`, `sessionId`, `questionId`, `dismissed` | The question was answered, skipped, or timed out |
| `tool_call_approved` | `toolCallId`, and when present `matchedRule`, `savedRule`, `saveError` | The tool call will run. `matchedRule` names the approval rule that decided it (`#2 allow run_process "dotnet test *" (user)`), `savedRule` the rule an always answer saved, `saveError` why saving failed |
| `tool_call_completed` | `toolCallId`, `toolName`, `elapsedMs`, `result: { success, ... }` | The tool finished |
| `heartbeat` | `stepNumber` | Progress marker while tools run |
| `context_status` | `estimatedTokens`, `usableInputLimit`, `remainingTokens`, `remainingPercent`, `warningLevel` | Context window usage |
| `context_compacted` | `strategy`, `messagesBefore`, `messagesAfter`, `estimatedTokensBefore`, `estimatedTokensAfter` | History was compacted |
| `task_plan_updated` | `changeKind`, `changedTaskId`, `totalCount`, `completedCount`, `tasks` | The run's task plan changed |
| `hook` | `hookEvent`, `hookName`, `outcome`, `exitCode` | A configured hook ran |
| `run_steered` | `steeringId`, `text`, `source` (`tui`, `desktop`, `rest`, `websocket`), `iteration`, `receivedUtc` | A message sent into the running turn was added to the conversation before the next model call |
| `verify_started` | `command`, `attempt` | The configured verify command started after a run changed files (`settings.json` `verify`) |
| `verify_completed` | `command`, `attempt`, `passed`, `exitCode`, `timedOut`, `durationMs`, `output`, `outcome` (`passed`, `handed_back`, `limit_reached`, or `reported`) | The verify command finished; on `handed_back` its output went back to the model and the run continues |
| `route_selected` | `profile`, `rule`, `endpointName`, `model`, `callKind` (`main`, `compaction`, `summary`, or `title`), `warning` (omitted when null) | A routing rule (`routing.json`) sent a model call to a different endpoint than the previous call; see USAGE.md, Model routing and spend caps |
| `spend_status` | `runUsd`, `todayUsd`, `maxRunUsd`, `maxDailyUsd` (null caps are omitted), `unpricedModel` (omitted unless a model has no price) | Spend after each model call while a spend cap is set; when a cap (`settings.json` `limits`) is reached the run stops with an `error` whose `errorCode` is `spend_cap_reached` and the run status is `budget_exceeded` |
| `error` | `code`, `errorCode`, `message` | A run error |
| `run_completed` | `runId`, `sessionId`, `status`, `iterationsCompleted`, `toolCallCount`, `errorCount`, `durationMs`, `usage`, optional `modelCallCount`, `firstModelCallTtftMs`, `modelStreamingMs` | The run ended. Terminal. |

`run_completed` timing fields are optional and nonnegative. `modelCallCount` counts primary model calls, excluding
transport retries, compaction, and title generation. Omission means unknown, not zero.

## 5. Client-to-server frames

Every client frame is `{ "action": "...", ... }`. Field names are case-insensitive. A frame that is not a JSON object,
or names an unknown action, gets an `error` frame with `BadRequest`; the socket stays open.

### `subscribe` (run)

```json
{ "action": "subscribe", "runId": "8b2f..." }
```

Attach to one run (the id comes from the chat stream's `run_accepted` event or `GET /v3.0/api/runs`). The server
replays and then live-tails. The socket closes when the run ends. An unknown id returns `error` with
`NotFound`.

### `subscribe` (session)

```json
{ "action": "subscribe", "sessionId": "9f1c..." }
```

Attach to every run of a session: the runs already in flight and every run that starts later, from any surface.
Never errors when the session is idle. Also delivers `transcript_changed` for the session. This is what "mirror on
by default" uses when a conversation is opened.

Only one run or session subscription is allowed per socket; a second one is ignored.

### `subscribe` (all)

```json
{ "action": "subscribe", "all": true }
```

Receive `sessions_changed` for every conversation-list change, `endpoints_changed` and `config_changed` for
every configuration change, and `pricing_refreshed` for every pricing refresh. It combines with one run or session subscription on the same socket.

### `approve`

```json
{ "action": "approve", "runId": "8b2f...", "toolCallId": "call_1", "decision": "y" }
```

Resolve a pending tool approval. `decision` is `y` (approve once), `always` (approve for the rest of the run),
`always-tool` (approve and save an allow rule for the tool to settings.json), `always-pattern` or
`always-pattern:<glob>` (approve and save an allow rule for the frame's `suggestedPattern`, or for the glob given), or
anything else (deny). When `runId` is present, the approval resolves on that run, whether or not this socket
subscribed to it. Without `runId`, it resolves on the most recently attached run that has not ended. This
resolves the same pending approval as `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`.

### `answer`

```json
{ "action": "answer", "runId": "8b2f...", "questionId": "q_3c1...", "answers": ["Postgres"], "other": "and keep SQLite for tests", "skip": false }
```

Answer a pending `ask_user` question: `answers` are choice labels (one unless `multiSelect`; `Yes` or `No` for a
`confirm` question), `other` is free text,
and `skip: true` skips. Run targeting works like `approve`. Not gated by `cloud.allowRemoteToolApproval`, because a
question has no side effects of its own. This resolves the same question as `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`.

### `steer`

```json
{ "action": "steer", "runId": "8b2f...", "text": "Use the v2 client instead." }
```

Send a message into a running turn (steering), with the same rules as `POST /v3.0/api/runs/{runId}/steer`: it is added
to the conversation as a user message before the run's next model call, never during a tool call, and the run emits
`run_steered` when it is delivered. A refusal comes back as an `error` frame whose `reason` is the REST `detailCode`:
`RunFinished` (send the text as a new prompt), `RunNotSteerable` (the run is mirrored from a terminal or desktop process),
or `SteeringFull`; an unknown run is `NotFound`. Not gated by `cloud.allowRemoteToolApproval`, because steering only adds
words.

### `publish`

```json
{ "action": "publish", "runId": "8b2f...", "sessionId": "9f1c...", "endpointName": "openai-gpt4o",
  "model": "gpt-4o", "frame": "{\"eventType\":\"assistant_text\",\"text\":\"...\"}" }
```

Producer path. A surface that runs the engine in its own process (the terminal, the desktop app) streams its run
into the hub so other surfaces can mirror it. The first frame for a `runId` creates the run in the hub. Each
`frame` is one serialized canonical envelope, relayed verbatim to subscribers. A `run_completed` frame ends the
run.

### `notify`

```json
{ "action": "notify", "sessionId": "9f1c..." }
```

A surface changed the conversation list out of band (rename, duplicate, delete). The hub broadcasts
`sessions_changed`.

### `notify_transcript`

```json
{ "action": "notify_transcript", "sessionId": "9f1c..." }
```

An in-process surface persisted a turn without streaming a run through the hub. The hub broadcasts
`transcript_changed` to the session's subscribers and `sessions_changed` to list subscribers.

### `notify_rewound`

```json
{ "action": "notify_rewound", "sessionId": "9f1c...", "messageCount": 4, "removedCount": 2, "filesRestored": true }
```

An in-process surface (the terminal or desktop app) cut a session's conversation back and saved it. The hub broadcasts
`session_rewound` and `transcript_changed` to the session's subscribers and `sessions_changed` to list subscribers.

## 6. Tool approvals

A run started through `POST /v3.0/api/chat/stream` uses the `AutoSafe` policy. Read-only tools run
immediately. A tool that would prompt (writing a file, running a process) behaves as follows:

- If the server runs without interactive approvals (`mux serve` without `--allow-tools`, and the tray agent when
  it is not connected to Mux Cloud), the tool is denied.
- Otherwise the run pauses. The hub emits `approval_requested` into the run's stream, and the chat stream response
  also receives an `approval_requested` event of the same shape. A socket that subscribes while the run waits still sees the request,
  because it is part of the run's replay buffer.
- Any client may answer with an `approve` frame or `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`. The first answer wins. The hub
  then emits `approval_resolved`, and `tool_call_approved` or a denial error follows.
- `toolAutoApproveSeconds` is the countdown a client may show before approving on the user's behalf. The server
  never auto-approves on a timer, and canceling the run or disconnecting the chat stream denies the call.
- A run started with `autoApproveTools: true` (the dashboard's **Auto-approve tools** switch) approves these tools
  itself, so no `approval_requested` is emitted. It applies only when the caller could approve interactively.
- While a run waits, `GET /v3.0/api/runs/{runId}` reports status `awaiting_approval`.
- Approval rules (`approvalRules` in settings.json and `.mux/settings.json`, see `docs/CONFIG.md`) are checked first:
  a deny rule refuses the call, an ask rule always prompts, and an allow rule approves it with no
  `approval_requested`. Rules apply to every caller alike; a run whose caller cannot approve (no interactive
  approvals, or relayed while `cloud.allowRemoteToolApproval` is false) denies whatever would otherwise prompt.

For a run relayed from Mux Cloud while `cloud.allowRemoteToolApproval` is false, prompting tools are denied as if
interactive approvals were off, and `autoApproveTools` is ignored.

## 6a. Questions (`ask_user`)

A run started through `POST /v3.0/api/chat/stream` with `askUser: true` hands the model's `ask_user` calls to the user
(without it, the model is told no user is available and picks a default). The hub emits
`ask_user` into the run's stream (so it is in the replay buffer) and the chat stream response receives an `ask_user`
event of the same shape. Any client answers with an `answer` frame or `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`; the first answer wins and the
hub emits `ask_user_resolved`. An unanswered question times out after `timeoutSeconds` (900), and the model is told
to choose a sensible default. While a question waits, the run's status reads `awaiting_approval`, and
`GET /v3.0/api/runs` and `GET /v3.0/api/runs/{runId}` report `PendingQuestionCount` and `PendingQuestions` (each
question's id, text, `kind`, options, and `multiSelect`). A question also raises the Mux Cloud
`approval_requested` machine status, so a phone gets a push notification.

A question has a `kind`. `choice` (the default) offers 2 to 4 `options`, several of them when `multiSelect` is true.
`confirm` is a yes/no question: the model sends no options, the hub supplies the options `Yes` and `No`, and
`multiSelect` is always false. Clients render `confirm` as a yes/no prompt and may show localized text, but they answer
with the wire labels `Yes` or `No` (never localized), free text under `other`, or `skip`. A client that does not know
`kind` can treat every question as `choice`, since the `Yes` and `No` options are in the frame. For `confirm` the
model's tool result adds `confirmed: true|false` beside `answers` (null when the user typed an answer instead).

## 7. Ordering, replay, and limits

- Frames of one run arrive in emission order.
- Each run keeps its last 512 frames for replay. A long run's oldest frames can fall out of the buffer.
- A slow subscriber never stalls a run. Each subscriber has a bounded queue of 1024 frames, and the oldest queued
  frame is dropped when it is full.
- Frames of different runs on one session-scoped socket may interleave.

## 8. Error handling

- An unauthorized upgrade gets one `error` frame (`Unauthorized`), then the socket closes with `1008`.
- A malformed client frame or an unknown action gets `error` (`BadRequest`), and the socket stays open.
- Subscribing to an unknown run gets `error` (`NotFound`), and the socket stays open.
- A transport failure ends the session. Reconnect and subscribe again. The replay buffer fills in what was missed.

## 8a. Chat stream (Server-Sent Events)

`POST /v3.0/api/chat/stream` streams one run as Server-Sent Events. Each event is `event: <name>` and
`data: <json>`, where `<name>` is the payload's `eventType`, every payload is camelCase JSON, and run events are the
same envelopes this socket delivers for the run, byte for byte. A client can therefore share one event handler
between the chat stream and a run or session subscription.

| Event | Payload | Meaning |
| --- | --- | --- |
| `run_accepted` | `runId`, `sessionId` | First event. Its `runId` is the run's id, the same id every later event and frame of the run carries (`run_started`, `approval_requested`, `ask_user`, `run_completed`, `run_canceled`): use it to cancel (`POST /v3.0/api/runs/{runId}/cancel`), to answer approvals and questions, to read `GET /v3.0/api/runs/{runId}`, and to `subscribe` here |
| `attachments_resolved` | `attached: [ { path, kind, bytes, lines, inlined } ]`, `skipped: [ { path, reason } ]`, `notes`, `totalBytes` | What the prompt's `@path` mentions attached |
| run envelopes | as in section 4 | `run_started`, `assistant_text`, `assistant_thinking`, `tool_call_proposed`, `tool_call_approved`, `tool_call_completed`, `heartbeat`, `context_status`, `context_compacted`, `task_plan_updated`, `hook`, `verify_started`, `verify_completed`, `run_steered`, `route_selected`, `spend_status`, `error` (with `contractVersion`; the run may continue), `run_completed` |
| `approval_requested` | as in section 4 | A tool waits for a decision (section 6) |
| `ask_user` | as in section 4 | A question waits for an answer (section 6a) |
| `plan_proposed` | `plan`, `steps`, `text`, `executionPrompt` | The plan a plan-mode run presented |
| `turn_completed` | `role`, `id` (the session id), `content`, `endpoint`, `model`, `stats: { ttftMs, streamingMs, totalMs, inputTokens, outputTokens, totalTokens }` | Terminal: the turn was saved to the session |
| `run_canceled` | `runId`, `sessionId` | Terminal: the run was canceled |
| `error` | an `ErrorResponse` (`code`, `message`, `requestId`), no `contractVersion` | Terminal: the stream failed |

```text
event: run_accepted
data: {"eventType":"run_accepted","runId":"8b2f...","sessionId":"9f1c..."}

event: assistant_text
data: {"contractVersion":2,"eventType":"assistant_text","timestampUtc":"2026-12-03T17:00:00.1234567Z","text":"Hello"}

event: turn_completed
data: {"eventType":"turn_completed","role":"assistant","id":"9f1c...","content":"Hello there.","endpoint":"local","model":"qwen3","stats":{"ttftMs":120,"streamingMs":690,"totalMs":812,"inputTokens":40,"outputTokens":6,"totalTokens":46}}
```

The 2.x names (`run`, `token`, `thinking`, `tool`, `compacted`, `approval`, `attachments`, `plan`, `done`,
`canceled`) and their PascalCase payloads are gone.

## 9. Mux Cloud tunnel (client side)

When a machine is connected to Mux Cloud (`mux cloud login`, or the Mux Cloud panel on any surface), the process
that owns the hub port (normally the tray agent) keeps one outbound WebSocket open to
`wss://app.usemux.ai/v3.0/tunnel`. Through it, the cloud dashboard and the mobile app reach this machine's REST API
and `/v3.0/ws` exactly as a local client does. The tunnel protocol is specified in Mux Cloud's
[WEBSOCKETS_API.md](https://github.com/jchristn/MuxCloud/blob/main/WEBSOCKETS_API.md), and the contract types ship in
the [`MuxCloud.Protocol`](https://www.nuget.org/packages/MuxCloud.Protocol) NuGet package (3.0.0).

On the machine side:

- **Enrollment.** `mux cloud login` exchanges your email and password for a machine id and machine secret
  (`POST https://app.usemux.ai/v3.0/api/machines/enroll`). They are saved in `settings.json` under `cloud`. The
  password is never stored.
- **Sign-out.** `mux cloud logout` (and Sign out on every other surface) first calls
  `POST /v3.0/api/machines/sign-out` with an HMAC proof of the machine secret (prefix `mux-signout:`), so the cloud
  revokes the machine and closes its tunnel with `4403` instead of listing it as offline. Then it deletes the
  credential. If the cloud cannot be reached, the local sign-out still happens and the machine stays listed (offline)
  until it is removed in the cloud dashboard.
- **Handshake and heartbeat.** The tunnel sends `tunnel.hello` with an HMAC proof of the machine secret. The machine
  counts as online after `tunnel.welcome`. Both sides ping on the welcome's `heartbeatSeconds`, and three missed pongs
  trigger a reconnect.
- **Capabilities.** The hello advertises an explicit list of what this mux implements (`http.relay`, `http.streaming`,
  `http.cancel`, `ws.relay`, `machine.status`), never every name the protocol package defines, plus each opt-in
  capability that is turned on: `endpoints.sync` only while endpoint sync is on. The welcome's `capabilities` is the
  negotiated set; mux uses a feature only if it is there (for example, `machine.status` pushes are sent only when
  `machine.status` was negotiated).
- **Reconnects** use exponential backoff with jitter (2 seconds doubling to 60). A revoked machine (`4403`), an
  unknown credential (`4401`), or an unsupported protocol version (`4426`, with the cloud's message such as "Update mux to
  3.0 to reconnect to Mux Cloud") stops reconnecting and shows the reason on every surface.
- **Forwarding.** Each relayed request is forwarded to `http://127.0.0.1:<rest.port>` with the local API key and two
  headers:

  | Header | Value | Effect |
  | --- | --- | --- |
  | `X-Mux-Relay` | `cloud` | Marks the request as relayed. The dashboard page renders without the local key. |
  | `X-Mux-Base-Path` | `/m/{machineId}` | The dashboard builds every API and WebSocket URL under this prefix, so they route back through the cloud. |

  Responses stream back as they are produced, so chat streaming works remotely. Requests run concurrently, so a
  slow request never blocks another one or the heartbeat. Relayed WebSockets (`/v3.0/ws`) are bridged frame by
  frame.
- **Parity.** A relayed caller can do everything a local caller can. The one remote-specific switch is
  `cloud.allowRemoteToolApproval` (default `true`). When it is `false`, relayed runs deny tools that would prompt.
- **Status pushes.** The tunnel sends `machine.status` frames so the cloud machine list and mobile notifications stay
  current: `status` (active runs and runs awaiting approval, on connect, on each new run, and every 60 seconds),
  `approval_requested` (a tool approval or an `ask_user` question is waiting), and `run_completed`. They carry no
  conversation content.

## 10. Minimal client checklist

1. Connect with `Authorization: Bearer <key>` (or, in a browser, `?ticket=` from `POST /v3.0/api/ws-tickets`) and
   wait for `server_connected`.
2. Subscribe to a run, a session, or `all`.
3. Render `assistant_text` deltas. Show `tool_call_proposed` and `tool_call_completed`.
4. On `approval_requested`, prompt the user and send `approve` with `runId`, `toolCallId`, and `decision`.
   Dismiss the prompt on `approval_resolved`.
5. Stop on `run_completed`. For a session subscription, keep the socket open for the next run.
6. Reconnect after a transport failure, and resubscribe.
