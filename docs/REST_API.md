# mux REST API

_Introduced in mux v0.9.0. **Opt-in and local by default.**_

mux can expose an optional local HTTP + WebSocket API over its existing in-process services, so other
processes and UIs can drive it without shelling out per run. It is built on **Watson 7** and follows the
Watson 7 hosting conventions in `agents/requirements/BACKEND_ARCHITECTURE.md`, with the single-user
deviations noted under [Conformance](#conformance).

> **Where the server runs.** The tray agent hosts it, and the terminal UI, the desktop app, and the VS Code
> extension start the agent when it is not running (set `MUX_AGENT_AUTOSTART=0`, or `mux.server.autoStart` to
> false in VS Code, to stop that). `mux serve` runs the server on its own. `mux print` and the other one-shot
> commands never start it.

## Starting the server

```bash
mux serve                              # loopback, API key from settings.json (generated on first start)
mux serve --open                       # also open the dashboard, signed in, in the default browser
mux serve --port 9000                  # custom port
mux serve --api-key-file ~/.mux/key    # key read from a file
MUX_REST_APIKEY=... mux serve          # key from the environment
```

`mux serve` binds to `127.0.0.1` by default, prints the base URL and the API key (in full only when it was just
generated; otherwise masked, since the full key is `rest.apiKey` in settings.json), and blocks until `Ctrl+C`.

The key never needs the command line, where process lists and shell history would show it. It comes from, in
order: `--api-key-file`, the deprecated `--api-key <key>` (still accepted in 3.0 with a warning; removed in 4.0),
`MUX_REST_APIKEY`, `rest.apiKey` in settings.json, or a newly generated key saved to settings.json. Keys are
generated from the operating system's cryptographic random source (`mux_` plus 40 letters and digits).
`--no-auth` was removed in 3.0: the server always requires its key, and a server started without one generates
a key for the life of the process.

### Tray agent

The cross-platform **tray agent** (`Mux.Agent`) hosts the same server in the background and adds a
system-tray icon with **Launch Dashboard**, **Launch Terminal**, **Launch Desktop**, **About**, and **Exit**. It
always starts the server. The terminal UI, the desktop app, and the VS Code extension (through
`mux agent start`) start it when it is not running, and replace one from another mux version; `mux agent status`
shows whether it runs. Only one agent runs at a time (single-instance lock). The install scripts install it as
an app (see the README), and `run-at-startup` registers it to start at login.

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
|---|---|---|
| `hostname` | `127.0.0.1` | Bind host. Loopback IPv4 is pinned to avoid Windows `localhost`/IPv6 latency. |
| `port` | `8710` | Bind port (clamped 1–65535). |
| `ssl` | `false` | Bind with SSL. |
| `apiKey` | `null` | Local key; auto-generated and persisted on first `serve` when blank. Literal or `${VAR}`. |
| `allowedOrigins` | `[]` | Browser origins (for example `https://tools.example.test`) allowed to call the API cross-origin. CORS is closed by default; only a listed origin gets `Access-Control-Allow-Origin` (set to that origin). `*` is never honored. |
| `requestHistory.enabled` | `true` | Record calls to this server in `requests.db` (see [Request history](#request-history)). Applies at once. |
| `requestHistory.retentionDays` | `7` | Days recorded requests are kept (1-3650). Pruned hourly. |
| `requestHistory.maxBodyBytes` | `65536` | Most bytes of each recorded request and response body (0-1048576; 0 keeps none). |
| `requestHistory.maxEntries` | `10000` | Most recorded requests kept (100-1000000); the oldest go first. |
| `corsAllowOrigin` | empty | Deprecated single origin from earlier versions, treated as one more `allowedOrigins` entry. The old default `*` is ignored (and logged). |

Environment overrides: `MUX_REST_HOST`, `MUX_REST_PORT`, `MUX_REST_APIKEY`. CLI flags (`--host`, `--port`,
`--api-key-file`, `--api-key`) win over both.

## Authentication

Every route except `/v3.0/api/health`, `/openapi.json`, `/swagger`, the dashboard page, and the sign-in routes
below requires authentication with exactly one scheme:

| Scheme | Who uses it | How |
|---|---|---|
| Bearer key | Native clients, the VS Code extension, the tray, the Mux Cloud forwarder | `Authorization: Bearer <key>` |
| Session cookie | The web dashboard | `HttpOnly`, `SameSite=Strict` cookie `mux_session_<port>` from `POST /v3.0/api/session` |
| WebSocket ticket | Browsers opening `/v3.0/ws` | `?ticket=<ticket>` from `POST /v3.0/api/ws-tickets` (single use, 30 seconds) |

When an `Authorization` header is present it alone decides. Keys are compared in constant time. A missing or
wrong credential returns `401`. The key is never accepted in a URL.

**Dashboard sign-in.** The dashboard page carries no secret. The tray agent, the desktop app, `mux serve --open`,
and the VS Code extension open it as `/dashboard#code=<bootstrap code>` (a fragment, so the code never reaches the
server or its logs). The page removes the code from the address bar and exchanges it for the session cookie.
Opened any other way, the page asks for the API key and exchanges that instead.

| Method | Path | Auth | Description |
|---|---|---|---|
| POST | `/v3.0/api/session` | none | Body `{ "BootstrapCode" }` or `{ "ApiKey" }` (exactly one). Sets the session cookie (valid 24 hours, until sign-out, or until the server restarts) and returns `{ Authenticated, Scheme: "session", ExpiresUtc }`. `400` for neither or both, `401` when not accepted, `403` when `Origin` is another site, `429` when rate limited. |
| GET | `/v3.0/api/session` | any | `{ Authenticated: true, Scheme }` with `Scheme` `bearer`, `session`, or `ticket`; `401` otherwise. |
| DELETE | `/v3.0/api/session` | none | Revokes the cookie's session and clears the cookie. |
| POST | `/v3.0/api/bootstrap-codes` | any | `201` `{ Code, ExpiresUtc, DashboardPath }`: a single-use code valid 60 seconds. Open `DashboardPath` (`/dashboard#code=...`) on this server to land signed in. |
| POST | `/v3.0/api/ws-tickets` | any | `201` `{ Ticket, ExpiresUtc }`: a single-use ticket valid 30 seconds for one `/v3.0/ws?ticket=...` upgrade. |

**Host and origin checks.** Every request's `Host` header must name this server: `127.0.0.1` or `[::1]` on the
server's port, or the configured `hostname` (a server bound to `0.0.0.0` also accepts any IP literal). Anything
else, which is what a DNS-rebinding page sends, gets `400` with error `InvalidHost`. CORS is closed unless
`rest.allowedOrigins` lists the origin; a preflight from an unlisted origin gets `403`. The session cookie does not
authenticate a request whose `Origin` is neither this server nor a listed origin.

**Rate limiting.** After 10 failed authentication attempts (wrong bearer key, typed key, bootstrap code, or
WebSocket ticket) from one source address within 60 seconds, every credential that address presents gets `429`
with `Retry-After` until the window ends, whether or not it is right. Requests without a credential are not
affected.

**Request ids.** Every response carries `X-Request-Id`. A well-formed inbound `X-Request-Id` (1 to 128 letters,
digits, `.`, `_`, `:`, `-`) is echoed; otherwise the server mints one (`req_...`). Error bodies carry it as
`requestId`, and the server's request log line ends with it.

## Conventions (v3.0)

- **Paths.** Every route is under `/v3.0`. A `/v1.0` path (the 2.x API) answers `426` with
  `{ "Error": "ClientUpgradeRequired", "Message": "..." }`, the 2.x error shape, so an old client can tell the user
  to update.
- **JSON.** Property names are camelCase on the wire, in requests and replies. Field lists below written with a
  capital first letter (for example `{ Items, Count }`) name the same fields; send and read them camelCase. Request
  bodies are matched without regard to case.
- **Errors.** Every failure is one `ErrorResponse`: `{ "code", "message", "requestId", "errors"?, "field"?,
  "detailCode"?, "args"?, "retryAfterSeconds"?, "reason"?, "requiredPermission"?, "requestType"?, "resourceId"? }`.
  `code` is PascalCase and matches Mux Cloud: `BadRequest`, `ValidationFailed` (with `errors` or `field`),
  `InvalidHost`, `Unauthorized`, `Forbidden`, `OriginNotAllowed`, `NotFound`, `Conflict`, `ProtectedRecord`,
  `PreconditionFailed`, `BodyTooLarge`, `TooManyAttempts`, `UpstreamError`, `Unavailable`, `InternalServerError`.
- **Status codes.** `200` for reads and updates, `201` for creates (the body is the created record), `400` for a
  malformed or invalid body, `401` without a valid credential, `403` when the caller may not do this (for example a
  relayed tool approval while `cloud.allowRemoteToolApproval` is false), `404` for an unknown record, `409` for a
  name in use or a protected record, `412` for a stale `If-Match`, `429` when rate limited (with `Retry-After`),
  `502` when an upstream model backend fails.
- **Paging.** Every collection is paged: `?pageNumber=1&pageSize=25` (page size 1 to 1000, default 25), and
  `sortBy`/`sortDir` where a route lists sort fields (an unknown field is `400`). The reply is
  `{ "items", "pageNumber", "pageSize", "totalCount", "totalPages" }`. A usage time series returns every bucket on
  one page unless `pageSize` is given.
- **Records.** Configuration collections change one record at a time. Records carry a stable `id` (prefix `ep_`,
  `mcp_`, `prm_`, `sag_`, `hok_`, `cmd_`, `srp_`) and a `revision`. `GET /{id}` sends the revision as an `ETag`;
  `PUT`, `PATCH`, and `DELETE` accept `If-Match` and answer `412` when the record changed meanwhile. `{id}` also
  accepts the record's name. Secrets are write-only: replies carry a `...Set` flag, and a blank secret on a write
  keeps the stored one.

## API documentation (OpenAPI / Swagger)

The server publishes a complete, machine-readable **OpenAPI 3.0** description of every route and serves an
interactive **Swagger UI** to browse and try it:

| Path | Description |
|---|---|
| `GET /openapi.json` | The OpenAPI 3.0.3 document: info, tag groups, the bearer security scheme, every operation (summary, description, parameters, request body, responses), and reusable component schemas with example values. |
| `GET /swagger` | Swagger UI rendered against `/openapi.json`. |

Both are **unauthenticated** even when a key is configured — the usual expectation for API docs — so a client
can discover the surface before it has a key. Every documented operation still advertises the bearer
requirement, so a client generated from the document sends `Authorization: Bearer <key>` automatically.

## Endpoints

All paths are versioned under `/v3.0/api`.

| Method | Path | Auth | Description |
|---|---|---|---|
| GET | `/openapi.json` | none | OpenAPI 3.0 document describing the whole API (see [API documentation](#api-documentation-openapi--swagger)). |
| GET | `/swagger` | none | Interactive Swagger UI. |
| GET | `/v3.0/api/health` | none | Status, product version, **`apiVersion`** (`3`, the REST API version a client negotiates against), **`features`** (optional capabilities: `ws-tickets`, `config-records`, `endpoint-revisions`, `endpoint-export`), pid, uptime. |
| GET | `/v3.0/api/overview` | key | The dashboard home aggregate: version, uptime, auth state, config directory, counts (endpoints, MCP servers, prompts, subagents, skills, hooks, commands, keybindings, sessions, messages), the default endpoint, recent sessions, derived `Notices`, and `Observability`: `{ "Enabled", "ServiceName", "OtlpEndpoint", "Services": [ { "Kind", "Name", "Url", "Credentials" } ] }` (OpenTelemetry export status and the bundled Grafana/Prometheus/Tempo/Loki URLs with local default credentials, for the External services card; see [TELEMETRY.md](../TELEMETRY.md)). |
| GET | `/v3.0/api/endpoints` | key | Configured endpoints, paged, with every editable field, `id`, and `revision`. **Secrets masked** (`apiKeySet`; header values blank with `valueSet`). |
| POST | `/v3.0/api/endpoints` | key | Create an endpoint (`201`). `409` when the name is in use. |
| GET | `/v3.0/api/endpoints/{id}` | key | One endpoint (by id or name), with an `ETag`. |
| PATCH | `/v3.0/api/endpoints/{id}` | key | Change the fields sent; others keep their values. A blank secret keeps the stored one. Honors `If-Match`. |
| DELETE | `/v3.0/api/endpoints/{id}` | key | Delete an endpoint and return it. Honors `If-Match`. |
| POST | `/v3.0/api/endpoints/{id}/rename` | key | `{ "name" }`: rename, keeping the id and stored secrets. |
| POST | `/v3.0/api/endpoints/{id}/default` | key | Make this the default endpoint (the others are demoted). |
| POST | `/v3.0/api/endpoints/{id}/duplicate` | key | `{ "name"? }`: copy the endpoint, stored secrets included, under a new id (`201`). |
| POST | `/v3.0/api/endpoints/{id}/load` | key | Warm the model (`{ ok, reachable, error }`); `502` when the endpoint cannot be reached. |
| GET | `/v3.0/api/endpoints/{id}/models` | key | Ask the endpoint's backend which models its credentials can use: `{ id, name, adapterType, configuredModel, success, models }`. A backend failure is `502` with the backend's code in `detailCode` (Vertex AI reports `models_not_supported`). |
| POST | `/v3.0/api/endpoints/import` | key | `{ "source": "<endpoint id or name>", "models": [ ... ] }` adds one endpoint per model, each a server-side copy of the source (stored keys carry over), with a unique name. Already-configured models are skipped. `201` with the created endpoints as a page. |
| GET | `/v3.0/api/endpoints/export` | key | `endpoints.json` as stored, secrets masked (`"set"` or `"not set"`), as a download. |
| POST | `/v3.0/api/endpoints/export/unmasked` | key | The same file with secrets in clear, `Cache-Control: no-store`, at most 5 calls a minute per source (`429`), and an audit log line. |
| GET | `/v3.0/api/palettes` | key | Every built-in and custom color palette, fully resolved (paged). |
| POST | `/v3.0/api/palettes` | key | `{ id, name, dark, base, colors }` adds a custom palette (`201`). `colors` maps role names to hex values; roles left out inherit from `base`. `409` for an id in use or a built-in id. |
| GET/PUT/DELETE | `/v3.0/api/palettes/{id}` | key | Read, replace, or delete one palette. Built-ins are read-only (`409` `ProtectedRecord`). Deleting the active palette makes the default active. |
| GET | `/v3.0/api/palettes/active` | key | `{ active, defaultId, cursorBlink }`; `active` is omitted until one is chosen. |
| PUT | `/v3.0/api/palettes/active` | key | `{ "id": "<palette id or system>" }` sets the palette every surface renders with. `404` for an unknown id. |
| GET/POST | `/v3.0/api/mcp-servers` | key | List (paged) or create (`201`) MCP servers. The auth secret is write-only (`authSecretSet`). `409` for a name in use. |
| GET/PUT/DELETE | `/v3.0/api/mcp-servers/{id}` | key | Read, replace, or delete one server (by id or name). A blank `authSecret` keeps the stored one. |
| POST | `/v3.0/api/mcp-servers/{id}/validate` | key | Connect to a saved server, run the MCP handshake, and list its tools. Optional `{ "timeoutSeconds" }` (1 to 120, default 30). |
| POST | `/v3.0/api/mcp-servers/validate` | key | The same for an unsaved definition: `{ "server": { ... } }`. Always `200` with `{ "name", "connected", "method", "toolCount", "tools", "error", "details", "elapsedMs" }`. On failure `error` is the one-line cause (`connection refused by host:port`, `host not found`, `TLS handshake ... failed`, `no response ... within N s`, `HTTP 401 Unauthorized`, `initialize returned JSON-RPC error ...`, or `command 'x' was not found on PATH`), and `details` is the diagnosis: the request URL, HTTP status, `Content-Type`, `Content-Length`, `WWW-Authenticate`, `Retry-After`, `Server`, whether an `Mcp-Session-Id` was issued, the start of the response body, the MCP client's error, and for stdio the resolved command path and the server's stderr. Auth secrets never appear. `400` for an empty or invalid body. |
| GET/POST | `/v3.0/api/prompts` | key | Prompt profiles (name, active, and all three prompt fields: `systemPrompt`, `toolsDisabledPrompt`, `compactionPrompt`), paged; create with `201`. A blank field inherits the built-in default. |
| GET/PUT/DELETE | `/v3.0/api/prompts/{id}` | key | Read, replace, or delete one profile. On replace a `null` (omitted) advanced field preserves the stored value. |
| POST | `/v3.0/api/prompts/{id}/activate` | key | Make this the active profile (exactly one is active). |
| GET | `/v3.0/api/prompts/catalog` | key | The operational prompt catalog: every model-facing prompt grouped by kind, with its coded default, current effective value, required placeholders, `Overridden` flag, and whether it is `Editable`. Returns `{ "items": [ … ] }`. |
| PUT | `/v3.0/api/prompts/catalog` | key | Set or clear one global-scoped override: `{ "key": "<catalog key>", "content": "<text>" }`. A blank/omitted `content` clears the override (restores the default). Rejects an unknown or profile-scoped key (`400`) and an override that drops a required placeholder (`400`). Returns the updated entry. |
| POST | `/v3.0/api/context/file` | key | Build a model-context block from a file: `{ "path", "content", "mode"?, "inlineThresholdBytes"?, "headLines"?, "summaryChunkLines"? }`. A file at or below the inline threshold returns whole; a larger file is **mapped** (a structural outline with line ranges), **summarized** (an iterative map-reduce summary the server runs), or **truncated**, per `mode` (default from settings). Returns `{ "Text", "Mode", "Inlined", "OutlineEntryCount", "FromCache" }`. Lets a thin client offload mapping/summarizing to the server. |
| GET | `/v3.0/api/files/complete?prefix=<text>&workingDirectory=<dir>&max=<n>` | key | Completion for `@` file mentions: project paths matching `prefix` (the text after `@`), best first, relative to `workingDirectory` (default: the server's current directory) with forward slashes; directories end with `/`. Dependency and build folders are never offered. `max` is 1 to 100 (default 20). Returns `{ "WorkingDirectory", "Prefix", "Paths", "Mentions" }`, where `Mentions` are the paths formatted as mentions (quoted when they contain spaces). `400` when the directory does not exist or `max` is out of range. The chat routes resolve `@path` mentions in prompts server-side, so clients only need this for completion. |
| GET | `/v3.0/api/context/instructions?workingDirectory=<dir>` | key | The project instruction files a run in `workingDirectory` (default: the server's current directory) loads into its system prompt: the user-level `MUX.md` in the config directory, then `MUX.md`, `AGENTS.md`, or `CLAUDE.md` (the first found) at each level from the repository root down. Returns `{ "WorkingDirectory", "Enabled", "Sources", "DroppedSources", "TotalBytes", "Truncated", "Text" }`; files beyond `projectInstructionsMaxBytes` are listed in `DroppedSources`, outermost first. `400` when the directory does not exist. |
| GET | `/v3.0/api/memory?workingDirectory=<dir>&query=<words>&name=<name>` | key | The persistent memories visible from a directory (project first, then global, newest first). `query` filters by words; `name` returns one (404 when missing). See [Memory](#memory). |
| POST | `/v3.0/api/memory` | key | Create (201) or update (200) a memory: `{ "Name", "Description", "Content", "Scope", "WorkingDirectory" }`. |
| DELETE | `/v3.0/api/memory?name=<name>&scope=<scope>&workingDirectory=<dir>` | key | Delete a memory and return it (404 when missing). |
| GET | `/v3.0/api/worktrees?workingDirectory=<dir>` | key | The isolated git worktrees mux keeps for subagents and jobs, as `{ Items, Count }` (400 outside git). See [Worktrees](#worktrees). |
| POST | `/v3.0/api/worktrees/prune?workingDirectory=<dir>` | key | Remove unchanged worktrees and forget ones whose folder is gone; returns the names removed. |
| DELETE | `/v3.0/api/worktrees?name=<name>&force=<bool>&keepBranch=<bool>&workingDirectory=<dir>` | key | Remove one worktree (404 when unknown, 409 when it would lose work without `force` or `keepBranch`). |
| GET/POST | `/v3.0/api/subagents` | key | Subagent definitions (including `isolation`: `worktree` or empty), paged; create with `201`. |
| GET/PUT/DELETE | `/v3.0/api/subagents/{id}` | key | Read, replace, or delete one subagent. |
| GET/POST | `/v3.0/api/hooks` | key | Plugin hooks, paged; create with `201`. |
| GET/PUT/DELETE | `/v3.0/api/hooks/{id}` | key | Read, replace, or delete one hook. |
| GET/POST | `/v3.0/api/commands` | key | Plugin custom commands, paged; create with `201`. Names are unique (`409`). |
| GET/PUT/DELETE | `/v3.0/api/commands/{id}` | key | Read, replace, or delete one custom command. |
| GET | `/v3.0/api/keybindings` | key | The recorded overrides as `{ commandId, chord }` items (paged). |
| PUT | `/v3.0/api/keybindings/{commandId}` | key | `{ "chord" }` binds one command; a blank chord unbinds it. An override equal to the default is dropped. |
| DELETE | `/v3.0/api/keybindings/{commandId}` | key | Reset one command to its default (`404` when it has no override). |
| GET | `/v3.0/api/keybindings/commands` | key | Every bindable command: `{ commandId, title, category, defaultChord, effectiveChord, overridden }` items (paged). `effectiveChord` is the override when one is recorded, else the default; null (or omitted) when unbound. |
| GET | `/v3.0/api/trust?workingDirectory=<dir>` | key | Project trust for the project containing `workingDirectory` (the `/trust` command): `{ WorkingDirectory, ProjectRoot, Level }`, `Level` one of `all`, `playbooks`, `ignore`, `unknown`. |
| PUT | `/v3.0/api/trust` | key | `{ "WorkingDirectory", "Level" }` with `all`, `playbooks`, `ignore`, or `reset` (removes the decision). Returns the same shape. `400` for a missing directory or unknown level. Allowed through Mux Cloud. |
| GET | `/v3.0/api/processes` | key | The background processes the model started with `process_start`: `{ Items: [ { Id, Name, Command, WorkingDirectory, ProcessId, StartedUtc, ExitedUtc, Running, ExitCode, StoppedByUser, OutputChars, UnreadChars } ], Count }`. |
| GET | `/v3.0/api/processes/{id}/output?chars=<n>` | key | Recent output: `{ Id, Command, Text, Running, ExitCode }` (`chars` default 4000, at most 200000). `404` for an unknown id. |
| POST | `/v3.0/api/processes/{id}/stop` | key | Stop a process (its whole tree): `{ Id, Text, DroppedChars, Running, ExitCode, … }`. The id `all` stops every running process and returns `{ Stopped }`. |
| DELETE | `/v3.0/api/processes` | key | Remove exited processes: `{ Removed }`. |
| GET | `/v3.0/api/search/settings` | key | Web search settings: `{ enabled, allowFallback, providers: [ { id, name, providerType, endpoint, apiKeySet, enabled, isDefault, timeoutMs } ], providerTypes }`. API keys are never returned. |
| PUT | `/v3.0/api/search/settings` | key | `{ "enabled", "allowFallback" }`. Providers change only through the provider routes. |
| GET/POST | `/v3.0/api/search/providers` | key | Search providers, paged; create with `201`. `apiKey` is write-only. `400` for a blank name or an unknown `providerType` (`tavily`, `you`); `409` for a name in use. |
| GET/PUT/DELETE | `/v3.0/api/search/providers/{id}` | key | Read, replace, or delete one provider (by id or name). A blank `apiKey` keeps the stored key. |
| POST | `/v3.0/api/search/providers/{id}/default` | key | Make this the default provider (the others are demoted). |
| GET | `/v3.0/api/skills` | key | Skills list (name, description, enabled, valid, command count). |
| GET | `/v3.0/api/skills/detail?id=<id>` | key | One skill with its `SKILL.md` body. |
| PUT | `/v3.0/api/skills/enabled` | key | Toggle enablement: `{ "id": "<id>", "enabled": true }`. |
| PUT | `/v3.0/api/skills/category` | key | Set or clear a category override: `{ "id": "<id>", "category": "review" }` (null or blank clears; the value is normalized to kebab-case). Returns the updated skill; 400 for a malformed category, 404 for an unknown skill. Skill DTOs carry `Category`, `CategoryOverridden`, and `FileCategory`. |
| GET | `/v3.0/api/skills/packs` | key | `{ Items, Count }` of the opt-in skill packs: `Id`, `Title`, `Description`, `Category`, `Source`, `License`, `SkillCount`, `InstalledCount`. |
| GET | `/v3.0/api/skills/packs/{id}` | key | One pack with `Skills`: `[ { Id, Description, Category, Installed, FileCount } ]`. 404 for an unknown pack. |
| POST | `/v3.0/api/skills/packs/install` | key | Install a pack, or one skill: `{ "Pack": "marketing", "Skill"?: "seo-audit", "Force"?: false }` → `{ Pack, Installed, Removed, Skipped }` (each skipped entry is `"id: reason"`). A skill of the user's own with the same name is never replaced. 400 for invalid JSON or a missing `Pack`, 404 for an unknown pack or skill. |
| POST | `/v3.0/api/skills/packs/remove` | key | Remove what a pack installed (same body and result). Skills edited since install are skipped unless `Force`; skills the pack did not install are never removed. 400 and 404 as for install. |
| GET | `/v3.0/api/skills/categories` | key | `{ Items, Count, Known }`: the categories in use with skill counts, and the canonical categories to offer when editing. |
| DELETE | `/v3.0/api/skills?id=<id>` | key | Delete a skill folder. |
| POST | `/v3.0/api/skills/expand` | key | Expand typed slash text into the message that runs a skill: `{ "Input": "/code-review main", "WorkingDirectory"? }` → `{ "Matched", "Skill", "Arguments", "Prompt", "IsPlaybook" }`. The skill body becomes the prompt with `$ARGUMENTS` and `$1`..`$9` substituted in prose (never inside code fences); a skill with commands gets a `run_skill` hint. Project skills under `WorkingDirectory` (default: the server's current directory) shadow user skills. `Matched` is `false` when no usable, user-invocable skill has that name; `400` when `Input` is missing or the directory does not exist. The dashboard composer calls this for any `/name` that is not a dashboard command. |
| GET | `/v3.0/api/sessions` | key | Persisted sessions (id, title, endpoint, model, timestamps, `Labels`, `Tags`). |
| POST | `/v3.0/api/sessions/{id}/metadata` | key | Edit a session's labels/tags. Body: `{ "addLabels": ["wip"], "removeLabels": [], "setTags": [{ "key": "env", "value": "prod" }], "removeTagKeys": [] }` — all fields optional. Tag keys are normalized (lowercased, slugified to `[a-z0-9._-]`); labels dedupe case-insensitively. Returns the updated summary. `404` when the id is unknown; `400` when a label/tag fails normalization. |
| GET | `/v3.0/api/sessions/export?id=<id>&format=md\|html` | key | Render a session → `{ "format", "filename", "content" }` for download. |
| DELETE | `/v3.0/api/sessions?id=<id>` | key | Delete a session. |
| POST | `/v3.0/api/sessions/{id}/compact` | key | Compact a saved conversation (the `/compact` command): the model summarizes the older turns and the shorter history is saved. Optional body `{ "Endpoint" }` (default: the session's endpoint, then the default endpoint). Returns `{ Compacted, Message, Endpoint, MessagesBefore, MessagesAfter, EstimatedTokensBefore, EstimatedTokensAfter, ContextWindow }`. `404` unknown session, `409` while a run for the session is in progress, `502` when the model fails. |
| POST | `/v3.0/api/chat` | key | Plain (tool-free) chat completion against a configured endpoint. Body: `{ "endpoint": "<name>", "messages": [{ "role": "user", "content": "…" }] }` → `{ "role": "assistant", "content": "…", "endpoint", "model", "stats": { "ttftMs", "streamingMs", "totalMs", "inputTokens", "outputTokens", "totalTokens" } }`. |
| POST | `/v3.0/api/chat/stream` | key | Agentic run over Server-Sent Events. Event names and payloads match the run's `/v3.0/ws` frames: each event is `event: <eventType>` with camelCase JSON, and run envelopes (`run_started`, `assistant_text`, `assistant_thinking`, `tool_call_proposed`, `tool_call_completed`, `context_compacted`, `task_plan_updated`, `run_completed`, ...) are byte for byte the WebSocket frames. Chat events: `run_accepted` (first, `{ runId, sessionId }`, so the client can cancel via `POST /v3.0/api/runs/{runId}/cancel` or subscribe over the WebSocket), `attachments_resolved` (`{ attached: [ { path, kind, bytes, lines, inlined } ], skipped: [ { path, reason } ], notes, totalBytes }`), `approval_requested` (with `mux serve --allow-tools`; answered by `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`), `ask_user` (only when the request sets `askUser: true`; `kind` is `choice` or `confirm`, a yes/no question whose options are `Yes` and `No`; answered by `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`; times out after 15 minutes), `plan_proposed` (`{ plan, steps, text, executionPrompt }`), and the terminal `turn_completed` (the saved reply and `stats`), `run_canceled`, or `error` (an `ErrorResponse`). The full list is in [WEBSOCKETS_API.md](../WEBSOCKETS_API.md#8a-chat-stream-server-sent-events). Body adds optional `id` (session), `workingDirectory` (the directory tools resolve paths against; it must exist, else `400`; falls back to the session's recorded directory, then the server's). `planMode: true` runs the turn in plan mode (read-only tools only); the client approves the `plan_proposed` plan by sending `executionPrompt` as the next turn without `planMode`. `autoApproveTools: true` runs tools that would raise `approval_requested` without asking; it is honored only when the caller may approve tools (see `GET /v3.0/api/chat/capabilities`), so a request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false still has those tools denied. Persists the turn to the shared session store, and once the conversation passes 250 characters of content replaces the first-prompt title with an AI-generated one (as the desktop does), signalling `transcript_changed`. |
| POST | `/v3.0/api/chat/stream` | key | Agentic run over Server-Sent Events (`run`/`token`/`thinking`/`tool`/`attachments`/`compacted`/`approval`/`ask_user`/`plan`/`done`/`canceled`/`error`). `tool` events carry `{ Id, Name, Status, ElapsedMs, Arguments, Result, ResultTruncated }`: `Arguments` (raw JSON text) on `running`, `Result` (truncated to 8000 characters, like the desktop tool card) on `ok`/`fail`. `attachments` (once, when the prompt had `@path` mentions) is `{ Attached: [ { Path, Kind, Bytes, Lines, Inlined } ], Skipped: [ { Path, Reason } ], Notes, TotalBytes }`. `compacted` (when the run compacts its context) is `{ MessagesBefore, MessagesAfter, EstimatedTokensBefore, EstimatedTokensAfter, SummaryCreated, Strategy, Reason }`. `ask_user` (only when the request sets `askUser: true`; otherwise the model is told no user is available) is `{ RunId, QuestionId, Question, Kind, Options: [ { Label, Description } ], MultiSelect, AllowOther, AllowSkip, TimeoutSeconds }`; answer with `POST /v3.0/api/runs/{runId}/questions/{questionId}/answer`; an unanswered question times out after 15 minutes and the model continues with a default. The first event is `run` (`{ "RunId", "SessionId" }`) so the client can address the run (cancel it via `POST /v3.0/api/runs/{runId}/cancel`, or subscribe over the WebSocket). Body adds optional `id` (session), `workingDirectory` (the directory tools resolve paths against; it must exist, else `400`; falls back to the session's recorded directory, then the server's), and, with `mux serve --allow-tools`, mutating tools raise an `approval` event answered by `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}`. `planMode: true` runs the turn in plan mode (read-only tools only); when the model presents its plan with `exit_plan`, a `plan` event carries `{ plan, steps, text, executionPrompt }` before `done`, and the client approves by sending `executionPrompt` as the next turn without `planMode`. `autoApproveTools: true` runs tools that would raise an `approval` event without asking; it is honored only when the caller may approve tools (see `GET /v3.0/api/chat/capabilities`), so a request relayed through Mux Cloud while `cloud.allowRemoteToolApproval` is false still has those tools denied. Persists the turn to the shared session store, and once the conversation passes 250 characters of content replaces the first-prompt title with an AI-generated one (as the desktop does), signalling `transcript_changed`. |
| POST | `/v3.0/api/runs/{runId}/questions/{questionId}/answer` | key | Answer an `ask_user` question: `{ "answers": [ "<label>" ], "other"?: "<free text>", "skip"?: false }`. A `confirm` question is answered with the label `Yes` or `No` (wire values, never localized). `404` when no question is pending. Questions have no side effects, so they can be answered through Mux Cloud even when `cloud.allowRemoteToolApproval` is false. |
| POST | `/v3.0/api/runs/{runId}/approvals/{toolCallId}` | key | Answer a tool approval: `{ "decision": "y" \| "always" \| "n" }`. `404` when nothing is pending. A relayed call while `cloud.allowRemoteToolApproval` is false is `403` with `reason` `remote_tool_approval_disabled` and `requiredPermission` `cloud.allowRemoteToolApproval`. |
| GET | `/v3.0/api/chat/capabilities` | key | What this caller may do about tool approvals: `{ "ToolApprovals", "AutoApproveTools", "Relayed", "Reason" }`. `Reason` is `remote_approval_off` (relayed while `cloud.allowRemoteToolApproval` is false), `read_only` (the hub has no interactive approvals: no `--allow-tools` and no Mux Cloud connection), or empty. The dashboard uses it to enable its **Auto-approve tools** switch. |
| GET | `/v3.0/api/settings` | key | Editable settings subset, **secrets masked** (`rest.apiKeySet` instead of the key). |
| PUT | `/v3.0/api/settings` | key | Update settings (validated/clamped, written to `settings.json`). The body may name only the fields to change: it is merged onto the current settings (names matched without regard to case, `Rest` and `Cloud` merged field by field), so omitted fields keep their values. The REST API key changes only when a non-blank `rest.apiKey` is supplied. Settings include `SystemPromptPath`, `MaxTokenBudget`, `ContextWindowSafetyMarginPercent`, `TokenEstimationRatio`, `SkillRefreshIntervalSeconds`, `SkillsDirectory`, and `TelemetryEnabled`. |
| | | | **Settings surface.** `GET /v3.0/api/settings` reads the settings (masked), `GET /v3.0/api/settings/fields` describes every administrable field, and `PATCH /v3.0/api/settings` is the validated write: every field is checked first and the reply lists per-field errors (`400 ValidationFailed` with `errors`), unknown and read-only fields included. `PUT` stays for 3.0 as the lenient merge the current dashboard and VS Code send (whole objects with display-only fields that `PATCH` refuses); it is audited like `PATCH` and is to be removed when those clients move to `PATCH` (phase 4). |
| GET | `/v3.0/api/usage/summary` | key | Window KPI summary. Query: `from`/`to` (epoch ms) or `range=hour\|day\|week\|month\|quarter\|year\|all` (quarter = 91 days, year = 52 weeks, all = no window), plus `endpoint`, `model`, `callKind`, `session`, `label` (comma-separated), `tag` (comma-separated `key:value`). Label/tag filters resolve to the sessions carrying them (query-time join) and compose with AND. Returns `{ FromUnixMs, ToUnixMs, Metrics }`. |
| GET | `/v3.0/api/usage/timeseries` | key | Dense, evenly-spaced series for charting. Granularity is derived from the range — hour = 60×1-min, day = 96×15-min, week = 84×2-hour, month = 60×12-hour, quarter = 91×1-day, year = 52×1-week, all = from the oldest matching event to now in about 90 buckets of a nice width (1 min up to 1 week; the day grid when there are no events) — and empty slices are zero-filled. Explicit `from`/`to` get about 90 buckets. Each bucket's `Calls` and `Errors` drive the calls-by-outcome chart. Returns `{ Items: [ { BucketStartUnixMs, Metrics } ], Count }`. |
| GET | `/v3.0/api/usage/timeseries/split` | key | The same buckets split by `dimension=model\|endpoint\|provider\|command\|callkind` (default `model`): one series per value, ranked by total tokens over the window, keeping the top `top` values (1–20, default 6) and folding the rest into one series keyed `Other` (`IsOther: true`; only when at least two values would be folded). Series stack to the totals. Buckets carry totals and timing means, not percentiles. `label`/`tag` (a session can carry several) and unknown dimensions return 400. Returns `{ Items: [ { Key, IsOther, Buckets: [ { BucketStartUnixMs, Metrics } ] } ], Count }`. |
| GET | `/v3.0/api/usage/heatmap` | key | Token heatmap in the viewer's local time: `range` (as above) and `tzOffsetMinutes` (JavaScript's `new Date().getTimezoneOffset()`, clamped to ±840), plus the usual filters. Time runs along the x-axis (`Columns`) and the steps within each period down the y-axis (`Rows`): hour 12 five-minute columns × 5 minutes; day 24 hours × 4 quarter-hours; week 7 days × 12 two-hour steps; month a calendar of 14 half-day columns (Mon AM … Sun PM) × 5 or 6 Monday-start weeks (6 when the last 30 days need it); quarter 13 Monday-start weeks × 7 weekdays; year 52 or 53 weeks × 7 weekdays of daily cells; all sized from the data span. Returns `{ Layout, TotalTokens: [ … ], Calls: [ … ] }` with one value per cell in display order (row by row); `Layout` carries `Rows`, `Columns`, `CellCount`, `BucketMs`, `ColumnUnit`, `ColumnKind`, `RowKind`, `ColumnTimesUnixMs`, `RowTimesUnixMs`, `ColumnLabels`, `ColumnLabelAnchors`, `RowLabels`, `CellStartsUnixMs`, `OutsideWindow` (cells before the window or after now), `WindowFromUnixMs`, `ColumnGroup`, and `Caption`. |
| GET | `/v3.0/api/usage/errors` | key | Failed calls in the window counted by error code, most frequent first; failures with no recorded code count as `unknown`. Same window filters. Returns `{ Items: [ { ErrorCode, Count } ], Count }`. |
| GET | `/v3.0/api/usage/breakdown` | key | Totals grouped by `dimension=model\|endpoint\|provider\|command\|callkind\|label\|tag`, sorted by cost. For `label`/`tag`, a session contributes to every label/tag it carries, so per-value totals can exceed the grand total (intentional fan-out). Returns `{ Items: [ { Dimension, Value, Metrics } ], Count }`. |
| GET | `/v3.0/api/usage/events` | key | Paginated raw call history (newest first). Query: window filters + `success`, `page`, `pageSize`. Returns `{ Items: [ … per-call rows with CostUsd and AppliedReasoningEffort (the effort value actually sent, or null) … ], TotalCount, PageNumber, PageSize }`. |
| DELETE | `/v3.0/api/usage/events?id=<id>` | key | Delete one recorded call by its row id. Returns `{ Deleted: <count> }`. |
| GET | `/v3.0/api/usage/filters` | key | Distinct `Endpoints`/`Models`/`Labels`/`Tags` for filter controls plus `{ Enabled }` (false when telemetry is off). |
| GET | `/v3.0/api/pricing/models` | key | The model pricing table from `pricing.json`: `{ modelId, inputPerMTok, cachedInputPerMTok, outputPerMTok }` items (paged; `sortBy=modelId`). |
| GET/PUT/DELETE | `/v3.0/api/pricing/models/{modelId}` | key | Read, set, or remove one model's prices (per million tokens). Negative prices are `400`. |
| GET | `/v3.0/api/runs` | key | List active and recently-finished runs as summaries (most-recently-started first). Returns `{ Items: [ { RunId, SessionId, EndpointName, Model, Status, IsTerminal, StartedUtc, CompletedUtc, PendingApprovalCount, PendingQuestionCount, PendingQuestions } ], Count }`. `PendingQuestions` lists each waiting `ask_user` question as `{ QuestionId, Question, Kind, Options: [ { Label, Description } ], MultiSelect }`, oldest first. Terminal runs are retained ~5 minutes for inspection, then evicted. |
| GET | `/v3.0/api/runs/{runId}` | key | Inspect one run: `{ RunId, SessionId, EndpointName, Model, Status, IsTerminal, StartedUtc, CompletedUtc, IterationsCompleted, ToolCallCount, ErrorCount, InputTokens, OutputTokens, TotalTokens, FinalEstimatedTokens, CurrentToolName, LastError, TotalTaskCount, CompletedTaskCount, Tasks: [ { Id, Title, Status } ], PendingApprovalCount, PendingQuestionCount, PendingQuestions }` (`PendingQuestions` as in the run list). `Status` is `running`, `awaiting_approval`, `completed`, `failed`, or `canceled`, and reads `awaiting_approval` while an approval or a question is pending. `404` when the run is unknown or evicted. |
| POST | `/v3.0/api/runs/{runId}/cancel` | key | Cooperatively cancel a run (trips its cancellation token; publishes a terminal `run_completed` with status `canceled` to stream subscribers). `200` `{ Ok, RunId, Status }` on success; `404` when the run is unknown or already finished. |
| GET | `/dashboard` | none¹ | The web dashboard (HTML). |
| GET | `/v3.0/ws` | key or ticket² | Live per-run event stream: subscribe by run or session id and replay + tail the canonical event envelope. See [WebSocket](#websocket). |

¹ The dashboard page is served without authentication and carries no secret; it signs in as described under
[Authentication](#authentication).

² The WebSocket upgrade must carry `Authorization: Bearer <key>` (native clients) or a single-use
`?ticket=<ticket>` from `POST /v3.0/api/ws-tickets` (browsers, which cannot set headers on a WebSocket). The key
is never accepted in the URL. An unauthenticated upgrade receives a single `error` frame and is closed.

## Prompt management

Every string the model reads is addressable in one of two places:

- **Prompt profiles** (`/v3.0/api/prompts`) hold the switchable persona prompts — `systemPrompt`,
  `toolsDisabledPrompt`, and `compactionPrompt`. Exactly one profile is active; a blank field inherits the
  built-in default. All three are editable over REST (earlier releases exposed only `systemPrompt`).
- **The operational prompt catalog** (`/v3.0/api/prompts/catalog`) is a single, code-defined inventory of
  every other model-facing prompt, grouped by *kind*: `compaction`, `task-planning`, `title-generation`,
  `tool-section`, `tool-description`, `tool-result`, and `diagnostics`. Each entry ships with a sensible coded
  default, so the catalog is fully populated out of the box. A user override for a global-scoped entry is
  stored in the `operational` map of `~/.mux/prompts.json`; an absent key resolves to the default.

Set an override with `PUT /v3.0/api/prompts/catalog` (`{ "key", "content" }`); clear it (restore the default)
by sending blank `content`. Overrides are validated: an override that drops a placeholder the prompt requires
(for example `{ToolName}` in `result.unknown_tool`, or `{OperatingSystem}`/`{Shell}`/`{ShellArgsHint}` in
`tool.run_process`) is rejected with `400`. Subagent personas are not in the catalog — they keep their own
home in `subagents.json` and are edited through `/v3.0/api/subagents`.

## Large-file context

Instead of truncating a large file (or, for the agent's own `read_file` tool, refusing it outright), mux turns
it into a navigable block. The behavior is a `context` settings group in `settings.json` (also editable on
every Settings page):

- `largeFileMode` — `map` (default), `summarize`, or `truncate`. **Map** emits a structural outline with line
  ranges plus the first lines, so the model can pull an exact range with `read_file(offset, limit)` — ground
  truth, instant, and free. **Summarize** runs an iterative map-reduce and emits a dense summary that still
  carries line-range pointers. **Truncate** keeps the strict head-slice / refusal for anyone who wants the cap.
- `inlineThresholdBytes` — files at or below this size inline whole (default 64 KiB).
- `summaryChunkLines` — lines per chunk when summarizing (default 400).
- `summaryCacheEnabled` / `summaryCacheRetentionDays` — summaries are cached on disk, content-addressed by
  hash (so an edit misses automatically), under `~/.mux/cache/file-summaries/`, and a periodic pass evicts
  entries older than the retention window (default 7 days).

The agent's `read_file` tool applies the same setting: a file over its inline cap returns a structural map
(default) rather than a `file_too_large` refusal, while an explicit `offset`/`limit` still pages the exact
range the map points at. Summarizing needs a model call, so the tool itself maps; a thin client asks the
server to summarize via `POST /v3.0/api/context/file`, which runs the summarizer and serves the cache.

## Memory

`GET /v3.0/api/memory?workingDirectory=<dir>` lists the persistent memories visible from a directory: its project's
memories, then the global ones, newest first within each, as `{ WorkingDirectory, ProjectKey, Enabled, Memories }`.
Add `query=<words>` to keep only memories that contain every word, or `name=<name>` for one memory (404 when there
is none). `POST /v3.0/api/memory` with `{ Name, Description, Content, Scope, WorkingDirectory }` creates a memory
(201) or updates the one with the same name (200); `Scope` is `project` (default) or `global`.
`DELETE /v3.0/api/memory?name=<name>&scope=<scope>&workingDirectory=<dir>` deletes one and returns it (404 when it
does not exist). A `workingDirectory` that does not exist is a 400. These read and write the same files as the
terminal, the desktop app, `mux memory`, and the model's `remember` tool.

## Worktrees

`GET /v3.0/api/worktrees?workingDirectory=<dir>` lists the isolated git worktrees mux created for subagents and jobs
in the repository containing `<dir>` (under `.git/mux-worktrees`), as `{ Items, Count }`. Each item has `Name`,
`Path`, `Branch` (`mux/...`), `Head`, `BaseCommit`, `Kind`, `CreatedUtc`, `Exists`, `Dirty`, and `CommitsAhead`.
`POST /v3.0/api/worktrees/prune` removes the ones with no commits and no uncommitted changes (and forgets
registrations whose folder is gone) and returns the names removed. `DELETE /v3.0/api/worktrees?name=<name>` removes
one by name, branch, or path; it answers 409 rather than lose uncommitted changes or unmerged commits, unless
`force=true` (discard) or `keepBranch=true` (remove the folder, keep the branch). A directory outside git is a 400 and
an unknown name a 404. These are the same operations as `mux worktree` and `/worktrees`.

## Web dashboard

`GET /dashboard` serves a self-contained single-page dashboard (no external assets — CSS/JS/logos are
inlined). Links can open a specific place: `/dashboard?session=<id>` or `/dashboard#session=<id>` opens that
conversation in Chat (an unknown id leaves the normal view), and `/dashboard#settings` (or any other view name)
opens that view. Mux Cloud uses the session link to open a machine's conversation. It provides:

- **Chat** — chat over any configured endpoint (endpoint picker, message bubbles, markdown + code blocks,
  new-chat), with a per-message **(i)** hover showing time-to-first-token, streaming time, and token counts.
  Backed by `POST /v3.0/api/chat`.
- **Configuration** — full-width management tables with custom modal add/edit forms and icon row actions
  (no browser dialogs) for **Endpoints, MCP Servers, Prompts, Subagents, Hooks & custom commands, Keybindings,
  and Skills** (enable/disable/view/delete). Secrets are never shown; leave a secret blank to keep it. Backed
  by the CRUD routes above. An MCP server's row menu has **Validate**, which calls
  `POST /v3.0/api/mcp-servers/{id}/validate` and shows the tools, or the failure cause and full diagnosis with a
  **Copy details** button.
- **Sessions** — browse saved sessions, export any to HTML/Markdown (client-side download), or delete.
- **Settings** — a form-based editor over `settings.json` (agent, context, features, REST server) with masked
  secrets and per-group "restart required" hints. Backed by `GET`/`PUT /v3.0/api/settings`.
- **Usage** — calls by outcome (with failure reasons), tokens by type, tokens, calls, or cost by model,
  endpoint, provider, or call kind, cost, latency, TTFT, streaming-time, and throughput box plots, usage by dimension, and a token
  heatmap on a labelled local-time grid, over selectable ranges (hour/day/week/month/quarter/year/all) with
  endpoint/model/label/tag filters, a KPI strip, and inline SVG charts that switch between bars and lines and
  export as CSV or PNG. Clicking a column filters the paginated per-call history table
  to that bucket. Backed by the `GET /v3.0/api/usage/*` routes.
- **Pricing** — a form-based editor over `pricing.json` (per-model input/cached/output rates in USD per
  million tokens) used to derive usage cost. Backed by `/v3.0/api/pricing/models`.
- **Server Info** — health/version/uptime and the configured endpoints.
- Color palettes shared with every surface: the top-bar palette button opens a picker with previews of all
  fourteen built-ins and your custom palettes, plus a form for creating or editing one with color pickers.

The usage routes read a shared local SQLite database (`~/.mux/usage.db`) written by every mux instance on
the machine, so the dashboard reflects CLI activity too. When telemetry is disabled the query routes return
empty results with `Enabled: false`. Every usage `Metrics` object carries: `Calls`, `Errors`, `ErrorRate`,
`InputTokens`, `CachedTokens`, `OutputTokens`, `TotalTokens`, `CostUsd`, `CacheHitRate`, `AvgTtftMs`,
`P50/P95/P99TtftMs`, `AvgTotalMs`, `P50/P95/P99TotalMs`, `AvgStreamMs`, and `AvgTokensPerSec`.

Open it from the tray agent (**Launch Dashboard**), the desktop app, or `mux serve --open`, which sign it in with a
one-time code; or open `http://127.0.0.1:<port>/dashboard` and enter the API key.

### Postman collection

A documented Postman collection covering the full API surface lives at
`assets/postman/mux.postman_collection.json`, with a companion environment at
`assets/postman/mux.postman_environment.json`. Import both, set the `baseUrl` and `apiKey` variables
(the key is `rest.apiKey` in settings.json), and the collection-level bearer auth applies
the key to every request except Health. Requests are grouped into folders by resource, each with
collection-, folder-, and request-level documentation and example bodies.

### Examples

```bash
# Health (no auth)
curl http://127.0.0.1:8710/v3.0/api/health

# Endpoints (authenticated)
curl -H "Authorization: Bearer <key>" http://127.0.0.1:8710/v3.0/api/endpoints

# Sessions
curl -H "Authorization: Bearer <key>" http://127.0.0.1:8710/v3.0/api/sessions
```

Health response:

```json
{ "Status": "healthy", "Product": "mux", "Version": "1.5.0", "Pid": 12345,
  "StartedUtc": "2026-09-07T17:00:00Z", "Uptime": "0.00:01:23", "TimestampUtc": "2026-09-07T17:01:23Z" }
```

## WebSocket

The WebSocket endpoint `/v3.0/ws` (run streaming and mirroring, session and list notifications, tool approvals,
and the producer `publish` path) is documented in full in [WEBSOCKETS_API.md](../WEBSOCKETS_API.md). Tool approvals
are emitted on the run stream as `approval_requested` and `approval_resolved` frames, and an `approve` frame
resolves the run named by its `runId`.

## Workspaces

`GET /v3.0/api/workspaces` suggests working directories for a new conversation: the directories recent sessions ran
in (most recently used first, each with `Path`, `Name`, `Source: "recent"`, `LastUsedUtc`, `SessionCount`), then the
user's home directory (`Source: "home"`). Any existing directory can be passed as `WorkingDirectory` to
`POST /v3.0/api/chat/stream`; a directory that does not exist returns 400. An open conversation keeps the directory
it started in. `GET /v3.0/api/sessions` and `GET /v3.0/api/sessions/detail` include each session's
`WorkingDirectory` (empty when none was recorded).

## Mux Cloud

| Route | Purpose |
|---|---|
| `GET /v3.0/api/cloud/status` | The machine's Mux Cloud status: `State` and `StateName` (both the enum name: `Disabled`, `Connecting`, `Connected`, `Reconnecting`, `SignedOut`, `Revoked`), `StateKey` (what users see: `not_signed_in`, `off`, `connecting`, `connected`, `reconnecting`, `signed_out`, `removed`), `StateLabel` (English label for `StateKey`), `Reason` (English, with detail), `ReasonCode` (stable code for `Reason`, or empty: `not_signed_in`, `turned_off`, `agent_not_running`, `another_process`, `not_hosted_here`, `clock_skew`, `credential_rejected`, `removed`, `upgrade_required`, `unreachable`, `connection_dropped`, `heartbeat_timeout`, `replaced`, `server_restarting`, `rate_limited`, `handshake_rejected`), `ServerUrl`, `MachineId`, `MachineName`, `AccountEmail`, `AllowRemoteToolApproval`, `HostedHere`, `ConnectionId`, `ConnectedUtc`, `LatencyMs`, `RetryInSeconds`. |
| `POST /v3.0/api/cloud/login` | Accepted only from a direct caller on this machine (a loopback source, not relayed through Mux Cloud), because it takes the account password; anyone else gets 403. Repeated wrong passwords are rate limited (429). Body `{ "Email", "Password", "ServerUrl"?, "MachineName"? }`. Exchanges the credentials for a machine credential (the password is sent to Mux Cloud once and never stored), connects, and returns the status. 400 for a missing field or a refusal, 401 for wrong credentials, 502 when Mux Cloud cannot be reached. |
| `POST /v3.0/api/cloud/logout` | Signs the machine out of Mux Cloud first (best effort: the cloud revokes it, see the cloud's `POST /v3.0/api/machines/sign-out`), then deletes the machine credential, turns the connection off, and returns the status. The local sign-out happens even when the cloud cannot be reached. |

`GET /v3.0/api/settings` includes a `Cloud` block (`Enabled`, `ServerUrl`, `MachineName`, `MachineId`,
`AccountEmail`, `MachineSecretSet`, `AllowRemoteToolApproval`, `HeartbeatSeconds`, `ReconnectMaxDelaySeconds`,
`AllowInvalidCertificates`). The machine secret is never returned. `PUT /v3.0/api/settings` applies every field
except the credential.

### Relayed requests

Requests that arrive through the Mux Cloud tunnel are forwarded to this API by the machine itself, with the local
API key and two headers:

| Header | Value | Effect |
|---|---|---|
| `X-Mux-Relay` | `cloud` | The request came through Mux Cloud. The forwarder's bearer key authenticates it, so the dashboard needs no sign-in. `POST /v3.0/api/cloud/login` refuses it. When `cloud.allowRemoteToolApproval` is false, chat runs deny tools that would prompt, and `POST /v3.0/api/runs/{runId}/approvals/{toolCallId}` and WebSocket `approve` frames return 403 / `forbidden`. `autoApproveTools` on a relayed chat run is ignored in that case. |
| `X-Mux-Base-Path` | `/m/{machineId}` | The dashboard builds every API and WebSocket URL under this prefix so they route back through the cloud. Only letters, digits, `_`, `-`, and `/` are accepted. |

Everything else behaves exactly as for a local caller. The forwarder drops any `Authorization`, `Cookie`, and relay
headers the remote browser sent before adding its own.

## Security posture

- **Loopback + key, always.** The server never runs without its key. The dashboard page carries no secret,
  `Host` is validated against DNS rebinding, and CORS is closed unless `allowedOrigins` lists an origin.
- **Secrets are never surfaced.** Endpoint responses project a whitelist of fields; API keys, headers, and
  credentials are excluded.
- **Loopback by default.** The server listens only while the tray agent or `mux serve` runs, on `127.0.0.1`
  unless you change `hostname`. Set `MUX_AGENT_AUTOSTART=0` to stop the terminal UI and desktop app from
  starting the agent.

## Conformance

The AUTHENTICATION.md applicability record (what applies to a single-user local server, what does not, and why)
is in [CONFORMANCE.md](CONFORMANCE.md).

Conforms to the Watson 7 hosting rules in `agents/requirements/BACKEND_ARCHITECTURE.md`: `WebserverSettings`
+ `Webserver`, per-feature route registrar classes, required `Preflight` + `PostRouting` (CORS + logging),
`127.0.0.1` pinned, versioned `/v3.0/api` paths, explicit status codes, typed DTOs, thin entry point with an
instance host (`MuxServer`), strict C# style, and env-overridable settings.

Justified single-user deviations: **no multi-tenancy / tenant `RequestContext`** (mux is single-user local;
auth is one local key), **one local database** (`requests.db` holds request history and the audit log; everything
else stays in mux's existing files), and **no dashboard** (the tray agent is the operator
surface). The server publishes a full **OpenAPI 3.0** document and Swagger UI (Watson's `UseOpenApi`); further
run-driving routes are documented follow-ups.

## Request history

Every call to `/v3.0/api/*` except the health probe is recorded in `requests.db` (SQLite, in the configuration
directory) after its response is sent: method, path, query, status, duration, sizes, source address, scheme
(`bearer`, `session`, `ticket`, `none`), whether it came through Mux Cloud, request and response headers, and the
bodies up to `rest.requestHistory.maxBodyBytes`. Credentials never reach the database: `Authorization`, `Cookie`,
`Set-Cookie`, and headers whose names contain `token`, `secret`, or `api-key` read `(redacted)`, and the `ticket`,
`apiKey`, `key`, `token`, `code`, `password`, and `secret` query parameters are redacted in place. Bodies are never
kept for sign-in (`/session`), Mux Cloud sign-in (`/cloud/login`), WebSocket tickets, bootstrap codes, endpoint sync,
unmasked endpoint export, settings writes, conversation routes (`/chat`, `/sessions`, `/runs`), or the request
history and audit routes themselves; those entries say `bodiesExcluded: true`. Streamed responses (chat) keep no
response body. Turn recording off with `rest.requestHistory.enabled: false`.

| Method | Path | Notes |
|---|---|---|
| GET | `/v3.0/api/request-history` | Page of entries without headers or bodies, newest first. Filters: `method`, `statusCode`, `statusMin`, `statusMax`, `failed` (`true` for 400 and above), `pathContains`, `requestId`, `isRelayed`, `minDurationMs`, `maxDurationMs`, `fromUtc`, `toUtc`. Sort: `sortBy` = `createdUtc`, `durationMs`, `statusCode`, `method`, or `path`; `sortDir` = `asc` or `desc`. Paging: `pageNumber`, `pageSize` (1-1000, default 25). |
| GET | `/v3.0/api/request-history/summary` | Success and failure counts and mean duration per bucket: `fromUtc`, `toUtc` (default the last 24 hours), `bucketMinutes` (1-10080, default 60, at most 2000 buckets). Every bucket of the range is returned, empty ones included. |
| GET | `/v3.0/api/request-history/{id}` | One entry with headers and bodies; `404` `NotFound` when unknown. |
| DELETE | `/v3.0/api/request-history/{id}` | Delete one entry: `204`, or `404`. |
| DELETE | `/v3.0/api/request-history` | Delete every entry matching the list filters (`olderThanUtc` is accepted for `toUtc`); returns `{ "deletedCount": 12 }`. |

```json
{
  "items": [
    { "id": "rqh_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", "requestId": "req_9f2c4b7a1d3e5f60", "method": "GET", "path": "/v3.0/api/endpoints",
      "query": "", "statusCode": 200, "durationMs": 3.2, "requestBytes": 0, "responseBytes": 812, "sourceIp": "127.0.0.1",
      "userAgent": "mux-vscode/3.0.0", "authScheme": "bearer", "isRelayed": false, "requestBodyTruncated": false,
      "responseBodyTruncated": false, "bodiesExcluded": false, "createdUtc": "2026-12-03T17:00:00.000Z" }
  ],
  "pageNumber": 1, "pageSize": 25, "totalCount": 1, "totalPages": 1
}
```

## Audit log

Security-relevant events are recorded in the `audit_records` table of `requests.db` and kept for 90 days:

| `eventType` | When |
|---|---|
| `auth.sign_in`, `auth.sign_out` | `POST` and `DELETE /v3.0/api/session` (`success` or `failure`) |
| `auth.failure` | Any `401` (`reason` `missing_credential` or `invalid_credential`) |
| `auth.rate_limited` | A `429` after repeated failures from one address |
| `auth.websocket_denied` | A refused `/v3.0/ws` upgrade (closed with `1008`) |
| `access.denied` | Any `403`, for example a refused CORS preflight |
| `auth.key_changed` | `rest.apiKey` changed through `PATCH` or `PUT /v3.0/api/settings` |
| `settings.update` | `PATCH /v3.0/api/settings` changed settings (`detail` lists the paths, never the values), or `PUT /v3.0/api/settings` saved them (`detail` names the route) |
| `server.restart` | `POST /v3.0/api/restart` was accepted |
| `cloud.sign_in`, `cloud.sign_out` | `POST /v3.0/api/cloud/login` and `/logout` |
| `sync.unlock` | `POST /v3.0/api/endpoint-sync/unlock` (`sync.enable`, `sync.disable`, and `sync.reset` are reserved for the endpoint sync routes) |
| `endpoints.export_unmasked` | `POST /v3.0/api/endpoints/export/unmasked` exported the endpoints with secrets in clear; `detail` is the endpoint count |
| `audit.delete` | Audit records were deleted |

Each record carries `result` (`success`, `failure`, or `denied`), `reason`, `requestId`, `traceId`, `principal`
(`local-user` or `anonymous`), `authScheme`, `isRelayed`, `method`, `path`, `sourceIp`, `statusCode`, `resource`,
`detail`, and `createdUtc`. Credentials and setting values are never recorded. Denials (401, 403, 429, refused
WebSockets) are capped at 30 records per source address per minute.

| Method | Path | Notes |
|---|---|---|
| GET | `/v3.0/api/audit` | Page of records, newest first. Filters: `eventType` (exact, or a prefix ending in `.` such as `auth.`), `result`, `sourceIp`, `requestId`, `isRelayed`, `fromUtc`, `toUtc`. Sort: `createdUtc`, `eventType`, `result`, `statusCode`. Paging as above. |
| GET | `/v3.0/api/audit/{id}` | One record, or `404`. |
| DELETE | `/v3.0/api/audit/{id}` | Delete one record: `204`, or `404`. Audited. |
| DELETE | `/v3.0/api/audit` | Delete every record matching the filters; returns `{ "deletedCount": n }`. Audited. |

## Settings administration

| Method | Path | Notes |
|---|---|---|
| GET | `/v3.0/api/settings/fields` | Every administrable setting with metadata: `path` (the `settings.json` path, for example `rest.port`), `section`, `type` (`string`, `integer`, `number`, `boolean`, `enum`, `stringList`), `applyMode` (`live` or `restart`), `restartRequired`, `pendingRestart`, `secret` and `secretSet`, `value` (in effect, environment overrides applied, secrets read `(set)` or `(not set)`), `default`, `minimum`, `maximum`, `allowedValues`, `format`, `environmentVariable`, `envOverridden`, and `description`. Also `restartAvailable` and `pendingRestart` (paths saved since start that wait for a restart). |
| PATCH | `/v3.0/api/settings` | A partial `settings.json`-shaped object, for example `{ "rest": { "requestHistory": { "retentionDays": 14 } } }`. Every field is validated before anything is saved; invalid input is `400` with `code` `ValidationFailed` (or `BadRequest` for one field) and one `errors` entry per field: `UnknownSetting`, `InvalidType`, `OutOfRange`, `InvalidValue`, `Required`, `ReadOnly` (the Mux Cloud credential changes only by signing in or out), or `EnvironmentOverridden` (the field is set by its environment variable). A secret sent back as its mask or `null` keeps the stored value. Returns `changed`, `restartRequired` (the changed paths that wait for a restart), and the field list. Changes are audited as `settings.update`. `409` `SettingsNotWritable` when `settings.json` cannot be written. |
| POST | `/v3.0/api/restart` | Restart the server to apply saved changes: `202` with `{ "accepted": true, "pendingRestart": [ ... ] }`, after which `mux serve`, the tray agent, or the desktop app stops and starts its server with the saved settings. `409` `RestartUnavailable` when the host cannot restart it (an embedding application that did not subscribe to `ServerAdministration.RestartRequested`). Audited as `server.restart`. |

## Planned (not yet implemented)

- Per-id session read/delete and run-driving `POST /sessions` / `POST /sessions/{id}/messages`.
- A task-state route beyond `GET /v3.0/api/runs/{runId}` (for example historical/persisted run state).
- Generated client SDKs from the OpenAPI document (the OpenAPI 3.0 document + Swagger UI now ship at
  `/openapi.json` and `/swagger`).

### Approval countdown settings (1.6.0)

Settings DTOs expose `ToolAutoApproveSeconds` (integer, default `0`). Endpoint DTOs
expose the same field as a nullable integer: omitted/null inherits global settings,
`0` disables the countdown, and a positive number overrides the global delay.
Configuration files use the camel-case property `toolAutoApproveSeconds`.

When interactive web tools are enabled, each `approval_requested` event includes the
resolved `toolAutoApproveSeconds`, alongside `runId`, `toolCallId`, `toolName`, and
`arguments`. Dashboard and VS Code clients show the countdown while the prompt is
visible and post the ordinary approval decision on expiry. Zero never auto-approves.
The server does not run a timer after a client disconnects. Custom clients may
require a manual decision regardless of this advisory countdown. Cancelling the
run resolves its pending approvals as denied.
