# mux REST API

This is the reference for every REST route the local mux server serves under `/v3.0`. The WebSocket at `/v3.0/ws`
and the chat stream's Server-Sent Events are in [WEBSOCKETS_API.md](../WEBSOCKETS_API.md); the MCP server
(`mux mcp serve`) is in [MCP_API.md](../MCP_API.md). Upgrading from 2.x is described in
[MIGRATING_TO_3.0.md](MIGRATING_TO_3.0.md). The machine-readable form of this reference is the server's own
`GET /openapi.json`, and a Postman collection with every operation is in `assets/postman/`.

The server is local and opt-in. The tray agent hosts it, and the terminal UI, the desktop app, and the VS Code
extension start the agent when it is not running (set `MUX_AGENT_AUTOSTART=0`, or `mux.server.autoStart` to false in
VS Code, to stop that). `mux serve` runs the server on its own. `mux print` and the other one-shot commands never
start it.

## Starting the server

```bash
mux serve                              # 127.0.0.1:8710, API key from settings.json (generated on first start)
mux serve --open                       # also open the dashboard, signed in, in the default browser
mux serve --port 9000                  # custom port
mux serve --api-key-file ~/.mux/key    # key read from a file
MUX_REST_APIKEY=... mux serve          # key from the environment
mux serve --allow-tools                # let chat runs ask for tool approvals instead of denying mutating tools
```

`mux serve` binds `127.0.0.1` by default, prints the base URL and the API key (in full only when it was just
generated; otherwise masked, since the full key is `rest.apiKey` in settings.json), and blocks until `Ctrl+C`.

The key never needs the command line, where process lists and shell history would show it. It comes from, in
order: `--api-key-file`, the deprecated `--api-key <key>` (still accepted in 3.0 with a warning; removed in 4.0),
`MUX_REST_APIKEY`, `rest.apiKey` in settings.json, or a newly generated key saved to settings.json. Keys are
generated from the operating system's cryptographic random source (`mux_` plus 40 letters and digits). The server
always requires its key; `--no-auth` was removed in 3.0.

The cross-platform tray agent (`Mux.Agent`) hosts the same server in the background, with a tray icon whose menu
shows the version and the server's address, opens the dashboard, terminal, and desktop app, Mux Cloud, and Settings,
and has a Help submenu (documentation, changelog, issues, Discord, data folder, agent log), About Mux, and Quit Mux. Only one agent runs at a time. `mux agent status`
shows whether it runs.

## Configuration

The `rest` block in `settings.json`:

```json
{
  "rest": {
    "hostname": "127.0.0.1",
    "port": 8710,
    "ssl": false,
    "apiKey": null,
    "allowedOrigins": [],
    "requestHistory": { "enabled": true, "retentionDays": 7, "maxBodyBytes": 65536, "maxEntries": 10000 }
  }
}
```

| Field | Default | Notes |
| --- | --- | --- |
| `hostname` | `127.0.0.1` | Bind address. Loopback IPv4 is pinned on purpose: on Windows a name that resolves to IPv6 first stalls clients. |
| `port` | `8710` | Bind port, 1 to 65535. |
| `ssl` | `false` | Serve HTTPS (and `wss://`). |
| `apiKey` | `null` | The local key. Generated and saved on first `serve` when blank. A literal or `${VAR}`. |
| `allowedOrigins` | `[]` | Browser origins (for example `https://tools.example.test`) allowed to call the API cross-origin. CORS is closed by default; a listed origin gets `Access-Control-Allow-Origin` set to itself. `*` is never honored. |
| `requestHistory.enabled` | `true` | Record calls in `requests.db` (see [Request history](#request-history)). Applies at once. |
| `requestHistory.retentionDays` | `7` | Days recorded requests are kept, 1 to 3650. Pruned hourly. |
| `requestHistory.maxBodyBytes` | `65536` | Most bytes of each recorded body, 0 to 1048576 (0 keeps none). |
| `requestHistory.maxEntries` | `10000` | Most recorded requests kept, 100 to 1000000; the oldest go first. |
| `corsAllowOrigin` | empty | Deprecated single origin from 2.x, treated as one more `allowedOrigins` entry. The old default `*` is ignored and logged. |

Environment overrides: `MUX_REST_HOST`, `MUX_REST_PORT`, `MUX_REST_APIKEY`. Command-line flags (`--host`, `--port`,
`--api-key-file`, `--api-key`) win over both. Every other setting is described in [CONFIG.md](CONFIG.md) and
administrable through [Settings](#settings).

## Conventions

| Topic | Rule |
| --- | --- |
| Base URL | `http://127.0.0.1:8710` by default (`rest.hostname`, `rest.port`). Behind Mux Cloud the same API is reached at `https://app.usemux.ai/m/{machineId}` (see [Mux Cloud relay](#mux-cloud-relay)). |
| Versioning | Every REST route is under `/v3.0/api/`. A `/v1.0` path (the 2.x API) answers `426` in the 2.x shape (see [Errors](#errors)). There is no second route tree. |
| Format | JSON request and response bodies, `Content-Type: application/json`, camelCase property names. Request bodies are matched without regard to case. Timestamps are UTC ISO 8601. |
| IDs | PrettyId k-sortable strings with a type prefix: `ep_` (endpoint), `mcp_` (MCP server), `prm_` (prompt profile), `sag_` (subagent), `hok_` (hook), `cmd_` (custom command), `srp_` (search provider), `ses_` (session), `rqh_` (request history entry), `aud_` (audit record). Sessions saved by 2.x keep their GUID ids. Where a route says so, `{id}` also accepts the record's name. |
| Records | Configuration collections change one record at a time. A record carries `id` and `revision`; `GET /{id}` sends the revision as `ETag`, and writes that accept `If-Match` answer `412 PreconditionFailed` when the record changed meanwhile. |
| Secrets | Write-only. Replies carry a `...Set` flag (`apiKeySet`, `authSecretSet`, `machineSecretSet`), and a blank secret on a write keeps the stored one. |
| Lists | Every collection is one page (see [Lists](#lists)). |
| Request ids | Every response carries `X-Request-Id`. A well-formed inbound `X-Request-Id` (1 to 128 letters, digits, `.`, `_`, `:`, `-`) is echoed; otherwise the server mints one (`req_...`). `X-Correlation-Id` is echoed the same way and defaults to the request id. Error bodies carry the request id as `requestId`, and the server's request log line ends with it. A W3C `traceparent` header continues the caller's trace. |
| OpenAPI | `GET /openapi.json` and `GET /swagger`, both anonymous. Every operation has an `operationId` (listed under each route below), its parameters, request body, and responses, with schemas under `components.schemas`. |
| Examples | Examples below come from a real server. Long lists and long strings in them are shortened. `$MUX_KEY` stands for the API key. |

### Status codes

| Status | Meaning |
| --- | --- |
| 200 | OK. Reads, updates, and actions. |
| 201 | Created. The body is the created record. |
| 202 | Accepted (`POST /v3.0/api/restart`). |
| 204 | No content (deleting one request history entry or audit record). |
| 400 | `BadRequest` (malformed JSON, a bad query value, a missing directory), `ValidationFailed` (field errors in `errors` or `field`), or `InvalidHost` (the `Host` header does not name this server). |
| 401 | `Unauthorized`: no credential, or a wrong one. Every authenticated route answers an anonymous caller with `401` before its handler runs. |
| 403 | `Forbidden` (for example a relayed tool approval while `cloud.allowRemoteToolApproval` is false, or a relayed Mux Cloud sign-in) or `OriginNotAllowed` (a browser `Origin` that is neither this server nor listed). |
| 404 | `NotFound`: no record has that id or name. |
| 409 | `Conflict` (a name in use, a run in progress, work a worktree would lose, `RestartUnavailable`) or `ProtectedRecord` (a built-in palette). |
| 412 | `PreconditionFailed`: the `If-Match` revision is stale. |
| 413 | `BodyTooLarge`. |
| 426 | `ClientUpgradeRequired`: the request used a 2.x `/v1.0` path. |
| 429 | `TooManyAttempts`, with `Retry-After` in seconds (repeated authentication failures, Mux Cloud sign-in, unmasked export). |
| 500 | `InternalServerError`. |
| 502 | `UpstreamError`: the model backend or another upstream failed. `detailCode` carries the backend's own code when it sent one. |
| 503 | `Unavailable`: a subsystem the route needs is turned off. |

### Errors

Every failed call returns one `ErrorResponse`, the same shape Mux Cloud uses. Members that do not apply are omitted.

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

A single bad query value names its field:

```json
{
  "code": "BadRequest",
  "message": "sortBy must be one of: name.",
  "requestId": "req_c4b839d0345e785b6a9f3a49a22d6d3e",
  "errors": [ { "field": "sortBy", "code": "UnsupportedSort", "message": "sortBy must be one of: name.", "args": { "allowed": "name" } } ],
  "field": "sortBy",
  "detailCode": "UnsupportedSort",
  "args": { "allowed": "name" }
}
```

| Member | Meaning |
| --- | --- |
| `code` | Stable PascalCase code from the status table. Clients translate it. |
| `message` | English text with context, shown when the client has no translation. |
| `requestId` | The request id, equal to the `X-Request-Id` header. Quote it when reporting a problem. |
| `errors` | Per-field problems (`field`, `code`, `message`, optional `args`) when validation failed. |
| `field`, `detailCode`, `args` | The field the error is about, a finer stable code under `code` (for example `Duplicate`, `UnsupportedSort`), and values for the localized text. |
| `retryAfterSeconds` | Seconds before retrying (429), equal to `Retry-After`. |
| `reason`, `requiredPermission`, `requestType`, `resourceId` | Denial context on 403, for example `reason: remote_tool_approval_disabled` with `requiredPermission: cloud.allowRemoteToolApproval`. |

A `/v1.0` path keeps the 2.x shape on purpose, so a 2.x client can show it:

```json
{ "Error": "ClientUpgradeRequired", "Message": "This mux server speaks the 3.0 API (/v3.0). Update the client: the VS Code extension, the Mux Cloud app, or your scripts (see docs/MIGRATING_TO_3.0.md at https://github.com/jchristn/Mux)." }
```

### Lists

Every collection route returns a page and takes the paging parameters. Filters apply before paging, so
`totalCount` and `totalPages` count every match.

```json
{ "items": [ ... ], "pageNumber": 1, "pageSize": 25, "totalCount": 248, "totalPages": 10 }
```

| Query | Description |
| --- | --- |
| `pageNumber` | 1-based page, default 1. |
| `pageSize` | Default 25, 1 to 1000. |
| `sortBy` | A field from the route's sort list (in its parameter table below). Anything else is `400` with `field: "sortBy"` and `detailCode: "UnsupportedSort"`. |
| `sortDir` | `asc` or `desc`. |
| `q` | Case-insensitive text search, where the route lists it. |

A usage time series returns every bucket on one page unless `pageSize` is given.

## Authentication

Every route except `GET /v3.0/api/health`, `GET /openapi.json`, `GET /swagger`, the dashboard page, and
`POST` and `DELETE /v3.0/api/session` requires exactly one credential:

| Scheme | Who uses it | How |
| --- | --- | --- |
| Bearer key | Native clients, scripts, the VS Code extension, the tray, the Mux Cloud forwarder | `Authorization: Bearer <key>` |
| Session cookie | The web dashboard | `HttpOnly`, `SameSite=Strict` cookie `mux_session_<port>` from `POST /v3.0/api/session` (24 hours, until sign-out, or until the server restarts) |
| WebSocket ticket | Browsers opening `/v3.0/ws` | `?ticket=<ticket>` from `POST /v3.0/api/ws-tickets` (single use, 30 seconds) |

When an `Authorization` header is present it alone decides. Keys are compared in constant time. The key is never
accepted in a URL.

**Dashboard sign-in.** The dashboard page carries no secret. The tray agent, the desktop app, `mux serve --open`,
and the VS Code extension open it as `/dashboard#code=<bootstrap code>` (a fragment, so the code never reaches the
server or its logs). The page removes the code from the address bar and exchanges it at `POST /v3.0/api/session`
for the session cookie. Opened any other way, the page asks for the API key and exchanges that instead.

**Host and origin checks.** Every request's `Host` header must name this server: `127.0.0.1` or `[::1]` on the
server's port, or the configured `hostname` (a server bound to `0.0.0.0` also accepts any IP literal). Anything
else, which is what a DNS-rebinding page sends, gets `400 InvalidHost`. CORS is closed unless
`rest.allowedOrigins` lists the origin; a preflight from an unlisted origin gets `403`. The session cookie does not
authenticate a request whose `Origin` is neither this server nor a listed origin.

**Rate limiting.** After 10 failed authentication attempts (a wrong bearer key, typed key, bootstrap code, or
WebSocket ticket) from one source address within 60 seconds, every credential that address presents gets `429`
with `Retry-After` until the window ends, whether or not it is right. Requests without a credential are not
affected.

The applicability of the authentication requirements to a single-user local server is recorded in
[CONFORMANCE.md](CONFORMANCE.md).

## Route index

| Section | Operations |
| --- | --- |
| [API documents](#api-documents) | `GET /openapi.json`, `GET /swagger` |
| [Health](#health) | `GET /v3.0/api/health`, `GET /v3.0/api/update` |
| [Sign-in and tickets](#sign-in-and-tickets) | `GET /v3.0/api/session`, `POST /v3.0/api/session`, `DELETE /v3.0/api/session`, `POST /v3.0/api/bootstrap-codes`, `POST /v3.0/api/ws-tickets`, `GET /v3.0/api/auth/context` |
| [Overview](#overview) | `GET /v3.0/api/overview` |
| [Endpoints](#endpoints) | `GET /v3.0/api/endpoints`, `POST /v3.0/api/endpoints`, `GET /v3.0/api/endpoints/export`, `POST /v3.0/api/endpoints/export/unmasked`, `POST /v3.0/api/endpoints/import`, `GET /v3.0/api/endpoints/{id}`, `PATCH /v3.0/api/endpoints/{id}`, `DELETE /v3.0/api/endpoints/{id}`, `POST /v3.0/api/endpoints/{id}/rename`, `POST /v3.0/api/endpoints/{id}/default`, `POST /v3.0/api/endpoints/{id}/duplicate`, `POST /v3.0/api/endpoints/{id}/load`, `GET /v3.0/api/endpoints/{id}/models` |
| [Chat](#chat) | `POST /v3.0/api/chat/stream`, `GET /v3.0/api/chat/capabilities`, `POST /v3.0/api/chat`, `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`, `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`, `POST /v3.0/api/runs/{runId}/steer` |
| [Runs](#runs) | `GET /v3.0/api/runs`, `GET /v3.0/api/runs/{runId}`, `POST /v3.0/api/runs/{runId}/cancel` |
| [Background processes](#background-processes) | `GET /v3.0/api/processes`, `DELETE /v3.0/api/processes`, `POST /v3.0/api/processes/stop-all`, `GET /v3.0/api/processes/{id}`, `GET /v3.0/api/processes/{id}/output`, `POST /v3.0/api/processes/{id}/stop` |
| [Sessions](#sessions) | `GET /v3.0/api/sessions`, `POST /v3.0/api/sessions`, `POST /v3.0/api/sessions/delete`, `GET /v3.0/api/workspaces`, `GET /v3.0/api/sessions/{id}`, `PUT /v3.0/api/sessions/{id}`, `DELETE /v3.0/api/sessions/{id}`, `PUT /v3.0/api/sessions/{id}/metadata`, `GET /v3.0/api/sessions/{id}/export`, `POST /v3.0/api/sessions/{id}/compact`, `POST /v3.0/api/sessions/{id}/retry` |
| [Checkpoints](#checkpoints) | `GET /v3.0/api/checkpoints`, `POST /v3.0/api/checkpoints/undo`, `POST /v3.0/api/checkpoints/redo` |
| [Prompts](#prompts) | `GET /v3.0/api/prompts`, `POST /v3.0/api/prompts`, `GET /v3.0/api/prompt-catalog`, `GET /v3.0/api/prompts/{id}`, `PUT /v3.0/api/prompts/{id}`, `DELETE /v3.0/api/prompts/{id}`, `POST /v3.0/api/prompts/{id}/activate`, `GET /v3.0/api/prompt-catalog/{key}`, `PUT /v3.0/api/prompt-catalog/{key}`, `DELETE /v3.0/api/prompt-catalog/{key}` |
| [Subagents](#subagents) | `GET /v3.0/api/subagents`, `POST /v3.0/api/subagents`, `GET /v3.0/api/subagents/{id}`, `PUT /v3.0/api/subagents/{id}`, `DELETE /v3.0/api/subagents/{id}` |
| [Hooks and custom commands](#hooks-and-custom-commands) | `GET /v3.0/api/hooks`, `POST /v3.0/api/hooks`, `GET /v3.0/api/commands`, `POST /v3.0/api/commands`, `GET /v3.0/api/hooks/{id}`, `PUT /v3.0/api/hooks/{id}`, `DELETE /v3.0/api/hooks/{id}`, `GET /v3.0/api/commands/{id}`, `PUT /v3.0/api/commands/{id}`, `DELETE /v3.0/api/commands/{id}` |
| [Keybindings](#keybindings) | `GET /v3.0/api/keybindings`, `GET /v3.0/api/keybindings/commands`, `PUT /v3.0/api/keybindings/{commandId}`, `DELETE /v3.0/api/keybindings/{commandId}` |
| [MCP servers](#mcp-servers) | `GET /v3.0/api/mcp-servers`, `POST /v3.0/api/mcp-servers`, `POST /v3.0/api/mcp-servers/validate`, `GET /v3.0/api/mcp-servers/{id}`, `PUT /v3.0/api/mcp-servers/{id}`, `DELETE /v3.0/api/mcp-servers/{id}`, `POST /v3.0/api/mcp-servers/{id}/validate`, `GET /v3.0/api/mcp/import/candidates`, `POST /v3.0/api/mcp/import` |
| [Skills](#skills) | `GET /v3.0/api/skill-packs`, `GET /v3.0/api/skills`, `POST /v3.0/api/skills`, `POST /v3.0/api/skills/expand`, `GET /v3.0/api/skill-categories`, `GET /v3.0/api/skill-packs/{id}`, `POST /v3.0/api/skill-packs/{id}/install`, `POST /v3.0/api/skill-packs/{id}/uninstall`, `GET /v3.0/api/skills/{id}`, `PUT /v3.0/api/skills/{id}`, `DELETE /v3.0/api/skills/{id}`, `PUT /v3.0/api/skills/{id}/enabled`, `PUT /v3.0/api/skills/{id}/category` |
| [Project trust](#project-trust) | `GET /v3.0/api/trust`, `PUT /v3.0/api/trust` |
| [Settings](#settings) | `GET /v3.0/api/settings`, `PUT /v3.0/api/settings`, `PATCH /v3.0/api/settings`, `GET /v3.0/api/settings/fields`, `GET /v3.0/api/settings/approval-rules`, `PUT /v3.0/api/settings/approval-rules`, `GET /v3.0/api/settings/routing`, `PUT /v3.0/api/settings/routing`, `POST /v3.0/api/restart` |
| [Web search](#web-search) | `GET /v3.0/api/search/settings`, `PUT /v3.0/api/search/settings`, `GET /v3.0/api/search/providers`, `POST /v3.0/api/search/providers`, `GET /v3.0/api/search/providers/{id}`, `PUT /v3.0/api/search/providers/{id}`, `DELETE /v3.0/api/search/providers/{id}`, `POST /v3.0/api/search/providers/{id}/default` |
| [Mux Cloud](#mux-cloud) | `GET /v3.0/api/cloud/status`, `POST /v3.0/api/cloud/login`, `POST /v3.0/api/cloud/logout` |
| [Palettes](#palettes) | `GET /v3.0/api/palettes`, `POST /v3.0/api/palettes`, `GET /v3.0/api/palettes/active`, `PUT /v3.0/api/palettes/active`, `GET /v3.0/api/palettes/{id}`, `PUT /v3.0/api/palettes/{id}`, `DELETE /v3.0/api/palettes/{id}` |
| [Usage and pricing](#usage-and-pricing) | `GET /v3.0/api/usage/summary`, `GET /v3.0/api/usage/timeseries`, `GET /v3.0/api/usage/timeseries/split`, `GET /v3.0/api/usage/heatmap`, `GET /v3.0/api/usage/errors`, `GET /v3.0/api/usage/breakdown`, `GET /v3.0/api/usage/filters`, `GET /v3.0/api/pricing/models`, `GET /v3.0/api/usage/events`, `DELETE /v3.0/api/usage/events`, `GET /v3.0/api/pricing/models/{modelId}`, `PUT /v3.0/api/pricing/models/{modelId}`, `DELETE /v3.0/api/pricing/models/{modelId}`, `DELETE /v3.0/api/usage/events/{id}`, `GET /v3.0/api/pricing/source`, `PUT /v3.0/api/pricing/source`, `POST /v3.0/api/pricing/refresh`, `GET /v3.0/api/pricing/providers` |
| [Context and files](#context-and-files) | `POST /v3.0/api/context/file`, `GET /v3.0/api/context/instructions`, `GET /v3.0/api/files/complete` |
| [Memories](#memories) | `GET /v3.0/api/memories`, `POST /v3.0/api/memories`, `GET /v3.0/api/memories/settings`, `GET /v3.0/api/memories/{id}`, `PUT /v3.0/api/memories/{id}`, `DELETE /v3.0/api/memories/{id}` |
| [Worktrees](#worktrees) | `GET /v3.0/api/worktrees`, `POST /v3.0/api/worktrees/prune`, `GET /v3.0/api/worktrees/{name}`, `DELETE /v3.0/api/worktrees/{name}` |
| [Request history](#request-history) | `GET /v3.0/api/request-history`, `DELETE /v3.0/api/request-history`, `GET /v3.0/api/request-history/summary`, `GET /v3.0/api/request-history/{id}`, `DELETE /v3.0/api/request-history/{id}` |
| [Audit](#audit) | `GET /v3.0/api/audit`, `DELETE /v3.0/api/audit`, `GET /v3.0/api/audit/{id}`, `DELETE /v3.0/api/audit/{id}` |

## API documents

The server describes itself. Both routes are anonymous so a client can discover the API before it has a key; every documented operation still advertises the bearer requirement, so a client generated from the document sends `Authorization: Bearer <key>`. The TypeScript SDK's REST module (`sdk/typescript`) is generated from this document.

### `GET /openapi.json`

**The OpenAPI document.** The OpenAPI 3.0.3 document for every operation in this reference: summaries, descriptions, parameters, request bodies, responses, the bearer security scheme, and component schemas with example values. Anonymous, so a client can discover the API before it has a key.

Authentication: none.

Response `200`: Successful response

```json
{
  "openapi": "3.0.3",
  "info": { "title": "mux Local API", "version": "3.0.0" },
  "paths": { "/v3.0/api/health": { "get": { "operationId": "getHealth" } } },
  "components": { "schemas": { "ErrorResponse": { "type": "object" } } }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Successful response |

Example:

```bash
curl "http://127.0.0.1:8710/openapi.json"
```

### `GET /swagger`

**Swagger UI.** The Swagger UI page rendered against `/openapi.json`. Anonymous.

Authentication: none.

Response `200`: Successful response

```html
<!DOCTYPE html>
<html>
  <head><title>mux Local API</title></head>
  <body><div id="swagger-ui"></div></body>
</html>
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Successful response |

Example:

```bash
curl "http://127.0.0.1:8710/swagger"
```

## Health

Liveness and update status. `GET /v3.0/api/health` is the one anonymous API route: health checks, the tray agent, the VS Code extension, and `scripts/smoke-serve.sh` poll it. `apiVersion` is the REST API major version (`3`), and `features` lists optional capabilities a client can test for: `ws-tickets`, `config-records`, `endpoint-revisions`, and `endpoint-export`.

### `GET /v3.0/api/health`

**Health and readiness.** Returns liveness, product and API versions, features, process id, and uptime. Unauthenticated so a supervisor can probe readiness. Clients check `apiVersion` (3) and look for optional capabilities in `features`.

Operation id: `getHealth`. Authentication: none.

Response `200` (HealthResponse, `application/json`): Success.

```json
{
  "status": "healthy",
  "product": "mux",
  "version": "3.0.0",
  "apiVersion": 3,
  "features": [
    "ws-tickets",
    "config-records"
  ],
  "pid": 16349,
  "startedUtc": "2026-12-04T16:23:26.9360990Z",
  "uptime": "0.00:04:04",
  "timestampUtc": "2026-12-04T16:27:31.7753410Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/health"
```

### `GET /v3.0/api/update`

**Update status.** Reports whether a newer mux release is available: the running and latest versions, the release page, how this copy was installed, and the command that updates it. It never installs. A plain call answers from the last check (no network) and starts the daily background check when `update.autoCheck` allows; `refresh=true` checks the release feed now. A failed check is reported in `error` with status 200.

Operation id: `getUpdate`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `refresh` | query | boolean | `true` checks the release feed now instead of answering from the last check. |

Response `200` (UpdateCheckResult, `application/json`): Success.

```json
{
  "currentVersion": "3.1.0",
  "latestVersion": "3.1.1",
  "updateAvailable": true,
  "checkedUtc": "2026-12-22T09:00:00Z",
  "releaseUrl": "https://github.com/jchristn/Mux/releases/tag/v3.1.1",
  "error": null,
  "installMethod": "install-script",
  "canSelfUpdate": true,
  "updateCommand": "mux update"
}
```

`installMethod` is one of `install-script`, `homebrew`, `homebrew-cask`, `apt`, `dnf`, `scoop`, `chocolatey`, `windows-installer`, `mac-app`, `appimage`, `dotnet-tool`, `development`, or `unknown`. Only `install-script` copies update themselves (`canSelfUpdate`), with `mux update`, which checks the release's minisign signature (see SECURITY.md) and the archive's SHA-256. Other copies show `updateCommand` (for example `brew upgrade mux`), or a download from `releaseUrl` when it is null.

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success, including a failed check (see `error`). |
| 401 | `Unauthorized` | Not authenticated. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/update?refresh=true" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Sign-in and tickets

How browsers sign in, and what a caller is. See [Authentication](#authentication) above for the schemes. `POST` and `DELETE /v3.0/api/session` are anonymous so the dashboard can sign in and out; every other route here needs a credential.

### `GET /v3.0/api/session`

**Read the caller's authentication.** Returns 200 with the scheme (`bearer`, `session`, or `ticket`) when the caller is authenticated, else 401. The dashboard calls it at load to decide whether to show its sign-in screen.

Operation id: `getAuthSession`. Authentication: required.

Response `200` (object, `application/json`): Authenticated.

```json
{
  "authenticated": true,
  "scheme": "bearer"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Authenticated. |
| 401 | `Unauthorized` | Not authenticated. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/session" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/session`

**Sign the dashboard in.** Exchanges exactly one of a single-use `bootstrapCode` (60 seconds, from the dashboard URL fragment) or the typed `apiKey` for the dashboard session cookie (`HttpOnly`, `SameSite=Strict`, 24 hours, lost on server restart). Refused with 403 when the request's `Origin` is another site, and with 429 and `Retry-After` after 10 failed attempts from one address within 60 seconds.

Operation id: `createAuthSession`. Authentication: none.

Request (object, required): Exactly one of the two fields.

```json
{
  "apiKey": "mux_********7890"
}
```

Response `200` (object, `application/json`): Signed in; the response sets the session cookie.

```json
{
  "authenticated": true,
  "scheme": "session",
  "expiresUtc": "2026-12-05T16:27:31.7815140Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Signed in; the response sets the session cookie. |
| 400 | `BadRequest`, `ValidationFailed` | Neither or both fields were sent. |
| 401 | `Unauthorized` | The code or key was not accepted. |
| 403 | `OriginNotAllowed` | The request came from another site's page. |
| 429 | `TooManyAttempts` | Too many failed attempts from this address; see `Retry-After`. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/session" \
  -H "Content-Type: application/json" \
  -d '{"apiKey": "mux_********7890"}'
```

### `DELETE /v3.0/api/session`

**Sign the dashboard out.** Revokes the session named by the cookie, if any, and clears the cookie.

Operation id: `deleteAuthSession`. Authentication: none.

Response `200` (object, `application/json`): Signed out.

```json
{
  "authenticated": false,
  "scheme": "none"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Signed out. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/session"
```

### `POST /v3.0/api/bootstrap-codes`

**Issue a dashboard bootstrap code.** Issues a single-use code, valid 60 seconds, that signs a browser in to the dashboard. Open `dashboardPath` (`/dashboard#code=...`) on this server; the page removes the code from the address bar and exchanges it at `POST /v3.0/api/session`.

Operation id: `createBootstrapCode`. Authentication: required.

Response `201` (object, `application/json`): Issued.

```json
{
  "code": "eceed09b6c137b70e6ec764a34321d31596d434c863c26c0d35cd695d094cf98",
  "expiresUtc": "2026-12-04T16:28:31.7833090Z",
  "dashboardPath": "/dashboard#code=eceed09b6c137b70e6ec764a34321d31596d434c863c26c0d35cd695d094cf98"
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Issued. |
| 401 | `Unauthorized` | Not authenticated. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/bootstrap-codes" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/ws-tickets`

**Issue a WebSocket ticket.** Issues a single-use ticket, valid 30 seconds, for one `/v3.0/ws?ticket=...` upgrade. Browsers use it because they cannot set `Authorization` on a WebSocket; native clients send the bearer header instead. The API key is never accepted in a WebSocket URL.

Operation id: `createWebSocketTicket`. Authentication: required.

Response `201` (object, `application/json`): Issued.

```json
{
  "ticket": "30f7c172f201926cfce05fe2178f33ce047dab926d165444837c02d7281d9420",
  "expiresUtc": "2026-12-04T16:28:01.7840830Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Issued. |
| 401 | `Unauthorized` | Not authenticated. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/ws-tickets" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/auth/context`

**Read the caller's principal and remote policy.** Returns who the caller is (`localKey` or `cloudRelay`), the scheme, whether the request was relayed by Mux Cloud, and whether this caller may answer tool approvals (`cloud.allowRemoteToolApproval` for relayed callers). Dashboards use it to gate UI; the server enforces the same rules.

Operation id: `getAuthContext`. Authentication: required.

Response `200` (AuthContextDto, `application/json`): The caller's context.

```json
{
  "principal": "localKey",
  "scheme": "bearer",
  "relayed": false,
  "toolApprovalAllowed": true,
  "requestId": "req_abc2820f0ddf67ce595d02a4b269edba"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | The caller's context. |
| 401 | `Unauthorized` | Not authenticated. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/auth/context" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Overview

One call that fills a home screen.

### `GET /v3.0/api/overview`

**Home overview aggregate.** Returns counts (endpoints, sessions, skills, hooks, …), the default endpoint, environment facts, recent sessions, and derived notices: everything a home screen needs in one call. Computed from config files, health, and the session store; no telemetry.

Operation id: `getOverview`. Authentication: required.

Response `200` (OverviewDto, `application/json`): Success.

```json
{
  "version": "3.0.0",
  "configDir": "/home/ada/.mux",
  "uptime": "4m 4s",
  "authEnabled": true,
  "endpoints": 0,
  "mcpServers": 0,
  "prompts": 0,
  "activePrompt": "Default",
  "subagents": 0,
  "skillsTotal": 0,
  "skillsEnabled": 0,
  "skillsInvalid": 0,
  "hooks": 0,
  "commands": 0,
  "keybindings": 0,
  "sessions": 0,
  "totalMessages": 0,
  "recentSessions": [],
  "notices": [
    {
      "level": "warning",
      "text": "No endpoints are configured. Add one on the Endpoints page to start chatting."
    },
    {
      "level": "info",
      "text": "No saved sessions yet. Your interactive sessions will appear here as you use mux."
    }
  ],
  "observability": {
    "enabled": false,
    "serviceName": "mux",
    "services": [
      {
        "kind": "grafana",
        "name": "Grafana",
        "url": "http://127.0.0.1:3000",
        "credentials": "admin / admin"
      },
      {
        "kind": "prometheus",
        "name": "Prometheus",
        "url": "http://127.0.0.1:9090"
      }
    ]
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/overview" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Endpoints

Model endpoints live in `endpoints.json`. Each one has a stable `id` (`ep_` prefix) and a `revision`. `{id}` also accepts the endpoint's name. Secrets are write-only: `apiKey` is never returned (`apiKeySet` says whether one is stored) and header values come back blank with `valueSet`; sending a blank secret on a write keeps the stored one. `GET /{id}` sends the revision as `ETag`, and `PATCH`, `DELETE`, and `rename` honor `If-Match` with `412` when the endpoint changed meanwhile. Every write reaches the other surfaces live through the WebSocket `endpoints_changed` frame.

### `GET /v3.0/api/endpoints`

**List endpoints.** Returns a page of endpoints as masked records: `apiKeySet` reports whether a key is stored and header values are blanked (`valueSet`). Filters: `name`, `adapterType`, `isDefault`.

Operation id: `listEndpoints`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, adapterType, model. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `name` | query | string | Exact name, case-insensitive. |
| `adapterType` | query | string | Adapter type, for example `openai`. |
| `isDefault` | query | boolean | `true` or `false`. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "ep_mx975tn8_iRWqbrli3Ibv7lVOIm9g",
      "revision": "21d5b073c48e1a1e0be3b5d49b83ca4d80fbe1074e49ad926dd1935dd6e8bb07",
      "syncExclude": false,
      "name": "ollama-local",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:11434",
      "model": "qwen2.5-coder:7b",
      "isDefault": false,
      "maxTokens": 8192,
      "temperature": 0.1,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "autoApproveTools": false,
      "showThinking": false,
      "apiKeySet": false,
      "authPlacement": "bearer",
      "headers": []
    },
    {
      "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
      "revision": "1a8bc1a5637cec00c1842af57c69ba0973fb45bbf47f93b7b60fa73645d51d81",
      "syncExclude": false,
      "name": "local-qwen",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:9/v1",
      "model": "qwen3:8b",
      "isDefault": true,
      "maxTokens": 4096,
      "temperature": 0.2,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "autoApproveTools": false,
      "showThinking": false,
      "apiKeySet": false,
      "authPlacement": "bearer",
      "headers": []
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 2,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/endpoints" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/endpoints`

**Create an endpoint.** Adds one endpoint and returns it with its new id. `isDefault: true` demotes the others. A duplicate name is refused with 409.

Operation id: `createEndpoint`. Authentication: required.

Request (EndpointDto, required): The endpoint. `id` and `revision` are ignored; `apiKey` is write-only.

```json
{
  "name": "local-qwen",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 4096,
  "temperature": 0.2,
  "contextWindow": 32768,
  "timeoutMs": 120000
}
```

Response `201` (EndpointDto, `application/json`): Created.

```json
{
  "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "revision": "1a8bc1a5637cec00c1842af57c69ba0973fb45bbf47f93b7b60fa73645d51d81",
  "syncExclude": false,
  "name": "local-qwen",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 4096,
  "temperature": 0.2,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example (the request body above saved as `request.json`):

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

Error example (`409`):

```json
{
  "code": "Conflict",
  "message": "An endpoint named 'local-qwen' already exists.",
  "requestId": "req_e5a6a9f388e948189f1df09e8002128f",
  "detailCode": "Duplicate"
}
```

### `GET /v3.0/api/endpoints/export`

**Export endpoints.json (masked).** Returns the whole `endpoints.json` document as a download, in the file's own field names, with every secret value replaced by `set` or `not set` (D21).

Operation id: `exportEndpoints`. Authentication: required.

Response `200` (object, `application/json`): The `endpoints.json` document.

```json
{
  "endpoints": [
    {
      "id": "ep_mx975tn8_iRWqbrli3Ibv7lVOIm9g",
      "toolAutoApproveSeconds": null,
      "name": "ollama-local",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:11434",
      "model": "qwen2.5-coder:7b",
      "isDefault": false,
      "maxTokens": 8192,
      "temperature": 0.1,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "headers": {},
      "autoApproveTools": false,
      "maxAgentIterations": null,
      "quirks": {
        "assembleToolCallDeltas": true,
        "supportsParallelToolCalls": false,
        "supportsTools": true,
        "enableMalformedToolCallRecovery": true,
        "requiresToolResultContentAsString": false,
        "defaultFinishReason": "stop",
        "stripRequestFields": [
          "parallel_tool_calls",
          "stream_options"
        ]
      },
      "showThinking": false,
      "authPlacement": "bearer",
      "apiKey": "not set"
    },
    {
      "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
      "toolAutoApproveSeconds": null,
      "name": "qwen-local",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:9/v1",
      "model": "qwen3:8b",
      "isDefault": true,
      "maxTokens": 8192,
      "temperature": 0.4,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "headers": {},
      "autoApproveTools": false,
      "maxAgentIterations": null,
      "quirks": {
        "assembleToolCallDeltas": true,
        "supportsParallelToolCalls": false,
        "supportsTools": true,
        "enableMalformedToolCallRecovery": true,
        "requiresToolResultContentAsString": false,
        "defaultFinishReason": "stop",
        "stripRequestFields": [
          "parallel_tool_calls",
          "stream_options"
        ]
      },
      "showThinking": false,
      "authPlacement": "bearer",
      "apiKey": "not set"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | The `endpoints.json` document. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/endpoints/export" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/endpoints/export/unmasked`

**Export endpoints.json with raw secrets.** Returns the whole `endpoints.json` document with raw API keys and header values. Audited, sent with `Cache-Control: no-store`, never captured in request history, and limited to 5 calls a minute (429). Through the Mux Cloud relay the raw values pass through the relay's memory without being stored (D21, D29).

Operation id: `exportEndpointsUnmasked`. Authentication: required.

Response `200` (object, `application/json`): The `endpoints.json` document.

```json
{
  "endpoints": [
    {
      "id": "ep_mx975tn8_iRWqbrli3Ibv7lVOIm9g",
      "toolAutoApproveSeconds": null,
      "name": "ollama-local",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:11434",
      "model": "qwen2.5-coder:7b",
      "isDefault": false,
      "maxTokens": 8192,
      "temperature": 0.1,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "headers": {},
      "autoApproveTools": false,
      "maxAgentIterations": null,
      "quirks": {
        "assembleToolCallDeltas": true,
        "supportsParallelToolCalls": false,
        "supportsTools": true,
        "enableMalformedToolCallRecovery": true,
        "requiresToolResultContentAsString": false,
        "defaultFinishReason": "stop",
        "stripRequestFields": [
          "parallel_tool_calls",
          "stream_options"
        ]
      },
      "showThinking": false,
      "authPlacement": "bearer"
    },
    {
      "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
      "toolAutoApproveSeconds": null,
      "name": "qwen-local",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:9/v1",
      "model": "qwen3:8b",
      "isDefault": true,
      "maxTokens": 8192,
      "temperature": 0.4,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "headers": {},
      "autoApproveTools": false,
      "maxAgentIterations": null,
      "quirks": {
        "assembleToolCallDeltas": true,
        "supportsParallelToolCalls": false,
        "supportsTools": true,
        "enableMalformedToolCallRecovery": true,
        "requiresToolResultContentAsString": false,
        "defaultFinishReason": "stop",
        "stripRequestFields": [
          "parallel_tool_calls",
          "stream_options"
        ]
      },
      "showThinking": false,
      "authPlacement": "bearer"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | The `endpoints.json` document. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 429 | `TooManyAttempts` | Too many attempts; see `Retry-After`. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/export/unmasked" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/endpoints/import`

**Import models as endpoints.** Adds one endpoint per model in `models`, each a copy of the `source` endpoint (adapter, URL, stored credentials, region, project, tuning) with its own model and a unique name. Models already configured on the same adapter and URL are skipped. Returns the created endpoints.

Operation id: `importEndpointModels`. Authentication: required.

Request (EndpointImportRequest, required): The source endpoint and the models to add.

```json
{
  "source": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "models": [
    "llama3.2:3b"
  ]
}
```

Response `201` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "ep_mx975uet_ZmHdUtmmnPP7xOAkqawK",
      "revision": "d30a0da069a1fbef9a816c602fb8ad9d73f4ab006879ad7bf51dcadb3148e092",
      "syncExclude": false,
      "name": "llama3.2:3b",
      "adapterType": "ollama",
      "baseUrl": "http://127.0.0.1:9/v1",
      "model": "llama3.2:3b",
      "isDefault": false,
      "maxTokens": 8192,
      "temperature": 0.4,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "autoApproveTools": false,
      "showThinking": false,
      "apiKeySet": false,
      "authPlacement": "bearer",
      "headers": []
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/import" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"source": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk", "models": ["llama3.2:3b"]}'
```

### `GET /v3.0/api/endpoints/{id}`

**Read an endpoint.** Returns one masked endpoint. The `ETag` header carries its revision for `If-Match`.

Operation id: `getEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |

Response `200` (EndpointDto, `application/json`): Success.

```json
{
  "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "revision": "1a8bc1a5637cec00c1842af57c69ba0973fb45bbf47f93b7b60fa73645d51d81",
  "syncExclude": false,
  "name": "local-qwen",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 4096,
  "temperature": 0.2,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No endpoint has the id or name 'ep_nope'.",
  "requestId": "req_733ee5e185ed0f38db994f205f7b8e67"
}
```

### `PATCH /v3.0/api/endpoints/{id}`

**Update an endpoint's fields.** Changes only the fields present in the body; every other field keeps its value on disk, so two clients editing different fields never overwrite each other. A blank `apiKey` or header value keeps the stored secret. With `If-Match`, a stale revision is refused with 412.

Operation id: `patchEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (EndpointPatchRequest, required): The fields to change.

```json
{
  "temperature": 0.4,
  "maxTokens": 8192
}
```

Response `200` (EndpointDto, `application/json`): Success.

```json
{
  "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "revision": "612f7ea17b5e62b3e7afefe4f672ebbfecf104344740395b2e0f30846942cad9",
  "syncExclude": false,
  "name": "local-qwen",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 8192,
  "temperature": 0.4,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X PATCH "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"temperature": 0.4, "maxTokens": 8192}'
```

### `DELETE /v3.0/api/endpoints/{id}`

**Delete an endpoint.** Deletes one endpoint and returns it. `scope` (`here` or `everywhere`) chooses what happens to a synced endpoint once endpoint sync ships; today both delete it on this machine. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |
| `scope` | query | string | `here` or `everywhere`. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (EndpointDto, `application/json`): Success.

```json
{
  "id": "ep_mx975tt8_FCspkRfeZPPmwv1y110d",
  "revision": "db5f31fdbfd99d22911f583dfc5d7f96f35786dcddb3ab710447f8c09ac5015c",
  "syncExclude": false,
  "name": "qwen-copy",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": false,
  "maxTokens": 8192,
  "temperature": 0.4,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tt8_FCspkRfeZPPmwv1y110d" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/endpoints/{id}/rename`

**Rename an endpoint.** Renames one endpoint. Its id and secrets are kept. A name in use is refused with 409.

Operation id: `renameEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (EndpointNameRequest, required): The new name.

```json
{
  "name": "qwen-local"
}
```

Response `200` (EndpointDto, `application/json`): Success.

```json
{
  "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "revision": "4df85e9af8293730239946bd470f46998eb5a6498e9d16d20010fa810751272d",
  "syncExclude": false,
  "name": "qwen-local",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 8192,
  "temperature": 0.4,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk/rename" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "qwen-local"}'
```

### `POST /v3.0/api/endpoints/{id}/default`

**Make an endpoint the default.** Makes one endpoint this machine's default and demotes the others.

Operation id: `setDefaultEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |

Response `200` (EndpointDto, `application/json`): Success.

```json
{
  "id": "ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk",
  "revision": "4df85e9af8293730239946bd470f46998eb5a6498e9d16d20010fa810751272d",
  "syncExclude": false,
  "name": "qwen-local",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": true,
  "maxTokens": 8192,
  "temperature": 0.4,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk/default" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/endpoints/{id}/duplicate`

**Duplicate an endpoint.** Copies one endpoint, stored secrets included, under a new id. A blank `name` picks a free copy name.

Operation id: `duplicateEndpoint`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |

Request (EndpointNameRequest, required): Optional name for the copy.

```json
{
  "name": "qwen-copy"
}
```

Response `201` (EndpointDto, `application/json`): Created.

```json
{
  "id": "ep_mx975tt8_FCspkRfeZPPmwv1y110d",
  "revision": "db5f31fdbfd99d22911f583dfc5d7f96f35786dcddb3ab710447f8c09ac5015c",
  "syncExclude": false,
  "name": "qwen-copy",
  "adapterType": "ollama",
  "baseUrl": "http://127.0.0.1:9/v1",
  "model": "qwen3:8b",
  "isDefault": false,
  "maxTokens": 8192,
  "temperature": 0.4,
  "contextWindow": 32768,
  "timeoutMs": 120000,
  "autoApproveTools": false,
  "showThinking": false,
  "apiKeySet": false,
  "authPlacement": "bearer",
  "headers": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk/duplicate" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "qwen-copy"}'
```

### `POST /v3.0/api/endpoints/{id}/load`

**Warm an endpoint's model.** Asks the backend to load the endpoint's model so the first chat turn is fast. A backend that cannot be reached answers 502.

Operation id: `loadEndpointModel`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |

Response `200` (ModelLoadReply, `application/json`): Success.

```json
{
  "ok": true,
  "reachable": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 502 | `UpstreamError` | A model provider, MCP server, or Mux Cloud failed or could not be reached (`UpstreamError`). |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk/load" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`502`):

```json
{
  "code": "UpstreamError",
  "message": "The endpoint could not be reached: no response: Connection refused (127.0.0.1:9).",
  "requestId": "req_cd8aad006590ed17fdb6e0fbd1599cef"
}
```

### `GET /v3.0/api/endpoints/{id}/models`

**List an endpoint's available models.** Asks the endpoint's backend which models its credentials can use (OpenAI, Anthropic, Gemini, Bedrock, Azure OpenAI, xAI, Ollama, Ollama Cloud, and OpenAI-compatible model lists). A failure answers 502 `UpstreamError` with the lister's code in `detailCode` (for example `models_not_supported` for Vertex AI).

Operation id: `listEndpointModels`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The endpoint id (`ep_...`); a name is accepted too. |

Response `200` (EndpointModelsDto, `application/json`): Success.

```json
{
  "id": "string",
  "name": "string",
  "adapterType": "string",
  "configuredModel": "string",
  "success": false,
  "models": [
    "string"
  ],
  "errorCode": "string",
  "errorMessage": "string"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 502 | `UpstreamError` | A model provider, MCP server, or Mux Cloud failed or could not be reached (`UpstreamError`). |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/endpoints/ep_mx975tqu_k2G0otcqX6lnLSkBh4Jk/models" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`502`):

```json
{
  "code": "UpstreamError",
  "message": "Connection refused (127.0.0.1:9)",
  "requestId": "req_442e6db3253862648911ec07a0c4c202",
  "detailCode": "backend_unreachable"
}
```

## Chat

`POST /v3.0/api/chat` is a plain completion. `POST /v3.0/api/chat/stream` runs the agent (tools, skills, project instructions, hooks) and streams it as Server-Sent Events whose names and payloads match the `/v3.0/ws` run frames byte for byte; the full event list is in [WEBSOCKETS_API.md](../WEBSOCKETS_API.md#8a-chat-stream-server-sent-events). Address a run with the `runId` of its `run_accepted` event: cancel it with `POST /v3.0/api/runs/{runId}/cancel`, subscribe to it over the WebSocket, answer its approvals and questions with the two routes below.

Tool approvals. A run uses the `AutoSafe` policy: read-only tools run at once. A tool that would write a file or run a process is denied when the server has no interactive approvals (`mux serve` without `--allow-tools`, and a tray agent not connected to Mux Cloud); otherwise the run raises `approval_requested` with `toolAutoApproveSeconds` (the countdown a client may show; `0` never auto-approves, and the server runs no timer) and waits. The first answer wins, from `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}` or a WebSocket `approve` frame. `autoApproveTools: true` on the request approves such tools without asking, honored only when the caller may approve (see `GET /v3.0/api/chat/capabilities`). For a request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false, those tools are denied and approval answers are refused with `403`. [Approval rules](#get-v30apisettingsapproval-rules) apply first: a matching deny rule refuses the call, an ask rule always prompts, and an allow rule approves it without a prompt, for every caller alike; a caller that cannot approve (a hub without interactive approvals, or that relayed request) is denied whatever would otherwise prompt.

Questions. With `askUser: true` the model's `ask_user` calls reach the user as `ask_user` events (`kind` is `choice` or `confirm`; a `confirm` question offers `Yes` and `No`). Answer with `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer` or a WebSocket `answer` frame. A question has no side effects, so it can be answered through Mux Cloud whatever `cloud.allowRemoteToolApproval` says. An unanswered question times out after 15 minutes and the model picks a default.

### `POST /v3.0/api/chat/stream`

**Run a streaming chat completion (SSE).** Runs a completion and streams the result as Server-Sent Events, named and shaped like the run's `/v3.0/ws` frames (see WEBSOCKETS_API.md). Every payload is camelCase JSON with `eventType` first. Chat events: `run_accepted` (the run and session ids, first), `attachments_resolved` (what `@path` mentions attached or skipped), `approval_requested` (a tool-approval prompt, only when interactive tools are enabled, answered with `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`), `ask_user` (a question for the user when the request set `askUser`; its `kind` is `choice` or `confirm`, a yes/no question whose options are `Yes` and `No`; answered with `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`), `plan_proposed` (a plan-mode proposal), `steering_undelivered` (steering the run ended before delivering, for the client to send as new prompts; see `POST /v3.0/api/runs/{runId}/steer`), `turn_completed` (terminal: the turn was saved; carries the reply and stats), `run_canceled` (terminal), and `error` (terminal, an `ErrorResponse`). Run envelopes, identical to the WebSocket frames: `run_started`, `assistant_text`, `assistant_thinking`, `tool_call_proposed`, `tool_call_approved`, `tool_call_completed`, `context_status`, `context_compacted`, `task_plan_updated`, `hook`, `verify_started`, `verify_completed`, `run_steered`, `route_selected`, `spend_status`, `heartbeat`, `error` (an agent error envelope; the run may continue), and `run_completed`. The request body is identical to `POST /v3.0/api/chat`. The response is `text/event-stream`, not JSON.

Operation id: `chatStream`. Authentication: required.

Request (ChatRequest, required): The endpoint and conversation to run.

```json
{
  "endpoint": "qwen-local",
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "messages": [
    {
      "role": "user",
      "content": "Say hello."
    }
  ]
}
```

Response `200` (`text/event-stream`): An event stream. Each event is `event: <name>\ndata: <json>\n\n`.

```text
event: run_accepted
data: {"eventType":"run_accepted","runId":"8b2f6c1e0d9a4f7bb3c2a1d0e9f8c7b6","sessionId":"ses_mx975wvb_0yYLhParhw00XvbiBU8"}

event: run_started
data: {"contractVersion":2,"eventType":"run_started","timestampUtc":"2026-12-04T17:00:00.1000000Z","sessionId":"ses_mx975wvb_0yYLhParhw00XvbiBU8","endpointName":"qwen-local","model":"qwen3:8b","approvalPolicy":"AutoSafe","workingDirectory":"/home/ada/src/app","maxIterations":256,"toolsEnabled":true}

event: assistant_text
data: {"contractVersion":2,"eventType":"assistant_text","timestampUtc":"2026-12-04T17:00:00.4000000Z","text":"Hello"}

event: run_completed
data: {"contractVersion":2,"eventType":"run_completed","timestampUtc":"2026-12-04T17:00:00.9000000Z","status":"completed","iterationsCompleted":1,"toolCallCount":0,"errorCount":0,"durationMs":812}

event: turn_completed
data: {"eventType":"turn_completed","role":"assistant","id":"ses_mx975wvb_0yYLhParhw00XvbiBU8","content":"Hello there.","endpoint":"qwen-local","model":"qwen3:8b","stats":{"ttftMs":120,"streamingMs":690,"totalMs":812,"inputTokens":40,"outputTokens":6,"totalTokens":46}}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | An event stream. Each event is `event: <name>\ndata: <json>\n\n`. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -N -X POST "http://127.0.0.1:8710/v3.0/api/chat/stream" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"endpoint": "qwen-local", "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8", "messages": [{"role": "user", "content": "Say hello."}]}'
```

### `GET /v3.0/api/chat/capabilities`

**Tool-approval capabilities for this caller.** Reports whether tool calls that need approval prompt this caller (`toolApprovals`) and whether it may ask runs to auto-approve them (`autoApproveTools`). A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false gets `false` for both with `reason` `remote_approval_off`; a hub without interactive approvals reports `read_only`. Chat runs enforce the same rule.

Operation id: `getChatCapabilities`. Authentication: required.

Response `200` (ChatCapabilities, `application/json`): Success.

```json
{
  "toolApprovals": false,
  "autoApproveTools": false,
  "relayed": false,
  "reason": "read_only"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/chat/capabilities" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/chat`

**Run a chat completion.** Runs a completion against a configured endpoint and returns the assistant reply plus per-turn timing/token statistics. Pass the full conversation (including the new user turn) in `messages`. Supply `id` to associate the run with a session for telemetry; supply `workingDirectory` to resolve tool paths in a specific workspace.

Operation id: `chat`. Authentication: required.

Request (ChatRequest, required): The endpoint and conversation to run.

```json
{
  "endpoint": "qwen-local",
  "messages": [
    {
      "role": "user",
      "content": "Say hello."
    }
  ]
}
```

Response `200` (ChatReply, `application/json`): Success.

```json
{
  "role": "assistant",
  "id": "9f1c…",
  "content": "The README documents…",
  "endpoint": "openai-gpt4o",
  "model": "gpt-4o"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/chat" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"endpoint": "qwen-local", "messages": [{"role": "user", "content": "Say hello."}]}'
```

Error example (`502`):

```json
{
  "code": "UpstreamError",
  "message": "The model backend failed: Failed to connect to http://127.0.0.1:9/v1: Connection refused (127.0.0.1:9)",
  "requestId": "req_2d69fd56e745998b2d0d4675de78cc19"
}
```

### `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`

**Answer an ask_user question.** Resolves an `ask_user` event raised during a streaming run started with `askUser: true`: pick choice labels in `answers` (`Yes` or `No` for a `confirm` question; these wire labels are never localized), give free text in `other`, or set `skip`. Unanswered questions time out after 15 minutes and the model continues with a default. Questions have no side effects, so they are answerable through Mux Cloud even when remote tool approval is off.

Operation id: `answerRunQuestion`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `runId` | path | string | The run id. |
| `questionId` | path | string | The question id from the `ask_user` event. |

Request (ChatAnswerRequest, required): The answer (`runId` and `questionId` in the body are ignored).

```json
{
  "answers": [
    "Postgres"
  ]
}
```

Response `200` (RunPromptReply, `application/json`): Success.

```json
{
  "runId": "run_9c2f",
  "toolCallId": "call_1",
  "decision": "y",
  "accepted": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/runs/run_nope/questions/q_1/answer" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"answers": ["Postgres"]}'
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No pending question 'q_1' on run 'run_nope'.",
  "requestId": "req_9053b1f639266cb2d3330b54a03bd702"
}
```

### `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`

**Decide a tool-approval prompt.** Resolves an `approval_requested` event raised during an interactive run. `decision` is `y` (approve once), `always` (approve for the rest of the run), `always-tool` or `always-pattern[:<glob>]` (approve and save an allow rule to settings.json; the `approval_requested` frame's `suggestedPattern` is used when no glob is given), or `n` (deny); anything else denies. A request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false is refused with 403 and the denial fields `reason: remote_tool_approval_disabled` and `requiredPermission: cloud.allowRemoteToolApproval`.

Operation id: `decideRunApproval`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `runId` | path | string | The run id. |
| `toolCallId` | path | string | The tool call id from the `approval` event. |

Request (ChatApproveRequest, required): The decision (`runId` and `toolCallId` in the body are ignored).

```json
{
  "decision": "y"
}
```

Response `200` (RunPromptReply, `application/json`): Success.

```json
{
  "runId": "run_9c2f",
  "toolCallId": "call_1",
  "decision": "y",
  "accepted": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 403 | `Forbidden` | The caller may not perform the operation; the denial fields say why. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/runs/run_nope/approvals/call_1" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"decision": "y"}'
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No pending approval for tool call 'call_1' on run 'run_nope'.",
  "requestId": "req_43e8beaed3cf1b6ba9d35ae3ac7f349b"
}
```

### `POST /v3.0/api/runs/{runId}/steer`

**Steer a running turn.** Sends a message into a run started by `POST /v3.0/api/chat/stream` while it is busy. The message is added to the conversation as a user message before the run's next model call, never during a tool call, and a `run_steered` event (with the returned `steeringId`) reports the delivery. A message that arrives while the model writes its final answer keeps the run going so the model answers it. Answers 202. A finished run answers 409 with `detailCode: RunFinished`, a run mirrored from a terminal or desktop process answers 409 with `RunNotSteerable`, and more than 32 waiting messages answer 409 with `SteeringFull`: send the text as a new prompt instead. Messages the run ends before delivering come back in a `steering_undelivered` event on the run's stream (`runId`, `messages: [ { steeringId, text, receivedUtc } ]`), for the client to send as new prompts. Steering only adds words, so it is allowed through Mux Cloud whatever `cloud.allowRemoteToolApproval` says. The saved transcript keeps each delivered message as a user message with `steering: true`. The WebSocket `steer` action (`{ "action": "steer", "runId": "...", "text": "..." }`) does the same.

Operation id: `steerRun`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `runId` | path | string | The run id from `run_accepted`. |

Request (RunSteerRequest, required): The message.

```json
{
  "text": "Use the v2 client instead."
}
```

Response `202` (RunSteerReply, `application/json`): Success.

```json
{
  "runId": "run_9c2f",
  "steeringId": "str_5b1e",
  "text": "Use the v2 client instead.",
  "pending": 1,
  "receivedUtc": "2026-12-22T10:00:00Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 202 |  | Accepted: the message reaches the model before its next step. |
| 400 | `BadRequest`, `ValidationFailed` | `text` is missing, blank, or longer than 32768 characters (`field: "text"`, `detailCode` `Required` or `TooLong`). |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | No run has that id. |
| 409 | `Conflict` | `detailCode` `RunFinished` (send it as a new prompt), `RunNotSteerable` (the run is mirrored from another process), or `SteeringFull`. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/runs/run_9c2f/steer" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"text": "Use the v2 client instead."}'
```

Error example (`409`):

```json
{
  "code": "Conflict",
  "message": "Run run_9c2f has finished. Send the text as a new prompt.",
  "detailCode": "RunFinished",
  "requestId": "req_43e8beaed3cf1b6ba9d35ae3ac7f349b"
}
```

## Runs

The run hub keeps every run started through this server or published into it by the terminal and desktop app. Terminal runs stay listed for about five minutes, then are evicted. `status` is `running`, `awaiting_approval` (an approval or a question is pending), `completed`, `failed`, or `canceled`.

### `GET /v3.0/api/runs`

**List runs.** Returns active and recently-finished runs as summaries, most-recently-started first. Terminal runs are retained briefly (a few minutes) for inspection, then evicted.

Operation id: `listRuns`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "runId": "29ef58fdd1ad474db2856dbe55102f2f",
      "sessionId": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
      "endpointName": "qwen-local",
      "model": "qwen3:8b",
      "status": "failed",
      "isTerminal": true,
      "startedUtc": "2026-12-04T16:27:36.7256100Z",
      "completedUtc": "2026-12-04T16:27:37.4975390Z",
      "pendingApprovalCount": 0,
      "pendingQuestionCount": 0,
      "pendingQuestions": []
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/runs" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/runs/{runId}`

**Inspect a run.** Returns the full live state of a run: status, counters, the currently executing tool, the last error, and the current task-plan checklist. The `{runId}` path segment is the run's id: the `runId` of the chat stream's `run_accepted` event, which every frame of the run also carries.

Operation id: `getRun`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `runId` | path | string |  |

Response `200` (RunStateReply, `application/json`): Success.

```json
{
  "runId": "8b2f…",
  "sessionId": "9f1c…",
  "endpointName": "openai-gpt4o",
  "model": "gpt-4o",
  "status": "running",
  "isTerminal": false,
  "startedUtc": "2026-09-15T12:00:00Z",
  "iterationsCompleted": 0,
  "toolCallCount": 0,
  "errorCount": 0,
  "totalTaskCount": 3,
  "completedTaskCount": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/runs/run_nope" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No run with id run_nope.",
  "requestId": "req_dc2103d49483536e2fb47543cce80ac5"
}
```

### `POST /v3.0/api/runs/{runId}/cancel`

**Cancel a run.** Requests cooperative cancellation of an active run: the run's cancellation token is tripped so the agent loop and any in-flight tool stop at the next check, and a terminal `run_completed` (status `canceled`) is published to any stream subscribers. Returns 404 when the run is unknown or already finished.

Operation id: `cancelRun`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `runId` | path | string |  |

Response `200` (RunCancelReply, `application/json`): Success.

```json
{
  "ok": true,
  "runId": "8b2f…",
  "status": "canceled"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | No active run with that id. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/runs/run_nope/cancel" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No active run with id run_nope to cancel.",
  "requestId": "req_603bb4341813b809055b14e874cd0d45"
}
```

## Background processes

Processes the model started with the `process_start` tool. `{id}` is the process id the tool reported.

### `GET /v3.0/api/processes`

**List background processes.** Returns a page of the background processes the model started with `process_start` (dev servers, watchers), running and exited (the `/processes` command). `running` filters by state; `fromUtc` and `toUtc` filter on the start time.

Operation id: `listProcesses`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: startedUtc, name, id. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `running` | query | boolean | `true` for running processes only, `false` for exited ones. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 0,
  "totalPages": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/processes" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/processes`

**Clear exited background processes.** Removes processes that have exited from the list and returns how many were removed. `state` must be `exited` (the default).

Operation id: `clearProcesses`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `state` | query | string | `exited` (the only accepted value). |

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/processes" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/processes/stop-all`

**Stop every background process.** Stops every running background process and returns how many were stopped.

Operation id: `stopAllProcesses`. Authentication: required.

Response `200` (ProcessStopAllResponse, `application/json`): Success.

```json
{
  "stoppedCount": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/processes/stop-all" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/processes/{id}`

**Read a background process.** Returns one background process.

Operation id: `getProcess`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The process id, such as `p1`. |

Response `200` (ProcessDto, `application/json`): Success.

```json
{
  "id": "p1",
  "command": "npm run dev",
  "running": true,
  "processId": 4242
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/processes/prc_nope" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No background process has id 'prc_nope'.",
  "requestId": "req_b3b9e834ce82fa2f5171965c8e1c36d5"
}
```

### `GET /v3.0/api/processes/{id}/output`

**Read a background process's recent output.** The tail of the process's output buffer. `chars` (default 4000, 1 to 200000) limits the size.

Operation id: `getProcessOutput`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The process id. |
| `chars` | query | integer | How many trailing characters to return. |

Response `200` (ProcessOutputDto, `application/json`): Success.

```json
{
  "id": "p1",
  "command": "npm run dev",
  "text": "ready on http://127.0.0.1:5173",
  "running": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/processes/prc_nope/output?chars=4000" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No background process has id 'prc_nope'.",
  "requestId": "req_2029701c23b31cd770a03dd95b435311"
}
```

### `POST /v3.0/api/processes/{id}/stop`

**Stop a background process.** Stops the process (its whole process tree) and returns its final unread output.

Operation id: `stopProcess`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The process id. |

Response `200` (ProcessOutputDto, `application/json`): Success.

```json
{
  "id": "p1",
  "command": "npm run dev",
  "text": "ready on http://127.0.0.1:5173",
  "running": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/processes/prc_nope/stop" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No background process has id 'prc_nope'.",
  "requestId": "req_d5bf8a75179f1dbf0978e0fb88565b52"
}
```

## Sessions

Saved conversations in the shared session store (`sessions/` in the configuration directory), written by every surface. New sessions get `ses_` ids; older GUID ids stay readable. A turn run through `POST /v3.0/api/chat/stream` is saved with its tool calls and tool results. Writes signal `transcript_changed` and `sessions_changed` on the WebSocket. Session routes never keep bodies in request history.

### `GET /v3.0/api/sessions`

**List sessions.** Returns a page of saved conversations as summaries, most recently updated first unless `sortBy` is given. Sessions are shared across the terminal UI, desktop app, web dashboard, and VS Code extension. `fromUtc` and `toUtc` filter on the last update.

Operation id: `listSessions`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: updatedUtc, createdUtc, title, messageCount. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `label` | query | string | Only sessions carrying this label. |
| `tag` | query | string | Only sessions carrying this tag, as `key:value`. |
| `workingDirectory` | query | string | Only sessions that ran in this directory. |
| `fromUtc` | query | string | Updated at or after this ISO 8601 UTC time. |
| `toUtc` | query | string | Updated before this ISO 8601 UTC time. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
      "title": "Fix the flaky test",
      "endpointName": "qwen-local",
      "model": "qwen3:8b",
      "createdUtc": "2026-12-04T16:27:35.9763900Z",
      "updatedUtc": "2026-12-04T16:27:35.9768140Z",
      "messageCount": 2,
      "workingDirectory": "",
      "labels": [
        "wip"
      ],
      "tags": [
        {
          "key": "env",
          "value": "dev"
        }
      ]
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/sessions" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/sessions`

**Create a session.** Saves a new conversation. The server assigns a `ses_` id unless the body names a free `id` (409 when it is taken). A blank `title` is derived from the first user message; `labels` and `tags` are normalized.

Operation id: `createSession`. Authentication: required.

Request (SessionSaveRequest, required): The conversation to persist.

```json
{
  "title": "Scratch",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "messages": [
    {
      "role": "user",
      "content": "hi"
    }
  ]
}
```

Response `201` (SessionSummary, `application/json`): Created.

```json
{
  "id": "ses_mx975wvz_873GmktlpJb7UMo9cuf",
  "title": "Scratch",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "createdUtc": "2026-12-04T16:27:35.9992750Z",
  "updatedUtc": "2026-12-04T16:27:35.9992760Z",
  "messageCount": 1,
  "workingDirectory": "",
  "labels": [],
  "tags": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/sessions" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"title": "Scratch", "endpointName": "qwen-local", "model": "qwen3:8b", "messages": [{"role": "user", "content": "hi"}]}'
```

### `POST /v3.0/api/sessions/delete`

**Delete several sessions.** Deletes the sessions named in `ids` and returns how many were deleted. Ids that name no session are skipped.

Operation id: `deleteSessions`. Authentication: required.

Request (SessionDeleteRequest, required): The ids to delete.

```json
{
  "ids": [
    "ses_mx975wvz_873GmktlpJb7UMo9cuf"
  ]
}
```

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/sessions/delete" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"ids": ["ses_mx975wvz_873GmktlpJb7UMo9cuf"]}'
```

### `GET /v3.0/api/workspaces`

**Suggest working directories.** Returns working-directory suggestions for a new conversation: the directories recent sessions ran in, most recently used first, then the user's home directory. Any existing directory may be passed as `workingDirectory` to `POST /v3.0/api/chat/stream`; these are only suggestions.

Operation id: `listWorkspaces`. Authentication: required.

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "path": "/home/ada",
      "name": "ada",
      "source": "home",
      "sessionCount": 0
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/workspaces" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/sessions/{id}`

**Read a session transcript.** Returns the full transcript (oldest message first, tool-call structure preserved) of one session.

Operation id: `getSession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id (a `ses_` id or an older GUID id). |

Response `200` (SessionDetailDto, `application/json`): Success.

```json
{
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "title": "Fix the flaky test",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "labels": [
    "wip"
  ],
  "tags": [
    {
      "key": "env",
      "value": "dev"
    }
  ],
  "workingDirectory": "",
  "messages": [
    {
      "role": "user",
      "content": "Why does test_sync fail on CI?",
      "displayOnly": false
    },
    {
      "role": "assistant",
      "content": "It depends on wall-clock time. Use a fake clock.",
      "displayOnly": false
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/sessions/{id}`

**Replace a session.** Replaces the messages, title, endpoint, and model of an existing conversation. Labels and tags in the body are added to the ones it has. A blank `title` is derived from the first user message.

Operation id: `replaceSession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id. |

Request (SessionSaveRequest, required): The conversation (`id` in the body is ignored).

```json
{
  "title": "Fix the flaky sync test",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "messages": [
    {
      "role": "user",
      "content": "Why does test_sync fail on CI?"
    },
    {
      "role": "assistant",
      "content": "It depends on wall-clock time. Use a fake clock."
    }
  ]
}
```

Response `200` (SessionSummary, `application/json`): Success.

```json
{
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "title": "Fix the flaky sync test",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "createdUtc": "2026-12-04T16:27:35.9763900Z",
  "updatedUtc": "2026-12-04T16:27:35.9896680Z",
  "messageCount": 2,
  "workingDirectory": "",
  "labels": [
    "wip"
  ],
  "tags": [
    {
      "key": "env",
      "value": "dev"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example (the request body above saved as `request.json`):

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

### `DELETE /v3.0/api/sessions/{id}`

**Delete a session.** Deletes one session and returns its summary.

Operation id: `deleteSession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id. |

Response `200` (SessionSummary, `application/json`): Success.

```json
{
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "title": "Fix the flaky sync test",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "createdUtc": "2026-12-04T16:27:35.9763900Z",
  "updatedUtc": "2026-12-04T16:27:35.9922560Z",
  "messageCount": 2,
  "workingDirectory": "",
  "labels": [
    "ci"
  ],
  "tags": [
    {
      "key": "env",
      "value": "dev"
    },
    {
      "key": "area",
      "value": "sync"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/sessions/{id}/metadata`

**Edit a session's labels and tags.** Adds and removes labels and sets (by key) and removes tags on one session. Tag keys are normalized (lowercased and slugified); labels dedupe case-insensitively. Returns the updated summary.

Operation id: `updateSessionMetadata`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id. |

Request (SessionMetadataPatch, required): The label and tag edits to apply.

```json
{
  "addLabels": [
    "ci"
  ],
  "removeLabels": [
    "wip"
  ],
  "setTags": [
    {
      "key": "area",
      "value": "sync"
    }
  ],
  "removeTagKeys": []
}
```

Response `200` (SessionSummary, `application/json`): Success.

```json
{
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "title": "Fix the flaky sync test",
  "endpointName": "qwen-local",
  "model": "qwen3:8b",
  "createdUtc": "2026-12-04T16:27:35.9763900Z",
  "updatedUtc": "2026-12-04T16:27:35.9922560Z",
  "messageCount": 2,
  "workingDirectory": "",
  "labels": [
    "ci"
  ],
  "tags": [
    {
      "key": "env",
      "value": "dev"
    },
    {
      "key": "area",
      "value": "sync"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8/metadata" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"addLabels": ["ci"], "removeLabels": ["wip"], "setTags": [{"key": "area", "value": "sync"}], "removeTagKeys": []}'
```

### `GET /v3.0/api/sessions/{id}/export`

**Export a session.** Returns the session rendered as a file: `text/markdown` for `format=md` (default) or `text/html` for `format=html`, with a `Content-Disposition` attachment filename.

Operation id: `exportSession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id. |
| `format` | query | string | Export format: `md` (default) or `html`. |

Response `200` (`text/markdown`): The rendered document.

```markdown
# Fix the flaky sync test

- **Session id:** ses_mx975wvb_0yYLhParhw00XvbiBU8
- **Endpoint:** qwen-local
- **Model:** qwen3:8b
- **Updated (UTC):** 2026-12-04 16:27:35Z
- **Messages:** 2

---

## User

Why does test_sync fail on CI?

## Assistant

It depends on wall-clock time. Use a fake clock.
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | The rendered document. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8/export?format=md" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/sessions/{id}/compact`

**Compact a saved conversation.** Summarizes the older turns of a saved conversation with the model (the `/compact` command) and saves the shorter history. The body is optional; `endpoint` picks the model, else the session's endpoint, else the default. Returns 409 while a run for the session is in progress.

Operation id: `compactSession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string |  |

Request (SessionCompactRequest, required): Optional: the endpoint that writes the summary.

```json
{}
```

Response `200` (SessionCompactResult, `application/json`): Success.

```json
{
  "compacted": false,
  "message": "The conversation is short enough that there is nothing to compact.",
  "endpoint": "qwen-local",
  "messagesBefore": 2,
  "messagesAfter": 2,
  "estimatedTokensBefore": 21,
  "estimatedTokensAfter": 21,
  "contextWindow": 32768
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | A run for the session is in progress. |
| 502 | `UpstreamError` | The model failed to write the summary. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/sessions/ses_mx975wvb_0yYLhParhw00XvbiBU8/compact" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{}'
```

### `POST /v3.0/api/sessions/{id}/retry`

**Rewind the last turn to retry it.** Prepares `/retry` for a saved conversation: cuts the last turn (from the last typed user message on; a user message with an `origin`, such as a verify hand-back, is part of its turn) off the saved transcript, restores the files that turn changed when the session's working directory is a git work tree and the newest checkpoint belongs to that turn, and returns the prompt to run again (the body's `prompt` when given, else the original) with the shorter conversation. The server does not start the run: send the returned `prompt` through `POST /v3.0/api/chat/stream` with the session id (and the returned `messages` plus the prompt as `messages`). Viewers of the session get a `session_rewound` frame, then `transcript_changed` (see WEBSOCKETS_API.md). Returns 409 while a run for the session is in progress or when there is no turn to retry.

Operation id: `retrySession`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The session id. |

Request (SessionRetryRequest, optional): Replacement prompt text, and whether to restore files.

```json
{
  "prompt": "Fix the failing test, and keep the public API unchanged.",
  "restoreFiles": true
}
```

| Field | Type | Description |
| --- | --- | --- |
| `prompt` | string or null | Replacement prompt text; null or blank reruns the last prompt. |
| `restoreFiles` | bool or null | Restore the files the last turn changed (git work trees only). Null or omitted means `true`. |

Response `200` (SessionRetryResult, `application/json`): Success.

```json
{
  "sessionId": "ses_2Vh8yX0mQe3Lr7Tq9Wb1Kc5Nd4Fg6Hj",
  "prompt": "Fix the failing test, and keep the public API unchanged.",
  "originalPrompt": "Fix the failing test.",
  "messagesBefore": 6,
  "messagesAfter": 4,
  "removedCount": 2,
  "isRepository": true,
  "filesRestored": true,
  "filesSkipped": false,
  "messages": [
    { "role": "user", "content": "Read README.md" },
    { "role": "assistant", "content": "It describes..." }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest` | The body is not valid JSON. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | No session has the id. |
| 409 | `Conflict` | A run for the session is in progress, or the conversation has no turn to retry. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/sessions/ses_2Vh8yX0mQe3Lr7Tq9Wb1Kc5Nd4Fg6Hj/retry" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"prompt": null}'
```

## Checkpoints

Undo and redo of a chat turn's file changes in a git working tree, using git shadow refs only (the branch, history, and stash are untouched). Every route needs the working directory.

### `GET /v3.0/api/checkpoints`

**Checkpoint availability.** Reports whether the working directory (given by the `workingDirectory` query parameter, or the server's directory) is a git repository and whether a turn's changes can currently be undone or redone.

Operation id: `getCheckpointStatus`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | The working directory to inspect. Defaults to the server's current directory. |

Response `200` (CheckpointStatus, `application/json`): Success.

```json
{
  "workingDirectory": "C:/Code/Mux",
  "isRepository": true,
  "canUndo": true,
  "canRedo": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/checkpoints?sessionId=ses_nope" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "A 'workingDirectory' query parameter is required.",
  "requestId": "req_ffe9c7ac723dbbf035a4c51f721ac74d"
}
```

### `POST /v3.0/api/checkpoints/undo`

**Undo the last turn.** Restores the working tree to before the last chat turn's file changes, using git shadow refs only (your branch, history, and stash are untouched). Returns the new undo/redo availability.

Operation id: `undoCheckpoint`. Authentication: required.

Request (CheckpointActionRequest, required): The working directory to act on.

```json
{
  "sessionId": "ses_nope"
}
```

Response `200` (CheckpointActionResult, `application/json`): Success.

```json
{
  "restored": true,
  "label": "turn 3",
  "canUndo": false,
  "canRedo": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/checkpoints/undo" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"sessionId": "ses_nope"}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "'workingDirectory' is required.",
  "requestId": "req_2fea96bbb563b084b1e2bc42ec7ae8e7"
}
```

### `POST /v3.0/api/checkpoints/redo`

**Redo an undone turn.** Re-applies the file changes of a turn that was undone. Returns the new undo/redo availability.

Operation id: `redoCheckpoint`. Authentication: required.

Request (CheckpointActionRequest, required): The working directory to act on.

```json
{
  "sessionId": "ses_nope"
}
```

Response `200` (CheckpointActionResult, `application/json`): Success.

```json
{
  "restored": true,
  "label": "turn 3",
  "canUndo": false,
  "canRedo": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/checkpoints/redo" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"sessionId": "ses_nope"}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "'workingDirectory' is required.",
  "requestId": "req_0a18c142a45b1d481ddd27690910e17f"
}
```

## Prompts

Every string the model reads is addressable in one of two places. Prompt profiles (`/prompts`, ids `prm_`) hold the switchable persona prompts, `systemPrompt`, `toolsDisabledPrompt`, and `compactionPrompt`; exactly one profile is active and a blank field inherits the built-in default. The operational prompt catalog (`/prompt-catalog`) is the code-defined inventory of every other model-facing prompt, grouped by kind (`compaction`, `task-planning`, `title-generation`, `tool-section`, `tool-description`, `tool-result`, `diagnostics`). Each entry has a coded default; a user override for a global entry is stored in the `operational` map of `prompts.json`. An override that drops a placeholder the prompt requires (for example `{ToolName}` in `result.unknown_tool`) is refused with `400`. Subagent personas are not in the catalog; they live in `/subagents`.

### `GET /v3.0/api/prompts`

**List prompt profiles.** Returns a page of prompt profiles, each with its id and revision.

Operation id: `listPromptProfiles`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "Default",
      "id": "prm_mx975w2c_6ngj6PnqkpXNjrm0Ecd",
      "revision": "8d298ba3e5bf0fb514745295a5189c0d94e59ba4ba1bafc91bc8a11e73b4a358",
      "isActive": true,
      "systemPrompt": "",
      "toolsDisabledPrompt": "",
      "compactionPrompt": ""
    },
    {
      "name": "concise",
      "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
      "revision": "98bcbf711a6ca5174648587918eb3b7d83856a260376a36cd26385999a7ac781",
      "isActive": false,
      "systemPrompt": "Be concise and cite files.",
      "toolsDisabledPrompt": "",
      "compactionPrompt": ""
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 2,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/prompts" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/prompts`

**Create a prompt profile.** Adds one prompt profile and returns it with its new id. A duplicate name is refused with 409. A blank `systemPrompt` inherits the built-in default; an omitted prompt field keeps its stored value. Use `POST /prompts/{id}/activate` to switch the active profile.

Operation id: `createPromptProfile`. Authentication: required.

Request (PromptProfileDto, required): The prompt profile; `id` and `revision` are ignored.

```json
{
  "name": "concise",
  "systemPrompt": "Be concise and cite files.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

Response `201` (PromptProfileDto, `application/json`): Created.

```json
{
  "name": "concise",
  "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
  "revision": "98bcbf711a6ca5174648587918eb3b7d83856a260376a36cd26385999a7ac781",
  "isActive": false,
  "systemPrompt": "Be concise and cite files.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/prompts" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "concise", "systemPrompt": "Be concise and cite files.", "toolsDisabledPrompt": "", "compactionPrompt": ""}'
```

### `GET /v3.0/api/prompt-catalog`

**List the operational prompt catalog.** Returns a page of the operational prompts the model reads, with each one's coded default, current effective value, required placeholders, and whether an override is in effect. `kind` and `overridden` filter.

Operation id: `listPromptCatalog`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: key, kind. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `kind` | query | string | Only prompts of this kind. |
| `overridden` | query | boolean | `true` for overridden prompts only, `false` for defaults only. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "key": "system",
      "kind": "system-persona",
      "scope": "Profile",
      "displayName": "System prompt",
      "description": "The main persona sent with every turn when the endpoint supports tools.",
      "placeholders": [
        "{WorkingDirectory}",
        "{ToolDescriptions}",
        "{TaskPlanningGuidance}"
      ],
      "default": "You are mux, an AI assistant. You help the user by reading, writing, and editing data including documents, code, and other types in their project. You have access to tools that let you interact with t ...",
      "effective": "You are mux, an AI assistant. You help the user by reading, writing, and editing data including documents, code, and other types in their project. You have access to tools that let you interact with t ...",
      "overridden": false,
      "editable": false
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 37,
  "totalPages": 37
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/prompt-catalog?pageSize=1" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/prompts/{id}`

**Read a prompt profile.** Returns one prompt profile. The `ETag` header carries its revision for `If-Match`.

Operation id: `getPromptProfile`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The prompt profile id; a name is accepted too. |

Response `200` (PromptProfileDto, `application/json`): Success.

```json
{
  "name": "concise",
  "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
  "revision": "98bcbf711a6ca5174648587918eb3b7d83856a260376a36cd26385999a7ac781",
  "isActive": false,
  "systemPrompt": "Be concise and cite files.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/prompts/prm_mx975w2c_zzvyuRakwWMGqkRkGR4" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/prompts/{id}`

**Replace a prompt profile.** Replaces one prompt profile, keeping its id. With `If-Match`, a stale revision is refused with 412. A blank `systemPrompt` inherits the built-in default; an omitted prompt field keeps its stored value. Use `POST /prompts/{id}/activate` to switch the active profile.

Operation id: `replacePromptProfile`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The prompt profile id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (PromptProfileDto, required): The prompt profile.

```json
{
  "name": "concise",
  "systemPrompt": "Be concise. Cite files with line numbers."
}
```

Response `200` (PromptProfileDto, `application/json`): Success.

```json
{
  "name": "concise",
  "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
  "revision": "80c3996d47e5ae7cab03d5de73ec97db792b8f19e2fb3baaa480d6ed2bdf1da7",
  "isActive": false,
  "systemPrompt": "Be concise. Cite files with line numbers.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/prompts/prm_mx975w2c_zzvyuRakwWMGqkRkGR4" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "concise", "systemPrompt": "Be concise. Cite files with line numbers."}'
```

### `DELETE /v3.0/api/prompts/{id}`

**Delete a prompt profile.** Deletes one prompt profile and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deletePromptProfile`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The prompt profile id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (PromptProfileDto, `application/json`): Success.

```json
{
  "name": "concise",
  "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
  "revision": "eef8b06fb7862be9b70d31954de1473f4086f1cf6743b70285558e688d8d9e42",
  "isActive": true,
  "systemPrompt": "Be concise. Cite files with line numbers.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/prompts/prm_mx975w2c_zzvyuRakwWMGqkRkGR4" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/prompts/{id}/activate`

**Activate a prompt profile.** Makes one prompt profile active and deactivates the others.

Operation id: `activatePromptProfile`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The prompt profile id; a name is accepted too. |

Response `200` (PromptProfileDto, `application/json`): Success.

```json
{
  "name": "concise",
  "id": "prm_mx975w2c_zzvyuRakwWMGqkRkGR4",
  "revision": "eef8b06fb7862be9b70d31954de1473f4086f1cf6743b70285558e688d8d9e42",
  "isActive": true,
  "systemPrompt": "Be concise. Cite files with line numbers.",
  "toolsDisabledPrompt": "",
  "compactionPrompt": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/prompts/prm_mx975w2c_zzvyuRakwWMGqkRkGR4/activate" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/prompt-catalog/{key}`

**Read an operational prompt.** Returns one catalog entry.

Operation id: `getPromptCatalogEntry`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `key` | path | string | The catalog key, for example `compaction.user`. |

Response `200` (PromptCatalogEntryDto, `application/json`): Success.

```json
{
  "key": "result.unknown_tool",
  "kind": "tool-result",
  "scope": "Global",
  "displayName": "Tool result: unknown tool",
  "description": "The message returned to the model when it calls a tool that is not registered.",
  "placeholders": [
    "{ToolName}"
  ],
  "default": "Tool '{ToolName}' is not registered and no external executor is configured.",
  "effective": "Tool '{ToolName}' is not registered and no external executor is configured.",
  "overridden": false,
  "editable": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/prompt-catalog/result.unknown_tool" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/prompt-catalog/{key}`

**Override an operational prompt.** Stores an override for a global-scoped prompt. Refuses a blank `content` (send `DELETE` to restore the default), a profile-scoped key, and an override that drops a required placeholder. Returns the updated entry.

Operation id: `setPromptOverride`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `key` | path | string | The catalog key. |

Request (PromptOverrideDto, required): The override text.

```json
{
  "content": "There is no tool named {ToolName}. Check the tool list."
}
```

Response `200` (PromptCatalogEntryDto, `application/json`): Success.

```json
{
  "key": "result.unknown_tool",
  "kind": "tool-result",
  "scope": "Global",
  "displayName": "Tool result: unknown tool",
  "description": "The message returned to the model when it calls a tool that is not registered.",
  "placeholders": [
    "{ToolName}"
  ],
  "default": "Tool '{ToolName}' is not registered and no external executor is configured.",
  "effective": "There is no tool named {ToolName}. Check the tool list.",
  "overridden": true,
  "editable": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/prompt-catalog/result.unknown_tool" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"content": "There is no tool named {ToolName}. Check the tool list."}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "Override for 'result.unknown_tool' is missing required placeholder(s): {ToolName} (Parameter 'content')",
  "requestId": "req_5b6ea8bc68c65dd19bfb33010a85f49a",
  "errors": [
    {
      "field": "content",
      "code": "Invalid",
      "message": "Override for 'result.unknown_tool' is missing required placeholder(s): {ToolName} (Parameter 'content')"
    }
  ],
  "field": "content",
  "detailCode": "Invalid"
}
```

### `DELETE /v3.0/api/prompt-catalog/{key}`

**Restore an operational prompt's default.** Removes the override of one prompt and returns the entry with its default in effect. Succeeds when there was no override.

Operation id: `resetPromptOverride`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `key` | path | string | The catalog key. |

Response `200` (PromptCatalogEntryDto, `application/json`): Success.

```json
{
  "key": "result.unknown_tool",
  "kind": "tool-result",
  "scope": "Global",
  "displayName": "Tool result: unknown tool",
  "description": "The message returned to the model when it calls a tool that is not registered.",
  "placeholders": [
    "{ToolName}"
  ],
  "default": "Tool '{ToolName}' is not registered and no external executor is configured.",
  "effective": "Tool '{ToolName}' is not registered and no external executor is configured.",
  "overridden": false,
  "editable": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/prompt-catalog/result.unknown_tool" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Subagents

Subagent definitions in `subagents.json` (ids `sag_`). `{id}` also accepts the name. `isolation: "worktree"` runs the subagent in its own git worktree (see [Worktrees](#worktrees)).

### `GET /v3.0/api/subagents`

**List subagents.** Returns a page of subagents, each with its id and revision.

Operation id: `listSubagents`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "product-manager",
      "id": "sag_mx975w54_SeyHmXfeVuDDaQ60E1P",
      "revision": "46e7b9be259b59e486264045bfe901736b6eeaa049928066ec35eedb8a8ddf1a",
      "description": "Clarifies the problem, defines scope, and writes user stories and acceptance criteria.",
      "systemPrompt": "You are a pragmatic product manager. Turn a request into a crisp problem statement, a small set of user stories, and testable acceptance criteria, and call out scope, non-goals, assumptions, and open ...",
      "allowedTools": [
        "read_file",
        "grep"
      ],
      "maxIterations": 20
    },
    {
      "name": "architect",
      "id": "sag_mx975w54_WcJHnJpgA2evmCe15Ug",
      "revision": "0b61d322d67196b2edd87ce6828896d8421da6e6f8792e03f614fa7137425b63",
      "description": "Designs the technical approach and evaluates trade-offs before code is written.",
      "systemPrompt": "You are a software architect. Given a goal and the existing codebase, propose a concrete technical design: the components/interfaces to add or change, data flow, key trade-offs with at least one consi ...",
      "allowedTools": [
        "read_file",
        "grep"
      ],
      "maxIterations": 25
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 9,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/subagents" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/subagents`

**Create a subagent.** Adds one subagent and returns it with its new id. A duplicate name is refused with 409. A blank `endpointName` uses the parent's endpoint.

Operation id: `createSubagent`. Authentication: required.

Request (SubagentDto, required): The subagent; `id` and `revision` are ignored.

```json
{
  "name": "researcher",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep"
  ],
  "maxIterations": 10
}
```

Response `201` (SubagentDto, `application/json`): Created.

```json
{
  "name": "researcher",
  "id": "sag_mx975w55_aa91yKjqhMbqCL0X3Ey",
  "revision": "1f36864f4ebdc3d66e03eabaccbb48d70171609beefc6acc3f3410cfa938dceb",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep"
  ],
  "maxIterations": 10
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example (the request body above saved as `request.json`):

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/subagents" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

Error example (`400`):

```json
{
  "code": "ValidationFailed",
  "message": "A subagent name is required. (Parameter 'name')",
  "requestId": "req_660eec0c8a4c2e2e819323f6412ae16a",
  "field": "name"
}
```

### `GET /v3.0/api/subagents/{id}`

**Read a subagent.** Returns one subagent. The `ETag` header carries its revision for `If-Match`.

Operation id: `getSubagent`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The subagent id; a name is accepted too. |

Response `200` (SubagentDto, `application/json`): Success.

```json
{
  "name": "researcher",
  "id": "sag_mx975w55_aa91yKjqhMbqCL0X3Ey",
  "revision": "1f36864f4ebdc3d66e03eabaccbb48d70171609beefc6acc3f3410cfa938dceb",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep"
  ],
  "maxIterations": 10
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/subagents/sag_mx975w55_aa91yKjqhMbqCL0X3Ey" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/subagents/{id}`

**Replace a subagent.** Replaces one subagent, keeping its id. With `If-Match`, a stale revision is refused with 412. A blank `endpointName` uses the parent's endpoint.

Operation id: `replaceSubagent`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The subagent id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (SubagentDto, required): The subagent.

```json
{
  "name": "researcher",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep",
    "glob"
  ],
  "maxIterations": 12
}
```

Response `200` (SubagentDto, `application/json`): Success.

```json
{
  "name": "researcher",
  "id": "sag_mx975w55_aa91yKjqhMbqCL0X3Ey",
  "revision": "65d53da0b071cdc4dff718c9300e72519bf904c31c81120c401f271ccba52f11",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep",
    "glob"
  ],
  "maxIterations": 12
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example (the request body above saved as `request.json`):

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/subagents/sag_mx975w55_aa91yKjqhMbqCL0X3Ey" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

Error example (`412`):

```json
{
  "code": "PreconditionFailed",
  "message": "The record 'sag_mx975w55_aa91yKjqhMbqCL0X3Ey' changed since revision 'stale'; reload it and try again.",
  "requestId": "req_dc5da247e3d14f7ae2019d73ed6095c7"
}
```

### `DELETE /v3.0/api/subagents/{id}`

**Delete a subagent.** Deletes one subagent and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteSubagent`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The subagent id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (SubagentDto, `application/json`): Success.

```json
{
  "name": "researcher",
  "id": "sag_mx975w55_aa91yKjqhMbqCL0X3Ey",
  "revision": "65d53da0b071cdc4dff718c9300e72519bf904c31c81120c401f271ccba52f11",
  "description": "Reads code and answers questions.",
  "systemPrompt": "You are a read-only research agent.",
  "allowedTools": [
    "read_file",
    "grep",
    "glob"
  ],
  "maxIterations": 12
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/subagents/sag_mx975w55_aa91yKjqhMbqCL0X3Ey" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Hooks and custom commands

Plugin hooks (ids `hok_`) and custom commands (ids `cmd_`) share `hooks.json`. `{id}` also accepts the name. Writes honor `If-Match`.

### `GET /v3.0/api/hooks`

**List hooks.** Returns a page of hooks, each with its id and revision.

Operation id: `listHooks`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, event. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "log-start",
      "id": "hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5",
      "revision": "fd8a4b1e1383cf08807dcb2eeb575a189e0d73c7a0e7bfa588df44174bdc4985",
      "event": "session-start",
      "matcher": "",
      "command": "echo",
      "args": [
        "started"
      ],
      "blocking": false,
      "timeoutMs": 15000
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/hooks" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/hooks`

**Create a hook.** Adds one hook and returns it with its new id. A duplicate name is refused with 409. `event` is one of the hook event wire names, for example `session-start` or `pre-tool-use`; an unknown event is refused with 400.

Operation id: `createHook`. Authentication: required.

Request (HookDto, required): The hook; `id` and `revision` are ignored.

```json
{
  "name": "log-start",
  "event": "session-start",
  "command": "echo",
  "args": [
    "started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

Response `201` (HookDto, `application/json`): Created.

```json
{
  "name": "log-start",
  "id": "hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5",
  "revision": "fd8a4b1e1383cf08807dcb2eeb575a189e0d73c7a0e7bfa588df44174bdc4985",
  "event": "session-start",
  "matcher": "",
  "command": "echo",
  "args": [
    "started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/hooks" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "log-start", "event": "session-start", "command": "echo", "args": ["started"], "blocking": false, "timeoutMs": 15000}'
```

### `GET /v3.0/api/commands`

**List custom commands.** Returns a page of custom commands, each with its id and revision.

Operation id: `listCustomCommands`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "build",
      "id": "cmd_mx975w7z_nIxP90KgPIzExog3PJW",
      "revision": "8480f11666d35e42152cf9646eff64f903e2b0269162f4dbd9b002fab99a5320",
      "description": "Build the solution",
      "command": "dotnet",
      "args": [
        "build"
      ],
      "timeoutMs": 30000
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/commands" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/commands`

**Create a custom command.** Adds one custom command and returns it with its new id. A duplicate name is refused with 409. Custom commands are stored in `hooks.json` beside the hooks.

Operation id: `createCustomCommand`. Authentication: required.

Request (CustomCommandDto, required): The custom command; `id` and `revision` are ignored.

```json
{
  "name": "build",
  "description": "Build the solution",
  "command": "dotnet",
  "args": [
    "build"
  ],
  "timeoutMs": 30000
}
```

Response `201` (CustomCommandDto, `application/json`): Created.

```json
{
  "name": "build",
  "id": "cmd_mx975w7z_nIxP90KgPIzExog3PJW",
  "revision": "8480f11666d35e42152cf9646eff64f903e2b0269162f4dbd9b002fab99a5320",
  "description": "Build the solution",
  "command": "dotnet",
  "args": [
    "build"
  ],
  "timeoutMs": 30000
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/commands" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "build", "description": "Build the solution", "command": "dotnet", "args": ["build"], "timeoutMs": 30000}'
```

### `GET /v3.0/api/hooks/{id}`

**Read a hook.** Returns one hook. The `ETag` header carries its revision for `If-Match`.

Operation id: `getHook`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The hook id; a name is accepted too. |

Response `200` (HookDto, `application/json`): Success.

```json
{
  "name": "log-start",
  "id": "hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5",
  "revision": "fd8a4b1e1383cf08807dcb2eeb575a189e0d73c7a0e7bfa588df44174bdc4985",
  "event": "session-start",
  "matcher": "",
  "command": "echo",
  "args": [
    "started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/hooks/hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/hooks/{id}`

**Replace a hook.** Replaces one hook, keeping its id. With `If-Match`, a stale revision is refused with 412. `event` is one of the hook event wire names, for example `session-start` or `pre-tool-use`; an unknown event is refused with 400.

Operation id: `replaceHook`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The hook id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (HookDto, required): The hook.

```json
{
  "name": "log-start",
  "event": "session-start",
  "command": "echo",
  "args": [
    "session started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

Response `200` (HookDto, `application/json`): Success.

```json
{
  "name": "log-start",
  "id": "hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5",
  "revision": "39270f9f1c685a52032bcda19749800767d71c1210969c0c2b641c7e69267cb4",
  "event": "session-start",
  "matcher": "",
  "command": "echo",
  "args": [
    "session started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/hooks/hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "log-start", "event": "session-start", "command": "echo", "args": ["session started"], "blocking": false, "timeoutMs": 15000}'
```

### `DELETE /v3.0/api/hooks/{id}`

**Delete a hook.** Deletes one hook and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteHook`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The hook id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (HookDto, `application/json`): Success.

```json
{
  "name": "log-start",
  "id": "hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5",
  "revision": "39270f9f1c685a52032bcda19749800767d71c1210969c0c2b641c7e69267cb4",
  "event": "session-start",
  "matcher": "",
  "command": "echo",
  "args": [
    "session started"
  ],
  "blocking": false,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/hooks/hok_mx975w6y_QUyZE4XdjIuGPzK5Qw5" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/commands/{id}`

**Read a custom command.** Returns one custom command. The `ETag` header carries its revision for `If-Match`.

Operation id: `getCustomCommand`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The custom command id; a name is accepted too. |

Response `200` (CustomCommandDto, `application/json`): Success.

```json
{
  "name": "build",
  "id": "cmd_mx975w7z_nIxP90KgPIzExog3PJW",
  "revision": "8480f11666d35e42152cf9646eff64f903e2b0269162f4dbd9b002fab99a5320",
  "description": "Build the solution",
  "command": "dotnet",
  "args": [
    "build"
  ],
  "timeoutMs": 30000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/commands/cmd_mx975w7z_nIxP90KgPIzExog3PJW" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/commands/{id}`

**Replace a custom command.** Replaces one custom command, keeping its id. With `If-Match`, a stale revision is refused with 412. Custom commands are stored in `hooks.json` beside the hooks.

Operation id: `replaceCustomCommand`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The custom command id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (CustomCommandDto, required): The custom command.

```json
{
  "name": "build",
  "description": "Build in Release",
  "command": "dotnet",
  "args": [
    "build",
    "-c",
    "Release"
  ],
  "timeoutMs": 60000
}
```

Response `200` (CustomCommandDto, `application/json`): Success.

```json
{
  "name": "build",
  "id": "cmd_mx975w7z_nIxP90KgPIzExog3PJW",
  "revision": "0325d5399fec86181e28b51a941d873b7d1ccef2f77c63189d67a1a2a6c399cb",
  "description": "Build in Release",
  "command": "dotnet",
  "args": [
    "build",
    "-c",
    "Release"
  ],
  "timeoutMs": 60000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/commands/cmd_mx975w7z_nIxP90KgPIzExog3PJW" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "build", "description": "Build in Release", "command": "dotnet", "args": ["build", "-c", "Release"], "timeoutMs": 60000}'
```

### `DELETE /v3.0/api/commands/{id}`

**Delete a custom command.** Deletes one custom command and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteCustomCommand`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The custom command id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (CustomCommandDto, `application/json`): Success.

```json
{
  "name": "build",
  "id": "cmd_mx975w7z_nIxP90KgPIzExog3PJW",
  "revision": "0325d5399fec86181e28b51a941d873b7d1ccef2f77c63189d67a1a2a6c399cb",
  "description": "Build in Release",
  "command": "dotnet",
  "args": [
    "build",
    "-c",
    "Release"
  ],
  "timeoutMs": 60000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/commands/cmd_mx975w7z_nIxP90KgPIzExog3PJW" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Keybindings

Terminal and desktop key overrides in `keybindings.json`. `{commandId}` is a command id from `GET /v3.0/api/keybindings/commands`.

### `GET /v3.0/api/keybindings`

**List keybinding overrides.** Returns a page of keybinding overrides (command id and chord; a null chord unbinds the command).

Operation id: `listKeybindings`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "commandId": "app.quit",
      "chord": "ctrl+shift+q"
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/keybindings" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/keybindings/commands`

**List bindable commands.** Every bindable command with its title, category, shipped default chord, the chord in effect after overrides, and whether it is overridden.

Operation id: `listKeybindingCommands`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | `commandId`, `title`, or `category`. |
| `q` | query | string | Search in command id and title. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "commandId": "mux.quit",
      "title": "Exit",
      "category": "Session",
      "defaultChord": "ctrl+q",
      "effectiveChord": "ctrl+q",
      "overridden": false
    },
    {
      "commandId": "mux.save",
      "title": "Save session",
      "category": "Session",
      "defaultChord": "ctrl+s",
      "effectiveChord": "ctrl+s",
      "overridden": false
    }
  ],
  "pageNumber": 1,
  "pageSize": 2,
  "totalCount": 27,
  "totalPages": 14
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/keybindings/commands?pageSize=2" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/keybindings/{commandId}`

**Set one keybinding.** Overrides one command's chord. A null or blank `chord` unbinds the command. Other overrides are not touched.

Operation id: `setKeybinding`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `commandId` | path | string | The command id, for example `app.quit`. |

Request (KeybindingDto, required): The chord (`commandId` in the body is ignored).

```json
{
  "chord": "ctrl+shift+q"
}
```

Response `200` (KeybindingDto, `application/json`): Success.

```json
{
  "commandId": "app.quit",
  "chord": "ctrl+shift+q"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/keybindings/app.quit" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"chord": "ctrl+shift+q"}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "'ctrl+nosuchkey' is not a key chord: Chord 'ctrl+nosuchkey' key token 'nosuchkey' is not recognized.",
  "requestId": "req_6a114c9449ef8c0db0ec605e5f437cd0",
  "errors": [
    {
      "field": "chord",
      "code": "Invalid",
      "message": "'ctrl+nosuchkey' is not a key chord: Chord 'ctrl+nosuchkey' key token 'nosuchkey' is not recognized."
    }
  ],
  "field": "chord",
  "detailCode": "Invalid"
}
```

### `DELETE /v3.0/api/keybindings/{commandId}`

**Reset one keybinding.** Removes one command's override so its shipped default applies again, and returns the removed override.

Operation id: `resetKeybinding`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `commandId` | path | string | The command id. |

Response `200` (KeybindingDto, `application/json`): Success.

```json
{
  "commandId": "app.quit",
  "chord": "ctrl+shift+q"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/keybindings/app.quit" \
  -H "Authorization: Bearer $MUX_KEY"
```

## MCP servers

MCP servers mux connects to as a client, in `mcp-servers.json` (ids `mcp_`). `{id}` also accepts the name. `authSecret` is write-only (`authSecretSet`); a blank one on a write keeps the stored secret. To run mux itself as an MCP server, see [MCP_API.md](../MCP_API.md).

### `GET /v3.0/api/mcp-servers`

**List MCP servers.** Returns a page of MCP servers, each with its id and revision.

Operation id: `listMcpServers`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, transport. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "filesystem",
      "id": "mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO",
      "revision": "04c7115047f2c969eb038cfb17bb338cc590ca65bc1bf5c827e8d20cd3df1f05",
      "transport": "stdio",
      "command": "npx",
      "args": [
        "-y",
        "@modelcontextprotocol/server-filesystem",
        "/home/ada/src"
      ],
      "env": [],
      "mcpPath": "/mcp",
      "authType": "none",
      "authHeader": "X-API-Key",
      "authSecretSet": false
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/mcp-servers" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/mcp-servers`

**Create a MCP server.** Adds one MCP server and returns it with its new id. A duplicate name is refused with 409. `transport` is `stdio` (uses `command`, `args`, `env`) or `http` (uses `url`, `mcpPath`). Auth secrets are masked on read (`authSecretSet`); a blank `authSecret` keeps the stored secret.

Operation id: `createMcpServer`. Authentication: required.

Request (McpServerDto, required): The MCP server; `id` and `revision` are ignored.

```json
{
  "name": "filesystem",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src"
  ],
  "authType": "none"
}
```

Response `201` (McpServerDto, `application/json`): Created.

```json
{
  "name": "filesystem",
  "id": "mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO",
  "revision": "04c7115047f2c969eb038cfb17bb338cc590ca65bc1bf5c827e8d20cd3df1f05",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src"
  ],
  "env": [],
  "mcpPath": "/mcp",
  "authType": "none",
  "authHeader": "X-API-Key",
  "authSecretSet": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/mcp-servers" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "filesystem", "transport": "stdio", "command": "npx", "args": ["-y", "@modelcontextprotocol/server-filesystem", "/home/ada/src"], "authType": "none"}'
```

### `POST /v3.0/api/mcp-servers/validate`

**Validate an unsaved MCP server.** Connects to an unsaved definition (`server`; a blank `authSecret` reuses the secret saved under the same name), runs the MCP handshake, and lists its tools. Always returns 200 with `connected`; on failure `error` is a one-line cause (for example `connection refused`, `host not found`, `HTTP 401 Unauthorized`, or `command 'x' was not found on PATH`) and `details` holds the diagnosis: the request URL, HTTP status, content type, `WWW-Authenticate`, the start of the response body, the MCP client's error, or a stdio server's resolved command and stderr. Auth secrets are never returned.

Operation id: `validateMcpServer`. Authentication: required.

Request (McpValidateRequestDto, required): The unsaved server definition and an optional timeout.

```json
{
  "server": {
    "name": "probe",
    "transport": "http",
    "url": "http://127.0.0.1:9/mcp"
  },
  "timeoutSeconds": 5
}
```

Response `200` (McpValidateResponseDto, `application/json`): Success.

```json
{
  "name": "probe",
  "connected": false,
  "method": "http",
  "toolCount": 0,
  "tools": [],
  "error": "Failed to connect to HTTP MCP server 'probe' at http://127.0.0.1:9/mcp: connection refused by 127.0.0.1:9 (nothing is listening on that port)",
  "details": "Request: POST http://127.0.0.1:9/mcp/mcp (JSON-RPC initialize)\nResult: connection refused by 127.0.0.1:9 (nothing is listening on that port) after 2 ms\nError: Connection refused (127.0.0.1:9) -> Conne ...",
  "elapsedMs": 11
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/mcp-servers/validate" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"server": {"name": "probe", "transport": "http", "url": "http://127.0.0.1:9/mcp"}, "timeoutSeconds": 5}'
```

### `GET /v3.0/api/mcp-servers/{id}`

**Read a MCP server.** Returns one MCP server. The `ETag` header carries its revision for `If-Match`.

Operation id: `getMcpServer`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The MCP server id; a name is accepted too. |

Response `200` (McpServerDto, `application/json`): Success.

```json
{
  "name": "filesystem",
  "id": "mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO",
  "revision": "04c7115047f2c969eb038cfb17bb338cc590ca65bc1bf5c827e8d20cd3df1f05",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src"
  ],
  "env": [],
  "mcpPath": "/mcp",
  "authType": "none",
  "authHeader": "X-API-Key",
  "authSecretSet": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/mcp-servers/mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/mcp-servers/{id}`

**Replace a MCP server.** Replaces one MCP server, keeping its id. With `If-Match`, a stale revision is refused with 412. `transport` is `stdio` (uses `command`, `args`, `env`) or `http` (uses `url`, `mcpPath`). Auth secrets are masked on read (`authSecretSet`); a blank `authSecret` keeps the stored secret.

Operation id: `replaceMcpServer`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The MCP server id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (McpServerDto, required): The MCP server.

```json
{
  "name": "filesystem",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src/app"
  ],
  "authType": "none"
}
```

Response `200` (McpServerDto, `application/json`): Success.

```json
{
  "name": "filesystem",
  "id": "mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO",
  "revision": "841f1a8e1c0bee6eaaf4f2ee850b048d3d08a0dde9a1cb8493337672a0ff6919",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src/app"
  ],
  "env": [],
  "mcpPath": "/mcp",
  "authType": "none",
  "authHeader": "X-API-Key",
  "authSecretSet": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example (the request body above saved as `request.json`):

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/mcp-servers/mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

### `DELETE /v3.0/api/mcp-servers/{id}`

**Delete a MCP server.** Deletes one MCP server and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteMcpServer`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The MCP server id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (McpServerDto, `application/json`): Success.

```json
{
  "name": "filesystem",
  "id": "mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO",
  "revision": "841f1a8e1c0bee6eaaf4f2ee850b048d3d08a0dde9a1cb8493337672a0ff6919",
  "transport": "stdio",
  "command": "npx",
  "args": [
    "-y",
    "@modelcontextprotocol/server-filesystem",
    "/home/ada/src/app"
  ],
  "env": [],
  "mcpPath": "/mcp",
  "authType": "none",
  "authHeader": "X-API-Key",
  "authSecretSet": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/mcp-servers/mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/mcp-servers/{id}/validate`

**Validate a saved MCP server.** Connects to a saved MCP server, runs the MCP handshake, and lists its tools. Answers like the unsaved form: 200 with `connected`, and on failure a one-line `error` with diagnostic `details`.

Operation id: `validateSavedMcpServer`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The MCP server id; a name is accepted too. |

Request (McpValidateRequestDto, required): Optional `timeoutSeconds` (1 to 120, default 30).

```json
{
  "timeoutSeconds": 5
}
```

Response `200` (McpValidateResponseDto, `application/json`): Success.

```json
{
  "name": "filesystem",
  "connected": false,
  "method": "stdio",
  "toolCount": 0,
  "tools": [],
  "error": "Failed to start MCP server 'filesystem' (npx): the process started but the MCP handshake failed: initialize failed: The connection closed before the response arrived.",
  "details": "Command: npx -y @modelcontextprotocol/server-filesystem /home/ada/src/app\nResolved: /home/ada/.nvm/versions/node/v24.21.0/bin/npx\nClient log: [16:27:32.969Z] Launched MCP server: npx -y @modelcontextp ...",
  "elapsedMs": 1935
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/mcp-servers/mcp_mx975ui9_hHHmtIKhHlsHbTzcxrO/validate" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"timeoutSeconds": 5}'
```

### `GET /v3.0/api/mcp/import/candidates`

**List MCP servers to import from other tools.** Reads the MCP configuration of Claude Desktop, Claude Code (`~/.claude.json`, `.mcp.json`), Cursor, VS Code (stable and Insiders, `mcp.json` and `settings.json`, JSONC), Codex (`config.toml`), and Gemini CLI on this machine and lists every server they define. Changes nothing, and runs only when called: mux never scans on its own. `sources` has one report per file mux knows of (`exists`, `error`, `serverCount`, `importableCount`, and the remembered `decision`, `accepted` or `declined`). Each candidate has a `status`: `new`, or skipped as `duplicate` (same name, same command and arguments, or same URL as a server mux has, or an earlier source in the scan), `unsupported` (for example the legacy SSE transport), `disabled`, or `invalid`, with a stable `reasonCode` (`duplicate-name`, `duplicate-definition`, `duplicate-in-scan`, `sse-unsupported`, `unknown-transport`, `disabled`, `incomplete`, `bad-url`). Literal secrets are never returned: `secrets` names each one and `server` carries the environment reference mux would store instead (auth secrets are masked as in `GET /v3.0/api/mcp-servers`). Project files are listed only when `projectDirectory` is given.

Operation id: `listMcpImportCandidates`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `projectDirectory` | query | string | Optional. An absolute, existing directory whose checked-in files (`.mcp.json`, `.cursor/mcp.json`, `.vscode/mcp.json`, `.gemini/settings.json`) to include. |

Response `200` (McpImportCandidatesResponseDto, `application/json`): Success.

```json
{
  "projectDirectory": null,
  "sources": [
    {
      "source": "cursor",
      "sourceName": "Cursor",
      "scope": "user",
      "sourceKey": "cursor:user",
      "path": "/home/ada/.cursor/mcp.json",
      "exists": true,
      "error": null,
      "serverCount": 2,
      "importableCount": 1,
      "decision": null,
      "decidedUtc": null
    }
  ],
  "candidates": [
    {
      "id": "cursor:user:github",
      "source": "cursor",
      "sourceName": "Cursor",
      "scope": "user",
      "sourceKey": "cursor:user",
      "path": "/home/ada/.cursor/mcp.json",
      "name": "github",
      "status": "new",
      "reasonCode": null,
      "reason": null,
      "importable": true,
      "warnings": [],
      "secrets": [
        { "field": "env", "key": "GITHUB_TOKEN", "reference": "${GITHUB_TOKEN}" }
      ],
      "server": {
        "name": "github",
        "transport": "stdio",
        "command": "npx",
        "args": ["-y", "@modelcontextprotocol/server-github"],
        "env": ["GITHUB_TOKEN=${GITHUB_TOKEN}"],
        "authType": "none",
        "authSecretSet": false
      }
    },
    {
      "id": "cursor:user:filesystem",
      "source": "cursor",
      "sourceName": "Cursor",
      "scope": "user",
      "sourceKey": "cursor:user",
      "path": "/home/ada/.cursor/mcp.json",
      "name": "filesystem",
      "status": "duplicate",
      "reasonCode": "duplicate-name",
      "reason": "mux already has a server named 'filesystem'.",
      "importable": false,
      "warnings": [],
      "secrets": [],
      "server": { "name": "filesystem", "transport": "stdio", "command": "npx", "args": [], "env": [], "authType": "none", "authSecretSet": false }
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `ValidationFailed` | `projectDirectory` is not an absolute path or does not exist. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/mcp/import/candidates" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/mcp/import`

**Import MCP servers from other tools.** Imports the new servers of the named `sources` (source keys such as `cursor:user` or `claude-code:project`, or bare ids such as `cursor`, which mean the user scope) or only the listed `candidates` (ids from the candidates route), into `mcp-servers.json`. Servers are saved with environment references in place of literal secrets unless their id is in `includeSecrets`. Sources in `decline` are remembered as declined, and imported files as accepted, in `mcp-import.json` (unless `remember` is false), so clients never ask twice. `dryRun` saves and remembers nothing. A project file is imported only when named explicitly. Sources: `claude-code`, `claude-desktop`, `cursor`, `vscode`, `codex`, `gemini`.

Operation id: `importMcpServers`. Authentication: required.

Request (McpImportRequestDto, required): At least one of `sources`, `candidates`, or `decline`. Optional `includeSecrets` (candidate ids), `dryRun` (default false), `remember` (default true), and `projectDirectory` (absolute, existing).

```json
{
  "sources": ["cursor", "claude-code"],
  "includeSecrets": [],
  "dryRun": false
}
```

Response `200` (McpImportResponseDto, `application/json`): Success. `imported` and `skipped` are candidates as above; `declined` lists the declined source keys; `errors` lists files of the selected sources that could not be read.

```json
{
  "dryRun": false,
  "imported": [
    { "id": "cursor:user:github", "name": "github", "status": "new", "importable": true, "secrets": [{ "field": "env", "key": "GITHUB_TOKEN", "reference": "${GITHUB_TOKEN}" }] }
  ],
  "skipped": [
    { "id": "cursor:user:filesystem", "name": "filesystem", "status": "duplicate", "reasonCode": "duplicate-name", "importable": false }
  ],
  "declined": [],
  "errors": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `ValidationFailed` | Nothing named, an unknown source or scope, an unknown candidate id, or a bad `projectDirectory`. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/mcp/import" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"sources": ["cursor"]}'
```

## Skills

Skills are folders with a `SKILL.md` in the skills directory (user skills) or in a project. `{id}` is the skill's folder name. Built-in skills are listed and readable but cannot be replaced or deleted (`404`). Skill packs are opt-in bundles that install skills into the user skills directory; a skill of the user's own with the same name is never replaced.

### `GET /v3.0/api/skill-packs`

**List skill packs.** Returns a page of the bundled skill packs with how many of each pack's skills are installed.

Operation id: `listSkillPacks`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: id, title, category. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "business",
      "title": "Business",
      "description": "Executive advisory, board, strategy, and operating playbooks.",
      "category": "business",
      "source": "https://github.com/alirezarezvani/claude-skills@19392f7",
      "license": "MIT",
      "skillCount": 44,
      "installedCount": 0
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 10,
  "totalPages": 10
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/skill-packs?pageSize=1" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/skills`

**List skills.** Returns a page of the installed skills without their bodies. `category` and `enabled` filter; `q` searches the id, title, and description.

Operation id: `listSkills`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: id, title, category. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `category` | query | string | Only skills in this category. |
| `enabled` | query | boolean | `true` or `false`. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "a11y-audit",
      "name": "a11y-audit",
      "title": "a11y-audit",
      "description": "Accessibility audit skill for scanning, fixing, and verifying WCAG 2.2 Level A and AA compliance across React, Next.js, Vue, Angular, Svelte, and plain HTML codebases. Use when auditing accessibility, ...",
      "enabled": true,
      "valid": true,
      "mutating": true,
      "commands": 2,
      "errors": [],
      "category": "frontend",
      "categoryOverridden": false,
      "fileCategory": "frontend"
    },
    {
      "id": "adr-new",
      "name": "adr-new",
      "title": "Create an architecture decision record",
      "description": "Creates a new ADR from a template under docs/adr.",
      "enabled": true,
      "valid": true,
      "mutating": true,
      "commands": 1,
      "errors": [],
      "category": "docs",
      "categoryOverridden": false,
      "fileCategory": "docs"
    }
  ],
  "pageNumber": 1,
  "pageSize": 2,
  "totalCount": 212,
  "totalPages": 106
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/skills?pageSize=2" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/skills`

**Create a skill.** Scaffolds a new skill folder named `name` and, when `body` is given, writes it as the SKILL.md. Returns the created skill.

Operation id: `createSkill`. Authentication: required.

Request (SkillWriteRequest, required): The skill id and optional SKILL.md text.

```json
{
  "name": "changelog-digest",
  "body": "---\nname: changelog-digest\ndescription: Summarize the latest CHANGELOG.md section.\ncategory: docs\n---\n\nRead CHANGELOG.md and summarize the topmost section in five bullets."
}
```

Response `201` (SkillDto, `application/json`): Created.

```json
{
  "id": "changelog-digest",
  "name": "changelog-digest",
  "title": "changelog-digest",
  "description": "Summarize the latest CHANGELOG.md section.",
  "enabled": true,
  "valid": true,
  "mutating": true,
  "commands": 0,
  "errors": [],
  "category": "docs",
  "categoryOverridden": false,
  "fileCategory": "docs",
  "body": "\nRead CHANGELOG.md and summarize the topmost section in five bullets."
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example (the request body above saved as `request.json`):

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/skills" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

Error example (`409`):

```json
{
  "code": "Conflict",
  "message": "A skill named 'changelog-digest' already exists.",
  "requestId": "req_d49729f8b223c7440e75a532891ee164",
  "field": "name",
  "detailCode": "Duplicate"
}
```

### `POST /v3.0/api/skills/expand`

**Expand a skill invocation.** Expands typed slash text (`/<skill> args`) into the user message that runs the skill: the skill body with `$ARGUMENTS` and `$1`..`$9` substituted in prose, plus a `run_skill` hint when the skill has commands. Project skills for `workingDirectory` (default: the server's current directory) shadow user skills. Returns `Matched=false` when no usable, user-invocable skill has that name.

Operation id: `expandSkill`. Authentication: required.

Request (SkillExpandRequestDto, required): The typed slash text and an optional working directory.

```json
{
  "input": "/changelog-digest v3.0.0",
  "workingDirectory": "/home/ada/src/app"
}
```

Response `200` (SkillExpandResponseDto, `application/json`): Success.

```json
{
  "matched": true,
  "skill": "changelog-digest",
  "arguments": "v3.0.0",
  "prompt": "Run the \"changelog-digest\" skill with these arguments: v3.0.0. Its instructions follow.\n\nRead CHANGELOG.md and summarize the topmost section in three bullets.\n\nArguments: v3.0.0",
  "isPlaybook": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/skills/expand" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"input": "/changelog-digest v3.0.0", "workingDirectory": "/home/ada/src/app"}'
```

### `GET /v3.0/api/skill-categories`

**List skill categories.** Returns a page of the categories in use and the canonical categories (`known`), each with how many skills it holds. Canonical categories come first, in the order clients should offer them.

Operation id: `listSkillCategories`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: category, count. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "category": "git",
      "count": 15,
      "known": true
    },
    {
      "category": "review",
      "count": 7,
      "known": true
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 27,
  "totalPages": 2
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/skill-categories" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/skill-packs/{id}`

**Read a skill pack.** Returns one pack with its skills and whether each is installed.

Operation id: `getSkillPack`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The pack id. |

Response `200` (SkillPackDto, `application/json`): Success.

```json
{
  "id": "business",
  "title": "Business",
  "description": "Executive advisory, board, strategy, and operating playbooks.",
  "category": "business",
  "source": "https://github.com/alirezarezvani/claude-skills@19392f7",
  "license": "MIT",
  "skillCount": 44,
  "installedCount": 0,
  "skills": [
    {
      "id": "board-deck-builder",
      "description": "Assembles board and investor update decks from the perspectives of every C-suite role. Use when preparing board meetings, investor updates, quarterly business reviews, or fundraising narratives. Cover ...",
      "category": "business",
      "installed": false,
      "fileCount": 3
    },
    {
      "id": "board-meeting",
      "description": "Multi-agent board meeting protocol for strategic decisions. Runs a structured 6-phase deliberation: context loading, independent C-suite contributions (isolated, no cross-pollination), critic analysis ...",
      "category": "business",
      "installed": false,
      "fileCount": 4
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/skill-packs/business" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/skill-packs/{id}/install`

**Install a skill pack.** Installs the pack's skills (or the one named by `skill`) into the skills directory. Skills already installed are skipped unless `force` is true. The body is optional.

Operation id: `installSkillPack`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The pack id. |

Request (SkillPackRequestDto, required): Optional: one skill and the force flag.

```json
{
  "force": false
}
```

Response `200` (SkillPackResultDto, `application/json`): Success.

```json
{
  "pack": "business",
  "installed": [
    "board-deck-builder",
    "board-meeting"
  ],
  "removed": [],
  "skipped": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/skill-packs/business/install" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"force": false}'
```

### `POST /v3.0/api/skill-packs/{id}/uninstall`

**Uninstall a skill pack.** Removes the pack's installed skills (or the one named by `skill`). Skills edited since they were installed stay unless `force` is true. The body is optional.

Operation id: `uninstallSkillPack`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The pack id. |

Request (SkillPackRequestDto, required): Optional: one skill and the force flag.

```json
{
  "force": false
}
```

Response `200` (SkillPackResultDto, `application/json`): Success.

```json
{
  "pack": "business",
  "installed": [],
  "removed": [
    "board-deck-builder",
    "board-meeting"
  ],
  "skipped": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/skill-packs/business/uninstall" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"force": false}'
```

### `GET /v3.0/api/skills/{id}`

**Read a skill.** Returns one skill with its SKILL.md body.

Operation id: `getSkill`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The skill id (its folder name). |

Response `200` (SkillDto, `application/json`): Success.

```json
{
  "id": "release-notes",
  "name": "release-notes",
  "title": "Assemble release notes from the changelog",
  "description": "Prints the topmost section of CHANGELOG.md as release notes.",
  "enabled": true,
  "valid": true,
  "mutating": false,
  "commands": 1,
  "errors": [],
  "category": "workflow",
  "categoryOverridden": false,
  "fileCategory": "workflow",
  "body": "\n## Assemble release notes from the changelog\n\nThe user wants the most recent CHANGELOG.md section extracted as release notes.\n\nWhen CHANGELOG.md has no section for the release yet, build one from the ..."
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/skills/release-notes" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/skills/{id}`

**Replace a skill's SKILL.md.** Overwrites the skill's SKILL.md with `body` and returns the skill.

Operation id: `replaceSkill`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The skill id (its folder name). |

Request (SkillWriteRequest, required): The SKILL.md text (`name` is ignored).

```json
{
  "body": "---\nname: changelog-digest\ndescription: Summarize the latest CHANGELOG.md section.\ncategory: docs\n---\n\nRead CHANGELOG.md and summarize the topmost section in three bullets."
}
```

Response `200` (SkillDto, `application/json`): Success.

```json
{
  "id": "changelog-digest",
  "name": "changelog-digest",
  "title": "changelog-digest",
  "description": "Summarize the latest CHANGELOG.md section.",
  "enabled": true,
  "valid": true,
  "mutating": true,
  "commands": 0,
  "errors": [],
  "category": "docs",
  "categoryOverridden": false,
  "fileCategory": "docs",
  "body": "\nRead CHANGELOG.md and summarize the topmost section in three bullets."
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example (the request body above saved as `request.json`):

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/skills/changelog-digest" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

### `DELETE /v3.0/api/skills/{id}`

**Delete a skill.** Deletes the skill's folder and returns the skill as it was.

Operation id: `deleteSkill`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The skill id (its folder name). |

Response `200` (SkillDto, `application/json`): Success.

```json
{
  "id": "changelog-digest",
  "name": "changelog-digest",
  "title": "changelog-digest",
  "description": "Summarize the latest CHANGELOG.md section.",
  "enabled": true,
  "valid": true,
  "mutating": true,
  "commands": 0,
  "errors": [],
  "category": "writing",
  "categoryOverridden": true,
  "fileCategory": "docs",
  "body": "\nRead CHANGELOG.md and summarize the topmost section in three bullets."
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/skills/changelog-digest" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/skills/{id}/enabled`

**Enable or disable a skill.** Sets whether the skill is offered to the model and returns the skill.

Operation id: `setSkillEnabled`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The skill id (its folder name). |

Request (SkillEnabledRequest, required): The desired state.

```json
{
  "enabled": true
}
```

Response `200` (SkillDto, `application/json`): Success.

```json
{
  "id": "changelog-digest",
  "name": "changelog-digest",
  "title": "changelog-digest",
  "description": "Summarize the latest CHANGELOG.md section.",
  "enabled": true,
  "valid": true,
  "mutating": true,
  "commands": 0,
  "errors": [],
  "category": "writing",
  "categoryOverridden": true,
  "fileCategory": "docs"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/skills/changelog-digest/enabled" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"enabled": true}'
```

### `PUT /v3.0/api/skills/{id}/category`

**Set a skill's category.** Sets or (with a null or blank `category`) clears the category override; SKILL.md is never rewritten. Returns the skill.

Operation id: `setSkillCategory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The skill id (its folder name). |

Request (SkillCategoryRequestDto, required): The category, or null to clear the override.

```json
{
  "category": "writing"
}
```

Response `200` (SkillDto, `application/json`): Success.

```json
{
  "id": "changelog-digest",
  "name": "changelog-digest",
  "title": "changelog-digest",
  "description": "Summarize the latest CHANGELOG.md section.",
  "enabled": false,
  "valid": true,
  "mutating": true,
  "commands": 0,
  "errors": [],
  "category": "writing",
  "categoryOverridden": true,
  "fileCategory": "docs"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/skills/changelog-digest/category" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"category": "writing"}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "A category uses letters, digits, and single hyphens, at most 40 characters (for example code-review).",
  "requestId": "req_a87e24620697efacc33dda985eac4074",
  "errors": [
    {
      "field": "category",
      "code": "Invalid",
      "message": "A category uses letters, digits, and single hyphens, at most 40 characters (for example code-review)."
    }
  ],
  "field": "category",
  "detailCode": "Invalid"
}
```

## Project trust

Project trust (the `/trust` command) decides whether a project's checked-in skills that run commands are allowed. `level` is `all`, `playbooks`, `ignore`, or `unknown`. Allowed through Mux Cloud.

### `GET /v3.0/api/trust`

**Read project trust.** The trust decision for the project containing `workingDirectory` (the `/trust` command), which gates the project's checked-in skills that run commands.

Operation id: `getTrust`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | A directory inside the project. Defaults to the server's current directory. |

Response `200` (ProjectTrustDto, `application/json`): Success.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "projectRoot": "/home/ada/src/app",
  "level": "unknown"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/trust?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/trust`

**Set project trust.** Records `all`, `playbooks`, or `ignore` for the project containing `workingDirectory`; `reset` removes the decision.

Operation id: `setTrust`. Authentication: required.

Request (ProjectTrustRequest, required): The directory and level.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "level": "playbooks"
}
```

Response `200` (ProjectTrustDto, `application/json`): Success.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "projectRoot": "/home/ada/src/app",
  "level": "playbooks"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/trust" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"workingDirectory": "/home/ada/src/app", "level": "playbooks"}'
```

## Settings

`settings.json` through three routes. `GET` reads the settings with secrets masked. `PATCH` is the validated write: a partial `settings.json`-shaped object, every field checked before anything is saved, per-field errors on `400`, and a mask value never overwrites a secret. `PUT` is the lenient merge kept for older clients: the body is merged onto the current settings, unknown fields are ignored, and values are clamped. `GET /settings/fields` describes every administrable field, and `POST /restart` applies restart-required changes. Changes to `rest.apiKey` are audited as `auth.key_changed`, other changes as `settings.update`; values are never recorded.

### `GET /v3.0/api/settings`

**Read settings.** Returns the editable server settings. The REST API key is masked (`rest.apiKeySet` reports whether one is stored; `rest.apiKey` is never returned).

Operation id: `getSettings`. Authentication: required.

Response `200` (SettingsDto, `application/json`): Success.

```json
{
  "defaultApprovalPolicy": "ask",
  "toolAutoApproveSeconds": 0,
  "maxAgentIterations": 256,
  "maxConcurrency": 3,
  "toolTimeoutMs": 30000,
  "processTimeoutMs": 120000,
  "autoCompactEnabled": true,
  "compactionStrategy": "summary",
  "compactionPreserveTurns": 3,
  "contextWarningThresholdPercent": 80,
  "skillsEnabled": true,
  "taskPlanningEnabled": true,
  "taskParallelismEnabled": false,
  "setupCompleted": false,
  "ignoreCertErrors": false,
  "showBoundaryLines": false,
  "defaultEnqueueBehavior": "ask",
  "largeFileMode": "map",
  "inlineThresholdBytes": 65536,
  "inlineContextWindowFraction": 0.25,
  "summaryChunkLines": 400,
  "summaryCacheEnabled": true,
  "summaryCacheRetentionDays": 7,
  "rest": {
    "hostname": "127.0.0.1",
    "port": 8710,
    "ssl": false,
    "corsAllowOrigin": "",
    "apiKeySet": false
  },
  "contextWindowSafetyMarginPercent": 15,
  "tokenEstimationRatio": 3.5,
  "skillRefreshIntervalSeconds": 30,
  "telemetryEnabled": true,
  "cloud": {
    "enabled": false,
    "serverUrl": "https://app.usemux.ai",
    "machineSecretSet": false,
    "allowRemoteToolApproval": true,
    "heartbeatSeconds": 20,
    "reconnectMaxDelaySeconds": 60,
    "allowInvalidCertificates": false
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/settings" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/settings`

**Update settings.** Updates the server settings. Values are clamped/normalized on write. The REST API key changes only when a non-blank `rest.apiKey` is supplied.

Operation id: `putSettings`. Authentication: required.

Request (SettingsDto, required): The desired settings.

```json
{
  "maxTokenBudget": 120000
}
```

Response `200` (SettingsDto, `application/json`): Success.

```json
{
  "defaultApprovalPolicy": "ask",
  "toolAutoApproveSeconds": 0,
  "maxAgentIterations": 256,
  "maxConcurrency": 3,
  "toolTimeoutMs": 30000,
  "processTimeoutMs": 120000,
  "autoCompactEnabled": true,
  "compactionStrategy": "summary",
  "compactionPreserveTurns": 3,
  "contextWarningThresholdPercent": 80,
  "skillsEnabled": true,
  "taskPlanningEnabled": true,
  "taskParallelismEnabled": false,
  "setupCompleted": false,
  "ignoreCertErrors": false,
  "showBoundaryLines": false,
  "defaultEnqueueBehavior": "ask",
  "largeFileMode": "map",
  "inlineThresholdBytes": 65536,
  "inlineContextWindowFraction": 0.25,
  "summaryChunkLines": 400,
  "summaryCacheEnabled": true,
  "summaryCacheRetentionDays": 7,
  "rest": {
    "hostname": "127.0.0.1",
    "port": 8710,
    "ssl": false,
    "corsAllowOrigin": "",
    "apiKeySet": false
  },
  "maxTokenBudget": 120000,
  "contextWindowSafetyMarginPercent": 15,
  "tokenEstimationRatio": 3.5,
  "skillRefreshIntervalSeconds": 30,
  "telemetryEnabled": true,
  "cloud": {
    "enabled": false,
    "serverUrl": "https://app.usemux.ai",
    "machineSecretSet": false,
    "allowRemoteToolApproval": true,
    "heartbeatSeconds": 20,
    "reconnectMaxDelaySeconds": 60,
    "allowInvalidCertificates": false
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/settings" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"maxTokenBudget": 120000}'
```

### `PATCH /v3.0/api/settings`

**Change settings.** A partial `settings.json`-shaped object (for example `{ "rest": { "requestHistory": { "retentionDays": 14 } } }`). Only the named fields change. Every field is validated first; when any is invalid nothing is saved and the answer is 400 with one `errors` entry per field (`UnknownSetting`, `InvalidType`, `OutOfRange`, `InvalidValue`, `Required`, `EnvironmentOverridden`, `ReadOnly`). A secret sent as `(set)`, `(not set)`, or null is left unchanged. Each change is audited (`settings.update`, and `auth.key_changed` for `rest.apiKey`) with the paths, never the values.

Operation id: `patchSettings`. Authentication: required.

Request (object, required): The fields to change.

```json
{
  "rest": {
    "requestHistory": {
      "retentionDays": 14
    }
  }
}
```

Response `200` (SettingsUpdateResponse, `application/json`): Success.

```json
{
  "changed": [
    "rest.requestHistory.retentionDays"
  ],
  "restartRequired": [],
  "fields": [
    {
      "path": "defaultApprovalPolicy",
      "section": "general",
      "type": "enum",
      "applyMode": "live",
      "restartRequired": false,
      "pendingRestart": false,
      "secret": false,
      "value": "ask",
      "default": "ask",
      "allowedValues": [
        "ask",
        "auto_approve"
      ],
      "format": "any",
      "envOverridden": false,
      "description": "Default tool approval policy for new runs."
    },
    {
      "path": "toolAutoApproveSeconds",
      "section": "general",
      "type": "integer",
      "applyMode": "live",
      "restartRequired": false,
      "pendingRestart": false,
      "secret": false,
      "value": 0,
      "default": 0,
      "minimum": 0,
      "maximum": 3600,
      "format": "any",
      "envOverridden": false,
      "description": "Countdown a client may show before approving a prompting tool; 0 turns it off."
    }
  ],
  "restartAvailable": true,
  "pendingRestart": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | One or more fields are invalid; see errors. |
| 401 | `Unauthorized` | Authentication required. |
| 409 | `Conflict` | SettingsNotWritable: settings.json could not be written. |

Example:

```bash
curl -X PATCH "http://127.0.0.1:8710/v3.0/api/settings" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"rest": {"requestHistory": {"retentionDays": 14}}}'
```

Error example (`400`):

```json
{
  "code": "ValidationFailed",
  "message": "2 settings are invalid.",
  "requestId": "req_71d2deda8cfdb78bfec2b2d8bbbd2102",
  "errors": [
    {
      "field": "rest.port",
      "code": "OutOfRange",
      "message": "rest.port must be between 1 and 65535."
    },
    {
      "field": "nope",
      "code": "UnknownSetting",
      "message": "nope is not an administrable setting."
    }
  ]
}
```

### `GET /v3.0/api/settings/fields`

**Settings field metadata.** Every administrable setting with its current value (secrets masked as `(set)` or `(not set)`), type, range or allowed values, default, whether a change applies live or after a restart, whether an environment variable overrides it, and whether a saved change is waiting for a restart.

Operation id: `getSettingsFields`. Authentication: required.

Response `200` (SettingsFieldsResponse, `application/json`): Success.

```json
{
  "fields": [
    {
      "path": "defaultApprovalPolicy",
      "section": "general",
      "type": "enum",
      "applyMode": "live",
      "restartRequired": false,
      "pendingRestart": false,
      "secret": false,
      "value": "ask",
      "default": "ask",
      "allowedValues": [
        "ask",
        "auto_approve"
      ],
      "format": "any",
      "envOverridden": false,
      "description": "Default tool approval policy for new runs."
    },
    {
      "path": "toolAutoApproveSeconds",
      "section": "general",
      "type": "integer",
      "applyMode": "live",
      "restartRequired": false,
      "pendingRestart": false,
      "secret": false,
      "value": 0,
      "default": 0,
      "minimum": 0,
      "maximum": 3600,
      "format": "any",
      "envOverridden": false,
      "description": "Countdown a client may show before approving a prompting tool; 0 turns it off."
    }
  ],
  "restartAvailable": true,
  "pendingRestart": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/settings/fields" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/settings/approval-rules`

**Read approval rules.** The user's approval rules (`approvalRules` in settings.json) in order, plus the rules of the project containing `workingDirectory` (`.mux/settings.json`, read-only here). Rules match tool calls by tool name and an optional subject glob and allow, ask, or deny them; the last match wins and a hard deny always wins. Project allow rules apply only when the project is trusted (`applied` is false otherwise). The same rules the terminal `/permissions` view and the desktop editor show; see [CONFIG.md](CONFIG.md#approval-rules) for the subject each tool is matched on.

Operation id: `getApprovalRules`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | A directory inside the project whose rules to include. Defaults to the server's current directory. |

Response `200` (ApprovalRulesDto, `application/json`): Success.

```json
{
  "rules": [
    { "tool": "run_process", "pattern": "dotnet test *", "action": "allow", "hard": false, "description": null, "source": "user", "applied": true },
    { "tool": "run_process", "pattern": "rm -rf *", "action": "deny", "hard": true, "description": "never", "source": "user", "applied": true }
  ],
  "projectRules": [
    { "tool": "run_process", "pattern": "make *", "action": "allow", "hard": false, "description": null, "source": "project", "applied": false }
  ],
  "projectRoot": "/home/ada/src/app",
  "projectFile": "/home/ada/src/app/.mux/settings.json",
  "projectTrusted": false,
  "warnings": [
    "1 project allow rule(s) in /home/ada/src/app/.mux/settings.json were skipped because the project is not trusted. Run /trust all to apply them."
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest` | `workingDirectory` does not exist. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/settings/approval-rules?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/settings/approval-rules`

**Replace approval rules.** Replaces the user's approval rules with `rules`, in order. Every rule is validated first (action `allow`, `ask`, or `deny`; `hard` only on deny; patterns without control characters, at most 2048 characters; at most 500 rules) and nothing is written when any is invalid. Applies to the next tool call of every surface. `source` and `applied` are ignored on write. Audited as `settings.update`. Allowed through Mux Cloud.

Operation id: `putApprovalRules`. Authentication: required.

Request (ApprovalRulesRequest, required): The new rules. An empty list removes every rule.

```json
{
  "rules": [
    { "tool": "run_process", "pattern": "dotnet test *", "action": "allow" },
    { "tool": "run_process", "pattern": "git push*", "action": "deny", "description": "push from a terminal" }
  ]
}
```

Response `200` (ApprovalRulesDto, `application/json`): the saved rules, shaped like the `GET` answer for the server's current directory.

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest` | The body is not JSON, `rules` is missing, or a rule is invalid; the message lists each problem as `rule N: ...`. |
| 401 | `Unauthorized` | Authentication required. |
| 500 | `SaveFailed` | settings.json could not be written. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/settings/approval-rules" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"rules": [{"tool": "run_process", "pattern": "dotnet test *", "action": "allow"}]}'
```

### `GET /v3.0/api/settings/routing`

**Read model routing.** The routing profiles from routing.json and the active one, the configured endpoint names a rule can route to, the spend caps (`limits` in settings.json), today's recorded spend, and warnings (rules after a catch-all, rules naming endpoints that are not configured, profiles without a catch-all). For each model call the first rule whose `when` conditions all hold picks the endpoint; with no match the run's own endpoint is used. The same file the terminal `/routing` view and the desktop editor show; see [CONFIG.md](CONFIG.md#model-routing).

Operation id: `getRoutingSettings`. Authentication: required.

Response `200` (RoutingSettingsDto, `application/json`): Success.

```json
{
  "activeProfile": "frugal",
  "profiles": [
    {
      "name": "frugal",
      "rules": [
        { "name": "cheap compaction", "when": { "callKind": "compaction" }, "endpoint": "haiku" },
        { "when": { "subagent": "explore*" }, "endpoint": "haiku" },
        { "when": { "spendTodayAboveUsd": 10 }, "endpoint": "haiku" },
        { "endpoint": "sonnet" }
      ]
    }
  ],
  "endpoints": ["sonnet", "haiku"],
  "callKinds": ["main", "compaction", "summary", "title"],
  "limits": { "maxRunUsd": 2.5, "maxDailyUsd": 20 },
  "spendTodayUsd": 1.42,
  "warnings": []
}
```

`when` fields, all optional (every set field must hold; none makes a catch-all): `mode` (`plan` or `normal`), `subagent` (a glob over the subagent name), `callKind` (`main`, `compaction`, `summary`, or `title`), `contextAbovePercent` (1 to 100), `spendTodayAboveUsd`.

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required. |
| 500 | `ConfigInvalid` | routing.json is not valid JSON. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/settings/routing" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/settings/routing`

**Replace model routing.** Replaces routing.json with `profiles` and `activeProfile` (null turns routing off). Every profile is validated first (unique names; each rule needs an `endpoint`; `mode` is `plan` or `normal`; `callKind` is `main`, `compaction`, `summary`, or `title`; `subagent` is a valid glob; `activeProfile` names a profile) and nothing is written when any is invalid. A rule naming an endpoint that is not configured is allowed (a warning) and falls back to the run's own endpoint. Applies to the next run of every surface. The spend caps are settings (`limits.maxRunUsd`, `limits.maxDailyUsd`) and change through `PATCH /v3.0/api/settings`. Audited as `settings.update`. Allowed through Mux Cloud.

Operation id: `putRoutingSettings`. Authentication: required.

Request (RoutingSettingsRequest, required): The new routing configuration. An empty `profiles` list removes every profile.

```json
{
  "activeProfile": "frugal",
  "profiles": [
    { "name": "frugal", "rules": [{ "when": { "callKind": "compaction" }, "endpoint": "haiku" }, { "endpoint": "sonnet" }] }
  ]
}
```

Response `200` (RoutingSettingsDto, `application/json`): the saved configuration, shaped like the `GET` answer.

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest` | The body is not JSON, `profiles` is missing, or a profile or rule is invalid; the message lists each problem. |
| 401 | `Unauthorized` | Authentication required. |
| 500 | `SaveFailed` | routing.json could not be written. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/settings/routing" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"activeProfile": "frugal", "profiles": [{"name": "frugal", "rules": [{"when": {"callKind": "compaction"}, "endpoint": "haiku"}, {"endpoint": "sonnet"}]}]}'
```

### `POST /v3.0/api/restart`

**Restart the server.** Asks the host to restart this server so restart-required settings take effect. Answers 202 first; the restart follows a moment later. The tray agent and the desktop app restart their embedded server; `mux serve` stops its server and starts it again in the same process. A host that cannot restart answers 409 `RestartUnavailable`. Audited as `server.restart`.

Operation id: `restartServer`. Authentication: required.

Response `202` (RestartResponse, `application/json`): Success.

```json
{
  "accepted": true,
  "pendingRestart": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 202 |  | Success. |
| 401 | `Unauthorized` | Authentication required. |
| 409 | `RestartUnavailable` | RestartUnavailable: this host cannot restart the server. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/restart" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Web search

Web search settings and providers (ids `srp_`, types `tavily` and `you`). `apiKey` is write-only (`apiKeySet`).

### `GET /v3.0/api/search/settings`

**Read web search settings.** Whether web search is on, whether providers fall back, the known provider types, and the providers (read-only here; write them through `/search/providers`). API keys are never returned; `apiKeySet` reports whether one is stored.

Operation id: `getSearchSettings`. Authentication: required.

Response `200` (SearchSettingsDto, `application/json`): Success.

```json
{
  "enabled": false,
  "allowFallback": true,
  "providers": [],
  "providerTypes": [
    "tavily",
    "you"
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/search/settings" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/search/settings`

**Change web search switches.** Sets `enabled` and `allowFallback`. Providers in the body are ignored; they change only through their own routes.

Operation id: `putSearchSettings`. Authentication: required.

Request (SearchSettingsDto, required): The switches.

```json
{
  "enabled": true,
  "allowFallback": true
}
```

Response `200` (SearchSettingsDto, `application/json`): Success.

```json
{
  "enabled": true,
  "allowFallback": true,
  "providers": [],
  "providerTypes": [
    "tavily",
    "you"
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/search/settings" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"enabled": true, "allowFallback": true}'
```

### `GET /v3.0/api/search/providers`

**List search providers.** Returns a page of search providers, each with its id and revision.

Operation id: `listSearchProviders`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, providerType. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "tavily",
      "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
      "revision": "0b3e51368575edb57cc72031456c27ba3f9eafbbb1c76b07eeee300c47e7b5d4",
      "providerType": "tavily",
      "endpoint": "",
      "apiKeySet": true,
      "enabled": true,
      "isDefault": true,
      "timeoutMs": 15000
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/search/providers" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/search/providers`

**Create a search provider.** Adds one search provider and returns it with its new id. A duplicate name is refused with 409. `providerType` is `tavily` or `you`. A blank `apiKey` keeps the stored key.

Operation id: `createSearchProvider`. Authentication: required.

Request (SearchProviderDto, required): The search provider; `id` and `revision` are ignored.

```json
{
  "name": "tavily",
  "providerType": "tavily",
  "apiKey": "tvly-example",
  "enabled": true,
  "timeoutMs": 15000
}
```

Response `201` (SearchProviderDto, `application/json`): Created.

```json
{
  "name": "tavily",
  "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
  "revision": "0b3e51368575edb57cc72031456c27ba3f9eafbbb1c76b07eeee300c47e7b5d4",
  "providerType": "tavily",
  "endpoint": "",
  "apiKeySet": true,
  "enabled": true,
  "isDefault": true,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/search/providers" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "tavily", "providerType": "tavily", "apiKey": "tvly-example", "enabled": true, "timeoutMs": 15000}'
```

### `GET /v3.0/api/search/providers/{id}`

**Read a search provider.** Returns one search provider. The `ETag` header carries its revision for `If-Match`.

Operation id: `getSearchProvider`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The search provider id; a name is accepted too. |

Response `200` (SearchProviderDto, `application/json`): Success.

```json
{
  "name": "tavily",
  "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
  "revision": "0b3e51368575edb57cc72031456c27ba3f9eafbbb1c76b07eeee300c47e7b5d4",
  "providerType": "tavily",
  "endpoint": "",
  "apiKeySet": true,
  "enabled": true,
  "isDefault": true,
  "timeoutMs": 15000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/search/providers/srp_mx975whl_uf774SmiNLKKfpnaOY4" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/search/providers/{id}`

**Replace a search provider.** Replaces one search provider, keeping its id. With `If-Match`, a stale revision is refused with 412. `providerType` is `tavily` or `you`. A blank `apiKey` keeps the stored key.

Operation id: `replaceSearchProvider`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The search provider id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Request (SearchProviderDto, required): The search provider.

```json
{
  "name": "tavily",
  "providerType": "tavily",
  "apiKey": "",
  "enabled": true,
  "timeoutMs": 20000
}
```

Response `200` (SearchProviderDto, `application/json`): Success.

```json
{
  "name": "tavily",
  "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
  "revision": "713c0b3a41b7b37173e9e6d067355f8ec23082e1ec26dd84f7053b771d5d3f93",
  "providerType": "tavily",
  "endpoint": "",
  "apiKeySet": true,
  "enabled": true,
  "isDefault": true,
  "timeoutMs": 20000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/search/providers/srp_mx975whl_uf774SmiNLKKfpnaOY4" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"name": "tavily", "providerType": "tavily", "apiKey": "", "enabled": true, "timeoutMs": 20000}'
```

### `DELETE /v3.0/api/search/providers/{id}`

**Delete a search provider.** Deletes one search provider and returns it. With `If-Match`, a stale revision is refused with 412.

Operation id: `deleteSearchProvider`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The search provider id; a name is accepted too. |
| `If-Match` | header | string | The record revision last read; a stale revision answers 412. |

Response `200` (SearchProviderDto, `application/json`): Success.

```json
{
  "name": "tavily",
  "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
  "revision": "713c0b3a41b7b37173e9e6d067355f8ec23082e1ec26dd84f7053b771d5d3f93",
  "providerType": "tavily",
  "endpoint": "",
  "apiKeySet": true,
  "enabled": true,
  "isDefault": true,
  "timeoutMs": 20000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 412 | `PreconditionFailed` | The record changed since the revision sent in `If-Match`. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/search/providers/srp_mx975whl_uf774SmiNLKKfpnaOY4" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/search/providers/{id}/default`

**Make a search provider the default.** Makes one provider the default and clears the flag on the others.

Operation id: `setDefaultSearchProvider`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The search provider id; a name is accepted too. |

Response `200` (SearchProviderDto, `application/json`): Success.

```json
{
  "name": "tavily",
  "id": "srp_mx975whl_uf774SmiNLKKfpnaOY4",
  "revision": "713c0b3a41b7b37173e9e6d067355f8ec23082e1ec26dd84f7053b771d5d3f93",
  "providerType": "tavily",
  "endpoint": "",
  "apiKeySet": true,
  "enabled": true,
  "isDefault": true,
  "timeoutMs": 20000
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/search/providers/srp_mx975whl_uf774SmiNLKKfpnaOY4/default" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Mux Cloud

This machine's connection to Mux Cloud. `POST /cloud/login` takes the account password, so it is accepted only from a direct caller on this machine (a loopback source, not relayed); anyone else gets `403`, and repeated wrong passwords get `429`. The machine secret is never returned. See [Mux Cloud relay](#mux-cloud-relay) for how relayed requests reach this API.

### `GET /v3.0/api/cloud/status`

**Mux Cloud connection status.** Returns this machine's Mux Cloud tunnel status: `state` is one of `Disabled`, `Connecting`, `Connected`, `Reconnecting`, `SignedOut`, or `Revoked`, with the reason, server URL, machine name, account email, and whether remote tool approval is allowed.

Operation id: `getCloudStatus`. Authentication: required.

Response `200` (CloudStatus, `application/json`): Success.

```json
{
  "state": "disabled",
  "stateName": "Disabled",
  "stateKey": "not_signed_in",
  "stateLabel": "Not signed in",
  "reason": "This machine is not signed in to Mux Cloud.",
  "reasonCode": "not_signed_in",
  "serverUrl": "https://app.usemux.ai",
  "machineId": "",
  "machineName": "Joels-MacBook-Pro",
  "accountEmail": "",
  "allowRemoteToolApproval": true,
  "hostedHere": true,
  "connectionId": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/cloud/status" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/cloud/login`

**Sign this machine in to Mux Cloud.** Exchanges a Mux Cloud email and password for a machine credential (saved in settings.json under `cloud`; the password is never stored) and connects the tunnel. Anyone signed in to the account can then use this machine remotely, including approving tools unless `cloud.allowRemoteToolApproval` is false.

Operation id: `cloudLogin`. Authentication: required.

Request (CloudLoginRequestDto, required): The Mux Cloud credentials.

```json
{
  "email": "ada@example.com",
  "password": "",
  "serverUrl": "http://127.0.0.1:9"
}
```

Response `200` (CloudStatus, `application/json`): Success.

```json
{
  "state": "Connected",
  "stateName": "Connected",
  "stateKey": "connected",
  "stateLabel": "Connected",
  "reason": "",
  "reasonCode": "",
  "serverUrl": "https://app.usemux.ai",
  "machineId": "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0",
  "machineName": "studio-mac",
  "accountEmail": "you@example.com",
  "allowRemoteToolApproval": true,
  "hostedHere": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/cloud/login" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"email": "ada@example.com", "password": "", "serverUrl": "http://127.0.0.1:9"}'
```

Error example (`400`):

```json
{
  "code": "BadRequest",
  "message": "'email' and 'password' are required.",
  "requestId": "req_175138a45e1ad759547724d18a442dd2"
}
```

### `POST /v3.0/api/cloud/logout`

**Sign this machine out of Mux Cloud.** Deletes the machine credential, turns the connection off, and closes the tunnel.

Operation id: `cloudLogout`. Authentication: required.

Response `200` (CloudStatus, `application/json`): Success.

```json
{
  "state": "disabled",
  "stateName": "Disabled",
  "stateKey": "not_signed_in",
  "stateLabel": "Not signed in",
  "reason": "This machine is not signed in to Mux Cloud.",
  "reasonCode": "not_signed_in",
  "serverUrl": "https://app.usemux.ai",
  "machineId": "",
  "machineName": "Joels-MacBook-Pro",
  "accountEmail": "",
  "allowRemoteToolApproval": true,
  "hostedHere": true,
  "connectionId": ""
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/cloud/logout" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Palettes

Color palettes every surface renders with. Built-in palettes are read-only (`409 ProtectedRecord` on replace or delete). A custom palette's `colors` maps role names to hex values; roles left out inherit from `base`. Deleting the active palette makes the default active.

### `GET /v3.0/api/palettes`

**List color palettes.** Returns a page of built-in and custom palettes, fully resolved with all fourteen color roles. The active choice is at `GET /palettes/active`.

Operation id: `listPalettes`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: id, name. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "mux",
      "name": "Mux",
      "dark": true,
      "builtIn": true,
      "colors": {
        "background": "#080d1a",
        "surface": "#111827",
        "surfaceAlt": "#1e293b",
        "border": "#334155",
        "text": "#f1f5f9",
        "muted": "#94a3b8",
        "accent": "#4ade80",
        "accentText": "#052e16",
        "cursor": "#4ade80",
        "selection": "#14532d",
        "success": "#22c55e",
        "warning": "#fbbf24",
        "error": "#f87171",
        "info": "#60a5fa"
      }
    },
    {
      "id": "mux-light",
      "name": "Mux Light",
      "dark": false,
      "builtIn": true,
      "colors": {
        "background": "#f8fafc",
        "surface": "#ffffff",
        "surfaceAlt": "#f1f5f9",
        "border": "#cbd5e1",
        "text": "#1e293b",
        "muted": "#5b6b80",
        "accent": "#15803d",
        "accentText": "#ffffff",
        "cursor": "#15803d",
        "selection": "#bbf7d0",
        "success": "#15803d",
        "warning": "#b45309",
        "error": "#c81e1e",
        "info": "#1d4ed8"
      }
    }
  ],
  "pageNumber": 1,
  "pageSize": 2,
  "totalCount": 14,
  "totalPages": 7
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/palettes?pageSize=2" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/palettes`

**Create a custom palette.** Adds a custom palette. The id must be kebab-case and not a built-in id (409 `ProtectedRecord`); an id in use is refused with 409 `Conflict`. Colors must be hex; colors left out are inherited from `base` (default `mux` for a dark palette, `mux-light` for a light one). Activating is a separate call.

Operation id: `createPalette`. Authentication: required.

Request (PaletteDto, required): The palette.

```json
{
  "id": "team",
  "name": "Team",
  "dark": true,
  "base": "midnight",
  "colors": {
    "accent": "#4FC3F7"
  }
}
```

Response `201` (PaletteDto, `application/json`): Created.

```json
{
  "id": "team",
  "name": "Team",
  "dark": true,
  "builtIn": false,
  "base": "midnight",
  "colors": {
    "background": "#0b1020",
    "surface": "#121a2e",
    "surfaceAlt": "#1b2540",
    "border": "#2c3a5e",
    "text": "#e6ecff",
    "muted": "#8f9bc2",
    "accent": "#4fc3f7",
    "accentText": "#0b1020",
    "cursor": "#7aa2ff",
    "selection": "#26345c",
    "success": "#5fd7a7",
    "warning": "#f2c46d",
    "error": "#ff7a90",
    "info": "#6fd3ff"
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/palettes" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"id": "team", "name": "Team", "dark": true, "base": "midnight", "colors": {"accent": "#4FC3F7"}}'
```

### `GET /v3.0/api/palettes/active`

**Read the active palette choice.** Returns the active palette id (`active`, null until one is chosen; `system` follows the OS), the default id, and whether the TUI caret blinks.

Operation id: `getActivePalette`. Authentication: required.

Response `200` (PaletteActiveDto, `application/json`): Success.

```json
{
  "active": "team",
  "defaultId": "mux",
  "cursorBlink": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/palettes/active" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/palettes/active`

**Choose the active palette.** Sets the palette every surface renders with (`colorPalette` in settings.json). `id` is a built-in or custom palette id, or `system`.

Operation id: `setActivePalette`. Authentication: required.

Request (PaletteActiveRequest, required): The palette to activate.

```json
{
  "id": "team"
}
```

Response `200` (PaletteActiveDto, `application/json`): Success.

```json
{
  "active": "team",
  "defaultId": "mux",
  "cursorBlink": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/palettes/active" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"id": "team"}'
```

### `GET /v3.0/api/palettes/{id}`

**Read a palette.** Returns one built-in or custom palette.

Operation id: `getPalette`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The palette id. |

Response `200` (PaletteDto, `application/json`): Success.

```json
{
  "id": "team",
  "name": "Team",
  "dark": true,
  "builtIn": false,
  "base": "midnight",
  "colors": {
    "background": "#0b1020",
    "surface": "#121a2e",
    "surfaceAlt": "#1b2540",
    "border": "#2c3a5e",
    "text": "#e6ecff",
    "muted": "#8f9bc2",
    "accent": "#4fc3f7",
    "accentText": "#0b1020",
    "cursor": "#7aa2ff",
    "selection": "#26345c",
    "success": "#5fd7a7",
    "warning": "#f2c46d",
    "error": "#ff7a90",
    "info": "#6fd3ff"
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/palettes/team" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/palettes/{id}`

**Replace a custom palette.** Replaces one custom palette. Built-in palettes are protected (409 `ProtectedRecord`).

Operation id: `replacePalette`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The custom palette id. |

Request (PaletteDto, required): The palette (`id` in the body is ignored).

```json
{
  "id": "team",
  "name": "Team (blue)",
  "dark": true,
  "base": "midnight",
  "colors": {
    "accent": "#2196F3"
  }
}
```

Response `200` (PaletteDto, `application/json`): Success.

```json
{
  "id": "team",
  "name": "Team (blue)",
  "dark": true,
  "builtIn": false,
  "base": "midnight",
  "colors": {
    "background": "#0b1020",
    "surface": "#121a2e",
    "surfaceAlt": "#1b2540",
    "border": "#2c3a5e",
    "text": "#e6ecff",
    "muted": "#8f9bc2",
    "accent": "#2196f3",
    "accentText": "#0b1020",
    "cursor": "#7aa2ff",
    "selection": "#26345c",
    "success": "#5fd7a7",
    "warning": "#f2c46d",
    "error": "#ff7a90",
    "info": "#6fd3ff"
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict`, `ProtectedRecord` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/palettes/team" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"id": "team", "name": "Team (blue)", "dark": true, "base": "midnight", "colors": {"accent": "#2196F3"}}'
```

### `DELETE /v3.0/api/palettes/{id}`

**Delete a custom palette.** Deletes one custom palette and returns it. When it was active, the default palette becomes active. Built-in palettes are protected (409 `ProtectedRecord`).

Operation id: `deletePalette`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The custom palette id. |

Response `200` (PaletteDto, `application/json`): Success.

```json
{
  "id": "team",
  "name": "Team (blue)",
  "dark": true,
  "builtIn": false,
  "base": "midnight",
  "colors": {
    "background": "#0b1020",
    "surface": "#121a2e",
    "surfaceAlt": "#1b2540",
    "border": "#2c3a5e",
    "text": "#e6ecff",
    "muted": "#8f9bc2",
    "accent": "#2196f3",
    "accentText": "#0b1020",
    "cursor": "#7aa2ff",
    "selection": "#26345c",
    "success": "#5fd7a7",
    "warning": "#f2c46d",
    "error": "#ff7a90",
    "info": "#6fd3ff"
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `ProtectedRecord` | The request conflicts with current state, for example a duplicate name. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/palettes/team" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`409`):

```json
{
  "code": "ProtectedRecord",
  "message": "Built-in palette 'midnight' cannot be changed or deleted; save a custom palette with its own id.",
  "requestId": "req_02b566f7c31354480e77c96e4b66e1d0"
}
```

## Usage and pricing

The usage routes read `usage.db` (SQLite, in the configuration directory), written by every mux process on the machine, so the dashboard reflects terminal and MCP runs too. With telemetry off they return empty results and `GET /usage/filters` reports `enabled: false`.

Window filters, on every usage route: `fromUtc` and `toUtc` (ISO 8601, `toUtc` exclusive) or `range` = `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all` (any other value is `400` with `field: "range"`), plus `endpoint`, `model`, `callKind`, `session`, `label` (comma-separated), and `tag` (comma-separated `key:value`). Label and tag filters select the sessions carrying them and combine with AND. Every `metrics` object carries `calls`, `errors`, `errorRate`, `inputTokens`, `cachedTokens`, `outputTokens`, `totalTokens`, `costUsd`, `cacheHitRate`, time-to-first-token and total-time averages and percentiles, `avgStreamMs`, and `avgTokensPerSec`.

Prices are per million tokens. They come from `pricing.json` by default; with a pricing provider as the source (`pricing.source`, for example `weathertop`) they come from the provider's cached prices with your `pricing.json` overrides on top. The pricing source routes below read and change the source, refresh it, and list providers; every price carries an `origin` (`default`, `file`, `override`, or `provider`).

### `GET /v3.0/api/usage/summary`

**Usage summary.** Returns aggregate usage metrics (calls, tokens, cost, latency/TTFT distributions) for a window, optionally filtered by endpoint and/or model. When telemetry is disabled, returns empty metrics.

Operation id: `getUsageSummary`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`; any other value is refused with 400. Ignored when `fromUtc` or `toUtc` is supplied. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels; a call matches when its session has every label. |
| `tag` | query | string | Comma-separated `key:value` session tags; a call matches when its session has every tag. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |

Response `200` (UsageSummary, `application/json`): Success.

```json
{
  "fromUnixMs": 1796315257506,
  "toUnixMs": 1796401657506,
  "metrics": {
    "calls": 1,
    "errors": 1,
    "errorRate": 1,
    "inputTokens": 0,
    "cachedTokens": 0,
    "outputTokens": 0,
    "totalTokens": 0,
    "costUsd": 0,
    "cacheHitRate": 0,
    "avgTtftMs": 0,
    "p50TtftMs": 0,
    "p95TtftMs": 0,
    "p99TtftMs": 0,
    "avgTotalMs": 0,
    "p50TotalMs": 0,
    "p95TotalMs": 0,
    "p99TotalMs": 0,
    "avgStreamMs": 0,
    "avgTokensPerSec": 0,
    "totalMsDist": {
      "min": 0,
      "avg": 0,
      "p95": 0,
      "p99": 0,
      "max": 0,
      "count": 0
    },
    "ttftMsDist": {
      "min": 0,
      "avg": 0,
      "p95": 0,
      "p99": 0,
      "max": 0,
      "count": 0
    },
    "streamMsDist": {
      "min": 0,
      "avg": 0,
      "p95": 0,
      "p99": 0,
      "max": 0,
      "count": 0
    },
    "throughputDist": {
      "min": 0,
      "avg": 0,
      "p95": 0,
      "p99": 0,
      "max": 0,
      "count": 0
    }
  }
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/summary?range=day" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/timeseries`

**Usage time series.** Returns an evenly-spaced series of usage buckets for charting a window (60×1-min for the hour, 96×15-min for the day, 84×2-hour for the week, 60×12-hour for the month, 91×1-day for the quarter, 52×1-week for the year; `all` spans from the oldest matching event in about 90 buckets), optionally filtered by endpoint and/or model. Each bucket's `calls` and `errors` give the calls-by-outcome chart.

Operation id: `getUsageTimeseries`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels; a call matches when its session has every label. |
| `tag` | query | string | Comma-separated `key:value` session tags; a call matches when its session has every tag. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default: every bucket on one page). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "bucketStartUnixMs": 1796398080000,
      "metrics": {
        "calls": 0,
        "errors": 0,
        "errorRate": 0,
        "inputTokens": 0,
        "cachedTokens": 0,
        "outputTokens": 0,
        "totalTokens": 0,
        "costUsd": 0,
        "cacheHitRate": 0,
        "avgTtftMs": 0,
        "p50TtftMs": 0,
        "p95TtftMs": 0,
        "p99TtftMs": 0,
        "avgTotalMs": 0,
        "p50TotalMs": 0,
        "p95TotalMs": 0,
        "p99TotalMs": 0,
        "avgStreamMs": 0,
        "avgTokensPerSec": 0,
        "totalMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "ttftMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "streamMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "throughputDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        }
      }
    },
    {
      "bucketStartUnixMs": 1796398140000,
      "metrics": {
        "calls": 0,
        "errors": 0,
        "errorRate": 0,
        "inputTokens": 0,
        "cachedTokens": 0,
        "outputTokens": 0,
        "totalTokens": 0,
        "costUsd": 0,
        "cacheHitRate": 0,
        "avgTtftMs": 0,
        "p50TtftMs": 0,
        "p95TtftMs": 0,
        "p99TtftMs": 0,
        "avgTotalMs": 0,
        "p50TotalMs": 0,
        "p95TotalMs": 0,
        "p99TotalMs": 0,
        "avgStreamMs": 0,
        "avgTokensPerSec": 0,
        "totalMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "ttftMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "streamMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "throughputDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        }
      }
    }
  ],
  "pageNumber": 1,
  "pageSize": 2,
  "totalCount": 60,
  "totalPages": 30
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/timeseries?range=hour&pageSize=2" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/timeseries/split`

**Usage time series split by a dimension.** Returns one series per dimension value on the same buckets as `/usage/timeseries`, ranked by total tokens over the window. The top `top` values are kept and the rest are folded into one series keyed `Other` (`isOther` true). Buckets carry totals and timing means, not percentiles.

Operation id: `getUsageTimeseriesSplit`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `dimension` | query | string | Split dimension: `model` (default), `endpoint`, `provider`, `command`, or `callkind`. |
| `top` | query | integer | How many values to keep before folding the rest into `Other` (1-20, default 6). |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default: every series on one page). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "key": "qwen3:8b",
      "isOther": false,
      "buckets": [
        {
          "bucketStartUnixMs": 1796398080000,
          "metrics": {
            "calls": 0,
            "errors": 0,
            "errorRate": 0,
            "inputTokens": 0,
            "cachedTokens": 0,
            "outputTokens": 0,
            "totalTokens": 0,
            "costUsd": 0,
            "cacheHitRate": 0,
            "avgTtftMs": 0,
            "p50TtftMs": 0,
            "p95TtftMs": 0,
            "p99TtftMs": 0,
            "avgTotalMs": 0,
            "p50TotalMs": 0,
            "p95TotalMs": 0,
            "p99TotalMs": 0,
            "avgStreamMs": 0,
            "avgTokensPerSec": 0,
            "totalMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "ttftMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "streamMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "throughputDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            }
          }
        },
        {
          "bucketStartUnixMs": 1796398140000,
          "metrics": {
            "calls": 0,
            "errors": 0,
            "errorRate": 0,
            "inputTokens": 0,
            "cachedTokens": 0,
            "outputTokens": 0,
            "totalTokens": 0,
            "costUsd": 0,
            "cacheHitRate": 0,
            "avgTtftMs": 0,
            "p50TtftMs": 0,
            "p95TtftMs": 0,
            "p99TtftMs": 0,
            "avgTotalMs": 0,
            "p50TotalMs": 0,
            "p95TotalMs": 0,
            "p99TotalMs": 0,
            "avgStreamMs": 0,
            "avgTokensPerSec": 0,
            "totalMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "ttftMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "streamMsDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            },
            "throughputDist": {
              "min": 0,
              "avg": 0,
              "p95": 0,
              "p99": 0,
              "max": 0,
              "count": 0
            }
          }
        }
      ]
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/timeseries/split?range=hour&dimension=model" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/heatmap`

**Usage token heatmap.** Returns the token heatmap for a range on the clock-aligned grid every mux surface draws. `columns` are the x-axis and `rows` the y-axis; cell index i is row-major in display order (row x Columns + column). Time runs left to right: each column is one period in the viewer's local time (labeled along the x-axis) and each row one step within it (labeled on the left). hour = 12 five-minute columns x 5 one-minute rows; day = 24 hour columns x 4 quarter-hour rows; week = 7 day columns x 12 two-hour rows; quarter = 13 Monday-start week columns x 7 weekday rows; year = 52 or 53 Monday-start week columns x 7 weekday rows of daily cells covering the last 364 days, labeled by month; `all` picks the shape from its bucket width (2 to 7 rows) and adds columns back to the oldest matching event. month is a calendar instead: 14 half-day columns (Mon AM, Mon PM, ... Sun PM) x 5 or 6 Monday-start week rows, with a 6th row whenever the last 30 days do not fit in 5 weeks, so the whole window is always shown. `layout` carries every cell's start (`cellStartsUnixMs`) and whether it is outside the window (`outsideWindow`: in the future, or before `windowFromUnixMs`), the label kinds, the instants and invariant-culture labels of every row and column, the columns that may carry a label (`columnLabelAnchors`), and `columnGroup` (columns sharing one label: 2 for half-days); `totalTokens` and `calls` hold one value per cell in the same display order. Changed in 1.7.0: the axes were transposed (rows used to be periods), and `rowMs`, `rowUnit`, and `rowStartsUnixMs` were replaced by `columnUnit`, `rowTimesUnixMs`, `columnTimesUnixMs`, `columnLabelAnchors`, `cellStartsUnixMs`, and `outsideWindow`.

Operation id: `getUsageHeatmap`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | `hour`, `day` (default), `week`, `month`, `quarter`, `year`, or `all`. |
| `tzOffsetMinutes` | query | integer | The viewer's UTC offset with JavaScript's sign (`new Date().getTimezoneOffset()`: minutes to add to local time to get UTC, so UTC-5 is `300`). Clamped to -840..840; default 0 (UTC). |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `label` | query | string | Comma-separated session labels; a call matches when its session has every label. |
| `tag` | query | string | Comma-separated `key:value` session tags; a call matches when its session has every tag. |
| `session` | query | string | Filter to one session id. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |

Response `200` (UsageHeatmap, `application/json`): Success.

```json
{
  "layout": {
    "range": "hour",
    "nowUnixMs": 1796401657519,
    "utcOffsetMinutes": 0,
    "fromUnixMs": 1796398200000,
    "windowFromUnixMs": 1796398200000,
    "toUnixMs": 1796401800000,
    "bucketMs": 60000,
    "rows": 5,
    "columns": 12,
    "cellCount": 60,
    "columnGroup": 1,
    "columnKind": "minuteofhour",
    "rowKind": "minute",
    "columnUnit": "5m",
    "columnTimesUnixMs": [
      1796398200000,
      1796398500000
    ],
    "rowTimesUnixMs": [
      1796398200000,
      1796398260000
    ],
    "columnLabels": [
      ":30",
      ":35"
    ],
    "rowLabels": [
      "+0m",
      "+1m"
    ],
    "columnLabelAnchors": [
      0,
      1
    ],
    "cellStartsUnixMs": [
      1796398200000,
      1796398500000
    ],
    "outsideWindow": [
      false,
      false
    ],
    "caption": "Columns: 5 minutes starting · Rows: minutes after the column start"
  },
  "totalTokens": [
    0,
    0
  ],
  "calls": [
    0,
    0
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/heatmap?range=hour&tzOffsetMinutes=0" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/errors`

**Usage failures by error code.** Counts the failed calls in a window by error code, most frequent first. Failures with no recorded code are counted under `unknown`.

Operation id: `getUsageErrors`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels; a call matches when its session has every label. |
| `tag` | query | string | Comma-separated `key:value` session tags; a call matches when its session has every tag. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "errorCode": "llm_connection_error",
      "count": 1
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/errors?range=week" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/breakdown`

**Usage breakdown.** Returns usage grouped by a dimension (`model`, `endpoint`, `callKind`, …) for a window.

Operation id: `getUsageBreakdown`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `dimension` | query | string | Group-by dimension: `model` (default), `endpoint`, or `callKind`. |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels; a call matches when its session has every label. |
| `tag` | query | string | Comma-separated `key:value` session tags; a call matches when its session has every tag. |
| `callKind` | query | string | Filter to one call kind: `primary`, `compaction`, `subagent`, `chat`, or `probe`. |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "dimension": "model",
      "value": "qwen3:8b",
      "metrics": {
        "calls": 1,
        "errors": 1,
        "errorRate": 1,
        "inputTokens": 0,
        "cachedTokens": 0,
        "outputTokens": 0,
        "totalTokens": 0,
        "costUsd": 0,
        "cacheHitRate": 0,
        "avgTtftMs": 0,
        "p50TtftMs": 0,
        "p95TtftMs": 0,
        "p99TtftMs": 0,
        "avgTotalMs": 0,
        "p50TotalMs": 0,
        "p95TotalMs": 0,
        "p99TotalMs": 0,
        "avgStreamMs": 0,
        "avgTokensPerSec": 0,
        "totalMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "ttftMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "streamMsDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        },
        "throughputDist": {
          "min": 0,
          "avg": 0,
          "p95": 0,
          "p99": 0,
          "max": 0,
          "count": 0
        }
      }
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/breakdown?range=week&dimension=model" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/filters`

**Usage filter values.** Returns the distinct endpoints and models seen in the telemetry store (for populating filter controls), plus whether telemetry is enabled.

Operation id: `getUsageFilters`. Authentication: required.

Response `200` (UsageFiltersDto, `application/json`): Success.

```json
{
  "enabled": true,
  "endpoints": [
    "qwen-local"
  ],
  "models": [
    "qwen3:8b"
  ],
  "labels": [
    "ci"
  ],
  "tags": [
    {
      "key": "area",
      "value": "sync"
    },
    {
      "key": "env",
      "value": "dev"
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/filters" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/pricing/models`

**List model pricing.** Returns a page of the effective per-model prices (USD per million tokens) usage is priced with: `pricing.json` when the pricing source is `file`, otherwise the source's cached prices with your `pricing.json` overrides on top. `origin` says where each price came from. Works whether or not usage telemetry is on.

Operation id: `listModelPricing`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: modelId, inputPerMTok, outputPerMTok. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "modelId": "claude-opus-5-5",
      "inputPerMTok": 4,
      "cachedInputPerMTok": 0.2,
      "outputPerMTok": 20,
      "origin": "provider",
      "upstream": "anthropic"
    },
    {
      "modelId": "claude-sonnet-5-5",
      "inputPerMTok": 2,
      "cachedInputPerMTok": 0.1,
      "outputPerMTok": 10,
      "origin": "default",
      "upstream": null
    }
  ],
  "pageNumber": 1,
  "pageSize": 2,
  "totalCount": 24,
  "totalPages": 12
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/pricing/models?pageSize=2" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/usage/events`

**Usage event history.** Returns a page of raw usage events, newest first, with derived cost. With usage history turned off the page is empty.

Operation id: `listUsageEvents`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels. |
| `tag` | query | string | Comma-separated `key:value` session tags. |
| `callKind` | query | string | Filter to one call kind. |
| `success` | query | boolean | `true` or `false`. |
| `pageNumber` | query | integer | 1-based page number (default 1). |
| `pageSize` | query | integer | Rows per page, 1 to 500 (default 25). |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": 1,
      "timestampUnixMs": 1796401657496,
      "runId": "aa58cb7bb28549339753ade010854369",
      "sessionId": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
      "callKind": "primary",
      "command": "dashboard",
      "endpointName": "qwen-local",
      "adapterType": "Ollama",
      "model": "qwen3:8b",
      "baseHost": "127.0.0.1",
      "project": "p5docs",
      "inputTokens": 0,
      "cachedTokens": 0,
      "outputTokens": 0,
      "reasoningTokens": 0,
      "totalTokens": 0,
      "success": false,
      "errorCode": "llm_connection_error",
      "costUsd": 0
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/usage/events?range=week" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/usage/events`

**Delete usage events by filter.** Deletes every usage event the filter matches and returns how many. At least one filter is required; `range=all` deletes every event.

Operation id: `deleteUsageEvents`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `range` | query | string | Convenience window: `hour`, `day`, `week`, `month`, `quarter` (91 days), `year` (52 weeks), or `all`. |
| `fromUtc` | query | string | Window start, an ISO 8601 UTC time. Overrides `range`. |
| `toUtc` | query | string | Window end (exclusive), an ISO 8601 UTC time. Overrides `range`. |
| `endpoint` | query | string | Filter to a single endpoint name. |
| `model` | query | string | Filter to a single model. |
| `session` | query | string | Filter to one session id. |
| `label` | query | string | Comma-separated session labels. |
| `tag` | query | string | Comma-separated `key:value` session tags. |
| `callKind` | query | string | Filter to one call kind. |
| `success` | query | boolean | `true` or `false`. |

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/usage/events?toUtc=2026-01-01T00:00:00Z" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/pricing/models/{modelId}`

**Read one model's pricing.** Returns one model's effective price and its origin.

Operation id: `getModelPricing`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `modelId` | path | string | The model id. |

Response `200` (ModelPricingDto, `application/json`): Success.

```json
{
  "modelId": "qwen3:8b",
  "inputPerMTok": 0.1,
  "cachedInputPerMTok": 0.02,
  "outputPerMTok": 0.4,
  "origin": "file",
  "upstream": null
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/pricing/models/qwen3:8b" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/pricing/models/{modelId}`

**Set one model's pricing.** Creates or replaces one model's prices in `pricing.json`. Other models are not touched. With a pricing provider as the source, the entry is an override that wins over the provider's price (unless `pricing.overridesWin` is false). Negative prices are refused with 400. `origin` and `upstream` in the body are ignored.

Operation id: `setModelPricing`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `modelId` | path | string | The model id. |

Request (ModelPricingDto, required): The prices (`modelId` in the body is ignored).

```json
{
  "inputPerMTok": 0.1,
  "cachedInputPerMTok": 0.02,
  "outputPerMTok": 0.4
}
```

Response `200` (ModelPricingDto, `application/json`): Success.

```json
{
  "modelId": "qwen3:8b",
  "inputPerMTok": 0.1,
  "cachedInputPerMTok": 0.02,
  "outputPerMTok": 0.4,
  "origin": "file",
  "upstream": null
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/pricing/models/qwen3:8b" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"inputPerMTok": 0.1, "cachedInputPerMTok": 0.02, "outputPerMTok": 0.4}'
```

### `DELETE /v3.0/api/pricing/models/{modelId}`

**Delete one model's pricing.** Removes one model's entry from `pricing.json` and returns it. With a pricing provider as the source, the model falls back to the provider's price. 404 when `pricing.json` has no entry for the model.

Operation id: `deleteModelPricing`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `modelId` | path | string | The model id. |

Response `200` (ModelPricingDto, `application/json`): Success.

```json
{
  "modelId": "qwen3:8b",
  "inputPerMTok": 0.1,
  "cachedInputPerMTok": 0.02,
  "outputPerMTok": 0.4,
  "origin": "file",
  "upstream": null
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/pricing/models/qwen3:8b" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/usage/events/{id}`

**Delete a usage event.** Deletes one usage event.

Operation id: `deleteUsageEvent`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The numeric usage event id. |

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/usage/events/1" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/pricing/source`

**Read the pricing source.** Returns where usage cost comes from: the configured source (`file` for `pricing.json`, or a provider such as `weathertop`), how fresh its cached prices are, the last refresh attempt and its error, and how many models each layer prices. Reads local files only.

Operation id: `getPricingSource`. Authentication: required.

Response `200` (PricingSourceStatus, `application/json`): Success.

```json
{
  "source": "weathertop",
  "displayName": "Weathertop",
  "known": true,
  "remote": true,
  "usingFallback": false,
  "modelCount": 212,
  "providerModelCount": 190,
  "overrideCount": 1,
  "fetchedUtc": "2026-12-22T09:00:00Z",
  "ageHours": 2.5,
  "stale": false,
  "refreshing": false,
  "lastAttemptUtc": "2026-12-22T09:00:00Z",
  "lastSuccessUtc": "2026-12-22T09:00:00Z",
  "lastError": null,
  "lastErrorCode": null,
  "refreshHours": 24,
  "overridesWin": true,
  "autoRefresh": true,
  "sourceUrl": "https://weathertop.info",
  "providers": ["openai", "anthropic", "google", "xai", "google-vertex"],
  "fallbackProviders": [],
  "warnings": [],
  "notices": []
}
```

`usingFallback` is true when a provider is configured but `pricing.json` applies (nothing fetched yet, or an unknown source); `notices` says why. `lastErrorCode` is one of `network`, `timeout`, `rate_limited`, `malformed`, `empty`, `http_error`, `io`, or a Weathertop code such as `not_ready`.

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/pricing/source" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/pricing/source`

**Choose the pricing source.** Saves `pricing.source` in `settings.json` (other settings are untouched) and, when `refresh` is true (the default) and the source is remote, fetches its prices at once. A failed refresh does not undo the switch: `pricing.json` applies until a refresh succeeds, and the status says why. 400 when `source` is blank or no provider has that name.

Operation id: `setPricingSource`. Authentication: required.

Request (PricingSourceRequest, required): The source and whether to refresh it.

```json
{
  "source": "weathertop",
  "refresh": true
}
```

Response `200` (PricingSourceStatus, `application/json`): Success; the status after the switch (see `GET /v3.0/api/pricing/source`).

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields (`UnknownPricingSource` for an unknown name). |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/pricing/source" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"source": "weathertop", "refresh": true}'
```

### `POST /v3.0/api/pricing/refresh`

**Refresh prices now.** Fetches the configured source's prices and caches them. Answers 200 with `success: false` and an `errorCode` when the provider fails; the last good prices stay in use. A `file` source answers `skipped: true`. Sends only provider names to the pricing service, never prompts or usage. A finished refresh also reaches WebSocket clients as `pricing_refreshed`.

Operation id: `refreshPricing`. Authentication: required.

Response `200` (PricingRefreshResult, `application/json`): Success.

```json
{
  "source": "weathertop",
  "success": true,
  "skipped": false,
  "message": "Weathertop: 190 model prices cached.",
  "errorCode": null,
  "modelCount": 190,
  "fetchedUtc": "2026-12-22T09:00:00Z",
  "warnings": [],
  "fallbackProviders": []
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success (check `success`). |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/pricing/refresh" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/pricing/providers`

**List pricing providers.** Returns a page of the registered pricing providers, the configured one marked `active`.

Operation id: `listPricingProviders`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, displayName. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "name": "file",
      "displayName": "pricing.json",
      "description": "Per-model prices you keep in pricing.json, seeded with curated defaults.",
      "remote": false,
      "supportsEstimates": false,
      "active": false
    },
    {
      "name": "weathertop",
      "displayName": "Weathertop",
      "description": "Live list prices read hourly from each AI provider's official pricing page (https://weathertop.info).",
      "remote": true,
      "supportsEstimates": true,
      "active": true
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 2,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/pricing/providers" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Context and files

Helpers a thin client uses instead of reading the file system itself. Large files are turned into a navigable block instead of being cut off: the `context` settings group's `largeFileMode` is `map` (default, a structural outline with line ranges), `summarize` (an iterative map-reduce summary, cached under `cache/file-summaries/`), or `truncate`; files at or below `inlineThresholdBytes` (64 KiB) are inlined whole.

### `POST /v3.0/api/context/file`

**Build a file-context block.** Turns a file's contents into a model-context block. A file at or below the inline threshold is returned whole; a larger file is mapped (a structural outline with line ranges), summarized (an iterative map-reduce summary; the server runs the model call), or truncated, per the requested `mode` (default from settings). Lets a thin client offload mapping and summarizing to the server.

Operation id: `buildFileContext`. Authentication: required.

Request (FileContextRequestDto, required): The file contents and optional mode/threshold overrides.

```json
{
  "path": "main.py",
  "content": "print(1)\n",
  "mode": "map"
}
```

Response `200` (FileContextResponseDto, `application/json`): Success.

```json
{
  "text": "     1\tprint(1)\n     2\t\n",
  "mode": "map",
  "inlined": true,
  "outlineEntryCount": 0,
  "fromCache": false
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/context/file" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"path": "main.py", "content": "print(1)\n", "mode": "map"}'
```

### `GET /v3.0/api/context/instructions`

**List project instruction files.** Returns the project instruction files (`MUX.md`, `AGENTS.md`, or `CLAUDE.md` at each directory level up to the repository root, plus the user-level `MUX.md`) that a run in `workingDirectory` loads into its system prompt, in prompt order, with the combined text. Files beyond `projectInstructionsMaxBytes` are listed in `droppedSources`. Query: `workingDirectory` (optional; defaults to the server's current directory).

Operation id: `getProjectInstructions`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | The run's working directory; defaults to the server's current directory. |

Response `200` (ProjectInstructionsDto, `application/json`): Success.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "enabled": true,
  "sources": [
    "/home/ada/src/app/MUX.md"
  ],
  "droppedSources": [],
  "totalBytes": 16,
  "truncated": false,
  "text": "### MUX.md\n# App\n\nUse tabs."
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/context/instructions?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/files/complete`

**Complete @ file mentions.** Returns project paths that match `prefix` (the text typed after `@`), best first: exact path, file names that start with it, paths that start with it, names and paths that contain it, then fuzzy matches. Paths are relative to `workingDirectory` with forward slashes, and directories end with `/`. Dependency and build folders (`node_modules`, `.git`, `bin`, `obj`, and similar) are never offered. Query: `prefix` (optional; empty lists top-level entries), `workingDirectory` (optional; defaults to the server's current directory), `max` (1 to 100, default 20). Chat routes resolve `@path` mentions server-side, so a client only needs this for completion.

Operation id: `completeFileMentions`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `prefix` | query | string | The text typed after `@`; empty lists top-level entries. |
| `workingDirectory` | query | string | The project directory; defaults to the server's current directory. |
| `max` | query | integer | Most paths to return, 1 to 100 (default 20). |

Response `200` (FileCompletionDto, `application/json`): Success.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "prefix": "sr",
  "paths": [
    "src/",
    "src/util.py"
  ],
  "mentions": [
    "@src/",
    "@src/util.py"
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/files/complete?prefix=sr&max=5&workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Memories

Persistent memories, the same files the terminal, the desktop app, `mux memory`, and the model's `remember` tool use. `{id}` is the memory's slug. `scope` is `project` (default, the project containing `workingDirectory`) or `global`. A `workingDirectory` that does not exist is `400`.

### `GET /v3.0/api/memories`

**List memories.** Returns a page of the memories visible from `workingDirectory`: its project's memories, then the global ones. `scope` keeps one scope; `q` searches the id, name, description, and content.

Operation id: `listMemories`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: id, updatedUtc, createdUtc, scope. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `workingDirectory` | query | string | Selects the project scope. Defaults to the server's current directory. |
| `scope` | query | string | `project` or `global`. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [
    {
      "id": "test-command",
      "name": "test-command",
      "scope": "project",
      "description": "How to run the tests",
      "content": "Run tests with pytest -q",
      "createdUtc": "2026-12-04T16:27:35.5635450Z",
      "updatedUtc": "2026-12-04T16:27:35.5635450Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 1,
  "totalPages": 1
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/memories?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/memories`

**Create a memory.** Creates a memory. `scope` is `project` (default) or `global`; `workingDirectory` selects the project. A name whose slug is already used in the scope answers 409.

Operation id: `createMemory`. Authentication: required.

Request (MemorySaveRequestDto, required): The memory to create.

```json
{
  "name": "test-command",
  "description": "How to run the tests",
  "content": "Run tests with pytest -q",
  "scope": "project",
  "workingDirectory": "/home/ada/src/app"
}
```

Response `201` (MemoryDto, `application/json`): Created.

```json
{
  "id": "test-command",
  "name": "test-command",
  "scope": "project",
  "description": "How to run the tests",
  "content": "Run tests with pytest -q",
  "createdUtc": "2026-12-04T16:27:35.5635450Z",
  "updatedUtc": "2026-12-04T16:27:35.5635450Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 201 |  | Created. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 409 | `Conflict` | The request conflicts with current state, for example a duplicate name. |

Example (the request body above saved as `request.json`):

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/memories" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d @request.json
```

### `GET /v3.0/api/memories/settings`

**Read memory settings.** Returns whether memory is enabled and the project key the working directory maps to.

Operation id: `getMemorySettings`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | Selects the project scope. Defaults to the server's current directory. |

Response `200` (MemorySettingsDto, `application/json`): Success.

```json
{
  "workingDirectory": "/home/ada/src/app",
  "projectKey": "proj-c597edbce474",
  "enabled": true
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/memories/settings?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/memories/{id}`

**Read a memory.** Returns one memory. Without `scope`, the project scope is tried before the global one.

Operation id: `getMemory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The memory id (its slug). |
| `workingDirectory` | query | string | Selects the project scope. Defaults to the server's current directory. |
| `scope` | query | string | `project` or `global`. |

Response `200` (MemoryDto, `application/json`): Success.

```json
{
  "id": "test-command",
  "name": "test-command",
  "scope": "project",
  "description": "How to run the tests",
  "content": "Run tests with pytest -q",
  "createdUtc": "2026-12-04T16:27:35.5635450Z",
  "updatedUtc": "2026-12-04T16:27:35.5635450Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/memories/test-command?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `PUT /v3.0/api/memories/{id}`

**Replace a memory.** Replaces the description and content of one memory; its name and scope stay.

Operation id: `replaceMemory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The memory id. |
| `workingDirectory` | query | string | Selects the project scope. Defaults to the server's current directory. |
| `scope` | query | string | `project` or `global`. |

Request (MemoryUpdateRequest, required): The new description and content.

```json
{
  "description": "How to run the tests",
  "content": "Run tests with pytest -q -x",
  "scope": "project",
  "workingDirectory": "/home/ada/src/app"
}
```

Response `200` (MemoryDto, `application/json`): Success.

```json
{
  "id": "test-command",
  "name": "test-command",
  "scope": "project",
  "description": "How to run the tests",
  "content": "Run tests with pytest -q -x",
  "createdUtc": "2026-12-04T16:27:35.5635450Z",
  "updatedUtc": "2026-12-04T16:27:35.5676370Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X PUT "http://127.0.0.1:8710/v3.0/api/memories/test-command?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY" \
  -H "Content-Type: application/json" \
  -d '{"description": "How to run the tests", "content": "Run tests with pytest -q -x", "scope": "project", "workingDirectory": "/home/ada/src/app"}'
```

### `DELETE /v3.0/api/memories/{id}`

**Delete a memory.** Deletes one memory and returns it. Without `scope`, the project scope is tried before the global one.

Operation id: `deleteMemory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The memory id. |
| `workingDirectory` | query | string | Selects the project scope. Defaults to the server's current directory. |
| `scope` | query | string | `project` or `global`. |

Response `200` (MemoryDto, `application/json`): Success.

```json
{
  "id": "test-command",
  "name": "test-command",
  "scope": "project",
  "description": "How to run the tests",
  "content": "Run tests with pytest -q -x",
  "createdUtc": "2026-12-04T16:27:35.5635450Z",
  "updatedUtc": "2026-12-04T16:27:35.5676370Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/memories/test-command?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Worktrees

The isolated git worktrees mux creates for subagents and jobs, under `.git/mux-worktrees` of the repository containing `workingDirectory`, on `mux/...` branches. The same operations as `mux worktree` and `/worktrees`. A directory outside git is `400`.

### `GET /v3.0/api/worktrees`

**List isolated worktrees.** Returns a page of the worktrees mux created under `.git/mux-worktrees` for the repository containing `workingDirectory`, with each one's branch, base commit, commits ahead, and whether it has uncommitted changes. 400 outside a git repository.

Operation id: `listWorktrees`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | One-based page number (default 1). |
| `pageSize` | query | integer | Page size, 1 to 1000 (default 25). |
| `sortBy` | query | string | Sort field: name, createdUtc, kind. Omitted keeps the natural order. |
| `sortDir` | query | string | `asc` (default) or `desc`. |
| `q` | query | string | Case-insensitive text search. |
| `workingDirectory` | query | string | A folder inside the repository. Defaults to the server's current directory. |

Response `200` (object, `application/json`): Success.

```json
{
  "items": [],
  "pageNumber": 1,
  "pageSize": 25,
  "totalCount": 0,
  "totalPages": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/worktrees?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `POST /v3.0/api/worktrees/prune`

**Prune unchanged worktrees.** Removes worktrees (and their branches) that have no commits and no uncommitted changes, and forgets worktrees whose folder is already gone. Returns the names removed. Worktrees holding work are never touched.

Operation id: `pruneWorktrees`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `workingDirectory` | query | string | A folder inside the repository. |

Response `200` (WorktreePruneResponse, `application/json`): Success.

```json
{
  "pruned": [],
  "count": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |

Example:

```bash
curl -X POST "http://127.0.0.1:8710/v3.0/api/worktrees/prune?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/worktrees/{name}`

**Read a worktree.** Returns one worktree by name or `mux/` branch.

Operation id: `getWorktree`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `name` | path | string | The worktree name or branch. |
| `workingDirectory` | query | string | A folder inside the repository. |

Response `200` (WorktreeDto, `application/json`): Success.

```json
{
  "name": "subagent-reviewer",
  "path": "/src/app/.git/mux-worktrees/subagent-reviewer",
  "branch": "mux/subagent/reviewer",
  "head": "3f2a9c1",
  "baseCommit": "9b1e7d0",
  "kind": "subagent",
  "createdUtc": "2026-10-08T12:00:00Z",
  "exists": true,
  "dirty": false,
  "commitsAhead": 2
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/worktrees/nope?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No mux worktree is named 'nope'.",
  "requestId": "req_0f9c55d99d05e4871ae9dd7ae29c8192"
}
```

### `DELETE /v3.0/api/worktrees/{name}`

**Remove a worktree.** Removes one worktree by name (its name, `mux/` branch, or path). Refuses with 409 when it has uncommitted changes or unmerged commits, unless `force=true` (discard) or `keepBranch=true` (keep the branch). 404 when no worktree matches.

Operation id: `removeWorktree`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `name` | path | string | The worktree name, branch, or path. |
| `force` | query | boolean | `true` to discard uncommitted changes and unmerged commits. |
| `keepBranch` | query | boolean | `true` to remove the folder but keep the branch. |
| `workingDirectory` | query | string | A folder inside the repository. |

Response `200` (WorktreeDto, `application/json`): Success.

```json
{
  "name": "subagent-reviewer",
  "path": "/src/app/.git/mux-worktrees/subagent-reviewer",
  "branch": "mux/subagent/reviewer",
  "head": "3f2a9c1",
  "baseCommit": "9b1e7d0",
  "kind": "subagent",
  "createdUtc": "2026-10-08T12:00:00Z",
  "exists": true,
  "dirty": false,
  "commitsAhead": 2
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | The request was malformed or failed validation; `errors` lists the fields. |
| 401 | `Unauthorized` | Authentication required: send the API key as a bearer token or the dashboard session cookie. |
| 404 | `NotFound` | The referenced resource was not found. |
| 409 | `Conflict` | The request was malformed or failed validation; `errors` lists the fields. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/worktrees/nope?workingDirectory=/home/ada/src/app" \
  -H "Authorization: Bearer $MUX_KEY"
```

Error example (`404`):

```json
{
  "code": "NotFound",
  "message": "No mux worktree matches 'nope'. mux worktree list shows them.",
  "requestId": "req_0744f9cf8487bbfefd8000ec212c008a"
}
```

## Request history

Every call to `/v3.0/api/*` except the health probe is recorded in `requests.db` (SQLite, in the configuration directory) after its response is sent: method, path, query, status, duration, sizes, source address, scheme (`bearer`, `session`, `ticket`, `none`), whether it came through Mux Cloud, headers, and bodies up to `rest.requestHistory.maxBodyBytes`. Credentials never reach the database: `Authorization`, `Cookie`, `Set-Cookie`, and headers whose names contain `token`, `secret`, or `api-key` read `(redacted)`, and the `ticket`, `apiKey`, `key`, `token`, `code`, `password`, and `secret` query parameters are redacted in place. Bodies are never kept for sign-in, Mux Cloud sign-in, WebSocket tickets, bootstrap codes, unmasked endpoint export, settings writes, conversation routes (`/chat`, `/sessions`, `/runs`), or the request history and audit routes themselves (those entries say `bodiesExcluded: true`). Streamed responses keep no response body. Settings: `rest.requestHistory.enabled` (default `true`), `retentionDays` (7), `maxBodyBytes` (65536), `maxEntries` (10000).

### `GET /v3.0/api/request-history`

**List recorded requests.** One page of recorded calls to this server, newest first, without headers or bodies. Empty when request history is off (`rest.requestHistory.enabled`). `sortBy` is one of `createdUtc`, `durationMs`, `statusCode`, `method`, `path`.

Operation id: `listRequestHistory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | 1-based page number. Default 1. |
| `pageSize` | query | integer | Page size, 1-1000. Default 25. |
| `sortBy` | query | string | Sort field. Default createdUtc. |
| `sortDir` | query | string | asc or desc. Default desc. |
| `method` | query | string | HTTP method. |
| `statusCode` | query | integer | Exact status code. |
| `statusMin` | query | integer | Lowest status code, inclusive. |
| `statusMax` | query | integer | Highest status code, inclusive. |
| `failed` | query | boolean | true for statuses of 400 and above, false for below. |
| `pathContains` | query | string | A substring of the path, case-insensitive. |
| `requestId` | query | string | The exact X-Request-Id. |
| `isRelayed` | query | boolean | true for Mux Cloud relayed calls, false for local ones. |
| `minDurationMs` | query | number | Shortest duration in milliseconds. |
| `maxDurationMs` | query | number | Longest duration in milliseconds. |
| `fromUtc` | query | string | Earliest time (UTC, ISO 8601), inclusive. |
| `toUtc` | query | string | Latest time (UTC, ISO 8601), exclusive. |

Response `200` (object, `application/json`): One page.

```json
{
  "items": [
    {
      "id": "rqh_mx975y3x_AKJ7hVcnI6epefZqKIJ",
      "requestId": "req_d38fc1d3b21df7dd8ee26ceebcece83b",
      "method": "DELETE",
      "path": "/v3.0/api/pricing/models/qwen3:8b",
      "query": "",
      "statusCode": 200,
      "durationMs": 22.58,
      "requestBytes": 0,
      "responseBytes": 87,
      "sourceIp": "127.0.0.1",
      "userAgent": "Python-urllib/3.14",
      "authScheme": "bearer",
      "isRelayed": false,
      "requestBodyTruncated": false,
      "responseBodyTruncated": false,
      "bodiesExcluded": false,
      "createdUtc": "2026-12-04T16:27:37.581Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 154,
  "totalPages": 154
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | One page. |
| 400 | `BadRequest`, `ValidationFailed` | A query parameter is invalid. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/request-history?pageSize=1" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/request-history`

**Delete recorded requests by filter.** Deletes every entry the filters match (all entries when none is given). `olderThanUtc` is accepted for `toUtc`.

Operation id: `deleteRequestHistory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `method` | query | string | HTTP method. |
| `statusCode` | query | integer | Exact status code. |
| `statusMin` | query | integer | Lowest status code, inclusive. |
| `statusMax` | query | integer | Highest status code, inclusive. |
| `failed` | query | boolean | true for statuses of 400 and above, false for below. |
| `pathContains` | query | string | A substring of the path, case-insensitive. |
| `requestId` | query | string | The exact X-Request-Id. |
| `isRelayed` | query | boolean | true for Mux Cloud relayed calls, false for local ones. |
| `minDurationMs` | query | number | Shortest duration in milliseconds. |
| `maxDurationMs` | query | number | Longest duration in milliseconds. |
| `fromUtc` | query | string | Earliest time (UTC, ISO 8601), inclusive. |
| `toUtc` | query | string | Latest time (UTC, ISO 8601), exclusive. |
| `olderThanUtc` | query | string | Delete entries before this time (UTC, ISO 8601). Same as toUtc. |

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 0
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | A query parameter is invalid. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/request-history?toUtc=2026-01-01T00:00:00Z" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/request-history/summary`

**Summarize recorded requests.** Success and failure counts and mean duration per time bucket. Every bucket of the range is returned, empty ones included. `fromUtc` defaults to 24 hours before `toUtc`, `toUtc` to now, and `bucketMinutes` (1-10080) to 60; a range is at most 2000 buckets.

Operation id: `summarizeRequestHistory`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `method` | query | string | HTTP method. |
| `statusCode` | query | integer | Exact status code. |
| `statusMin` | query | integer | Lowest status code, inclusive. |
| `statusMax` | query | integer | Highest status code, inclusive. |
| `failed` | query | boolean | true for statuses of 400 and above, false for below. |
| `pathContains` | query | string | A substring of the path, case-insensitive. |
| `requestId` | query | string | The exact X-Request-Id. |
| `isRelayed` | query | boolean | true for Mux Cloud relayed calls, false for local ones. |
| `minDurationMs` | query | number | Shortest duration in milliseconds. |
| `maxDurationMs` | query | number | Longest duration in milliseconds. |
| `fromUtc` | query | string | Earliest time (UTC, ISO 8601), inclusive. |
| `toUtc` | query | string | Latest time (UTC, ISO 8601), exclusive. |
| `bucketMinutes` | query | integer | Bucket width in minutes, 1-10080. Default 60. |

Response `200` (RequestHistorySummary, `application/json`): Success.

```json
{
  "fromUtc": "2026-12-03T16:27:37.585453Z",
  "toUtc": "2026-12-04T16:27:37.585453Z",
  "bucketMinutes": 60,
  "totalCount": 128,
  "totalSuccess": 105,
  "totalFailure": 23,
  "averageDurationMs": 38.33515625,
  "buckets": [
    {
      "bucketStartUtc": "2026-12-03T16:27:37.585453Z",
      "bucketEndUtc": "2026-12-03T17:27:37.585453Z",
      "successCount": 0,
      "failureCount": 0,
      "averageDurationMs": 0
    },
    {
      "bucketStartUtc": "2026-12-03T17:27:37.585453Z",
      "bucketEndUtc": "2026-12-03T18:27:37.585453Z",
      "successCount": 0,
      "failureCount": 0,
      "averageDurationMs": 0
    }
  ]
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | A query parameter is invalid. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/request-history/summary?bucketMinutes=60" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/request-history/{id}`

**Read a recorded request.** One recorded call with its headers (credentials redacted) and bodies (truncated to `rest.requestHistory.maxBodyBytes`; never stored for routes that carry secrets or conversation content).

Operation id: `getRequestHistoryEntry`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The entry id (`rqh_...`). |

Response `200` (RequestHistoryEntry, `application/json`): Success.

```json
{
  "id": "rqh_mx975y3x_AKJ7hVcnI6epefZqKIJ",
  "requestId": "req_d38fc1d3b21df7dd8ee26ceebcece83b",
  "method": "DELETE",
  "path": "/v3.0/api/pricing/models/qwen3:8b",
  "query": "",
  "statusCode": 200,
  "durationMs": 22.58,
  "requestBytes": 0,
  "responseBytes": 87,
  "sourceIp": "127.0.0.1",
  "userAgent": "Python-urllib/3.14",
  "authScheme": "bearer",
  "isRelayed": false,
  "requestHeaders": {
    "Accept-Encoding": "identity",
    "Host": "127.0.0.1:8710",
    "User-Agent": "Python-urllib/3.14",
    "Authorization": "(redacted)",
    "Connection": "close"
  },
  "responseHeaders": {
    "X-Request-Id": "req_d38fc1d3b21df7dd8ee26ceebcece83b",
    "X-Correlation-Id": "req_d38fc1d3b21df7dd8ee26ceebcece83b",
    "Connection": "close",
    "Accept": "*/*",
    "Accept-Language": "en-US, en",
    "Accept-Charset": "ISO-8859-1, utf-8",
    "Cache-Control": "no-cache",
    "Host": "127.0.0.1:8710"
  },
  "requestBody": "",
  "responseBody": "{\"modelId\":\"qwen3:8b\",\"inputPerMTok\":0.1,\"cachedInputPerMTok\":0.02,\"outputPerMTok\":0.4}",
  "requestBodyTruncated": false,
  "responseBodyTruncated": false,
  "bodiesExcluded": false,
  "createdUtc": "2026-12-04T16:27:37.581Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required. |
| 404 | `NotFound` | No entry has the id. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/request-history/rqh_mx975y3x_AKJ7hVcnI6epefZqKIJ" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/request-history/{id}`

**Delete a recorded request.** Deletes one entry. Answers 204 with no body.

Operation id: `deleteRequestHistoryEntry`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The entry id (`rqh_...`). |

Response `204`: Deleted.

| Status | Code | When |
| --- | --- | --- |
| 204 |  | Deleted. |
| 401 | `Unauthorized` | Authentication required. |
| 404 | `NotFound` | No entry has the id. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/request-history/rqh_mx975y3x_AKJ7hVcnI6epefZqKIJ" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Audit

Security-relevant events, kept 90 days in the `audit_records` table of `requests.db`.

| `eventType` | When |
| --- | --- |
| `auth.sign_in`, `auth.sign_out` | `POST` and `DELETE /v3.0/api/session` (`success` or `failure`) |
| `auth.failure` | Any `401` (`reason` `missing_credential` or `invalid_credential`) |
| `auth.rate_limited` | A `429` after repeated failures from one address |
| `auth.websocket_denied` | A refused `/v3.0/ws` upgrade (closed with `1008`) |
| `access.denied` | Any `403`, for example a refused CORS preflight |
| `auth.key_changed` | `rest.apiKey` changed through `PATCH` or `PUT /v3.0/api/settings` |
| `settings.update` | `PATCH` or `PUT /v3.0/api/settings` saved settings (`detail` lists the paths, never the values) |
| `server.restart` | `POST /v3.0/api/restart` was accepted |
| `cloud.sign_in`, `cloud.sign_out` | `POST /v3.0/api/cloud/login` and `/logout` |
| `endpoints.export_unmasked` | `POST /v3.0/api/endpoints/export/unmasked`; `detail` is the endpoint count |
| `audit.delete` | Audit records were deleted |
| `sync.enable`, `sync.disable`, `sync.unlock`, `sync.reset` | Reserved for the endpoint sync routes, which this release does not serve yet |

Each record carries `result` (`success`, `failure`, or `denied`), `reason`, `requestId`, `traceId`, `principal` (`local-user` or `anonymous`), `authScheme`, `isRelayed`, `method`, `path`, `sourceIp`, `statusCode`, `resource`, `detail`, and `createdUtc`. Credentials and setting values are never recorded. Denials (401, 403, 429, refused WebSockets) are capped at 30 records per source address per minute.

### `GET /v3.0/api/audit`

**List audit records.** One page of security-relevant events, newest first: sign-ins and sign-outs, failed authentication and denials, key and settings changes, restarts, Mux Cloud sign-in and sign-out, and endpoint sync changes. `sortBy` is one of `createdUtc`, `eventType`, `result`, `statusCode`.

Operation id: `listAudit`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `pageNumber` | query | integer | 1-based page number. Default 1. |
| `pageSize` | query | integer | Page size, 1-1000. Default 25. |
| `sortBy` | query | string | Sort field. Default createdUtc. |
| `sortDir` | query | string | asc or desc. Default desc. |
| `eventType` | query | string | An event type, or a prefix ending in '.' such as auth. |
| `result` | query | string | success, failure, or denied. |
| `sourceIp` | query | string | The exact source address. |
| `requestId` | query | string | The exact request id. |
| `isRelayed` | query | boolean | true for Mux Cloud relayed calls, false for local ones. |
| `fromUtc` | query | string | Earliest time (UTC, ISO 8601), inclusive. |
| `toUtc` | query | string | Latest time (UTC, ISO 8601), exclusive. |

Response `200` (object, `application/json`): One page.

```json
{
  "items": [
    {
      "id": "aud_mx975wjn_TxpAizjliSMYMaCkOe4",
      "eventType": "cloud.sign_out",
      "result": "success",
      "reason": "",
      "requestId": "req_0e244a13336a3f830112a280320c1336",
      "traceId": "",
      "principal": "local-user",
      "authScheme": "bearer",
      "isRelayed": false,
      "method": "POST",
      "path": "/v3.0/api/cloud/logout",
      "sourceIp": "127.0.0.1",
      "statusCode": 200,
      "resource": "",
      "detail": "",
      "createdUtc": "2026-12-04T16:27:35.555Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 1,
  "totalCount": 7,
  "totalPages": 7
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | One page. |
| 400 | `BadRequest`, `ValidationFailed` | A query parameter is invalid. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/audit?pageSize=1" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/audit`

**Delete audit records by filter.** Deletes every record the filters match (all records when none is given), then records an `audit.delete` event with the count. `olderThanUtc` is accepted for `toUtc`.

Operation id: `deleteAudit`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `eventType` | query | string | An event type, or a prefix ending in '.' such as auth. |
| `result` | query | string | success, failure, or denied. |
| `sourceIp` | query | string | The exact source address. |
| `requestId` | query | string | The exact request id. |
| `isRelayed` | query | boolean | true for Mux Cloud relayed calls, false for local ones. |
| `fromUtc` | query | string | Earliest time (UTC, ISO 8601), inclusive. |
| `toUtc` | query | string | Latest time (UTC, ISO 8601), exclusive. |
| `olderThanUtc` | query | string | Delete records before this time (UTC, ISO 8601). Same as toUtc. |

Response `200` (DeletedCountResponse, `application/json`): Success.

```json
{
  "deletedCount": 2
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 400 | `BadRequest`, `ValidationFailed` | A query parameter is invalid. |
| 401 | `Unauthorized` | Authentication required. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/audit?eventType=settings." \
  -H "Authorization: Bearer $MUX_KEY"
```

### `GET /v3.0/api/audit/{id}`

**Read an audit record.** One audit record.

Operation id: `getAuditRecord`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The record id (`aud_...`). |

Response `200` (AuditRecord, `application/json`): Success.

```json
{
  "id": "aud_mx975wjn_TxpAizjliSMYMaCkOe4",
  "eventType": "cloud.sign_out",
  "result": "success",
  "reason": "",
  "requestId": "req_0e244a13336a3f830112a280320c1336",
  "traceId": "",
  "principal": "local-user",
  "authScheme": "bearer",
  "isRelayed": false,
  "method": "POST",
  "path": "/v3.0/api/cloud/logout",
  "sourceIp": "127.0.0.1",
  "statusCode": 200,
  "resource": "",
  "detail": "",
  "createdUtc": "2026-12-04T16:27:35.555Z"
}
```

| Status | Code | When |
| --- | --- | --- |
| 200 |  | Success. |
| 401 | `Unauthorized` | Authentication required. |
| 404 | `NotFound` | No record has the id. |

Example:

```bash
curl "http://127.0.0.1:8710/v3.0/api/audit/aud_mx975wjn_TxpAizjliSMYMaCkOe4" \
  -H "Authorization: Bearer $MUX_KEY"
```

### `DELETE /v3.0/api/audit/{id}`

**Delete an audit record.** Deletes one record and records an `audit.delete` event naming it. Answers 204 with no body.

Operation id: `deleteAuditRecord`. Authentication: required.

| Parameter | In | Type | Description |
| --- | --- | --- | --- |
| `id` | path | string | The record id (`aud_...`). |

Response `204`: Deleted.

| Status | Code | When |
| --- | --- | --- |
| 204 |  | Deleted. |
| 401 | `Unauthorized` | Authentication required. |
| 404 | `NotFound` | No record has the id. |

Example:

```bash
curl -X DELETE "http://127.0.0.1:8710/v3.0/api/audit/aud_mx975wjn_TxpAizjliSMYMaCkOe4" \
  -H "Authorization: Bearer $MUX_KEY"
```

## Routes outside the REST API

These are served by the same port but are not JSON operations, so they are not in `/openapi.json`.

| Route | Authentication | Description |
| --- | --- | --- |
| `GET /` | none | Redirects (`302`) to `/dashboard/`. |
| `GET /dashboard`, `GET /dashboard/...` | none | The web dashboard, a React single-page application built from `dashboard/` and embedded in Mux.Server. Every path under `/dashboard/` without a file extension returns the application page, so links can open a page directly (for example `/dashboard/endpoints` or `/dashboard/chat?session=<id>`). Files under `/dashboard/assets/` are fingerprinted and cached for a year; an unknown file is `404`. The page holds no key; it signs in as described under [Authentication](#authentication). |
| `GET /v3.0/ws` | bearer key or ticket | The WebSocket: run streaming and mirroring, session and configuration notifications, tool approvals and questions, and the producer `publish` path. See [WEBSOCKETS_API.md](../WEBSOCKETS_API.md). |
| any `/v1.0/...` | none | `426 ClientUpgradeRequired` in the 2.x shape. |

The dashboard uses only the routes in this document, through the TypeScript SDK (`sdk/typescript`).

## Mux Cloud relay

When this machine is signed in to Mux Cloud, the cloud dashboard and the mobile app reach this API through the
tunnel. The machine forwards each relayed request to `http://127.0.0.1:<rest.port>` with the local API key and two
headers:

| Header | Value | Effect |
| --- | --- | --- |
| `X-Mux-Relay` | `cloud` | The request came through Mux Cloud. The forwarder's bearer key authenticates it, so the dashboard needs no sign-in. `POST /v3.0/api/cloud/login` refuses it. When `cloud.allowRemoteToolApproval` is false, chat runs deny tools that would prompt, `autoApproveTools` is ignored, and `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}` and WebSocket `approve` frames are refused with `403`. |
| `X-Mux-Base-Path` | `/m/{machineId}` | The dashboard builds every API and WebSocket URL under this prefix so they route back through the cloud. Only letters, digits, `_`, `-`, and `/` are accepted. |

Everything else behaves exactly as for a local caller. The forwarder drops any `Authorization`, `Cookie`, and relay
headers the remote browser sent before adding its own. The tunnel itself is described in
[WEBSOCKETS_API.md](../WEBSOCKETS_API.md#9-mux-cloud-tunnel-client-side).

## Security posture

- **Loopback and a key, always.** The server binds `127.0.0.1` unless `rest.hostname` says otherwise and never runs
  without its key. The dashboard page carries no secret, `Host` is checked against DNS rebinding, and CORS is closed
  unless `allowedOrigins` lists an origin.
- **Secrets are never returned.** Endpoint, MCP server, search provider, and settings responses report `...Set`
  flags instead of values. The one exception is `POST /v3.0/api/endpoints/export/unmasked`, which is rate limited,
  sent with `Cache-Control: no-store`, and audited.
- **Nothing sensitive is recorded.** Request history redacts credentials and keeps no bodies for sign-in,
  settings, or conversation routes; the audit log never records credentials or setting values.

## Conformance

The server follows the Watson 7 hosting rules in `BACKEND_ARCHITECTURE.md`: one route table (`RouteOperationMap`)
in which every route registers once with its operation class and `operationId`, per-feature route registrar
classes, `Preflight` and `PostRouting` (CORS, request ids, logging, request history), `127.0.0.1` pinned, versioned
`/v3.0/api` paths, explicit status codes, typed DTOs, and an instance host (`MuxServer`). The single-user departures
(one local key instead of users and tenants, one local `requests.db` for request history and audit) and the
AUTHENTICATION.md applicability record are in [CONFORMANCE.md](CONFORMANCE.md).
