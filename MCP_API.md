# mux MCP API

`mux mcp serve` runs mux as a [Model Context Protocol](https://modelcontextprotocol.io) server, so Claude Code,
Codex, an editor, or another mux can hand it a task. This is the reference for its transports, tools, arguments,
results, and errors. The local REST API is in [docs/REST_API.md](docs/REST_API.md) and the WebSocket in
[WEBSOCKETS_API.md](WEBSOCKETS_API.md); setting mux up as a client of other MCP servers is in
[docs/USAGE.md](docs/USAGE.md).

The server is built on Voltaic, the MCP library mux also uses as a client. It is a separate process from
`mux serve` and the tray agent: it reads the same configuration directory (endpoints, settings, sessions, skills)
but does not need the local REST server to run.

## 1. Starting the server

```bash
mux mcp serve                                            # stdio, approval ceiling deny
mux mcp serve --approval-policy auto-safe -e qwen-local  # stdio, safe tools allowed, default endpoint
mux mcp serve --allow-skills -w ~/src/app                # expose run_skill; default working directory
mux mcp serve --http 8811 --host 127.0.0.1               # Streamable HTTP at http://127.0.0.1:8811/mcp
mux mcp serve --http 8811 --host 127.0.0.1 --api-key "$MUX_MCP_KEY"
```

| Option | Default | Description |
| --- | --- | --- |
| `--http <port>` | off (stdio) | Serve Streamable HTTP on this port instead of stdio. |
| `--host <name>` | `localhost` | The host name to bind with `--http`. Pass `--host 127.0.0.1` so IPv4 loopback clients can connect; on some systems `localhost` binds only `::1`. A host that is not loopback and has no key prints a warning. |
| `--api-key <key>` | the `mcpServeApiKey` setting, else none | With `--http`, every request must send `Authorization: Bearer <key>`. Ignored over stdio. |
| `--approval-policy <policy>` | `deny` | The approval ceiling for `run`: `deny`, `auto-safe`, or `auto`. `ask` is refused because no person is attached. |
| `--yolo` | off | Same as `--approval-policy auto`. |
| `-e`, `--endpoint <name>` | the default endpoint | The endpoint `run` uses when the call names none. |
| `-w`, `--working-directory <dir>` | the current directory | The directory tools resolve relative paths against. Must exist. |
| `--allow-skills` | off | Register `run_skill`. |
| `--allow-bash` | off | Register `bash`. |
| `--bash-path <path>` | discovered | The Bash executable for `bash` (Git Bash on Windows). |
| `--allow-powershell` | off | Register `powershell`. |
| `--powershell-path <path>` | discovered | The PowerShell executable for `powershell`. |
| `--log-messages` | off | Over stdio, log every protocol message in full to stderr instead of one-line summaries. |
| `--config-dir <dir>` | `~/.mux` | The configuration directory (as for every mux command). |

An unknown option or a missing value prints the usage to stderr and exits with code `2`. A server that fails to start
exits with code `1`; a server stopped with `Ctrl+C` exits with `0`. The status lines go to stderr:

```text
mux MCP server: tools run, list_sessions, get_session, list_endpoints, list_skills; approval ceiling deny.
Listening on http://127.0.0.1:8811/mcp. Press Ctrl+C to stop.
```

### Registering it with a client

```bash
claude mcp add mux -- mux mcp serve --approval-policy auto-safe
```

```toml
# ~/.codex/config.toml
[mcp_servers.mux]
command = "mux"
args = ["mcp", "serve", "--approval-policy", "auto-safe"]
```

```json
{ "servers": [ { "name": "mux-reviewer", "transport": "stdio", "command": "mux", "args": ["mcp", "serve", "--endpoint", "big-model"] } ] }
```

To serve a source checkout, register `scripts/<os>/run-mcp-server.sh` (`macos`, `linux`, `windows`, `wsl`, or `wsl2`)
in place of `mux`; it builds quietly and then runs `mux mcp serve` with the arguments given.

## 2. Transports

### stdio

The default, for clients that launch the server. Messages are newline-delimited JSON-RPC 2.0 on stdin and stdout.
While the server runs, everything mux would print goes to stderr, so nothing corrupts the protocol stream. The
server stops when stdin closes.

Voltaic logs every message to stderr, and MCP clients keep that log. mux shortens those lines to the method, request
id, and size, so prompts and answers stay out of client logs; `--log-messages` restores the full log:

```text
[16:25:18.907Z] Received: tools/call (id 3, 106 bytes)
[16:25:18.914Z] Sent: response (id 3, 99 bytes)
```

### Streamable HTTP

With `--http <port>`, the server answers MCP Streamable HTTP at `http://<host>:<port>/mcp`.

1. `POST /mcp` with the `initialize` request. The response carries an `MCP-Session-Id` header.
2. Send every later request as `POST /mcp` with that `MCP-Session-Id` header and
   `Accept: application/json, text/event-stream`.
3. With a key configured, every request carries `Authorization: Bearer <key>`. The key is compared in constant time.

```bash
curl -i -X POST http://127.0.0.1:8811/mcp \
  -H "Authorization: Bearer $MUX_MCP_KEY" \
  -H "Accept: application/json, text/event-stream" \
  -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"probe","version":"1"}}}'
```

| Status | Body | When |
| --- | --- | --- |
| 200 | JSON-RPC response (`application/json`) | Accepted. `initialize` adds the `MCP-Session-Id` header. |
| 400 | JSON-RPC error `-32600`, "Missing MCP-Session-Id header. Send an initialize request first to start a session." | A request other than `initialize` without a session. |
| 401 | `A valid bearer key is required (Authorization: Bearer <key>).` (`text/plain`), with `WWW-Authenticate: Bearer realm="mux"` | A key is configured and the request has no bearer key or a wrong one. |

## 3. Handshake

`initialize` answers with the server name `mux`, the product version, and instructions for the calling model:

```json
{
  "jsonrpc": "2.0",
  "id": 1,
  "result": {
    "protocolVersion": "2025-06-18",
    "capabilities": { "logging": {}, "completions": {}, "prompts": { "listChanged": true }, "resources": { "subscribe": true, "listChanged": true }, "tools": { "listChanged": true } },
    "serverInfo": { "name": "mux", "version": "3.0.0" },
    "instructions": "mux is an AI coding agent. Call run with a task to have mux do it (it reads and edits files and runs commands within the server's approval policy) and return the final answer. Use list_endpoints to pick a model, list_sessions and get_session to read past mux conversations, and list_skills to see mux's deterministic skills."
  }
}
```

mux publishes tools only; it lists no prompts or resources. `tools/list` returns the tools below with their JSON
Schema `inputSchema`. `run`, `list_sessions`, `get_session`, `list_endpoints`, and `list_skills` are always
registered; `bash`, `powershell`, and `run_skill` only with their `--allow-...` option.

## 4. Results and errors

Every tool result is one text content block holding a JSON object with snake_case names:

```json
{ "jsonrpc": "2.0", "id": 3, "result": { "content": [ { "type": "text", "text": "{\"endpoints\":[]}" } ] } }
```

Errors come back three ways:

| Kind | Shape | Examples |
| --- | --- | --- |
| Tool error | A normal result with `isError: true` and the message as its text. The calling model can read it and correct the call. | `No session has the id 'nope'. Use list_sessions to see the ids.`; `approval_policy 'auto' is more permissive than this server allows (deny). Restart the server with --approval-policy to raise it.`; `working_directory '/nonexistent/dir' does not exist.` |
| Argument validation | The same `isError: true` result, from the input schema check before the tool runs. | `Tool 'list_sessions' arguments.limit must be greater than or equal to 1.`; `Tool 'get_session' arguments is missing required property 'id'.` |
| Protocol error | A JSON-RPC `error` object. | `{"code":-32602,"message":"Tool 'nosuch' was not found."}` (also returned for `run_skill`, `bash`, or `powershell` when the server was started without their option) |

```json
{ "jsonrpc": "2.0", "id": 4, "result": { "content": [ { "type": "text", "text": "No session has the id 'nope'. Use list_sessions to see the ids." } ], "isError": true } }
```

An unexpected exception inside a tool is a tool error with the generic text
`Tool '<name>' failed because of an internal error.`, so internal details (paths, host names) never reach the client;
the server's stderr log has the exception.

## 5. Tools

### `run`

Runs `prompt` as one headless agent turn, resolved like `mux print`: the endpoint, system prompt, project
instructions, skills, hooks, and background processes. Runs are serialized, one at a time, so two turns never write
the same tree at once; the read-only tools are never blocked by a running turn. When the client sends a
`progressToken`, the server sends a progress notification after each tool call and step. Cancelling the request
cancels the turn. Each run is recorded in usage telemetry like `mux print`, so MCP-driven turns appear in `/usage`
and the dashboard.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `prompt` | string | yes | The task or question. |
| `endpoint` | string | no | An endpoint name (see `list_endpoints`). Default: `--endpoint`, else the default endpoint. |
| `working_directory` | string | no | The run's working directory, absolute or relative to the server default. Must exist. |
| `approval_policy` | string | no | `deny`, `auto-safe`, or `auto`. Default: the server's ceiling. A policy more permissive than the ceiling is a tool error. |
| `max_turns` | integer | no | Cap on agent iterations, 1 to 1024. |

The approval ceiling is the operator's decision. `deny` lets the agent read but not change anything; `auto-safe`
allows the tools mux classifies as safe; `auto` lets the calling model make mux edit files and run commands on this
machine, so pass it deliberately.

Result:

```json
{
  "answer": "The flaky test depends on wall-clock time; I replaced it with a fake clock in tests/test_sync.py.",
  "status": "completed",
  "endpoint": "qwen-local",
  "model": "qwen3:8b",
  "approval_policy": "auto-safe",
  "working_directory": "/home/ada/src/app",
  "iterations": 4,
  "tool_calls": 6,
  "errors": 0,
  "duration_ms": 18234,
  "input_tokens": 9120,
  "output_tokens": 812,
  "error": null
}
```

`status` is the run's outcome (`completed`, `failed`, or `canceled`). A run that fails, for example because the model
backend cannot be reached, is still a normal result, with `status: "failed"` and the cause in `error`:

```json
{ "answer": "", "status": "failed", "endpoint": "qwen-local", "model": "qwen3:8b", "approval_policy": "deny", "working_directory": "/home/ada/src/app", "iterations": 1, "tool_calls": 0, "errors": 1, "duration_ms": 753, "input_tokens": 0, "output_tokens": 0, "error": "Failed to connect to http://127.0.0.1:9/v1: Connection refused (127.0.0.1:9)" }
```

### `list_sessions`

Recent sessions from the shared session store, newest first.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `limit` | integer | no | 1 to 200, default 20. |

```json
{
  "total": 12,
  "sessions": [
    { "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8", "title": "Fix the flaky sync test", "endpoint": "qwen-local", "model": "qwen3:8b", "messages": 2, "working_directory": "/home/ada/src/app", "updated_utc": "2026-12-04T16:27:35.0000000Z" }
  ]
}
```

### `get_session`

One session's metadata and its newest messages. A message longer than 8000 characters is cut, with a note.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `id` | string | yes | The session id (see `list_sessions`). |
| `max_messages` | integer | no | 1 to 500, default 50. |

```json
{
  "id": "ses_mx975wvb_0yYLhParhw00XvbiBU8",
  "title": "Fix the flaky sync test",
  "endpoint": "qwen-local",
  "model": "qwen3:8b",
  "working_directory": "/home/ada/src/app",
  "created_utc": "2026-12-04T16:27:35.0000000Z",
  "updated_utc": "2026-12-04T16:27:35.0000000Z",
  "total_messages": 2,
  "messages": [
    { "role": "user", "content": "Why does test_sync fail on CI?" },
    { "role": "assistant", "content": "It depends on wall-clock time. Use a fake clock." }
  ]
}
```

An unknown id is a tool error: `No session has the id 'nope'. Use list_sessions to see the ids.`

### `list_endpoints`

The model endpoints mux can use. No arguments. API keys and headers are never returned, and credentials embedded in a
base URL (user information and query values) are masked as `***`. `is_server_default` marks the endpoint named by
`--endpoint`.

```json
{
  "endpoints": [
    { "name": "qwen-local", "adapter": "Ollama", "model": "qwen3:8b", "base_url": "http://127.0.0.1:11434/v1", "is_default": true, "is_server_default": false }
  ]
}
```

### `list_skills`

The skills available in a working directory, with each one's category. Project skills are included when the project
is trusted.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `working_directory` | string | no | Default: the server's working directory. Must exist. |
| `category` | string | no | Only this category, for example `review`, `testing`, or `cloud`. Must be kebab-case. |

```json
{
  "enabled": true,
  "run_skill_allowed": false,
  "category": null,
  "skills": [
    { "name": "release-notes", "description": "Prints the topmost section of CHANGELOG.md as release notes.", "category": "workflow", "playbook": false, "scope": "user", "commands": ["notes"] }
  ]
}
```

With skills turned off in settings (`skillsEnabled: false`) the result is `{ "enabled": false, "skills": [] }`.

### `run_skill`

Registered only with `--allow-skills`. Runs one command of a skill deterministically, without a model, and returns its
output.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `name` | string | yes | The skill name (see `list_skills`). |
| `command` | string | yes | The command name within the skill. |
| `args` | string[] | no | Arguments passed to the command. |
| `working_directory` | string | no | Default: the server's working directory. Must exist. |

The result is the skill tool's own JSON result (the command's stdout, stderr, and exit code). An unknown or disabled
skill is a tool error: `No enabled skill named 'x' is available here. Use list_skills to see them.`

### `bash`

Registered only with `--allow-bash`. Runs a Bash script directly, without a model turn, with the server account's
file system and environment access. It is not a sandbox, it is independent of the `run` approval ceiling, and it
opens no local approval prompt: use the calling client's approval controls. Each call runs in a fresh shell with
closed stdin and `--noprofile --norc`, with `BASH_ENV` and `ENV` removed; shell state does not persist between calls.
On Windows mux uses Git Bash (`working_directory` is a native Windows path; commands use Unix-style paths such as
`/c/src/app`); on macOS and Linux the system Bash.

| Argument | Type | Required | Description |
| --- | --- | --- | --- |
| `command` | string | yes | The Bash script. |
| `working_directory` | string | no | An existing directory, absolute or relative to the server default. |
| `timeout_ms` | integer | no | 1 to 3600000, default 120000. |

```json
{ "name": "bash", "arguments": { "command": "git status --short", "timeout_ms": 10000 } }
```

```json
{ "stdout": "hi\n", "stderr": "", "exit_code": 0, "timed_out": false, "output_truncated": false }
```

Each stream is captured up to 65,536 characters (`output_truncated` is then true) while both keep draining. A timeout
reports `timed_out: true`; a timeout or a cancelled request terminates the process tree.

### `powershell`

Registered only with `--allow-powershell`. The same arguments and result as `bash`, plus `executable`, the resolved
PowerShell path. It uses `pwsh` from `PATH` first; on Windows it also checks the standard PowerShell 7 location and
then falls back to Windows PowerShell (`powershell.exe`). `--powershell-path` wins over discovery. Scripts run with
`-NoLogo -NoProfile -NonInteractive`, closed stdin, and UTF-8 output, passed as `-EncodedCommand` so Unicode, quotes,
and newlines survive. Use `exit <code>` to set the exit code.

```json
{ "name": "powershell", "arguments": { "command": "Get-ChildItem -Name", "timeout_ms": 10000 } }
```

## 6. Telemetry

Each tool call is counted in `mux.mcp_server.calls` and timed in `mux.mcp_server.call.duration`, tagged with the tool
and transport, and traced as an `mcp_server tools/call` span (see [TELEMETRY.md](TELEMETRY.md)). The MCP host
exposes no request headers, so a call starts a new trace rather than continuing the client's.
