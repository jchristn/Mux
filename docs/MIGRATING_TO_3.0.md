# Migrating to mux 3.0

mux 3.0.0 is a breaking release of the local server's API. Everything the server answers moved from `/v1.0` to
`/v3.0` and changed shape, and nothing from the 2.x contract is served any more: a 2.x client gets an "update" answer
instead of a partial one. This guide is for people who call the local REST API, the WebSocket, or the MCP server
from their own code, and for people who build or embed mux. Every route is in [REST_API.md](REST_API.md), every
socket frame in [WEBSOCKETS_API.md](../WEBSOCKETS_API.md), and the MCP server in [MCP_API.md](../MCP_API.md). The
full list of changes is in [CHANGELOG.md](../CHANGELOG.md). Mux Cloud 3.0.0 ships alongside; its guide is
`docs/MIGRATING_TO_3.0.md` in the MuxCloud repository.

## What stops working on 2.x

| Client | What it sees against a 3.0 server | What to do |
| --- | --- | --- |
| VS Code extension 2.x | Every call answers `426 ClientUpgradeRequired`. | Update the extension (the Marketplace does this automatically). |
| A browser with the 2.x dashboard open | The same `426` answers. | Reload the page. The 3.0 dashboard signs in with a one-time code or the key. |
| mux 2.x on a machine connected to Mux Cloud 3.0 | The tunnel closes with `4426` and "Update mux to 3.0 to reconnect to Mux Cloud". | Update mux to 3.0 on every machine. |
| Your scripts on `/v1.0/...` | `426` with `{ "Error": "ClientUpgradeRequired", "Message": "..." }` | Follow the rest of this guide. |

The `426` body keeps the 2.x shape on purpose, so 2.x clients can show it. Everything under `/v3.0` uses the new
error body.

Configuration files are upgraded in place: records gain ids when 3.0 first reads them (`id` on endpoints, MCP
servers, prompt profiles, subagents, hooks, custom commands, and search providers), and a `rest.corsAllowOrigin` other
than `*` is treated as one `rest.allowedOrigins` entry. Running a 2.x build against files 3.0 has written is not
supported; keep a copy of the configuration directory if you might go back.

## .NET 10 only

mux 3.0 builds, tests, and ships for .NET 10 only; the `net8.0` targets are gone. Building from source needs the
.NET 10 SDK, and a project that references the `Mux.Core` or `Mux.Server` packages must target `net10.0`. The
installers and the `mux` tool need the .NET 10 runtime where they do not bundle one.

## For API clients

### 1. Paths

Replace the version segment: `/v1.0/api/...` becomes `/v3.0/api/...`, and `/v1.0/ws` becomes `/v3.0/ws`. Many routes
also moved from query-string ids to path ids; see [Renamed routes](#7-renamed-and-replaced-routes).

### 2. Authentication

- The server always requires its key. `mux serve --no-auth` is gone; a server started without a key generates one
  for the life of the process.
- `mux serve --api-key <key>` still works with a warning and goes away in 4.0. Use `--api-key-file` or
  `MUX_REST_APIKEY`.
- The WebSocket no longer accepts `?apiKey=`. Native clients send `Authorization: Bearer <key>` on the upgrade;
  browsers get a single-use ticket from `POST /v3.0/api/ws-tickets` and connect with `?ticket=`.
- The dashboard page no longer contains the key. It signs in at `POST /v3.0/api/session` with a bootstrap code from
  `POST /v3.0/api/bootstrap-codes` or a typed key, and gets an `HttpOnly` cookie.
- CORS is closed by default. `rest.corsAllowOrigin` (a string, default `*`) is replaced by `rest.allowedOrigins` (a
  list, default empty); `*` is never honored.
- A `Host` header that does not name the server gets `400 InvalidHost`, and 10 failed authentications from one
  address in 60 seconds get `429` with `Retry-After`.

### 3. JSON is camelCase

Every request body, response, Server-Sent Event, and WebSocket frame uses camelCase names. 2.x replied in
PascalCase (`{ "Items": [...], "Count": 2 }`); request bodies are still matched without regard to case, so a 2.x
request body usually works, but every reader of a response must change (`items`, `totalCount`, `runId`, ...).

### 4. Errors

2.x returned `{ "Error": "NotFound", "Message": "..." }`. 3.0 returns an `ErrorResponse`, the same shape Mux Cloud
uses:

```json
{
  "code": "ValidationFailed",
  "message": "2 settings are invalid.",
  "requestId": "req_71d2deda8cfdb78bfec2b2d8bbbd2102",
  "errors": [
    { "field": "rest.port", "code": "OutOfRange", "message": "rest.port must be between 1 and 65535." },
    { "field": "nope", "code": "UnknownSetting", "message": "nope is not an administrable setting." }
  ]
}
```

Read `code` where you read `Error` before. Codes are stable and PascalCase (`BadRequest`, `ValidationFailed`,
`Unauthorized`, `Forbidden`, `NotFound`, `Conflict`, `ProtectedRecord`, `PreconditionFailed`, `TooManyAttempts`,
`UpstreamError`, and the rest in REST_API.md). `requestId` equals the `X-Request-Id` response header. Status codes
are now consistent: `201` on create with the created record, `404` for an unknown id, `409` for a name in use, `400`
with per-field `errors`, `412` for a stale `If-Match`.

### 5. Lists are pages

Every collection returns one page and takes `pageNumber` (default 1), `pageSize` (1 to 1000, default 25), `sortBy`
(a per-route allow-list), and `sortDir`:

```json
{ "items": [ ... ], "pageNumber": 1, "pageSize": 25, "totalCount": 248, "totalPages": 10 }
```

A script that read the whole list in one call must now page, or pass `pageSize=1000`.

### 6. One record at a time

Configuration collections no longer take a whole-list `PUT`. Endpoints, MCP servers, prompt profiles, subagents,
hooks, custom commands, palettes, search providers, keybindings, and model prices are created, replaced, and deleted
one record at a time:

- `POST /v3.0/api/<collection>` creates a record and answers `201` with it, including its new `id` (prefixes `ep_`,
  `mcp_`, `prm_`, `sag_`, `hok_`, `cmd_`, `srp_`).
- `GET`, `PUT` (or `PATCH` for endpoints), and `DELETE /v3.0/api/<collection>/{id}` address one record. `{id}` also
  accepts the record's name.
- Each record carries a `revision`. `GET /{id}` sends it as `ETag`; send it back as `If-Match` on a write to get
  `412 PreconditionFailed` instead of overwriting someone else's change.
- Secrets stay write-only: replies carry `apiKeySet`, `authSecretSet`, and similar flags, and a blank secret on a
  write keeps the stored one.
- `GET /v3.0/api/endpoints/export` (masked) and `POST /v3.0/api/endpoints/export/unmasked` (rate limited and
  audited) download `endpoints.json` whole.

### 7. Renamed and replaced routes

| 2.x | 3.0 |
| --- | --- |
| `GET /endpoints` (array), `PUT /endpoints` (whole list) | `GET /endpoints` (page), `POST /endpoints`, `PATCH /endpoints/{id}`, `DELETE /endpoints/{id}` |
| `GET /endpoints/detail?name=` | `GET /endpoints/{id}` |
| `DELETE /endpoints?name=` | `DELETE /endpoints/{id}` |
| `GET /endpoints/models?name=` | `GET /endpoints/{id}/models` |
| `POST /model/load` | `POST /endpoints/{id}/load` |
| (none) | `POST /endpoints/{id}/rename`, `/default`, `/duplicate` |
| `GET`, `PUT`, `DELETE /mcp-servers` (whole list) | `GET`, `POST /mcp-servers`; `GET`, `PUT`, `DELETE /mcp-servers/{id}`; `POST /mcp-servers/{id}/validate` |
| `GET`, `PUT /prompts` | `GET`, `POST /prompts`; `GET`, `PUT`, `DELETE /prompts/{id}`; `POST /prompts/{id}/activate` |
| `GET`, `PUT /prompts/catalog` | `GET /prompt-catalog`; `GET`, `PUT`, `DELETE /prompt-catalog/{key}` |
| `GET`, `PUT /subagents` | `GET`, `POST /subagents`; `GET`, `PUT`, `DELETE /subagents/{id}` |
| `GET`, `PUT /hooks` (hooks and commands) | `/hooks`, `/hooks/{id}`, `/commands`, `/commands/{id}` |
| `GET`, `PUT /keybindings` | `GET /keybindings`; `PUT`, `DELETE /keybindings/{commandId}` |
| `GET`, `PUT /palettes`, `DELETE /palettes?id=` | `GET`, `POST /palettes`; `GET`, `PUT`, `DELETE /palettes/{id}` (`/palettes/active` is unchanged) |
| `GET`, `PUT /search` | `GET`, `PUT /search/settings`; `/search/providers` and `/search/providers/{id}` (`DELETE /search/providers/{name}` takes an id or name) |
| `GET /sessions/detail?id=`, `PUT /sessions`, `DELETE /sessions?id=` | `GET`, `PUT`, `DELETE /sessions/{id}`, `POST /sessions` (new sessions get `ses_` ids), `POST /sessions/delete` |
| `GET /sessions/export?id=&format=` | `GET /sessions/{id}/export?format=` |
| `POST /sessions/{id}/metadata` | `PUT /sessions/{id}/metadata` |
| `POST /chat/approve` | `POST /runs/{runId}/approvals/{toolCallId}` with `{ "decision" }` |
| `POST /chat/answer` | `POST /runs/{runId}/questions/{questionId}/answer` |
| `POST /processes/{id}/stop` with the id `all` | `POST /processes/stop-all` (`POST /processes/{id}/stop` stops one) |
| (none) | `GET /processes/{id}` |
| `GET`, `POST`, `DELETE /memory` (by `name` query) | `GET`, `POST /memories`; `GET`, `PUT`, `DELETE /memories/{id}`; `GET /memories/settings` |
| `DELETE /worktrees?name=` | `DELETE /worktrees/{name}` (and `GET /worktrees/{name}`) |
| `GET /skills/detail?id=`, `PUT /skills/body`, `DELETE /skills?id=` | `GET`, `PUT`, `DELETE /skills/{id}` |
| `PUT /skills/enabled`, `PUT /skills/category` (id in the body) | `PUT /skills/{id}/enabled`, `PUT /skills/{id}/category` |
| `GET /skills/categories` | `GET /skill-categories` |
| `GET /skills/packs`, `GET /skills/packs/{id}` | `GET /skill-packs`, `GET /skill-packs/{id}` |
| `POST /skills/packs/install`, `POST /skills/packs/remove` (pack in the body) | `POST /skill-packs/{id}/install`, `POST /skill-packs/{id}/uninstall` |
| `GET`, `PUT /usage/pricing` | `GET /pricing/models`; `GET`, `PUT`, `DELETE /pricing/models/{modelId}` |
| `DELETE /usage/events?id=` | `DELETE /usage/events/{id}` (and `DELETE /usage/events` with filters) |
| Usage queries `from` and `to` (Unix milliseconds) | `fromUtc` and `toUtc` (ISO 8601, `toUtc` exclusive), or `range` |

Routes new in 3.0 beside these: `/session`, `/bootstrap-codes`, `/ws-tickets`, `/auth/context`, `/request-history`,
`/audit`, `/settings/fields`, `PATCH /settings`, and `/restart`. Every other 2.x route kept its path under `/v3.0`.

### 8. Settings

`PATCH /v3.0/api/settings` is the validated write: send only the fields to change as a `settings.json`-shaped object
(`{ "rest": { "requestHistory": { "retentionDays": 14 } } }`). Every field is checked before anything is saved, and a
bad field answers `400 ValidationFailed` with one `errors` entry per field (`UnknownSetting`, `InvalidType`,
`OutOfRange`, `InvalidValue`, `Required`, `EnvironmentOverridden`, `ReadOnly`). `GET /v3.0/api/settings/fields`
describes every field (type, range, default, whether it applies live or after a restart), and
`POST /v3.0/api/restart` applies restart-required changes. `PUT /v3.0/api/settings` remains in 3.0 as the lenient
merge 2.x clients used (unknown fields ignored, values clamped); new code should use `PATCH`.

### 9. Chat stream events

`POST /v3.0/api/chat/stream` sends events named and shaped like the run's WebSocket frames, with camelCase payloads:

| 2.x event | 3.0 event |
| --- | --- |
| `run` (`{ RunId, SessionId }`) | `run_accepted` (`{ runId, sessionId }`) |
| `token` | `assistant_text` |
| `thinking` | `assistant_thinking` |
| `tool` (`running`, `ok`, `fail`) | `tool_call_proposed`, `tool_call_approved`, `tool_call_completed` |
| `attachments` | `attachments_resolved` |
| `compacted` | `context_compacted` |
| `approval` | `approval_requested` |
| `ask_user` | `ask_user` (camelCase, with `kind`: `choice` or `confirm`) |
| `plan` | `plan_proposed` |
| `done` | `turn_completed` |
| `canceled` | `run_canceled` |
| `error` (`{ Error, Message }`) | `error` (an `ErrorResponse`) |

The run envelopes (`run_started`, `context_status`, `task_plan_updated`, `heartbeat`, `run_completed`, ...) are now
in the stream too, byte for byte as on the WebSocket, so one handler serves both.

A run has one id. In 2.x the `run` event's `RunId` (the one the run routes take) differed from the `runId` on the
run's `run_started` and `run_completed` WebSocket frames, and a run mirrored from the terminal or the desktop app was
known to the server by an id none of its frames carried. In 3.0 `run_accepted`, every run envelope,
`approval_requested`, `ask_user`, `run_canceled`, the run routes, and `pendingQuestions` all use the same `runId`, so
a client can take it from any frame, including `run_started` on a session subscription.

### 10. WebSocket frames

| 2.x | 3.0 |
| --- | --- |
| `/v1.0/ws?apiKey=<key>` | `/v3.0/ws` with `Authorization: Bearer <key>`, or `?ticket=` from `POST /v3.0/api/ws-tickets` |
| `server.connected` | `server_connected` |
| `notify-transcript` action | `notify_transcript` |
| Error frame codes `unauthorized`, `not_found` | `ErrorResponse` codes `Unauthorized`, `NotFound`, `BadRequest`, `Forbidden`, with `requestId` (and `reason` on `Forbidden`) |
| A refused upgrade got one `error` frame | One `error` frame, then close `1008`, recorded in the audit log |
| Unknown actions and malformed frames ignored | `error` frame with `code: "BadRequest"`; the socket stays open |

New server frames for sockets subscribed with `all: true`: `endpoints_changed` (`change`, `origin`, `endpointIds`)
and `config_changed` (`change`, `section`, `file`, and `recordIds` for files whose records have ids). The `ask_user`
frame carries `kind`.

## For MCP clients

`mux mcp serve` keeps its tools, arguments, results, and transports (see [MCP_API.md](../MCP_API.md)). Its HTTP
bearer key is now compared in constant time. Over HTTP it now binds `127.0.0.1` by default (2.x bound a host name
that some systems, macOS among them, resolve only to `::1`, which refused IPv4 clients); pass `--host` to bind another
address.

## For people who build or embed mux

- Target `net10.0` (see [.NET 10 only](#net-10-only)).
- `Mux.Core` references `MuxCloud.Protocol` 3.0.0; the tunnel protocol is version 3, and a 2.x mux cannot connect to
  Mux Cloud 3.0.
- `MuxServer` registers every route in one route table (`MuxServer.Operations`), each with its operation id; the
  OpenAPI document at `/openapi.json` is generated from the same registrations.
- Public .NET API changes in `Mux.Core` and `Mux.Server` (tuples replaced by named types, cancellation tokens added to
  async methods, stores split) are listed in CHANGELOG.md as they land.
