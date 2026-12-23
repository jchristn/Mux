# mux Configuration Reference

All config lives under `~/.mux/` by default. Use `--config-dir` or `MUX_CONFIG_DIR` to select a different directory.

## Config Directory

Default:

```text
~/.mux/
```

Override:

```bash
# Bash
export MUX_CONFIG_DIR=/tmp/mux-config

# PowerShell
$env:MUX_CONFIG_DIR = "C:\\temp\\mux-config"

# CLI override
mux print --config-dir /tmp/mux-config --output-format jsonl --yolo "run the task"
```

Resolution precedence:
1. `--config-dir <path>`
2. `MUX_CONFIG_DIR`
3. `~/.mux/`

When config directory selection is applied, mux uses that directory for:
- `endpoints.json`
- `mcp-servers.json`
- `settings.json`
- `system-prompt.md`
- `prompts.json`
- `skills.json` and the `skills/` directory

If the directory does not exist, `mux` creates it. If `endpoints.json` is missing, `mux` seeds a default Ollama endpoint there. If `settings.json` is missing, `mux` writes editable default settings. If `prompts.json` is missing, `mux` seeds one active `Default` profile that inherits every built-in prompt. If the `skills/` directory is missing, `mux` creates it and seeds the curated default skills. Existing files are not overwritten.

## Files

| File | Purpose | Required |
|---|---|---|
| `endpoints.json` | Endpoint definitions | No, if CLI endpoint flags are sufficient |
| `mcp-servers.json` | MCP server definitions | No |
| `mcp-import.json` | Remembered answers of `mux mcp import` (which other tools' files you imported or declined) | Created on demand |
| `settings.json` | Global mux settings | No |
| `system-prompt.md` | Custom default system prompt | No |
| `prompts.json` | Named, switchable prompt profiles (system + internal prompts) | No |
| `skills/` | User-authored skills, one folder per skill (`SKILL.md` plus optional `scripts/` and `resources/`); seeded with a curated default set on first run | Created on demand |
| `skills.json` | Per-skill enablement, pinning, and category overrides (`"category": "review"` on a skill's entry; omitted when the skill uses its `SKILL.md` category), kept separate from each `SKILL.md` so toggling or recategorizing a skill never rewrites it | No |
| `trusted-projects.json` | Per-project trust decisions for checked-in skills with commands (`all`, `playbooks`, or `ignore`), written by `/trust` or `mux skill trust` | No |
| `MUX.md` | User-level instructions loaded into every system prompt ahead of any project instruction files | No |
| `sessions/` | Saved interactive sessions (one JSON file per session); the shell autosaves here at each turn boundary and `/sessions` browses/resumes them | Created on demand |
| `subagents.json` | Named subagents the model can delegate scoped sub-tasks to via `spawn_subagent`; seeded with an example on first run | No |
| `keybindings.json` | User overrides for command key chords (rebind or unbind); seeded empty on first run | No |
| `hooks.json` | Event hooks and custom slash commands run out-of-process (the plugin system); seeded empty on first run | No |
| `routing.json` | Model routing profiles: rules that send each model call to an endpoint, and the active profile; see [Model routing](#model-routing) | No |

For current non-interactive orchestration paths:
- `settings.json` is optional
- `mux print` resolves base endpoint values from `endpoints.json` or the internal default, then applies CLI overrides

## `endpoints.json`

Defines named model runner endpoints.

Example:

```json
{
  "endpoints": [
    {
      "name": "ollama-local",
      "adapterType": "ollama",
      "baseUrl": "http://localhost:11434",
      "model": "qwen2.5-coder:7b",
      "isDefault": true,
      "maxTokens": 8192,
      "temperature": 0.1,
      "contextWindow": 32768,
      "timeoutMs": 120000,
      "headers": {},
      "autoApproveTools": false,
      "toolAutoApproveSeconds": null,
      "maxAgentIterations": null,
      "quirks": null,
      "reasoningEffort": { "level": "high" },
      "showThinking": false
    }
  ]
}
```

Fields:

| Field | Type | Notes |
|---|---|---|
| `name` | string | unique endpoint name |
| `adapterType` | string | `ollama`, `ollama-cloud`, `openai`, `vllm`, `openai-compatible`, `anthropic`, `gemini`, `azure-openai`, `vertex`, `bedrock`, or `xai`. See [provider setup](PROVIDERS.md) |
| `baseUrl` | string | API root URL. For `openai`/`openai-compatible`/`vllm`, mux appends `/v1/chat/completions` (a base already ending in `/v1` is fine). For `ollama`, mux uses Ollama's native API root, usually `http://localhost:11434`, a trailing `/v1` is stripped for this adapter. For `anthropic`/`gemini`, optional, blank uses the provider's public API root. For `ollama-cloud`, fixed at `https://ollama.com`. For `xai`, optional, blank uses `https://api.x.ai/v1`. For `azure-openai`, **required**, the Azure resource endpoint (e.g. `https://my-resource.openai.azure.com`). For `vertex`/`bedrock`, optional, blank derives the regional host from `region` |
| `model` | string | model identifier sent to the backend. For `azure-openai`, this is the **deployment name** |
| `isDefault` | bool | preferred default endpoint |
| `maxTokens` | int | max output tokens |
| `temperature` | number | sampling temperature |
| `contextWindow` | int | model context window in tokens. When omitted, mux uses 32768 and `run_started.contextWindowSource` reports `default`; set it to the window your server actually serves (for Ollama, the `num_ctx` it runs with, not the model's trained maximum). `--context-window` overrides it for one run |
| `timeoutMs` | int | HTTP timeout |
| `headers` | object | auth or custom headers; values may be stored directly or sourced from environment-variable references |
| `toolAutoApproveSeconds` | int or null | interactive tool-approval countdown in seconds; null or omitted inherits the global setting, 0 disables timed approval, positive values approve once when the countdown expires |
| `autoApproveTools` | bool | auto-approve tool calls whenever this endpoint is active unless CLI approval flags override it |
| `maxAgentIterations` | int or null | optional endpoint override for the agent loop guard; `null` inherits `settings.json` |
| `quirks` | object or null | backend behavior flags |
| `reasoningEffort` | object or null | optional reasoning effort. Omit (or `null`) to send no reasoning field. A `level` (`none`, `minimal`, `low`, `medium`, `high`, `xhigh`, `max`) drives provider defaults: `none` asks the provider to turn reasoning off (unlike omitting the field), and `xhigh`/`max` map to a provider's highest level where it lacks them; optional `openAiValue` (an exact OpenAI value from the same set), `geminiThinkingBudget` (`-1`..`32768`), and `ollamaThink` (`low`/`medium`/`high`/`true`/`false`) override individual per-provider values |
| `showThinking` | bool | whether the model's reasoning ("thinking") is captured and displayed when this endpoint is active. Defaults to false; toggle live with `/thinking` or override a headless run with `--show-thinking` |
| `apiKey` | string or null | API key. For `ollama`, `openai-compatible`, and `vllm` it is placed per `authPlacement` (below). For `openai`, `xai`, and `ollama-cloud` it is a bearer key; for `anthropic` (`x-api-key`), `gemini` (`x-goog-api-key` header), and `azure-openai` (`api-key` header) it is passed to the provider's client. Literal value or a `${VAR}` reference. A reference to an unset variable fails the run before any request (`config_unresolved_env`), naming the variable. When absent, `openai` falls back to `OPENAI_API_KEY`, `anthropic` to `ANTHROPIC_API_KEY`, `gemini` to `GEMINI_API_KEY` then `GOOGLE_API_KEY`, `xai` to `XAI_API_KEY`, and `ollama-cloud` to `OLLAMA_API_KEY`; these keyed adapters fail with a clear configuration error when no key is found (an `openai` endpoint may instead carry `Authorization: Bearer ...` in `headers`). Ignored by `vertex`/`bedrock` (environment credentials). Mux supports API keys only, not account sign-in |
| `authPlacement` | string | how `apiKey` is presented for `ollama`, `openai-compatible`, and `vllm`: `bearer` (default, `Authorization: Bearer <key>`), `header` (a custom header named by `authParameterName`), or `query` (a query-string parameter named by `authParameterName`). Use `header`/`query` for services that don't accept bearer tokens. An explicit `headers` entry with the same name wins, and an existing query parameter is not duplicated. Ignored by `openai` (since 1.8, the Responses API with a bearer key; `mux probe` and `mux endpoint show` note it) and by the native adapters, which carry a fixed scheme |
| `authParameterName` | string or null | the header name (`header` placement) or query-string parameter name (`query` placement) that carries `apiKey`, e.g. `x-api-key` or `key`. Ignored when `authPlacement` is `bearer` |
| `region` | string or null | cloud region for `vertex` (e.g. `us-central1`) and `bedrock` (e.g. `us-east-1`). Literal or `${VAR}` |
| `project` | string or null | Google Cloud project id, required by `vertex`. Literal or `${VAR}` |
| `apiVersion` | string or null | **ignored since 1.8.** `azure-openai` now uses Azure's v1 API, which needs no `api-version` (the deployment goes in `model`). The field still loads, and `mux probe` and `mux endpoint show` note that it has no effect |

Header values support environment expansion:

```json
{
  "headers": {
    "Authorization": "Bearer ${OPENAI_API_KEY}"
  }
}
```

For `ollama`, `openai-compatible`, and `vllm` you can instead set `apiKey` and let `authPlacement` decide where it goes, no
hand-written header needed. This is the way to reach services that authenticate with a **custom header** or a
**query-string value** rather than a bearer token:

```json
{
  "endpoints": [
    { "name": "bearer-svc", "adapterType": "openai-compatible", "baseUrl": "https://api.example.com/v1",
      "model": "some-model", "apiKey": "${SVC_KEY}", "authPlacement": "bearer" },
    { "name": "header-svc", "adapterType": "openai-compatible", "baseUrl": "https://api.example.com/v1",
      "model": "some-model", "apiKey": "${SVC_KEY}", "authPlacement": "header", "authParameterName": "x-api-key" },
    { "name": "query-svc",  "adapterType": "openai-compatible", "baseUrl": "https://api.example.com/v1",
      "model": "some-model", "apiKey": "${SVC_KEY}", "authPlacement": "query",  "authParameterName": "api_key" }
  ]
}
```

`headers` still applies on top of the placed key, so you can add arbitrary custom headers alongside it.

### Frontier and cloud provider adapters

mux reaches these through PolyPrompt's native provider clients (PolyPrompt 4.0):

```json
{
  "endpoints": [
    { "name": "openai", "adapterType": "openai", "model": "gpt-6.1-sol", "apiKey": "${OPENAI_API_KEY}" },
    { "name": "claude", "adapterType": "anthropic", "model": "claude-sonnet-5-5", "apiKey": "${ANTHROPIC_API_KEY}" },
    { "name": "gemini", "adapterType": "gemini", "model": "gemini-3.8-flash", "apiKey": "${GEMINI_API_KEY}" },
    { "name": "azure", "adapterType": "azure-openai", "baseUrl": "https://my-resource.openai.azure.com",
      "model": "my-deployment", "apiKey": "${AZURE_OPENAI_API_KEY}" },
    { "name": "vertex", "adapterType": "vertex", "model": "gemini-2.5-pro", "project": "my-gcp-project", "region": "us-central1" },
    { "name": "bedrock", "adapterType": "bedrock", "model": "anthropic.claude-3-5-sonnet-20241022-v2:0", "region": "us-east-1" }
  ]
}
```

Credential notes:
- `anthropic` / `gemini` / `azure-openai`: set `apiKey` (literal or `${VAR}`). Gemini sends it in the `x-goog-api-key` header, never in the URL.
- `vertex`: credentials come from **Application Default Credentials**; set `GOOGLE_APPLICATION_CREDENTIALS` (a service-account key file) or run on GCP with a metadata server. `project` and `region` are required.
- `bedrock`: credentials come from the **AWS environment** (`AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`, optional `AWS_SESSION_TOKEN`), SigV4-signed per request. `region` is required.

Interactive endpoint management:
- `/endpoint`, `/endpoint list`, `/endpoint ls`, `/model`, `/model list`, or `/model ls` show saved endpoints and highlight the current session endpoint
- `/model` is an alias for `/endpoint` and supports the same `<name>`, `show`, `add`, `edit`, and `remove`/`delete`/`rm` forms
- `/endpoint add` starts a guided endpoint creation wizard
- `/endpoint edit <name>` starts a guided endpoint edit wizard
- `/endpoint show <name>` displays the stored endpoint fields and performs a lightweight connectivity probe
- `/endpoint remove <name>`, `/endpoint delete <name>`, and `/endpoint rm <name>` ask for confirmation and refuse to remove the endpoint active in the current session
- typing `a` or `always` at an approval prompt auto-approves the rest of the current run and saves `autoApproveTools: true` for the active endpoint

Non-interactive endpoint inspection:
- `mux endpoint list --output-format json` lists configured endpoints
- `mux endpoint ls --output-format json` is an alias for `mux endpoint list --output-format json`
- `mux endpoint show <name> --output-format json` returns one configured endpoint with header values redacted, including `maxAgentIterations`, `effectiveMaxAgentIterations`, and `maxAgentIterationsSource`

Wizard auth options:
- `none`
- `bearer token`
- `custom headers`

When the wizard collects auth values, you can either store the value directly in `endpoints.json` or provide an environment-variable reference. The wizard accepts `OPENAI_API_KEY`, `${OPENAI_API_KEY}`, `%OPENAI_API_KEY%`, `$OPENAI_API_KEY`, and `$env:OPENAI_API_KEY`, then stores environment references canonically as `${OPENAI_API_KEY}`.

Endpoint resolution:
1. If `--endpoint <name>` is provided, mux requires that endpoint to exist.
2. Otherwise mux uses the endpoint marked `isDefault: true`.
3. If no endpoint is marked default, mux falls back to the first configured endpoint.
4. If no endpoints exist, mux falls back to an internal local Ollama default.
5. CLI overrides such as `--model`, `--base-url`, and `--adapter-type` are then applied.

## `mcp-servers.json`

Defines MCP servers launched by mux.

Example:

```json
{
  "servers": [
    {
      "name": "github",
      "transport": "stdio",
      "command": "npx",
      "args": ["-y", "@modelcontextprotocol/server-github"],
      "env": {
        "GITHUB_TOKEN": "${GITHUB_TOKEN}"
      }
    },
    {
      "name": "remote-http",
      "transport": "http",
      "url": "https://mcp.example.com",
      "mcpPath": "/mcp"
    }
  ]
}
```

Fields:

| Field | Type | Notes |
|---|---|---|
| `name` | string | unique server name |
| `transport` | string | `stdio` or `http`; defaults to `stdio` for older configs that omit it |
| `command` | string | executable to launch for `stdio` servers |
| `args` | string[] | command arguments for `stdio` servers |
| `env` | object | environment variables with `${VAR}` expansion for `stdio` servers |
| `url` | string | base URL for HTTP MCP servers |
| `mcpPath` | string | streamable HTTP MCP path, usually `/mcp` |

Notes:
- `stdio` launches a local subprocess and communicates over stdin/stdout
- HTTP MCP currently uses streamable HTTP and does not currently expose per-server auth/header configuration in mux

## `mcp-import.json`

Written by `mux mcp import` (and the Import action of the TUI, desktop app, dashboard, and REST API) so you are never
asked twice about the same file. It lives in the configuration directory, so `MUX_CONFIG_DIR` moves it. Delete it, or
run `mux mcp import --forget [--source <id>]`, to be asked again.

```json
{
  "decisions": [
    { "source": "cursor", "path": "/home/ada/.cursor/mcp.json", "decision": "accepted", "decidedUtc": "2026-12-22T10:00:00Z" },
    { "source": "claude-code", "path": "/home/ada/src/app/.mcp.json", "decision": "declined", "decidedUtc": "2026-12-22T10:00:05Z" }
  ]
}
```

| Field | Type | Meaning |
|---|---|---|
| `source` | string | The tool: `claude-code`, `claude-desktop`, `cursor`, `vscode`, `codex`, or `gemini` |
| `path` | string | The file the answer applies to |
| `decision` | string | `accepted` or `declined` |
| `decidedUtc` | string | When the answer was given (UTC) |

An unreadable file is treated as empty and rewritten on the next answer.

## `settings.json`

Global mux settings. Edit them in the interactive shell with the **`/settings`** command (aliases
`/config`, `/preferences`, `/prefs`; also in the `F1` menu): a scrolling form covers every scalar/boolean
field below. Saving persists here; the run-affecting values (iteration cap, token budget, compaction,
context tuning, cert errors) apply on the next turn, while concurrency and startup-only wiring apply on the
next launch. Per-model overrides (such as an endpoint's own `maxAgentIterations`) stay in the endpoint
Add/Edit form and win over the global value for that endpoint.

Example:

```json
{
  "systemPromptPath": null,
  "defaultApprovalPolicy": "ask",
  "toolAutoApproveSeconds": 0,
  "toolTimeoutMs": 30000,
  "processTimeoutMs": 120000,
  "contextWindowSafetyMarginPercent": 15,
  "tokenEstimationRatio": 3.5,
  "autoCompactEnabled": true,
  "contextWarningThresholdPercent": 80,
  "compactionStrategy": "summary",
  "compactionPreserveTurns": 3,
  "maxAgentIterations": 256,
  "maxTokenBudget": null,
  "verify": { "command": null, "maxAttempts": 2, "timeoutMs": 600000, "outputBytes": 16384 },
  "update": { "autoCheck": "auto" },
  "ignoreCertErrors": false,
  "showBoundaryLines": false,
  "colorPalette": "midnight",
  "cursorBlink": true,
  "customPalettes": [],
  "skillsEnabled": true,
  "skillRefreshIntervalSeconds": 30,
  "skillsDirectory": null,
  "projectSkillsEnabled": true,
  "projectSkillRoots": [".mux/skills", ".claude/skills", ".agents/skills"],
  "skillListingMode": "relevant",
  "projectInstructionsEnabled": true,
  "projectInstructionsMaxBytes": 32768,
  "fileMentionMaxBytes": 262144,
  "skillProdPattern": "prod|production|live",
  "loopMaxIterations": 50,
  "loopMinIntervalSeconds": 30,
  "backgroundProcessMaxConcurrent": 8,
  "backgroundProcessOutputBytes": 1048576,
  "mcpServeApiKey": null,
  "memoryEnabled": true,
  "repetitionGuardEnabled": true,
  "memoryMaxBytes": 16384,
  "taskPlanningEnabled": true,
  "taskParallelismEnabled": false,
  "setupCompleted": false,
  "externalSearch": {
    "enabled": false,
    "allowFallback": true,
    "providers": []
  }
}
```

Fields:

| Field | Type | Notes |
|---|---|---|
| `systemPromptPath` | string or null | optional path to a custom prompt file |
| `toolAutoApproveSeconds` | int | interactive tool-approval countdown in seconds; default 0 (disabled); endpoints can override, including with 0 |
| `defaultApprovalPolicy` | string | `ask`, `auto`, or `deny` |
| `toolTimeoutMs` | int | built-in tool timeout (reserved; not yet enforced per tool call) |
| `processTimeoutMs` | int | default `run_process` timeout in ms when a call omits `timeout_ms`; clamped to `1000-3600000` (1 hour), default `120000`; an explicit `timeout_ms` per call also clamps to `1000-3600000` |
| `contextWindowSafetyMarginPercent` | int | safety margin for conversation truncation |
| `tokenEstimationRatio` | number | rough chars-to-tokens estimate |
| `autoCompactEnabled` | bool | automatically compact persisted history before interactive runs when the next prompt would exceed the usable context budget |
| `contextWarningThresholdPercent` | int | warning threshold for estimated context usage; clamped to `50-95` |
| `compactionStrategy` | string | `summary` or `trim`; controls `/compact`, interactive preflight auto-compaction, and in-run active-conversation compaction |
| `compactionPreserveTurns` | int | number of recent user-led turns to preserve during compaction; clamped to `1-10` |
| `maxAgentIterations` | int | default loop guard for tool-using runs; clamped to `1-1024`, defaults to `256`, and overridden by endpoint `maxAgentIterations` when that value is set; `--max-turns` overrides per run |
| `maxTokenBudget` | int or null | optional ceiling on estimated working-context tokens; when set and exceeded before a model call, the run stops with a `budget_exceeded` error; backend-agnostic (mux's estimate, not provider billing); overridden per run by `--max-token-budget`; `null` (default) disables the cap |
| `limits` | object | spend caps in US dollars: `maxRunUsd` (per run) and `maxDailyUsd` (per local day, across every run on this machine, read from usage telemetry); both `null` (off) by default; 0 or less also means off. A run that reaches one stops before its next model call with `spend_cap_reached` and status `budget_exceeded` (`mux print` exits `3`); see [Model routing](#model-routing) |
| `verify` | object | the command mux runs after a run that changed files, with its failures handed back to the model; see [`verify`](#verify) |
| `update` | object | when mux looks for a new release; see [`update`](#update) |
| `ignoreCertErrors` | bool | disable TLS certificate validation for mux-owned network requests; default `false` |
| `showBoundaryLines` | bool | draw dark-grey boundary lines in the interactive shell (above the prompt input, above the queued-messages strip, and left of the sidebar); toggle live with `/borders`; default `false` |
| `colorPalette` | string or omitted | the color palette every surface renders with: a built-in id (`mux`, `mux-light`, `midnight`, `ocean`, `aurora`, `forest`, `ember`, `rosewood`, `lavender`, `graphite`, `glacier`, `sandstone`, `meadow`, `high-contrast`), a custom palette id, or `system` (follow the OS light/dark setting; the terminal reads it as `mux`). Omitted until a palette is chosen, in which case the terminal uses `tuiTheme`, the desktop app its own theme mode, and the web dashboard its light/dark toggle. See [Color palettes](#color-palettes) |
| `customPalettes` | array | your own palettes (see [Color palettes](#color-palettes)); default `[]` |
| `cursorBlink` | bool | blink the terminal's prompt caret (drawn in the palette's `cursor` color); default `true` |
| `tuiTheme` | string | legacy terminal theme (`mux`, `dark`, `light`, `highcontrast`), used only while `colorPalette` is unset; `dark` maps to Graphite and `light` to Mux Light |
| `skillsEnabled` | bool | load user-authored skills and expose them to the model in the interactive shell; default `true` |
| `skillRefreshIntervalSeconds` | int | how often the shell re-scans the skills directory for changes; clamped to a minimum of `5`; default `30` |
| `skillsDirectory` | string or null | override for the skills directory (for a shared, version-controlled library); `null` uses `~/.mux/skills` |
| `projectSkillsEnabled` | bool | also discover skills checked into the current project (under `projectSkillRoots`, relative to the repository root, or the working directory outside a repository); a project skill shadows a user skill with the same id; project skills with commands stay blocked until the project is trusted (`/trust all`, `mux skill trust all`, or `--trust-project-skills` for one run); default `true` |
| `projectSkillRoots` | string[] | project skill directories, in precedence order; rooted and `..` entries are dropped, and an empty list restores the default `[".mux/skills", ".claude/skills", ".agents/skills"]` |
| `skillListingMode` | string | which enabled skills are listed in the system prompt: `relevant` (default; skills with `appliesTo` globs are listed only when a glob matches a file in the project, and a footer counts the rest), `all`, or `none` (skills stay callable through the `skill` tool and by name) |
| `projectInstructionsEnabled` | bool | load project instruction files into the system prompt: the user-level `MUX.md` in the config directory, then `MUX.md`, `AGENTS.md`, or `CLAUDE.md` (the first found in each directory) from the repository root down to the working directory; default `true`; `--no-project-instructions` skips them for one run |
| `skillProdPattern` | string | case-insensitive regular expression that marks a deployment target (Kubernetes context, cloud profile, subscription, or project, Terraform workspace, Pulumi stack) as production; infrastructure skills refuse to change a matching target (exit 3) unless the command repeats the exact name with `--confirm <name>`; blank or invalid patterns fall back to the default `prod|production|live` |
| `loopMaxIterations` | int | iteration cap for a `/loop` or `mux print --loop` that does not ask for one, and the most any loop may ask for; clamped to `1-1000`; default `50` |
| `loopMinIntervalSeconds` | int | shortest fixed-loop interval and shortest `schedule_next` delay, in seconds; clamped to `1-3600`; default `30` |
| `backgroundProcessMaxConcurrent` | int | most background processes (`process_start`) running at once per session; clamped to `1-64`; default `8` |
| `backgroundProcessOutputBytes` | int | output kept per background process; older output is dropped first; clamped to `16384-16777216`; default `1048576` |
| `mcpServeApiKey` | string | bearer key HTTP clients of `mux mcp serve --http` must send when `--api-key` is not given; null or empty requires none; ignored over stdio; default `null` |
| `memoryEnabled` | bool | persistent memory: the `remember`, `recall`, and `forget` tools, the memory index in the system prompt, `#` quick-add, and `/memory`; default `true` |
| `repetitionGuardEnabled` | bool | stop a model stuck repeating itself (the last 2,000 characters repeat a unit of up to 64 characters, or the last 1,000 have no letters or digits) and end the run `failed` with `degenerate_output`; default `true`; `--no-repetition-guard` turns it off for one run |
| `memoryMaxBytes` | int | UTF-8 bytes the memory index may add to the system prompt; the oldest entries are left out first; `0` omits the index (the tools still work); clamped to `0-262144`; default `16384` |
| `fileMentionMaxBytes` | int | most text, in UTF-8 bytes, that `@path` mentions in one prompt may attach; a large file falls back to its structural map to fit, and a mention that still does not fit is left out with a note; clamped to `0-16777216`, `0` turns attachments off; default `262144` |
| `projectInstructionsMaxBytes` | int | cap on the combined size of the instruction files, in UTF-8 bytes; the files farthest from the working directory are dropped first, and a single oversized file is cut short; clamped to `0-1048576`, `0` disables loading; default `32768` |
| `maxConcurrency` | int | maximum number of interactive jobs allowed to run at once; clamped to `1-32`, default `3` |
| `taskPlanningEnabled` | bool | offer the `plan_tasks`/`update_task` tools and teach the model to decompose large requests into a tracked task plan; default `true` |
| `taskParallelismEnabled` | bool | allow the opt-in orchestration engine to run independent tasks as parallel jobs under the shared write lease; has no effect unless `taskPlanningEnabled` is also true; default `false` |
| `setupCompleted` | bool | set once the first-run setup wizard has been completed or dismissed on this machine; when `false` and no endpoint names a model, each surface offers the wizard on launch. Re-run it any time (`/setup` in the terminal, the Setup entry on the other surfaces); default `false` |
| `defaultEnqueueBehavior` | string | how the interactive shell handles a submit while a job is active: `ask` (show the chooser), `run_now`, `queue_after` (both start a new job, the concurrency cap governs parallelism), or `add_to_focused` (append to the focused job); default `ask` |
| `externalSearch` | object | optional Tavily/You.com provider configuration for the `web_search` tool |
| `approvalRules` | array | rules that allow, ask, or deny tool calls by tool and pattern; see [Approval rules](#approval-rules); default empty |

Notes:
- `mux print` still defaults to deny semantics unless `--yolo`, `--approval-policy`, or the selected endpoint's `autoApproveTools` setting overrides it
- CLI flags override settings file values
- `--ignore-cert-errors`, `--insecure`, or `MUX_IGNORE_CERT_ERRORS=1` can enable certificate-error bypass for runs behind enterprise TLS inspection
- When `settings.json` is loaded, mux rewrites it with normalized values so newly added settings are visible with defaults
- `mux print` and `mux probe` reject `--approval-policy ask`, except `mux print` with `--permission-prompt-tool` (see `USAGE.md`)
- endpoint `maxAgentIterations` is nullable; leave it unset or set it to `null` to inherit the global `settings.json` default
- `mux print` and `mux probe` do not load MCP servers, even if `mcp-servers.json` exists

### Approval rules

`approvalRules` lets you decide tool calls ahead of time, by tool and by what the call does, instead of answering
the same prompt again and again. Every surface uses the same rules: the terminal, `mux print`, the MCP server, the
desktop app, the dashboard, the VS Code extension, and runs started from Mux Cloud.

```json
{
  "approvalRules": [
    { "tool": "run_process", "pattern": "dotnet test *|dotnet build *", "action": "allow" },
    { "tool": "write_file|edit_file|multi_edit", "pattern": "src/*", "action": "allow" },
    { "tool": "read_file", "pattern": ".env*", "action": "ask", "description": "secrets" },
    { "tool": "run_process", "pattern": "git push*", "action": "deny" },
    { "tool": "run_process", "pattern": "rm -rf *", "action": "deny", "hard": true },
    { "tool": "github.*", "action": "allow" }
  ]
}
```

| Field | Type | Description |
| --- | --- | --- |
| `tool` | string | Tool name or glob. Matched without regard to case. MCP tools are `<server>.<tool>`, so `github.*` covers one server. Default `*` (every tool) |
| `pattern` | string or null | Glob over the call's subject (table below). Omit it to match every call of the tool |
| `action` | string | `allow` (approve with no prompt), `ask` (always prompt), or `deny` (refuse). An unknown value reads as `ask` |
| `hard` | bool | Deny rules only: wins over every other rule and over auto-approve (`--yolo`, `autoApproveTools`). Default `false` |
| `description` | string | Optional note, shown in the editors and in the denial message. At most 500 characters |

Globs: `*` matches any run of characters (spaces and `/` included), `?` matches one character, and `|` separates
alternatives (`git status|git log *`). The whole subject must match. Patterns are at most 2048 characters and cannot
contain control characters; at most 500 rules.

The subject each tool is matched on:

| Tools | Subject |
| --- | --- |
| `run_process`, `process_start` | The command line: `command` followed by `args`, whitespace collapsed (`dotnet test src/App.csproj`) |
| `read_file`, `write_file`, `edit_file`, `multi_edit`, `delete_file`, `list_directory`, `file_metadata`, `manage_directory` | The path relative to the working directory with `/` separators (`src/app/a.cs`, `.` for the directory itself); a path outside it, `..` included, is absolute. Case-insensitive on Windows and macOS |
| `web_retrieve` | The host of the URL, lowercase (`docs.example.com`) |
| `glob`, `grep` | The pattern |
| `web_search` | The query |
| `spawn_subagent` | The subagent name |
| Anything else (MCP and plugin tools) | The arguments as compact JSON (`{"repo":"a/b"}`) |

Precedence:

- Rules are checked in order and the **last matching rule wins**, so put broad rules first and exceptions after them.
  User rules come first, then the project's (below), so a project rule wins a tie.
- A matching **hard deny** always wins, whatever comes after it and whatever the approval policy.
- With policy `ask` or `autosafe`, a matching allow rule approves at once, a deny rule refuses, and an ask rule
  prompts even for a read-only tool or after an "always" answer. Calls no rule matches follow the policy as before.
- With policy `deny` (the `mux print` default), allow rules are the only way a call runs, which makes them a safe
  list for headless runs. With `auto` (`--yolo`), only hard deny rules apply.
- Governance runs first: a tool removed by `--disallowed-tools`, the sandbox posture, or a plugin is refused before
  rules are checked.
- Rules apply to every caller the same way, Mux Cloud included. A run whose caller cannot approve tools (the
  dashboard chat on a server without interactive approvals, or a run relayed from Mux Cloud while
  `cloud.allowRemoteToolApproval` is false) runs what an allow rule approves and denies everything a rule or the
  policy would leave as a prompt.

Command safeguards. An allow rule for `run_process` or `process_start` never approves more than it names:

- A chained command (`;`, `&&`, `||`, `|`, `&`, newline) is approved only when every part matches the pattern, or
  when the pattern spells out the operator (`make && make install`). A pipeline is approved when each command matches
  one `|` alternative (`git log *|grep *`).
- A command substitution (`$(...)`, backticks, `<(...)`) or a file redirection (`>`, `<`; `2>&1` is fine) is
  approved only when the pattern spells it out.
- Deny and ask rules match the whole line, any part of a chain, or the inside of a substitution, so
  `{"pattern": "rm *", "action": "deny"}` also refuses `ls && rm -rf /`.

Saving rules from a prompt. Approval prompts on every surface offer, besides approve once and approve for the run:

- **Always allow this tool**: appends `{"tool": "<tool>", "action": "allow"}`.
- **Always allow `<pattern>`**: appends an allow rule for a suggested pattern: the program and subcommand for a
  command (`dotnet test *`, or `git status|git status *` for a call with nothing more), the directory for a path
  (`src/app/*`), the host, or the value. No pattern is offered for MCP tools.

The rule is written to `settings.json` and applies at once. Edit rules with `/permissions` in the terminal (`list`,
`add <allow|ask|deny|hard-deny> <tool> [pattern]`, `remove <n>`, `move <from> <to>`, `test <tool> <text>`), the
**Permissions** window in the desktop app, **Config > Approval rules** in the dashboard, or
`GET` and `PUT /v3.0/api/settings/approval-rules`.

## Project settings file (`.mux/settings.json`)

A project can check in settings that apply to everyone working in it. Mux reads `.mux/settings.json` at the project
root, found the same way as project skills and `/trust`: the nearest directory above the working directory that holds
a repository marker (`.git`), or the working directory itself. A missing file is ignored; an unreadable, invalid, or
oversized (over 1 MiB) file is reported as a warning in `/permissions` and the editors, and ignored. Unknown fields
are ignored, so newer groups do not break older versions.

```json
{
  "approvalRules": [
    { "tool": "run_process", "pattern": "npm run *", "action": "allow" },
    { "tool": "run_process", "pattern": "npm publish*", "action": "deny", "hard": true }
  ]
}
```

| Group | Description |
| --- | --- |
| `approvalRules` | Approval rules in the [same shape](#approval-rules) as `settings.json`, checked after the user's own. Ask and deny rules always apply, since they can only tighten approvals. Allow rules apply only when the project is trusted (`/trust all`); otherwise they are skipped with a warning, so cloning a repository can never approve a tool on its own |
| `verify` | A [`verify`](#verify) group for the project, such as `{ "command": "make check" }`. Running a command is permissive, so it applies only when the project is trusted (`/trust all`); an untrusted project's value is ignored. When it applies it replaces the user's `verify` group as a whole. It never turns verify on for a subagent or a `--no-verify` run, and `mux print --verify` still wins |

The project file is read-only in the editors; change it in the repository.

### `externalSearch`

`externalSearch` controls exposure of the built-in `web_search` tool. `web_search` is exposed only when `enabled` is `true` and at least one enabled provider has a name, provider type, endpoint, and API key. Supported provider types are:

- `tavily`
- `you`

Example with Tavily:

```json
{
  "externalSearch": {
    "enabled": true,
    "allowFallback": true,
    "providers": [
      {
        "name": "tavily-primary",
        "providerType": "tavily",
        "endpoint": "https://api.tavily.com/search",
        "apiKey": "${TAVILY_API_KEY}",
        "enabled": true,
        "isDefault": true,
        "timeoutMs": 60000
      }
    ]
  }
}
```

Example with You.com:

```json
{
  "externalSearch": {
    "enabled": true,
    "allowFallback": true,
    "providers": [
      {
        "name": "you-primary",
        "providerType": "you",
        "endpoint": "https://ydc-index.io/v1/search",
        "apiKey": "${YOU_API_KEY}",
        "enabled": true,
        "isDefault": true,
        "timeoutMs": 60000
      }
    ]
  }
}
```

Provider fields:

| Field | Type | Notes |
|---|---|---|
| `name` | string | unique provider name; usable as a `web_search` provider override |
| `providerType` | string | `tavily` or `you` |
| `endpoint` | string | provider API endpoint |
| `apiKey` | string | provider API key or environment-variable reference |
| `enabled` | bool | whether this provider may be selected |
| `isDefault` | bool | preferred provider when no override is supplied |
| `timeoutMs` | int | request timeout; clamped to `1000-300000` |

Use `/search add`, `/search edit`, `/search show`, and `/search remove`/`delete`/`rm` in interactive mode to maintain this configuration without editing JSON by hand.

`web_search` discovers candidate web results. `web_retrieve` fetches a known HTTP or HTTPS URL and does not require external-search configuration.

### `verify`

| Field | Type | Meaning |
|---|---|---|
| `command` | string or null | Shell command to run (`/bin/sh -c`, or `cmd.exe /c` on Windows) in the run's working directory when a run that changed files is about to finish. Trimmed; `null` or blank (default) turns verify off. `mux print --verify` overrides it for one run and `--no-verify` turns it off. |
| `maxAttempts` | int | How many failures one run hands back to the model. Clamped `0-10`, default `2`. `0` reports a failure without handing it back. |
| `timeoutMs` | int | Time limit for one run of the command; it is killed when exceeded and counts as a failure. Clamped `1000-3600000`, default `600000`. |
| `outputBytes` | int | How much of the end of the output is kept for the hand-back and the `verify_completed` event. Clamped `1024-1048576`, default `16384`. |

The command is your own configuration, so it runs without an approval prompt. It never runs in plan mode or under
`--sandbox read-only`, and subagent runs do not inherit it. A trusted project can set its own command in
[`.mux/settings.json`](#project-settings-file-muxsettingsjson). See [Verify after changes](USAGE.md#verify-after-changes).

### `update`

| Field | Type | Meaning |
|---|---|---|
| `autoCheck` | string | When mux looks for a new release, at most once a day: `auto` (default; only copies installed by the one-line installer), `on` (every copy), or `off`. Unknown values read as `auto`. `MUX_NO_UPDATE=1` turns it off whatever this says. |

The check asks the release feed for the latest version and records the answer in `update-check.json` in the config
directory; the terminal, tray agent, desktop app, and dashboard (`GET /v3.0/api/update`) all read that one record. A
failed check (offline, a timeout) is silent and keeps the last good answer. Nothing installs by itself: `mux update`
installs, and only for copies made by the one-line installer, after checking the release's minisign signature
(SECURITY.md) and the archive's SHA-256. Copies from Homebrew, apt, dnf, Scoop, Chocolatey, winget, the installers,
or `dotnet tool` are told the command that updates them. See [Updating](USAGE.md#updating).

### Color palettes

Every surface (terminal, desktop app, web dashboard, and VS Code when `mux.colorPalette` is `mux`) renders
with the palette named by `colorPalette`. Pick one with `/theme` or `/palette` in the terminal, **View > Theme** or
**Settings > Theme** in the desktop app, the palette button in the web dashboard's top bar, or **mux: Select
Color Palette** in VS Code. Each surface writes the choice here, so the others follow on their next launch.

A palette has fourteen color roles: `background`, `surface`, `surfaceAlt` (inputs, the prompt rectangle,
hover rows), `border`, `text`, `muted`, `accent`, `accentText` (text on the accent), `cursor` (the caret),
`selection`, `success`, `warning`, `error`, and `info`. Every built-in palette meets WCAG contrast floors:
7:1 for text, 4.5:1 for muted text and the accent, and 3:1 for the caret and status colors.

Custom palettes go in `customPalettes`. Any role you leave out comes from `base`, which can be any built-in or
custom palette id. Without a `base`, a dark palette inherits from `mux` and a light one from `mux-light`. Ids
are lowercase kebab-case and cannot reuse a built-in id or `system`. Colors are `#rrggbb` or `#rgb`. The palette
editors in every surface write this array for you:

```json
"customPalettes": [
  {
    "id": "team-dark",
    "name": "Team Dark",
    "dark": true,
    "base": "midnight",
    "colors": { "accent": "#ff8a3d", "cursor": "#ff8a3d" }
  }
]
```

In the terminal, the Mux palette keeps your terminal's own background. Every other palette paints the whole
screen and the prompt rectangle. The caret blinks in the palette's `cursor` color, stays solid while you
type, and stops blinking when `cursorBlink` is `false`. The palette picker toggles it.

## Model routing

`routing.json` holds named routing profiles. While a profile is active, each model call goes to the endpoint of the
first rule whose `when` conditions all hold; with no match (or no active profile) the run's own endpoint is used.

```json
{
  "activeProfile": "frugal",
  "profiles": [
    {
      "name": "frugal",
      "description": "cheap model for side work and after $10 a day",
      "rules": [
        { "name": "cheap compaction", "when": { "callKind": "compaction" }, "endpoint": "haiku" },
        { "when": { "callKind": "title" }, "endpoint": "haiku" },
        { "when": { "subagent": "explore*|research" }, "endpoint": "haiku" },
        { "when": { "mode": "plan" }, "endpoint": "opus" },
        { "when": { "contextAbovePercent": 80 }, "endpoint": "long-context" },
        { "when": { "spendTodayAboveUsd": 10 }, "endpoint": "haiku" },
        { "endpoint": "sonnet" }
      ]
    }
  ]
}
```

| `when` field | Matches when |
|---|---|
| `mode` | the run is in `plan` mode, or `normal` mode |
| `subagent` | the call is made inside a subagent whose name matches the glob (`*`, `?`, `\|` between alternatives); never the main run |
| `callKind` | the call is `main` (the agent loop, including subagents), `compaction`, `summary` (large-file summaries), or `title` (conversation titles) |
| `contextAbovePercent` | more than this percent (1 to 100) of the usable context window is in use |
| `spendTodayAboveUsd` | today's spend (usage telemetry plus the current run) is above this many US dollars |

A rule with no `when` (or an empty one) is a catch-all; rules after it are never reached (a warning). `endpoint`
names an endpoint from `endpoints.json`; a rule naming one that is not configured, or one that cannot be used (for
example a missing API key), falls back to the run's own endpoint with a warning, so a typo never stops a run.
Rules are optional `name`d; otherwise notices call them `rule N`.

Select a profile with `/routing <name>` (saved as `activeProfile`), `/routing off`, or for one session or run with
`--routing <name>` (or `--routing off`). The web dashboard and the desktop app edit the same file, and
`GET`/`PUT /v3.0/api/settings/routing` read and replace it. A routed call raises a `route_selected` event (a
transcript notice), and its usage record carries the rule in `routingRule`. Usage telemetry's database gained the
`routing_rule` column in schema version 3; older databases are migrated in place.

## `prompts.json`

Named, switchable **prompt profiles**, the prompts mux sends to the model. Edit them in the interactive shell with **`Ctrl+P`** or the **`/prompts`** command (also in the `F1` menu): a large editor lets you switch the active profile, edit each prompt, and add / rename / remove profiles. Changes apply to the running session and are saved here.

Each profile carries three prompts; **an empty field inherits the built-in default**, so a profile only stores what it customizes:

| Field | Purpose |
|---|---|
| `systemPrompt` | The main system prompt (persona) sent with every turn. Keeps the `{WorkingDirectory}` and `{ToolDescriptions}` placeholders, which mux fills in at run time. |
| `toolsDisabledPrompt` | Used instead of `systemPrompt` when the active endpoint does not support tools. Keeps `{WorkingDirectory}`. |
| `compactionPrompt` | The system prompt for the automatic history-compaction sidecar call. |

```json
{
  "prompts": [
    {
      "name": "Default",
      "isActive": true,
      "systemPrompt": "",
      "toolsDisabledPrompt": "",
      "compactionPrompt": ""
    }
  ]
}
```

Exactly one profile is active. The active profile's `systemPrompt` (when non-empty) is the primary source for the system prompt, see the resolution priority below.

## `system-prompt.md`

Optional plain-text or markdown file used as the default system prompt when no higher-priority override is present.

Resolution priority:
1. `--system-prompt <path>`
2. active `prompts.json` profile `systemPrompt` (when non-empty)
3. `settings.json.systemPromptPath`
4. `system-prompt.md` in the active config directory
5. built-in default prompt

## Environment Variables

`mux` recognizes:

| Variable | Description |
|---|---|
| `MUX_CONFIG_DIR` | override the active config directory |
| `MUX_IGNORE_CERT_ERRORS` | set to `1`, `true`, `yes`, or `on` to disable TLS certificate validation for mux-owned network requests; set to `0`, `false`, `no`, or `off` to force it off |
| `MUX_OBSERVABILITY_ENABLED` | turn OpenTelemetry export on or off (`observability.enabled`) |
| `MUX_OTLP_ENDPOINT` / `MUX_OTLP_PROTOCOL` | OTLP collector endpoint and protocol (`grpc` or `httpprotobuf`) |
| `MUX_PROMETHEUS_ENABLED` / `MUX_PROMETHEUS_PORT` | in-process Prometheus `/metrics` endpoint for long-running processes |
| `MUX_OTEL_SERVICE_NAME` | the `service.name` mux reports as |
| `MUX_CLOUD_ENABLED` | turn the Mux Cloud connection on or off (`cloud.enabled`) |
| `MUX_CLOUD_SERVER_URL` | Mux Cloud server URL (`cloud.serverUrl`) |
| `MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL` | allow or refuse tool approvals from Mux Cloud (`cloud.allowRemoteToolApproval`) |
| `MUX_NO_UPDATE` | set to `1`, `true`, or `yes` to turn off the daily update check (overrides `update.autoCheck`); `mux update` still works when run by hand |
| `MUX_UPDATE_BASE_URL` | the release feed `mux update` and the update check use, in the GitHub release layout (default `https://github.com/jchristn/Mux/releases`, or the one the installer recorded); for mirrors and tests |

Config values may reference environment variables using `${VAR_NAME}`, `%VAR_NAME%`, `$VAR_NAME`, or `$env:VAR_NAME`. The interactive endpoint wizard accepts the same forms and writes stored references as `${VAR_NAME}`. If both `--config-dir` and `MUX_CONFIG_DIR` are present, the CLI flag wins.

Certificate-error bypass applies to mux-created LLM HTTP clients, external-search provider HTTP clients, `web_retrieve` browser navigation, and Playwright browser installation. It does not change TLS behavior for shell commands launched with `run_process` or for external MCP server processes.

## CLI Override Notes

Common CLI overrides:
- `--config-dir`
- `--endpoint`
- `--model`
- `--base-url`
- `--adapter-type`
- `--temperature`
- `--max-tokens`
- `--context-window`
- `--compaction-strategy`
- `--ignore-cert-errors`
- `--insecure`
- `--approval-policy`
- `--system-prompt`
- `--working-directory`

These override config values after endpoint selection.

## REST server & tray agent (`settings.json` `rest`)

mux has a local REST + WebSocket server and a system-tray agent that hosts it. The agent starts the server
whenever it runs, and every user surface (the terminal UI, the desktop app, and the VS Code extension) starts
the agent if it is not running; set `MUX_AGENT_AUTOSTART=0` (or `mux.server.autoStart` to false in VS Code) to
turn that off. `mux serve` runs the server without the agent. Configure the server under the `rest` block:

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

| Field | Type | Notes |
|---|---|---|
| `hostname` | string | Bind host. Default `127.0.0.1` (loopback). |
| `port` | int | Bind port, clamped 1-65535. Default 8710. |
| `ssl` | bool | Bind with SSL. Default false. |
| `apiKey` | string or null | Local API key; auto-generated on first `mux serve` when blank. Literal or `${VAR}`. |
| `allowedOrigins` | string array | Browser origins allowed to call the API cross-origin. Default empty: CORS is closed. `*` is ignored. |
| `corsAllowOrigin` | string | Deprecated single allowed origin, read as one more `allowedOrigins` entry. Default empty; the old default `*` is ignored. |
| `requestHistory.enabled` | bool | Record calls to the local API in `requests.db` (credentials redacted). Default true. Applies at once. |
| `requestHistory.retentionDays` | int | Days recorded requests are kept, 1-3650. Default 7. |
| `requestHistory.maxBodyBytes` | int | Most bytes kept of each request and response body, 0-1048576. Default 65536. |
| `requestHistory.maxEntries` | int | Most recorded requests kept, 100-1000000. Default 10000. |

Environment overrides: `MUX_REST_HOST`, `MUX_REST_PORT`, `MUX_REST_APIKEY`. The server is **opt-in** and never
starts from a plain `mux`/`mux print` run. `GET /v3.0/api/settings/fields` lists every setting the server can change
with `PATCH /v3.0/api/settings`, and which ones need `POST /v3.0/api/restart`. Full reference: [REST_API.md](REST_API.md).

## Mux Cloud (`settings.json` `cloud`)

Mux Cloud lets you use this machine from a browser on another computer or from your phone, exactly as if you were
at it. Sign in once with `mux cloud login` (or `/cloud login` in the terminal UI, the Mux Cloud window in the
desktop app, the Mux Cloud panel in the dashboard's Settings, or `mux: Connect to Mux Cloud` in VS Code). Your email
and password are exchanged for a machine credential, which is saved here; the password is never stored. The process
that owns the local hub port (normally the tray agent) then keeps one outbound WebSocket open to Mux Cloud. It
watches this file, so signing in or out from any surface applies without a restart.

```json
{
  "cloud": {
    "enabled": true,
    "serverUrl": "https://app.usemux.ai",
    "machineId": "mch_01JD3M5ZK7T2R8W4Q6Y9P3N1A0",
    "machineName": "studio-mac",
    "machineSecret": "mcs_...",
    "accountEmail": "you@example.com",
    "allowRemoteToolApproval": true,
    "heartbeatSeconds": 20,
    "reconnectMaxDelaySeconds": 60,
    "allowInvalidCertificates": false
  }
}
```

| Field | Type | Notes |
|---|---|---|
| `enabled` | bool | Connect when signed in. Set by sign-in, cleared by sign-out. Default false. |
| `serverUrl` | string | Mux Cloud URL. Default `https://app.usemux.ai`. Point it at your own server to self-host. |
| `machineId` | string or null | Machine id issued at sign-in. Written only by signing in or out. |
| `machineName` | string or null | How this machine is listed in Mux Cloud. Null uses the host name. |
| `machineSecret` | string or null | This machine's Mux Cloud credential. Written only by signing in or out, and masked in every API response. Anyone who can read it can connect as this machine. |
| `accountEmail` | string or null | The account the machine is signed in to, for display. |
| `allowRemoteToolApproval` | bool | Whether users signed in to Mux Cloud may approve tools that edit files or run commands on this machine. Default true. When false, runs started through Mux Cloud deny those tools; local use is unaffected. |
| `heartbeatSeconds` | int | Proposed heartbeat interval, clamped 5-300. The server's value wins. Default 20. |
| `reconnectMaxDelaySeconds` | int | Largest delay between reconnect attempts, clamped 5-3600. Default 60. |
| `allowInvalidCertificates` | bool | Accept an invalid TLS certificate from a self-hosted server. Default false. |

`enabled`, `machineId`, `machineSecret`, and `accountEmail` are changed only by signing in or out
(`SettingsLoader.UpdateCloud`): a surface that saves an older copy of `settings.json` never signs the machine out or
back in. Every other field follows the usual last-save-wins rule and is editable from every surface, including
through Mux Cloud itself.

Anyone signed in to the Mux Cloud account can operate this machine remotely, including approving tools unless
`allowRemoteToolApproval` is false. Turn it off with `mux cloud remote-approval off`, `/cloud remote-approval off`,
the checkbox in the desktop app or dashboard, or `MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL=false`.

`mux cloud status` shows the connection as `Not signed in`, `Off` (signed in, but the connection is turned off or no
mux process is running it), `Connecting`, `Connected`, `Reconnecting`, `Signed out` (the credential was rejected; sign
in again), or `Removed` (the machine was removed in Mux Cloud), with a plain-language reason such as "This machine's
clock is off by more than 2 minutes". Every surface shows the same labels, translated where the surface is. Only one process per
machine runs the tunnel (a `cloud-tunnel.lock` file in the config directory). The protocol is described in
[WEBSOCKETS_API.md](../WEBSOCKETS_API.md#9-mux-cloud-tunnel-client-side).

## Usage telemetry (`settings.json` `telemetry`)

Every model call is recorded to a local SQLite database (`~/.mux/usage.db` by default), token counts,
time-to-first-token, streaming time, total latency, throughput, finish reason, and success, tagged with the
endpoint, model, command, session, and call kind. The store is written concurrently by every mux instance
(WAL mode, no external process) and read by the TUI `/usage` view and the `mux serve` dashboard. Capture is
best-effort: a telemetry fault never affects a run.

```json
{
  "telemetry": {
    "enabled": true,
    "retentionDays": 90,
    "databasePath": null,
    "pricingEnabled": true,
    "maxRows": 5000000
  }
}
```

| Field | Type | Notes |
|---|---|---|
| `enabled` | bool | Whether usage is captured/persisted. Default true. When false, no database is opened and the dashboard/`/usage` show an empty state. |
| `retentionDays` | int | Days of history to keep; rows older are pruned on open and daily. Clamped 0-3650; 0 keeps forever. Default 90. |
| `databasePath` | string or null | Override for the database file. Blank resolves to `usage.db` under the config directory. |
| `pricingEnabled` | bool | Whether derived cost is shown (from `pricing.json`). Default true. |
| `maxRows` | int | Secondary retention guard: max rows regardless of age. Floored at 1000. Default 5,000,000. |

Environment override: `MUX_TELEMETRY_ENABLED` (`1`/`true`/`0`/`false`) toggles capture without editing the file.

## OpenTelemetry export (`settings.json` `observability`)

mux always emits OpenTelemetry metrics and traces through the .NET `Meter` and `ActivitySource` named `Mux` (and the
REST server through Watson's `Watson` meter and source). This block controls whether the mux executables (`mux`,
`mux serve`, the tray agent, the desktop app) start an exporter that ships them, plus logs, to an observability stack
such as the bundled [`docker/compose.yaml`](../docker/compose.yaml). Export is **off by default**.

```json
{
  "observability": {
    "enabled": false,
    "serviceName": "mux",
    "otlpEnabled": true,
    "otlpEndpoint": "http://127.0.0.1:4317",
    "otlpProtocol": "grpc",
    "prometheusEnabled": false,
    "prometheusHostname": "127.0.0.1",
    "prometheusPort": 9464,
    "logsEnabled": true,
    "lokiEnabled": false,
    "lokiEndpoint": "http://127.0.0.1:3100/otlp",
    "traceSamplingRatio": 1.0,
    "metricsExportIntervalMs": 15000,
    "grafanaUrl": "http://127.0.0.1:3000",
    "prometheusUrl": "http://127.0.0.1:9090",
    "tempoUrl": "http://127.0.0.1:3200",
    "lokiUrl": "http://127.0.0.1:3100"
  }
}
```

| Field | Type | Notes |
|---|---|---|
| `enabled` | bool | Master switch. Default false: no exporter, no port, no connection. |
| `serviceName` | string | `service.name` on every signal. Default `mux`. |
| `otlpEnabled` / `otlpEndpoint` / `otlpProtocol` | bool / string / string | Push over OTLP. Defaults `true` / `http://127.0.0.1:4317` / `grpc` (`httpprotobuf` uses port 4318). |
| `prometheusEnabled` / `prometheusHostname` / `prometheusPort` | bool / string / int | In-process `/metrics` for long-running processes only. Defaults `false` / `127.0.0.1` / 9464 (clamped 1-65535). Unauthenticated. |
| `logsEnabled` | bool | Export diagnostic log lines with trace correlation. Default true. |
| `lokiEnabled` / `lokiEndpoint` | bool / string | Push logs straight to Loki 3.x. Defaults `false` / `http://127.0.0.1:3100/otlp`. |
| `traceSamplingRatio` | number | Root-span sampling, clamped 0-1. Default 1.0. |
| `metricsExportIntervalMs` | int | OTLP metric push cadence, clamped 1000-300000. Default 15000. |
| `grafanaUrl`, `prometheusUrl`, `tempoUrl`, `lokiUrl` | string | Browser URLs on the dashboard's External services card. Display only. |

Environment overrides: `MUX_OBSERVABILITY_ENABLED`, `MUX_OTLP_ENDPOINT`, `MUX_OTLP_PROTOCOL`, `MUX_PROMETHEUS_ENABLED`,
`MUX_PROMETHEUS_PORT`, `MUX_OTEL_SERVICE_NAME`. Every metric, span, dashboard, and alert is documented in
[TELEMETRY.md](../TELEMETRY.md).

## Model pricing (`pricing.json`)

Cost is derived at read time from a user-editable pricing table, so a rate correction re-values history. A
curated set of defaults is seeded on first run and manifest-tracked (`pricing.seeded.json`) so upgrades add
new model defaults without resurrecting rows you deleted or overwriting edited rates. Unknown models cost
nothing until you add a rate (edit this file or use the dashboard **Pricing** page).

```json
{
  "version": "2026-09",
  "models": {
    "claude-opus-4-8": { "inputPerMTok": 15.0, "cachedInputPerMTok": 1.5, "outputPerMTok": 75.0 },
    "gpt-4o":          { "inputPerMTok": 2.5,  "cachedInputPerMTok": 1.25, "outputPerMTok": 10.0 }
  }
}
```

Rates are US dollars per million tokens: `inputPerMTok` (uncached prompt), `cachedInputPerMTok` (cache-read),
and `outputPerMTok` (completion). Cost for a call is `(input − cached)·input + cached·cachedInput + output·output`.
Local models (Ollama, vLLM) have no default entry and cost 0.

A model id with a date suffix (`claude-opus-5-5-20261101`, `gpt-5.5-2026-11-01`), an `@version` tag, or a
`publishers/.../models/` prefix is priced by its base entry when it has no entry of its own.

### Pricing sources (`settings.json` `pricing`)

Instead of keeping `pricing.json` current by hand, you can let a pricing provider supply the prices. The default
source is `file`: prices come only from `pricing.json`, exactly as before. Set the source to `weathertop` to read
live list prices from [Weathertop](https://weathertop.info), a public service that reads each AI provider's official
pricing page every hour.

```json
{
  "pricing": {
    "source": "weathertop",
    "refreshHours": 24,
    "overridesWin": true,
    "autoRefresh": true,
    "weathertop": {
      "baseUrl": "https://weathertop.info",
      "providers": ["openai", "anthropic", "google", "xai", "google-vertex"],
      "timeoutSeconds": 20,
      "maxRetryAfterSeconds": 30
    }
  }
}
```

| Field | Default | Notes |
|---|---|---|
| `source` | `file` | `file` (pricing.json only) or a registered provider name (`weathertop`). An unknown name falls back to pricing.json with a warning. |
| `refreshHours` | `24` | Hours before cached provider prices count as stale. Clamped to 1 through 168. |
| `overridesWin` | `true` | When true, an entry you added or edited in `pricing.json` beats the provider's price for that model; when false, the provider wins. |
| `autoRefresh` | `true` | Refresh stale prices in the background when they are next used. A refresh never blocks a run. |
| `weathertop.baseUrl` | `https://weathertop.info` | Point it at a self-hosted Weathertop (the service is Apache-2.0). |
| `weathertop.providers` | the five shown | Upstream providers to fetch; an unknown one is skipped with a warning. |
| `weathertop.timeoutSeconds` | `20` | Per request, 1 through 300. |
| `weathertop.maxRetryAfterSeconds` | `30` | Longest `Retry-After` honored once after a 429, 0 through 120. |

How the effective table is built: the curated defaults, then the provider's cached prices, then your `pricing.json`
overrides (an entry that is not a default, or whose rate differs from the default). With `overridesWin: false` the
provider is applied last. When a model is offered by several upstreams (Anthropic and Vertex, for example) the
endpoint's own provider is preferred.

Provider prices are cached in `pricing-cache/<provider>.json` under the config directory, written atomically, and
never replaced by an empty or malformed response; `pricing-cache/<provider>.status.json` records the last attempt and
error. Until the first refresh succeeds, or while the service is unreachable, the last good cache (or `pricing.json`)
stays in use, and a failed refresh is retried no sooner than 15 minutes later. Mux sends Weathertop only `GET`
requests naming upstream providers; no prompts, files, or usage leave the machine. The one exception is
`mux pricing estimate`, which you run yourself and which posts only the model id and token counts you give it.

Every surface can read and change the source: `mux pricing` (CLI), `/pricing` (terminal), the **Pricing** page
(dashboard), the Pricing window (desktop), **mux: Choose pricing source** and **mux: Refresh pricing** (VS Code), and
`GET`/`PUT /v3.0/api/pricing/source`, `POST /v3.0/api/pricing/refresh`, and `GET /v3.0/api/pricing/providers` (REST).
A finished refresh is announced on the WebSocket as `pricing_refreshed`.

Adding another provider takes one class that implements `IPricingProvider` (`Mux.Core.Pricing`) and one line in
`PricingProviderRegistry.CreateDefault`.

## `subagents.json` (subagent delegation)

Subagents are named personas the model can delegate a self-contained sub-task to via the
`spawn_subagent` tool. Each runs in an **isolated conversation**, it never sees or mutates the
parent's history, so delegating focused work (a review, a scoped search, a mechanical change) keeps
the primary agent's context clean and lets a cheaper or more specialized model do the work. The tool is
offered to the model only when at least one valid subagent is defined.

```json
{
  "subagents": [
    {
      "name": "reviewer",
      "description": "Reviews a diff or file for bugs and risks; read-only.",
      "systemPrompt": "You are a meticulous code reviewer. Inspect the described files and report concrete bugs and risks. Do not modify any files.",
      "endpointName": null,
      "allowedTools": ["read_file", "grep", "glob", "list_directory", "file_metadata"],
      "maxIterations": null,
      "isolation": null
    }
  ]
}
```

| Field | Type | Notes |
|---|---|---|
| `name` | string | Unique name the model selects by; empty names are dropped. |
| `description` | string | Shown to the model in the `spawn_subagent` schema so it can pick the right one. |
| `systemPrompt` | string | Fully replaces the parent's system prompt for the isolated child run; required. |
| `endpointName` | string or null | Endpoint the subagent runs under; `null` inherits the parent's endpoint. |
| `allowedTools` | string[] | Tool-name globs the child is limited to; empty inherits the parent's tool policy. A tight list is the main way to constrain a delegated task. |
| `maxIterations` | int or null | Agent-loop cap for the child; `null` inherits the parent's cap. |
| `isolation` | string or null | `worktree` runs the subagent in its own git worktree on a new `mux/subagent/<name>` branch (see [USAGE.md](USAGE.md#worktree-isolation)); `null` or `none` uses the shared working tree. Any other value makes the definition invalid. The `isolation` argument of `spawn_subagent` overrides it per call. |

A subagent cannot itself spawn subagents, and it never carries the parent's task plan. `spawn_subagent`
does not hold the workspace write lease, so a delegated task's own mutating tools serialize normally.

## `keybindings.json` (custom key chords)

Overrides the default key chord bound to any command, by command id. A chord uses TUIKit syntax
(`"ctrl+k"`, `"f5"`); `null` unbinds the command's default chord. An unparseable chord is ignored (the
built-in binding stays), so a typo never breaks startup. The override applies to every surface, key
bindings, the menu bar, and footer hints. Run `/help` (or press `F1`) to see the current command ids and
their chords.

```json
{
  "bindings": {
    "mux.clear": "ctrl+k",
    "mux.save": null
  }
}
```

Common command ids: `mux.quit`, `mux.endpoint`, `mux.clear`, `mux.sidebar.toggle`, `mux.save`,
`mux.export`, `mux.undo`, `mux.redo`, `mux.queue`, `mux.steer` (send into the running turn, default `ctrl+enter`),
`mux.prompts`, `mux.menu`.

## `hooks.json` (plugin system: hooks & custom commands)

The plugin system extends mux with **out-of-process** event hooks and custom slash commands, no code is
loaded into the mux process. Both are launched as a literal argument vector (never through a shell), so
arguments are passed verbatim with no interpolation.

```json
{
  "hooks": [
    {
      "name": "notify-start",
      "event": "session-start",
      "command": "notify-send",
      "args": ["mux session started"],
      "blocking": false,
      "timeoutMs": 15000
    },
    {
      "name": "block-secrets",
      "event": "user-prompt-submit",
      "command": "python3",
      "args": ["/home/me/.mux/guard.py"],
      "blocking": true,
      "timeoutMs": 5000
    },
    {
      "name": "no-env-writes",
      "event": "pre-tool-use",
      "matcher": "write_file|edit_file|multi_edit",
      "command": "python3",
      "args": ["/home/me/.mux/guard_writes.py"],
      "timeoutMs": 5000
    },
    {
      "name": "format-after-edit",
      "event": "post-tool-use",
      "matcher": "write_file|edit_file",
      "command": "pwsh",
      "args": ["-NoProfile", "-File", "/home/me/.mux/format.ps1"]
    },
    {
      "name": "tests-must-pass",
      "event": "stop",
      "command": "bash",
      "args": ["/home/me/.mux/check_tests.sh"],
      "timeoutMs": 120000
    }
  ],
  "commands": [
    { "name": "deploy", "description": "Run the deploy script", "command": "bash", "args": ["scripts/deploy.sh"], "timeoutMs": 60000 }
  ]
}
```

**Hooks** run when a lifecycle event fires. Supported events:

| Event | When it fires | Vetoable |
|---|---|---|
| `session-start` | Once when the interactive shell starts | No |
| `user-prompt-submit` | When a prompt is submitted, before the turn runs | Yes |
| `session-end` | Once on a clean exit | No |
| `pre-tool-use` | After a tool call is approved, before it runs (every surface) | Exit 2 blocks the call |
| `post-tool-use` | After a tool call runs (every surface) | No; output is added to the result |
| `stop` | When the model finishes a run (every surface) | Exit 2 makes the model continue (at most 3 times per run) |

The event payload is delivered to the hook as a JSON document on **stdin**; the hook's **stdout** is
surfaced into the transcript. For a vetoable event, a hook with `"blocking": true` that exits non-zero
**blocks** the action (the prompt is refused). A hook whose command cannot start is treated as absent, so
a typo never wedges the session. `timeoutMs` is clamped to `100-600000` (default 15000).

**Tool hooks** (`pre-tool-use`, `post-tool-use`) and **stop hooks** run inside the agent loop, so they apply in the
terminal, `mux print`, the desktop app, and the web dashboard. They follow Claude Code's contract, so hooks written
for it port by changing only the configuration:

- `matcher` selects tools with the same glob syntax as `--allow-tools` (`*`, `?`, case-insensitive, whole name),
  with `|` between alternatives (`write_file|edit_file`). Empty matches every tool; it is ignored for other events.
- The stdin payload carries `hook_event_name` (`PreToolUse`, `PostToolUse`, or `Stop`), `session_id`, and `cwd`.
  Tool hooks also get `tool_name`, `tool_call_id`, and `tool_input` (the arguments as a JSON object);
  `post-tool-use` adds `tool_response` (`success`, `content`). Stop hooks get `stop_hook_active` (true after a stop
  hook already made the model continue in this run) and `last_assistant_message`.
- Exit codes: 0 continues. **2** speaks to the model: `pre-tool-use` blocks the call (the tool does not run and the
  hook's stderr is returned as the tool result), `post-tool-use` appends its stderr to the result, and `stop` sends
  its stderr back as a new user message so the model keeps working. Any other exit code, a timeout, or a command
  that cannot start is reported as a warning and the run goes on; a broken hook never blocks work.
- For `post-tool-use`, stdout from an exit-0 hook is appended to the tool result as `[hook <name>] <text>`.
- `blocking` does not apply to these events; the exit code decides.
- Each outcome is reported as a `hook` event in `--output-format jsonl` (`hookEvent`, `hookName`, `outcome`
  of `blocked`, `appended`, `continued`, or `warning`, `exitCode`, `toolName`, `toolCallId`, `message`), and a
  blocked call also produces an `error` event with code `tool_call_blocked_by_hook`.

**Custom commands** register as `/<name>` on the interactive command surface. Invoking one runs the
command out-of-process in the working directory and posts its output into the transcript. `timeoutMs`
defaults to 30000. Inspect the configured hooks and commands with `mux plugin list`.

### Timed tool approval

Set `"toolAutoApproveSeconds": 10` in `settings.json` to give each interactive tool
approval prompt a ten-second countdown. An endpoint can set the same property to
another number, set it to `0` to wait for an explicit decision, or leave it `null`
(or absent) to inherit the global setting. Negative values normalize to zero.
The settings and endpoint forms in the TUI, desktop, dashboard, and VS Code expose
these fields; a blank endpoint field means inherit.

The countdown approves **only the pending call**. Approve, Deny, Escape/close, or
turn cancellation resolves the prompt immediately. Countdown time starts when the
prompt is displayed and pauses when a TUI prompt is covered, a desktop dialog is
inactive, or a browser/webview is hidden. Existing immediate approval policies and
`autoApproveTools: true` still skip prompts; `deny` continues to deny without opening
a countdown. Headless `mux print`, the MCP server's `run` approval ceiling, and
external permission-prompt brokers do not gain a timeout-based grant.
