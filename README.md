<p align="center">
  <img src="assets/logo-green.png" width="360" alt="mux">
</p>

<p align="center">
  <em>Your AI agent, your models, your infrastructure.</em>
</p>

<p align="center">
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License"></a>
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-10.0-purple.svg" alt=".NET 10"></a>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/version-3.0.0-blue.svg" alt="v3.0.0"></a>
  <a href="https://github.com/jchristn/Mux/actions/workflows/ci.yml"><img src="https://github.com/jchristn/Mux/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://www.nuget.org/packages/Mux.Core"><img src="https://img.shields.io/nuget/v/Mux.Core.svg" alt="NuGet Mux.Core"></a>
</p>

[Get started](#getting-started) · [Mux Cloud](#mux-cloud) · [Model providers](#model-providers) · [CLI usage](#cli-usage) · [Configuration](#configuration) · [Documentation](#documentation)

Version 3.0.0 is in development on `main`; 2.1.0 is the released version.

Version 2.1.0 adds `/rename` (alias `/title`) to the terminal UI. It names the session, and the name shows in your
terminal tab, in the session browser, and on every other surface. The terminal's own title comes back when mux exits.

Version 2.0.0 added [Mux Cloud](#mux-cloud) ([app.usemux.ai](https://app.usemux.ai)): sign a machine in with
`mux cloud login` (or from the desktop app, dashboard, VS Code, or the tray menu) and use it from any browser, or
from the Mux Cloud app for iPhone, iPad, and Android, as if you were at it.

Version 1.8.0 moved the `openai` adapter to OpenAI's Responses API on PolyPrompt 4.0, so every current
OpenAI model works, including the codex-tuned coding models, and reasoning models keep their reasoning
across tool calls and resumed sessions. Model listing covers OpenAI, Anthropic, Gemini, Bedrock, and
Azure OpenAI, keyed adapters fall back to their standard API-key environment variables, reasoning effort
gains `none`, `xhigh`, and `max`, and the usage views show the effort actually sent. Credentials are API
keys only. See [model providers](docs/PROVIDERS.md) for the one change to check: an `openai` endpoint
pointed at a Chat Completions gateway should use `openai-compatible`.
It also added fourteen color palettes, plus your own, shared by the terminal, desktop app, web dashboard, and VS
Code, along with a blinking caret in the palette's cursor color. The terminal endpoint editor covers all 11
adapters, and models can be imported from any endpoint on every surface. See
[color palettes](docs/CONFIG.md#color-palettes).

Version 1.7.0 brought the same usage charts to the terminal, desktop app, web dashboard, and VS Code:
calls by outcome with failure reasons, tokens by model, endpoint, provider, or call kind, latency box plots,
usage by dimension, and a token heatmap, over ranges up to a year or all time, with click-through from any
bucket to the calls behind it. See [usage analytics](docs/USAGE.md#usage-analytics).

Version 1.6.0 added opt-in `bash` and `powershell` MCP tools
(`mux mcp serve --allow-bash --allow-powershell`),
configurable tool-approval countdowns, and a faint, responsive MUX watermark in an
idle TUI conversation. See [MCP usage](docs/USAGE.md#mux-as-an-mcp-server-mux-mcp-serve)
and [configuration](docs/CONFIG.md) for setup and Windows behavior.

## What is mux?

`mux` is an AI coding agent that gives you a Claude Code / Codex-like experience using the backend and model you choose — from the terminal, a web dashboard, a desktop app, or your editor. It connects to local runners, self-hosted inference servers, and hosted models through native and OpenAI-compatible adapters. See [model providers](#model-providers) for the supported connections.

`mux` can read and write files, run commands, search code, and manage a project across five surfaces that all share one engine (`Mux.Core`):
- **Interactive terminal UI** — a full-screen REPL with per-job transcripts, a tool-approval modal, slash commands, and resumable sessions (`mux`).
- **Non-interactive command surface** — single-shot runs for scripting and automation, including machine-readable `jsonl` output (`mux print`, `mux --print`).
- **Local web dashboard** — `mux serve` hosts a loopback, token-guarded REST + WebSocket API and an embedded single-page web dashboard (chat, configuration, usage/pricing analytics, sessions), run in the background by a cross-platform system-tray agent. Web chats persist server-side into the shared session store, so they appear (and resume) in the TUI and desktop app too; read-only by default, `mux serve --allow-tools` lets mutating tools prompt the browser for approval.
- **Cross-platform desktop app** — `mux Desktop`, an Avalonia client with conversations/threads, streaming chat, the full set of configuration managers, and the usage dashboard.
- **VS Code extension** — `mux` in the editor: a chat panel with in-editor tool approvals, inline commands and code actions (explain, fix, tests, refactor, commit message), editor context injection, and the shared session store, driven over the local `mux serve` API. Source in `src/Mux.VSCode`; see `docs/VSCODE.md`.

Away from the computer, [Mux Cloud](#mux-cloud) puts those machines in reach of any browser and of the Mux Cloud
mobile app for iPhone, iPad, and Android.

`mux` does not install or manage model runners. You bring your own local or remote inference backend, and `mux` connects to it.

## Screenshots

<details>
<summary>Click to expand</summary>

**Interactive TUI** — the terminal experience (`mux`)

<p align="center"><img src="assets/screenshots/tui-0.png" alt="mux TUI screenshot 1" width="900"></p>
<p align="center"><img src="assets/screenshots/tui-1.png" alt="mux TUI screenshot 2" width="900"></p>
<p align="center"><img src="assets/screenshots/tui-2.png" alt="mux TUI screenshot 3" width="900"></p>
<p align="center"><img src="assets/screenshots/tui-3.png" alt="mux TUI screenshot 4" width="900"></p>
<p align="center"><img src="assets/screenshots/tui-4.png" alt="mux TUI screenshot 5" width="900"></p>

**Desktop app** — the cross-platform Avalonia client (`mux Desktop`)

<p align="center"><img src="assets/screenshots/desktop-0.png" alt="mux Desktop screenshot 1" width="900"></p>
<p align="center"><img src="assets/screenshots/desktop-1.png" alt="mux Desktop screenshot 2" width="900"></p>
<p align="center"><img src="assets/screenshots/desktop-2.png" alt="mux Desktop screenshot 3" width="900"></p>
<p align="center"><img src="assets/screenshots/desktop-3.png" alt="mux Desktop screenshot 4" width="900"></p>

**Web dashboard** — the browser UI served by `mux serve`

<p align="center"><img src="assets/screenshots/web-0.png" alt="mux web dashboard screenshot 1" width="900"></p>
<p align="center"><img src="assets/screenshots/web-1.png" alt="mux web dashboard screenshot 2" width="900"></p>
<p align="center"><img src="assets/screenshots/web-2.png" alt="mux web dashboard screenshot 3" width="900"></p>
<p align="center"><img src="assets/screenshots/web-3.png" alt="mux web dashboard screenshot 4" width="900"></p>

</details>

## Highlights

- Backend-agnostic: one CLI for local and remote model runners
- Built-in tools: file edit/read/write/delete, directory management, glob, grep, process execution, and rendered web retrieval. File edits preserve existing UTF-8/UTF-16/UTF-32 encoding, BOM, and line endings; new files use UTF-8 without a BOM.
- External web search: optional Tavily and You.com providers expose `web_search` for result discovery
- Shell-aware process execution metadata: `run_process` tells the model which OS and shell it will run under
- MCP tool servers: define `stdio`/HTTP servers in `mcp-servers.json` or manage them with `/mcp`; the interactive UI connects to them, discovers their tools, exposes those tools to the model, and shows per-server connectivity
- Project instructions: `MUX.md`, `AGENTS.md`, or `CLAUDE.md` files from the repository root down to the working directory (plus a user-level `~/.mux/MUX.md`) are loaded into the system prompt on every surface, so a repository already set up for Codex or Claude Code works in mux unchanged
- Skills: versioned Markdown-plus-code capabilities in `~/.mux/skills` (and checked into a project under `.mux/skills`, `.claude/skills`, or `.agents/skills`) that turn a request into a fixed, deterministic procedure or a reusable playbook; run one by name with `/<skill> args` on any surface, author, inventory, and manage them in-app with `/skills` (or the `mux skill` verb), and a curated default set ships on first run. Project skills with commands load only after `/trust`, and skills declare `appliesTo` globs so only the relevant ones are listed to the model
- TUIKit interactive UI (`v0.8.2`): a full-screen shell with per-job transcripts, a job sidebar, a multi-line composer, slash commands / key bindings / menu over one command catalog, an interactive tool-approval modal, and autosaved resumable sessions. Multiple prompts run as concurrent background jobs (a single-writer lease serializes file edits); enqueue-while-busy lets you start a new job or append to the focused one. See `USAGE.md`.
- Loops: `/loop 5m <prompt>` re-runs a prompt on a fixed interval and `/loop <prompt>` lets the model pace itself with a `schedule_next` tool (an iteration that does not call it stops the loop); every loop has an iteration cap, iterations never overlap typed prompts or each other, `/loops` lists, pauses, resumes, and cancels them, the sidebar shows the next fire time, and loops persist with the session (restored paused). Headless: `mux print --loop 5m "<prompt>"` or `--loop self`. Skills `loop-until`, `fix-until-green`, `ci-watch`, and `flaky-test-hunt` cover the in-turn loops
- Background tasks: for a large request the model lays out the work as a tracked plan of tasks and advances them as it goes; the interactive shell draws a live checklist that updates in place (pending → running → done), the sidebar shows `TASKS n/m`, `/tasks` opens a viewer to inspect and hand-annotate the plan, and the plan persists across save/resume. A `task_plan_updated` event is emitted in `jsonl` mode for orchestrators. See `USAGE.md`
- Subagents: define named subagents in `~/.mux/subagents.json` and the model can delegate a scoped sub-task to one with the `spawn_subagent` tool; each runs in an isolated conversation (its own system prompt, endpoint, and tool allow-list) and returns only its final answer, keeping the primary agent's context clean
- Universal prompt management (`v0.12.3`): every string mux feeds a model — the persona, the compaction framing, the tool descriptions, the little tool-result payloads — is legible and editable, never buried in code. A single catalog defines every prompt with a sensible default (grouped by kind), overrides persist to `~/.mux/prompts.json`, and each surface (terminal, desktop, web, VS Code) can browse the catalog and edit or reset any entry; prompt profiles now expose all three persona fields. Editable over REST via `/v3.0/api/prompts/catalog`. See `docs/PROMPTS.md`
- Smart large-file context (`v0.12.3`): a file too big to inline becomes a navigable **map** (a structural outline with line ranges, so the model reads exact ranges with `read_file(offset, limit)`) instead of being truncated or refused — with **summarize** (a cached map-reduce summary that keeps line pointers) and **truncate** modes selectable per a `context` settings group. `read_file` returns a map by default, and `POST /v3.0/api/context/file` lets thin clients (the VS Code extension) offload mapping/summarizing to the server
- **Cross-surface session portability**: the terminal UI, desktop app, and web dashboard are three windows onto **one** session store (`~/.mux/sessions`, keyed by a shared session id). Start a conversation in any surface and pick it up in any other — the full transcript comes with it, in any ordering (web → TUI, desktop → web, and back). Every surface can **see, resume, rename, duplicate, export, and delete** the same sessions. Web chats persist server-side automatically (no lost turns if you close the tab), and tool-call structure survives the round trip. Sessions also record their working directory so a resumed agent continues against the same project. Point every surface at the same directory (or share it) and your work follows you.
- Local session export: `/export` (or `mux export <id>`) renders a session to a self-contained HTML file and Markdown — server-free, no network
- Custom keybindings: rebind or unbind any command's key chord in `~/.mux/keybindings.json`
- Undo/redo: in a git repository, mux snapshots the working tree before each turn so `/undo` and `/redo` roll a turn's file changes back and forward (git plumbing only — your branch, history, and stash are untouched)
- Retry and rewind: `/retry [new text]` rolls the last turn back (its files in a git repository, and the conversation) and runs it again, or runs the new text in its place; outside git it rewinds the conversation only and says so. `/undo --conversation` (or `-c`) also removes the undone turn from the conversation, and `/redo` puts it back. Every surface has it: the terminal, the desktop app (a Retry button, menu item, and palette entry), the dashboard and VS Code (a Retry button on the last turn), and `POST /v3.0/api/sessions/{id}/retry`; other open windows follow through the `session_rewound` event
- Plugin system: out-of-process event hooks (`session-start`, `user-prompt-submit`, `session-end`, and the tool-level `pre-tool-use`, `post-tool-use`, and `stop`) and custom `/<name>` slash commands configured in `~/.mux/hooks.json`; inspect with `mux plugin list`. Tool hooks follow Claude Code's payload and exit-code contract (exit 2 blocks a call, appends feedback, or makes the model continue), take an optional tool-name `matcher`, and run on every surface
- Interaction: `@path` mentions attach files to a prompt (with path completion in the terminal); persistent memory (`remember`, `recall`, `forget`, `#` quick-add, `/memory`, `mux memory`) carries facts across sessions per project and globally; plan mode (`/plan`, Shift+Tab, `mux print --plan`) explores read-only and then executes an approved plan; and the model can ask a multiple-choice or yes/no question with `ask_user`
- MCP server: `mux mcp serve` exposes mux to Claude Code, Codex, or any MCP client over stdio or Streamable HTTP (`--http <port>`, optional bearer key), with a `run` tool for headless turns plus read-only session, endpoint, and skill tools; built on Voltaic. Runs are recorded in usage telemetry, and stdio logs show message summaries instead of prompts (`--log-messages` for the full log). `scripts/<os>/run-mcp-server.sh` serves a source checkout. See `archive/MCP_SERVER_PLAN.md` and USAGE.md
- Worktree isolation: subagents with `"isolation": "worktree"` run in their own git worktree on a `mux/...` branch without the shared write lease; unchanged worktrees are removed and changed ones are kept on their branch with a summary. `mux worktree list|prune|remove`, `/worktrees` (terminal and desktop), the `/v3.0/api/worktrees` REST routes, and `scripts/<os>/worktrees.sh` manage them, and the desktop subagent editor has an Isolation choice. See `archive/WORKTREE_ISOLATION_PLAN.md`
- Background processes: the model starts dev servers, watchers, and `docker compose up` with `process_start` (optionally waiting for a ready line), reads only new output with `process_output`, and stops them with `process_stop`; output is kept in a bounded buffer, the number of running processes is capped, and everything is killed when the session ends. `/processes` in the terminal and desktop lists, shows output, and stops them, and the sidebar shows each one. The `react-dev-server` skill starts a React dev server this way and reports its URL
- Structured automation support: `mux print --output-format jsonl` emits one machine-readable event per line
- Local REST server & tray agent (`v0.9.0`, opt-in): `mux serve` starts a loopback-bound, token-guarded REST + WebSocket API (Watson 7) over mux's in-process services; a cross-platform Avalonia system-tray agent hosts it in the background with **About / Launch Mux / Exit**. Never auto-starts from a plain run. See `docs/REST_API.md`
- **Command completion and model switching**: slash-command suggestions in TUI, desktop, web chat, and VS Code; `/endpoint <name>` completion and direct switching in TUI, desktop, and web. Every surface records model changes as saved transcript notices, excluded from model context.
- Usage analytics: every model call is recorded to a local SQLite database (`~/.mux/usage.db`, multi-process safe, no external service) — tokens, cost, time-to-first-token, streaming time, latency, and throughput. See it via `/usage` and the live sidebar cost in the TUI, or the **Usage** and **Pricing** pages on the `mux serve` dashboard (charts and token heatmaps over time with endpoint/model filters; heatmaps have labeled axes and clock-aligned buckets). The TUI `/usage` view fills the screen. Cost derives from an editable `pricing.json`. See `docs/CONFIG.md`
- Pricing sources: instead of maintaining `pricing.json` by hand, switch the pricing source to [Weathertop](https://weathertop.info) for live list prices from each provider's official pricing page, cached locally, refreshed in the background, and never blocking a run; your own `pricing.json` entries stay as overrides. `mux pricing`, `/pricing`, the dashboard and desktop Pricing views, VS Code commands, and `/v3.0/api/pricing/source` all show the source, its freshness, and a Refresh action. The provider abstraction (`IPricingProvider`) takes a new source as one class plus one registration. See `docs/CONFIG.md`
- Desktop app (`v0.11.0`): `mux Desktop` is a cross-platform Avalonia client that links `Mux.Core` in-process. It offers streaming chat with Markdown, tables, and syntax-highlighted code (with per-response copy), thinking and tool-call cards, and auto-safe tool approvals; **parallel conversation tabs** that each run their own agent turn concurrently (switch tabs mid-turn without blocking); conversations/threads with AI-summarized titles, rename/export/bulk-delete; a command palette (`Ctrl+K`) and slash commands; MCP tools and skills in turns; live context/usage stats and the `mux serve` usage dashboard (candlestick charts with endpoint/conversation filters). Configuration is fully managed in-app — endpoints (with model import and validation), MCP servers (with connectivity checks), prompt profiles, skills, subagents, pricing, hooks, custom commands, keybindings, and web-search providers, plus a grouped settings surface, `/compact` and `/effort`, system/light/dark/**high-contrast** theming, and **full localization in 11 languages** (with right-to-left support for Arabic). Launch it with `scripts\windows\run-desktop.bat` / `./scripts/macos/run-desktop.sh` / `./scripts/linux/run-desktop.sh`. See `docs/DESKTOP.md`
- Run lifecycle (`v0.12.0`): `mux serve` tracks each streamed run as an addressable object you can list (`GET /v3.0/api/runs`), inspect (`GET /v3.0/api/runs/{runId}` — status, counters, task plan), and cancel (`POST /v3.0/api/runs/{runId}/cancel`, cooperative and server-side). The `/v3.0/ws` WebSocket is a live per-run event bridge: subscribe by run or session id and replay-then-tail the same event envelope `mux print --output-format jsonl` emits. Stop in the dashboard and the VS Code extension now cancels server-side. **Live session mirroring** works across surfaces — a run on one surface can be watched read-only on another (`mux mirror <sessionId>` in the terminal, `/mirror` in the dashboard, *Mirror a session's live run* in VS Code); the desktop app publishes its in-process runs through its embedded server. See `docs/REST_API.md`
- Observability (`v1.1.0`): OpenTelemetry metrics, traces, and logs for operators. `Mux.Core` emits on the `Mux` meter and activity source (agent runs and their stages, LLM calls with time-to-first-token and tokens, tools, approvals, MCP, web search, git checkpoints, hooks, subagents, the job pipeline, the write lease, the usage writer, sessions), the REST server adds Watson's HTTP metrics and per-request spans, and `mux`, the tray agent, and the desktop app export it all (OTLP, optional in-process Prometheus, Loki logs with trace correlation) when `observability.enabled` is on. `docker/compose.yaml` brings up a provisioned Prometheus + Tempo + Loki + Grafana stack with six per-domain dashboards and alert rules, and the web dashboard's home page links to it. See [TELEMETRY.md](TELEMETRY.md)
- Engine as a library: `Mux.Core` (and `Mux.Search`) publish to NuGet with a symbol package, so you can build your own experiences on the mux engine (`AgentLoop`, `SessionStore`, `McpToolManager`, `UsageQueryService`, `SettingsLoader`)
- Config isolation: set `MUX_CONFIG_DIR` to run with a fully isolated config directory
- Health checks: `mux probe` validates config, backend reachability, auth, and model access
- Endpoint & model inspection: `mux endpoint list`/`show` report the configured endpoints, and `mux endpoint models` live-enumerates the models each backend advertises (OpenAI, Anthropic, Gemini, Bedrock, Azure OpenAI, xAI, Ollama, and OpenAI-compatible servers) — as a table or `--output-format json`; `mux probe` and `mux endpoint show` add notes for settings that have no effect or are likely to fail

## Getting Started

Every surface — the terminal UI, the web dashboard, the desktop app, and the VS Code extension — runs on the
same `mux` engine and the same configuration under `~/.mux`. Install the CLI once and all four surfaces share
your endpoints, sessions, and settings. Pick the surface (or surfaces) you want below; they are not mutually
exclusive, and a conversation started in one resumes in another.

### Install the command in one line

For the `mux` command alone (the terminal UI, `mux print`, and `mux serve`), with no admin rights:

```bash
curl -fsSL https://usemux.ai/install.sh | sh        # macOS and Linux
```

```powershell
irm https://usemux.ai/install.ps1 | iex             # Windows (PowerShell)
```

The script picks the archive for your machine from the latest release, checks it against the release's
`SHA256SUMS`, and installs it for your user: `~/.local/bin/mux` on macOS and Linux (it prints the line to add to your
`PATH` if needed), `%LOCALAPPDATA%\Programs\mux-cli` on Windows (added to your user `PATH`). Pin a version with
`sh -s -- --version 3.1.0` or `$env:MUX_VERSION = '3.1.0'`, and preview with `--dry-run` / `-DryRun`. Read the scripts
first if you like: [install.sh](scripts/install/install.sh) and [install.ps1](scripts/install/install.ps1); every
release also attaches them, at `https://github.com/jchristn/Mux/releases/latest/download/install.sh` and `install.ps1`.
Update later with `mux update`: it installs a new release only after checking its signed `SHA256SUMS` (see
[SECURITY.md](SECURITY.md#release-signatures)), and `mux update --check` only reports. For the desktop app and tray
agent, use an installer below.

### Download an installer

Installers for macOS, Windows, and Linux are on the
[latest release](https://github.com/jchristn/Mux/releases/latest). They are self-contained, so no .NET SDK is needed.
Each one installs the desktop app, the `mux` command, and the tray agent, which starts when you log in.

| OS | Download | Notes |
| --- | --- | --- |
| macOS (Apple silicon or Intel) | `mux-<version>-osx-arm64.pkg` or `-osx-x64.pkg` (recommended) | Installs mux, adds `mux` to your PATH, and starts the tray agent. A `.dmg` is also available for drag-and-drop installs. |
| Windows (x64 or arm64) | `mux-<version>-win-x64-setup.exe` or `-win-arm64-setup.exe` | Adds `mux` to your PATH |
| Linux (x64 or arm64) | `.deb`, `.rpm`, or `.AppImage` | `sudo apt install ./mux_<version>_amd64.deb`, `sudo dnf install ./mux-<version>-1.x86_64.rpm`, or `chmod +x` the AppImage |
| CLI only, any OS | `mux-<version>-<rid>.tar.gz` / `.zip`, or `Mux.Cli.<version>.nupkg` | Unpack and put `mux` on your `PATH` |

Every release has one `SHA256SUMS` file covering every download. [INSTALL.md](INSTALL.md) has the full steps,
uninstalling, and checksum verification.

> [!IMPORTANT]
> **These builds are not code-signed, so Windows and macOS block the first launch.** This is expected and does not
> mean the download is damaged. mux is free, open-source software, and signing certificates are an ongoing cost we
> choose not to pass on. To confirm a file is the one published, check it against `SHA256SUMS`.

- **macOS:** macOS shows *"mux" Not Opened. Apple could not verify "mux" is free of malware that may harm your Mac or
  compromise your privacy.* with **Move to Trash** and **Done** buttons. To open it anyway:
  1. Click **Done**. Do not click Move to Trash.
  2. Open **System Settings > Privacy & Security** and scroll down to **Security**.
  3. Next to *"mux" was blocked to protect your Mac*, click **Open Anyway**. The button only appears for about an
     hour after the blocked attempt; if it is missing, try to open mux again first.
  4. Click **Open Anyway** again in the dialog that follows and enter your password. You only do this once.

  Or skip the prompt in Terminal: `xattr -dr com.apple.quarantine ~/Downloads/mux-<version>-osx-arm64.pkg` before
  opening the `.pkg`, or `xattr -dr com.apple.quarantine /Applications/mux.app` after copying the app from the
  `.dmg`. On macOS 15 and later, Control-click > **Open** no longer bypasses this prompt.
- **Windows:** "Windows protected your PC": click **More info**, then **Run anyway**. If your browser warns that the
  file *isn't commonly downloaded*, choose **Keep**. For a `.zip`, run `Unblock-File` on it (or right-click >
  Properties > Unblock) before extracting.
- **Linux:** no prompt. Make an AppImage executable with `chmod +x` before running it.

To build from source instead, follow the steps below.

### Prerequisites

- **.NET 10 SDK.** Mux targets `net10.0` only.
- **A model backend.** Choose a [supported provider](#model-providers). For a local start with [Ollama](https://ollama.com):

  ```bash
  ollama pull qwen2.5-coder:7b
  ollama serve
  ```

### Install the CLI (the foundation for every surface)

```bash
git clone https://github.com/jchristn/Mux.git
cd Mux

# Windows
scripts\windows\install-tool.bat

# Linux (use scripts/macos/ on macOS)
./scripts/linux/install-tool.sh

# WSL 2 (use scripts/wsl/ on WSL 1)
./scripts/wsl2/install-tool.sh
```

`scripts/` has one folder per platform: `macos/`, `linux/`, `windows/`, `wsl/` (WSL 1) and `wsl2/`
(WSL 2). Every folder has the same scripts, and each script is complete for its platform and refuses
to run on the wrong one:

| Script | What it does |
|---|---|
| `install-tool` / `reinstall-tool` / `remove-tool` | Install, replace or uninstall the `mux` global tool (refuses while `mux` is running) |
| `run-tui` / `run-desktop` / `run-agent` | Run the terminal UI or desktop app from source, or start the installed tray agent; all three install or refresh the per-user agent when needed and start it |
| `run-mcp-server` | Build and serve mux as an MCP server (stdio by default) |
| `run-at-startup` / `remove-from-startup` | Start the agent at login, or stop doing so |
| `kill-mux` | Stop every running mux process |
| `worktrees` | List, prune or remove mux's subagent worktrees |
| `publish-desktop` / `build-installers` | Self-contained desktop build / native installers for this OS |
| `publish-nuget` / `publish-vscode` | Publish the NuGet libraries / the VS Code extension |
| `generate-builtin-skills` | Regenerate `BUILTIN_SKILLS.md` |

Under WSL, use `scripts/wsl2/` (WSL 2) or `scripts/wsl/` (WSL 1), not `scripts/linux/` (which
refuses to run under WSL). The WSL scripts drop the Windows PATH (so a Windows `claude`, `node` or
`dotnet` is never picked up), add `~/.dotnet/tools` (and a user-local `~/.dotnet` when no other
Linux `dotnet` exists) to PATH, and explain how to recover from a CRLF checkout (it shows up as
`bash\r: No such file or directory`). `run-at-startup.sh` registers a hidden launcher in the Windows
Startup folder instead of a systemd or desktop autostart entry; each distro gets its own launcher. The desktop app and agent need WSLg on WSL 2 (no tray icon); on
WSL 1 they need an X server on Windows with `DISPLAY` set.

On Linux and WSL, the desktop app and the agent need the X11 client libraries Avalonia loads, and
every .NET program needs ICU. Stock WSL images and minimal installs often lack them (WSLg provides only
the display), and the failure shows up only at startup as `Unable to load shared library 'libICE.so.6'`
or `Couldn't find a valid ICU package`. `install-tool`, `reinstall-tool` and `run-at-startup` install
whatever is missing with apt-get (or dnf), through sudo; set `INSTALL_SYSTEM_PACKAGES=0` to have them
print the command instead. The launchers (`run-agent`, `run-desktop`, `run-tui`) only check and say
what is missing. On Ubuntu (including WSL) the packages are:

```bash
sudo apt install libx11-6 libice6 libsm6 libxext6 libxrandr2 libxi6 libxcursor1 libxfixes3 libfontconfig1 libicu74
sudo apt install xclip           # copy to clipboard from the TUI
sudo apt install wslu xdg-utils  # WSL: open links in the Windows browser
```

`install-tool` and `reinstall-tool` also build the desktop app ("Mux") and the tray agent ("Mux Agent") as
self-contained apps and install them twice, for you and for every user of the machine; `remove-tool` removes
both copies:

| OS | For you | For all users |
|---|---|---|
| macOS | `~/Applications/Mux.app`, `Mux Agent.app` | `/Applications/Mux.app`, `Mux Agent.app` |
| Linux, WSL | `~/.local/share/mux/apps/{desktop,agent}` (or under `$XDG_DATA_HOME`), with menu entries in `~/.local/share/applications` | `/opt/mux/{desktop,agent}`, with menu entries in `/usr/share/applications` |
| Windows | `%LOCALAPPDATA%\Programs\Mux\{Desktop,Agent}`, with Start Menu shortcuts | `%ProgramFiles%\Mux\{Desktop,Agent}`, with all-users Start Menu shortcuts |

The all-users copy needs administrator rights: on macOS and Linux the scripts write directly when they can
(macOS admin accounts can write `/Applications`) and otherwise use `sudo`, which may prompt; on Windows run
the script from an elevated prompt. Without those rights the scripts print a warning, keep the per-user
install, and succeed. Set `MUX_SYSTEM_INSTALL=0` to skip the all-users copy. The scripts refuse to replace an
app that is running from either location. On macOS, `run-desktop.sh` refreshes and opens the per-user
`Mux.app` (quit a running copy first).

Every user surface starts the tray agent when it is not already running: the terminal UI and the desktop app
at startup, and the VS Code extension through `mux agent start` when it connects. An agent from an older
version is replaced, but only by a copy of the current version. The `run-desktop` and `run-tui` scripts on
every OS first install or refresh the per-user agent when it is missing or from another version (set
`MUX_REFRESH_AGENT=1` to force a rebuild) and start it, so launching from source always brings up a current
agent too. They look for it in `MUX_AGENT` (a path to the executable or its folder), beside the
running program, in the install that program came from, then in the per-user and all-users installs above,
and finally in a source checkout's build output. `mux agent status` shows whether it runs and which
executable would be started. Set `MUX_AGENT_AUTOSTART=0` to stop the terminal UI and desktop app from
starting it, or `mux.server.autoStart` to false in VS Code.

`run-agent` starts that installed per-user agent (installing or refreshing it first when it is missing or stale)
and says so when one is already running. `run-at-startup` installs or refreshes the per-user tray agent (the same per-user copy `install-tool` puts in
place, without needing administrator rights) and registers that installed agent to start at login on every
platform: a LaunchAgent on macOS, a systemd user service or XDG autostart entry on Linux, those or a Windows
Startup-folder launcher on WSL, and the `HKCU\...\Run` key on Windows. `remove-from-startup` unregisters it and
leaves the app installed. `run-agent` runs it
without registering it (it sets `MUX_AGENT_AUTOSTART=0`, which turns off the agent's own first-run
login registration), and `kill-mux` stops a launchd- or systemd-managed agent through its supervisor
so it does not come straight back.

<details>
<summary>Framework selection and packaging scripts</summary>

Mux targets `net10.0` only. The source run, tool-install, and packaging scripts still accept a
leading `net10.0` (or `--framework net10.0` / `-f net10.0`, or `MUX_TFM=net10.0`) so existing
invocations keep working; any other framework is refused. Building from source requires the .NET 10 SDK.

`publish-desktop` takes `[RID] [TFM]`, `[RID] --framework <TFM>`, or just `--framework <TFM>` for the
host runtime. `build-installers` accepts a positional framework or `--framework <TFM>` alongside its
version and `--dry-run` arguments. Windows `publish-nuget.bat` accepts the framework after the API key.
Scripts that remove installations or publish the VS Code extension need no framework argument.

</details>

To pin a released version without building, download the self-contained CLI archive for your platform from
[GitHub Releases](https://github.com/jchristn/mux/releases). Each archive holds a single `mux` binary and needs no
.NET runtime:

```bash
curl -fsSL https://github.com/jchristn/mux/releases/download/v2.1.0/mux-2.1.0-linux-x64.tar.gz | tar xz -C /usr/local/bin mux
```

Archives are `mux-<version>-<rid>.tar.gz` for `linux-x64`, `linux-arm64`, `osx-x64`, and `osx-arm64`, and
`mux-<version>-win-x64.zip` and `-win-arm64.zip` for Windows. Each release lists every file's SHA-256 in `SHA256SUMS`.

On first run mux seeds `~/.mux/endpoints.json` (a default local Ollama endpoint) and `~/.mux/settings.json`.
Set `MUX_CONFIG_DIR` before first launch if you want an isolated config directory. The full walkthrough is in
[GETTING_STARTED.md](docs/GETTING_STARTED.md).

To confirm the model and tools work end to end, run `mux` and try:

```text
mux> create a file called hello.py that prints "hello world", then read it back to verify. if the file already exists, overwrite it. when finished, delete the file.
```

You should see `write_file` and `read_file` tool calls, the file created on disk, and the contents read back.

### Terminal UI

The interactive terminal UI is the default surface — just run the command with no arguments:

```bash
mux
```

You get a full-screen REPL with per-job transcripts, a job sidebar, a multi-line composer, slash commands and
key bindings, an interactive tool-approval modal, and autosaved, resumable sessions. Type `/?` (or press `F1`)
for the command menu, `/endpoint` (or `Ctrl+E`) to switch models, and `/sessions` to browse and resume past
conversations. Type `/end` to see matching commands; use Up/Down and Tab to complete. `/endpoint <name>`
suggests configured endpoint names and switches directly when submitted; bare `/endpoint` and `/endpoints`
open endpoint management. Submitted prompts retain the composer's dark grey background. The current prompt
pins to the top only when it would scroll out of view, with ` ...` indicating a longer prompt.

`/usage` opens fullscreen analytics with token heatmaps, timeframe selection, and labeled axes. Toasts use
severity colors; hidden `/toast debug`, `/toast info`, `/toast warn`, and `/toast error` commands can test them
(`/toast ?` lists levels). For scripting, `mux print --output-format jsonl` runs the same engine non-interactively. See
[USAGE.md](docs/USAGE.md).

### Web dashboard

Start the local server and open the browser dashboard:

```bash
mux serve                   # add --allow-tools to let browser chats run mutating tools with approval
```

`mux serve` hosts a loopback-bound, token-guarded REST + WebSocket API and the web dashboard (a React
single-page application embedded in the server, see `dashboard/README.md`) at the printed URL (default `http://127.0.0.1:8710/dashboard`) — chat, configuration, session
management, and usage/pricing analytics. A cross-platform system-tray agent can host it in the background;
from the tray you can open the dashboard, the terminal, or the desktop app, reach Mux Cloud and Settings, and
find help (documentation, changelog, issues, and the [Discord server](https://discord.gg/tRAN8HgvK5)). Chat supports slash-command
completion and `/endpoint <name>` selection: Tab completes a suggestion, while Enter on an endpoint
suggestion switches immediately and leaves a saved notice in the conversation. Per-response telemetry is
retained on reload, and its info tooltip stays within the conversation area. Usage includes token heatmaps.
See [docs/REST_API.md](docs/REST_API.md).

### Desktop app

Launch the Avalonia desktop client:

```bash
# Windows
scripts\windows\run-desktop.bat

# Linux (use scripts/macos/ on macOS)
./scripts/linux/run-desktop.sh
```

`mux Desktop` links `Mux.Core` in-process and offers streaming chat with Markdown, tables, and
syntax-highlighted code; **parallel conversation tabs** that each run their own turn concurrently;
AI-summarized conversation titles with rename/export/bulk-delete; a command palette (`Ctrl+K`); the full set
of in-app configuration managers; the usage dashboard with token heatmaps; and a UI localized into 11
languages. Slash commands and endpoint names offer completion; Enter on an endpoint suggestion switches
immediately and records a saved conversation notice. **Use this model** in an endpoint row's action menu
also selects it for the conversation. macOS has native File, Edit, View, Configure, Tools, Window, and Help
menus. Prompt preparation runs off the UI thread. Each response's info button shows tokens
processed across the turn's model calls, with input/output totals and estimated context size
in the details. Model timings distinguish the first call's time to first token, streaming summed
across all calls, and total turn time. A short prompt can still send a large tool catalog on every call. MCP tool
descriptions are sent once in the tool definitions, with only names repeated in the system prompt. See
[docs/DESKTOP.md](docs/DESKTOP.md).

### VS Code extension

Install **mux-ai** from the VS Code Marketplace (or search "mux" in the Extensions panel), then open the mux
view in the activity bar. On the first message the extension connects to a running `mux serve` or starts one
for you on loopback with a generated key. You get a streaming chat panel with in-editor tool approvals and
per-turn stats, inline commands and code actions (explain, fix, generate tests, refactor, commit message,
summarize diff, review file), editor context injection, a **Manage** view for endpoints / MCP servers /
prompts / subagents / skills / settings, a native usage dashboard, and the shared session store. The chat
composer completes slash commands, and endpoint selections leave saved model-switch notices that also
render when opening conversations from other clients. Source lives
in `src/Mux.VSCode`; the full guide is in [docs/VSCODE.md](docs/VSCODE.md).

## Mux Cloud

[Mux Cloud](https://app.usemux.ai) lets you use the mux on your own computers from anywhere: a browser on another
computer, or the **Mux Cloud** app on your phone or tablet. It is the same mux, with the same conversations, tool
approvals, endpoints, and settings, as if you were sitting at the machine. The service is free while in alpha, made by
Lattice AI, and open source ([github.com/jchristn/MuxCloud](https://github.com/jchristn/MuxCloud)).

Mux Cloud does not run an agent of its own. mux keeps running on your computer, with your models and your files,
and Mux Cloud relays between that computer and wherever you are. The computer has to have mux installed, be signed
in to Mux Cloud, and be turned on.

### Connect a machine

1. [Install mux](#getting-started) on the computer (Windows, macOS, or Linux) and set up an endpoint as usual.
2. Create a free account at [app.usemux.ai](https://app.usemux.ai), or in the mobile app.
3. Sign the machine in with the same account:

   ```text
   mux cloud login          Sign this machine in (email and password; the password is never stored)
   mux cloud status         Show the connection (Not signed in, Off, Connected, Reconnecting, Signed out, Removed)
   mux cloud remote-approval off   Refuse tool approvals that come through Mux Cloud
   mux cloud logout         Sign this machine out
   ```

   The same controls are in the terminal UI (`/cloud`), the desktop app (Mux Cloud window), the dashboard
   (Settings, Mux Cloud), VS Code (`mux: Connect to Mux Cloud`), and the tray agent's menu.

The process that owns the local hub port, normally the tray agent, keeps one outbound WebSocket open to Mux Cloud, so
the machine needs no inbound port, port forwarding, or VPN. Sign in as many machines as you like; each one appears
in your account under its host name (or `cloud.machineName`).

### From a browser

Sign in at [app.usemux.ai](https://app.usemux.ai) to see every machine and whether it is online, busy, or waiting on
you. Open a machine to get its full mux dashboard, relayed from the machine itself: chat, sessions, tool approvals,
configuration, and usage. The account pages cover your profile, password, signed-in sessions, removing a machine, and
deleting the account.

### From your phone or tablet: the Mux Cloud app

The **Mux Cloud** app for iPhone, iPad, and Android is a remote for mux. It needs a computer running mux, connected
as above; without one it has nothing to show.

- **App Store** (iPhone and iPad): [Mux Cloud](https://apps.apple.com/app/id6837555331)
- **Google Play** (Android phones and tablets): [Mux Cloud: coding agent](https://play.google.com/store/apps/details?id=ai.usemux.app)

Both listings were submitted for review in November 2026; the links work once the stores publish them.

With it you can:

- See your machines and which are online, busy, or waiting on you.
- Open any conversation and keep going, or start a new one in any folder on the machine, with any endpoint and model.
- Watch replies stream in live, including runs started at the computer or on another device.
- Approve or deny the commands and file edits mux wants to make, and answer the questions it asks while it works.
- Stop a run, undo a turn's file changes, or switch models mid-conversation.
- Get a notification when a run needs you or finishes.
- Manage endpoints and models, MCP servers, prompts, subagents, hooks, commands, skills, memory, worktrees,
  processes, and project trust, and read the usage and cost dashboards.

The app also has Face ID, Touch ID, or fingerprint lock, light and dark themes, a split view on tablets, and 12
languages. Its source is `src/MuxCloud.Mobile` in the MuxCloud repository.

### Security and privacy

- **Your code and conversations stay on your machines.** Mux Cloud passes them through and does not store them.
- **Your account can operate your machines.** Anyone signed in to it can do on a connected machine what you could do
  at its keyboard in mux, including approving tools that run commands and edit files. Keep the password safe.
- **Each machine decides about remote approvals.** Turn them off with `mux cloud remote-approval off` (or the same
  switch on any surface, or `MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL=false`); runs started through Mux Cloud then deny
  tools that change files or run commands, and local use is unaffected.
- **Removing access.** `mux cloud logout` on the machine, or removing the machine in Mux Cloud, cuts it off at once.

### Self-hosting

Mux Cloud is open source. To run your own, follow the [MuxCloud README](https://github.com/jchristn/MuxCloud), set
`cloud.serverUrl` (or `MUX_CLOUD_SERVER_URL`) on each machine, and enter the same server URL on the mobile app's
sign-in screen.

See [docs/CONFIG.md](docs/CONFIG.md#mux-cloud-settingsjson-cloud) for the `cloud` settings and
[WEBSOCKETS_API.md](WEBSOCKETS_API.md) for the tunnel protocol.

## Model providers

Choose a provider, configure a named endpoint, and select it in the surface you use.
All surfaces share `~/.mux/endpoints.json`; CLI runs select an endpoint with
`mux --endpoint <name>`. Native adapters handle each provider's protocol and authentication;
OpenAI-compatible adapters connect to local servers and gateways using that API format.

| Provider or server | Adapter | Connection and credentials |
|---|---|---|
| <a id="ollama"></a>[Ollama](docs/PROVIDERS.md#ollama) | `ollama` | Local or remote Ollama service; no key needed for an ordinary local server |
| <a id="ollama-cloud"></a>[Ollama Cloud](docs/PROVIDERS.md#ollama-cloud) | `ollama-cloud` | Direct cloud API; Ollama bearer key |
| <a id="openai"></a>[OpenAI](docs/PROVIDERS.md#openai) | `openai` | OpenAI Responses API (including codex-tuned models); bearer key or `OPENAI_API_KEY` |
| <a id="anthropic"></a>[Anthropic (Claude)](docs/PROVIDERS.md#anthropic) | `anthropic` | Native Messages API; Anthropic key or `ANTHROPIC_API_KEY` |
| <a id="gemini"></a>[Google Gemini (including the models behind Antigravity)](docs/PROVIDERS.md#google-gemini) | `gemini` | Gemini API; Google AI Studio key or `GEMINI_API_KEY` |
| <a id="azure-openai"></a>[Azure OpenAI](docs/PROVIDERS.md#azure-openai) | `azure-openai` | Azure resource URL (v1 API), deployment name, and API key |
| <a id="vertex"></a>[Google Vertex AI](docs/PROVIDERS.md#google-vertex-ai) | `vertex` | Project, region, and Application Default Credentials |
| <a id="bedrock"></a>[AWS Bedrock](docs/PROVIDERS.md#aws-bedrock) | `bedrock` | Region and AWS environment credentials |
| <a id="xai-grok"></a>[xAI Grok](docs/PROVIDERS.md#xai-grok) | `xai` | Native Responses API; xAI bearer key |
| <a id="vllm"></a>[vLLM](docs/PROVIDERS.md#vllm) | `vllm` | Your inference server's URL and authentication, if enabled |
| <a id="openai-compatible"></a>[LM Studio and other compatible servers](docs/PROVIDERS.md#openai-compatible-servers) | `openai-compatible` | Server or gateway URL and its authentication requirements |

Mux uses API keys only; it does not sign in with Claude, ChatGPT, or Google accounts or
use subscription quotas. Use the endpoint editor to add the connection, model, and
credentials, or edit `endpoints.json` directly. Store secret references such as `${MY_API_KEY}` instead
of literal keys. Select a model that supports tools for coding tasks.

The [provider setup guide](docs/PROVIDERS.md) gives every adapter an endpoint example,
credential setup, and relevant model or protocol notes. The [configuration reference](docs/CONFIG.md)
covers shared settings such as timeouts, context windows, reasoning effort, and tool approval.

## CLI Usage

```text
mux [prompt]                         Interactive REPL (default)
mux [OPTIONS] [prompt]               Interactive with overrides
mux --prompt "<prompt>"              Interactive, no splash, runs the prompt first
mux --print [OPTIONS] <prompt>       Single-shot mode
echo "prompt" | mux --print          Read prompt from stdin
mux probe [OPTIONS]                  Validate config and backend access
mux endpoint <subcommand> [OPTIONS]  Inspect configured endpoints
mux serve [OPTIONS]                   Start the local REST/WebSocket API + web dashboard (opt-in)
mux cloud <login|logout|status>      Connect this machine to Mux Cloud (use it from a browser or phone)
```

Use `mux print` as the preferred non-interactive entrypoint in scripts and automation. `--print` remains supported and is convenient for stdin piping. Use `mux endpoint list`/`ls`/`show` when automation needs to inspect stored endpoint configuration without entering the REPL. Use `mux serve` to bring up the token-guarded local REST API and web dashboard (see `docs/REST_API.md`).

The **desktop app** launches from the repo with `scripts\windows\run-desktop.bat` (Windows), `./scripts/linux/run-desktop.sh` (Linux), or `./scripts/macos/run-desktop.sh` (macOS); see `archive/DESKTOP_APP.md`.

### Options

| Option | Short / Alias | Description |
|---|---|---|
| `--help` | `-h`, `/?` | Show help and exit |
| `--version` | `/version` | Show version and exit; bare `mux -v` also prints the version |
| `--prompt <text>` |  | Interactive only: skip the splash and submit this prompt as the first turn |
| `--print` | `-p` | Single-shot mode |
| `--endpoint <name>` | `-e` | Use a named endpoint |
| `--routing <name>` |  | Use a routing profile from `routing.json` for this run or session (`off` turns routing off) |
| `--model <name>` | `-m` | Override model |
| `--base-url <url>` |  | Override base URL |
| `--adapter-type <type>` |  | Adapter identifier from the [provider table](#model-providers) |
| `--temperature <float>` |  | Override temperature |
| `--max-tokens <int>` |  | Override max output tokens |
| `--context-window <int>` |  | Override the context window size in tokens (1024 - 1048576) |
| `--effort <level>` |  | Reasoning effort: `off`, `none`, `minimal`, `low`, `medium`, `high`, `xhigh`, `max` |
| `--effort-openai-value <str>` |  | Override the exact OpenAI effort value (`reasoning.effort` on `openai`, `reasoning_effort` on Chat Completions servers) |
| `--effort-gemini-budget <int>` |  | Override the Gemini thinking budget (`-1`..`32768`) |
| `--effort-ollama-think <val>` |  | Override the Ollama `think` value (`low`/`medium`/`high`/`true`/`false`) |
| `--show-thinking` |  | Surface the model's reasoning ("thinking") for this run |
| `--max-turns <int>` |  | Override max agent loop iterations (1-1024) |
| `--max-token-budget <int>` |  | Stop with `budget_exceeded` when estimated context tokens exceed this |
| `--compaction-strategy <mode>` |  | Override compaction strategy: `summary` or `trim` |
| `--verify <command>` |  | Run this command after the run changes files and hand a failure back to the model (overrides `verify.command`) |
| `--no-verify` |  | Do not run the verify command for this run |
| `--config-dir <path>` |  | Override the active config directory |
| `--working-directory <path>` | `-w` | Tool execution directory |
| `--system-prompt <path>` |  | Override system prompt file |
| `--append-system-prompt <text>` |  | Append text to the resolved system prompt |
| `--no-project-instructions` |  | Do not load `MUX.md` / `AGENTS.md` / `CLAUDE.md` project instruction files for this run |
| `--no-repetition-guard` |  | Do not stop a model that degenerates into repetition (the guard ends such runs `failed` with `degenerate_output`) |
| `--trust-project-skills` |  | Load the project's checked-in skills that carry commands for this run, without recording a trust decision |
| `--sandbox <posture>` |  | Confinement posture: `none` (default), `read-only`, or `workspace-write` |
| `--allow-tools <globs>` |  | Comma-separated tool-name globs; only matching tools are allowed |
| `--deny-tools <globs>` |  | Comma-separated tool-name globs to deny (deny wins over allow) |
| `--add-dir <path>` |  | Additional writable root under `workspace-write` (repeatable) |
| `--output-schema <path>` |  | print: constrain the final response to a JSON Schema file |
| `--mcp-config <path\|json>` |  | print: load MCP servers from a file or inline JSON (enables MCP) |
| `--strict-mcp-config` |  | print: use only `--mcp-config` servers, ignoring `mcp-servers.json` |
| `--permission-prompt-tool <tool>` |  | print: MCP tool (`server.tool`) that approves or denies tool calls under the `ask` policy |
| `--permission-prompt-timeout <s>` |  | print: seconds to wait for the prompt tool's answer (10-86400, default 900) |
| `--auto-approve-tools <globs>` |  | print: tools that run without asking the prompt tool (comma separated) |
| `--input-format <format>` |  | print: `text` (default) or `jsonl` (multi-turn stdin records) |
| `--output-last-message <path>` |  | Write only the final assistant response text to a file |
| `--resume <id\|title>` |  | print: resume a persisted session by id or title |
| `--continue` |  | print: continue the most recently updated persisted session |
| `--session-id <id>` |  | print: run under a specific session id, creating it if absent |
| `--fork-session` |  | print: persist the resumed run under a new session id |
| `--no-session-persistence` |  | print: do not persist the session to disk for this run |
| `--yolo` |  | Auto-approve tool calls |
| `--approval-policy <policy>` |  | interactive: `ask`, `auto`, or `deny`; print/probe: `auto` or `deny` |
| `--output-format <format>` |  | `text`, `json`, or `jsonl` depending on the command |
| `--stats` / `--no-stats` |  | print: include or omit run statistics and token usage (default: off for `text`, on for `json`/`jsonl`) |
| `--buffer` | `--no-stream` | print: hold `text` output and emit it once at the end instead of streaming |
| `--loop <interval\|self>` |  | print: repeat the prompt every interval (`30s`, `5m`, `1h30m`) or self-paced (`self`) until the loop stops |
| `--loop-max <n>` |  | print: iteration cap for `--loop` (default and maximum: `loopMaxIterations`) |
| `--plan` |  | print: run in plan mode and print the plan instead of executing it |
| `--no-mcp` |  | Interactive only: skip MCP server initialization |
| `--ignore-cert-errors` | `--insecure` | Disable TLS certificate validation for mux-owned network requests |
| `--verbose` | `-v` | Extra progress to stderr in text mode |

### Interactive Commands

Every command is also reachable by key binding and the `F1` menu (one catalog, three surfaces).

```text
/endpoint, /model                 Open the endpoints / models picker (also Ctrl+E)
/endpoints, /models               Aliases for /endpoint
/mcp, /mcp-servers, /servers      Open the MCP servers manager (add / edit / remove)
/skills, /skill                   Open the skills manager (inventory / create / import)
/prompts                          Open the prompt-profile editor (also Ctrl+P)
/effort, /reasoning               Set the active endpoint's reasoning effort level
/thinking, /think                 Toggle displaying the model's reasoning ("thinking")
/sessions                         Browse saved sessions; resume, rename, duplicate, export, or delete
/rename [name|--reset], /title    Name the session and show the name in the terminal tab
/tasks                            View and annotate the focused job's task plan
/loop [interval] [--max N] <text> Repeat a prompt every interval, or self-paced when no interval is given
/loops [cancel|pause|resume <id>] List loops, or cancel (also `all`), pause, or resume one
/processes [output|stop <id>]      List background processes, show recent output, or stop one (also `all`)
/plan [prompt]                    Toggle plan mode, or enter it and submit a prompt (Shift+Tab cycles modes)
/memory [show|edit|delete <name>] List, view, edit, or delete memories (`# text` saves one)
/worktrees                        List, prune, or remove isolated worktrees
/save                             Save the current session
/export, /share                   Export the session to HTML + Markdown (server-free)
/undo, /redo                      Roll the working tree back/forward a turn (git repos)
/undo --conversation              Also remove the undone turn from the conversation
/retry [new text]                 Roll the last turn back and run it again (or the new text)
/theme, /palette                  Pick a color palette (14 built-in or your own; shared by every surface)
/sidebar                          Toggle the sidebar
/borders                          Toggle the boundary lines (off by default)
/mouse                            Toggle mouse capture (on by default)
/menu, /help, /?                  Open the navigable command menu (also F1)
/clear                            Clear the transcript
/exit, /quit, /q                  Quit mux
```

The `/endpoint` picker (also `Ctrl+E`) lists your configured endpoints; pick one to switch the active endpoint for subsequent prompts. The same modal offers **Add**, **Edit**, and **Remove** entries: **Add** and **Edit** run a guided form (adapter, base URL, model, auth mode — `none`, `bearer token`, or `custom headers` — default status, endpoint-scoped tool auto-approval, and optional advanced settings) and probe before saving; **Remove** asks for confirmation and refuses to delete the endpoint active in the current session. All three persist to `endpoints.json`. Endpoints can persist `autoApproveTools: true` so tool calls auto-approve whenever that endpoint is active unless CLI approval flags override it, and can set `maxAgentIterations` (leave it `null` to inherit the global `settings.json` default).

For secret values, the form lets you either store the value directly in `endpoints.json` or store an environment-variable reference. It accepts a bare variable name plus `${VAR}`, `%VAR%`, `$VAR`, and `$env:VAR`, then stores environment references canonically as `${VAR}`. For `ollama`, mux uses Ollama's native API root, so the usual base URL is `http://localhost:11434` (no `/v1`); a trailing `/v1` is tolerated and stripped for this adapter.

Below the configured endpoints (which are separated from the actions by a blank row), the picker also offers **Import from Ollama…** for bulk-importing completion models from a running Ollama server:

1. It prompts for the server's base URL, defaulting to `http://localhost:11434`. A missing scheme is filled in with `http://`, and a trailing `/v1` or slash is stripped so the value matches Ollama's native API root.
2. It queries the server's installed models (`GET /api/tags`) and presents a scrollable multi-select checklist of what it finds. `Space` toggles the highlighted model, `a` toggles all, `Enter` imports the checked models, and `Esc` cancels.
3. Because Ollama's model list does not distinguish completion models from embedding models, **every** installed model is shown with a reminder to select completion models only — leave embedding models (for example `nomic-embed-text`) unchecked.

Any model whose model-plus-endpoint combination is already configured is left out of the checklist, so re-running the import never creates duplicates (the picker's title notes how many were already imported). Each selected model is saved to `endpoints.json` as a new `ollama` endpoint pointing at the normalized base URL, named after the model and de-duplicated against your existing endpoint names, and becomes selectable like any other endpoint.

The `/mcp` command (aliases `/mcp-servers`, `/servers`; also on the `F1` menu under **Model**) opens the MCP servers manager, which edits `mcp-servers.json` through the same modal style as the endpoints picker. Each server row shows a live connectivity glyph — `●` online (with its discovered tool count), `○` offline — followed by the server name and transport detail. The list (separated from the actions by a blank row) sits above a **+ Add MCP server…** entry and, when servers exist, a **- Remove MCP server…** entry; selecting a server row opens its **Edit** form. **Add** and **Edit** run a guided form: a **name**, a **transport** (`stdio` or `http`), and the transport-specific fields — **command**, space-separated **args**, and comma-separated `KEY=VALUE` **env** for `stdio`; **url**, **mcp path** (default `/mcp`), and an **auth** scheme for `http`. Only the selected transport's fields are shown, so switching transports never leaves the other transport's stale values behind. For `http`, the auth scheme is **none**, a **bearer token**, or an **API key** sent in a caller-specified header (default `X-API-Key`); the secret is entered masked, persisted in `mcp-servers.json` under the server's `auth` object, and attached to every request to that server (token and key values support `${VAR}` environment-variable expansion, so secrets can live in the environment rather than in plaintext). The form validates that a `stdio` server has a command and an `http` server has a url. **Remove** asks for confirmation.

Configured MCP servers are connected live: on startup mux connects to each server, queries it for its available tools, and both registers those tools as callable (so the model can invoke them, routed back to the owning server) and appends them to the system prompt so the model is explicitly aware of them. Connectivity is re-validated on a periodic timer, and down servers are periodically retried; the manager's glyphs reflect the current state. Adding, editing, or removing a server through the modal reconnects in the background and takes effect on the next turn — no restart required.

### Reasoning Effort

Reasoning-capable models can trade latency and cost against how hard they think. mux carries one choice — a level — and translates it per backend, so picking `high` sends `reasoning.effort: high` to OpenAI's Responses API, `reasoning_effort: high` to an OpenAI-compatible endpoint, a dynamic thinking budget to Gemini, and `think: high` to Ollama. The level is stored per endpoint in `endpoints.json`; leaving it unset (the default) sends no reasoning field, so existing endpoints behave exactly as before.

`/effort` (alias `/reasoning`; also on the `F1` menu under **Model**) opens a picker — **Off · None · Minimal · Low · Medium · High · Extra high · Max** — with the active level marked. Off sends no reasoning field; None asks the provider to turn reasoning off. Choosing one persists it to the active endpoint and applies it to the next turn; the sidebar shows an `EFFORT` line so the current level stays visible. The endpoint Add/Edit form also carries a **Reasoning effort** field and an advanced **Gemini thinking budget** field for per-endpoint tuning.

Each level's default projection per provider (every value is individually overridable):

| Level | OpenAI `reasoning.effort` (`openai`) | `reasoning_effort` (Chat Completions servers) | Gemini `thinkingBudget` | Ollama `think` |
|---|---|---|---|---|
| Off | *(omitted)* | *(omitted)* | *(omitted)* | *(omitted)* |
| None | `none` | *(omitted)* | `0` | `false` |
| Minimal | `minimal` | `minimal` | `0` | `false` |
| Low | `low` | `low` | `1024` | `low` |
| Medium | `medium` | `medium` | `8192` | `medium` |
| High | `high` | `high` | `-1` (dynamic) | `high` |
| Extra high | `xhigh` | `high` | `-1` (dynamic) | `high` |
| Max | `max` | `high` | `-1` (dynamic) | `high` |

Not every model supports every level; the provider rejects a value its model lacks. The usage call details record the value that was actually sent.

Headless runs set the level with `--effort <level>` (with `off` forcing it off even when the endpoint sets a level) and tune the per-provider values with `--effort-openai-value`, `--effort-gemini-budget`, and `--effort-ollama-think`. The provider overrides apply only when a level is active. A run reports its effective selection in the `run_started` JSONL event under `reasoningEffort`, and `cliOverridesApplied` lists `reasoningEffort` when a flag drove the value.

```bash
mux print --yolo --effort high "review this diff and explain the tradeoffs"
mux print --yolo --effort medium --effort-gemini-budget 16000 "summarize the design doc"
```

Reasoning effort reaches Gemini as `thinkingConfig` only through mux's native Gemini path; when you reach a Gemini model through an OpenAI-compatible endpoint, the level ships as `reasoning_effort` instead. Backends whose model has no reasoning concept ignore the field.

### Model Thinking

Where effort controls how hard a model thinks, thinking display controls whether you see it. Reasoning models emit their deliberation on a separate channel, and mux can surface it — dimmed, above the answer in the chat transcript, and as its own event in headless. It is a property of the endpoint (`showThinking` in `endpoints.json`), off by default, so nothing changes until you turn it on.

`/thinking` (alias `/think`; also on the `F1` menu under **View**) toggles it for the active endpoint, persists the choice, and applies it to the next turn; the sidebar shows a `THINK on/off` line, and the endpoint Add/Edit form carries a **Show thinking (reasoning)** checkbox. When on, thinking streams into the transcript under a dim `💭 thinking` header, kept visually distinct from the answer and never mixed into it. Thinking is display-only: mux never sends the model's reasoning back to the model on the next turn.

Headless runs enable it with `--show-thinking` (overriding the endpoint for that run). In `--output-format jsonl`, thinking arrives as `assistant_thinking` events; in `text` mode it is written to stderr so stdout stays the answer (and `--output-last-message` stays clean).

```bash
mux print --yolo --show-thinking --output-format jsonl "explain the tradeoffs in this design"
```

### Skills

A skill is a versioned folder under `~/.mux/skills/<id>/` holding a `SKILL.md` — YAML frontmatter (name, description, when-to-use, mutation posture, tags, and commands) plus a Markdown body — and optional bundled scripts. Each command runs a fenced code block or a bundled script through an allowlisted interpreter (`bash`, `sh`, `pwsh`, `python`, `node`, `dotnet-script`) with a timeout and captured output, so a fuzzy request becomes the same fixed procedure every time. The Markdown carries judgment; the code carries determinism.

On startup mux discovers every skill, lists the enabled ones in the system prompt, and exposes two tools to the model: `skill` (read a skill's instructions and commands) and `run_skill` (execute one command deterministically, returned like `run_process`). A skill's code runs under the approval policy and the workspace write lease, the same posture as `run_process`. Caller arguments are passed to the interpreter as separate argv entries with no shell in between, so shell metacharacters in an argument are delivered literally rather than interpreted. A curated library of 212 default skills is seeded on first run, and ten opt-in packs add 166 more (engineering, security, data, docs, product, productivity, research, marketing, compliance, business; `mux skill pack list`, `/packs`, the dashboard, or the desktop app). Every skill has a category, shown and editable on every surface (`mux skill category`, `/skills`, the dashboard, desktop, VS Code, REST, and MCP `list_skills`); overrides live in `skills.json`, so SKILL.md is never rewritten. Skills can bundle `scripts/`, `references/`, and `assets/` referenced as `${SKILL_DIR}`, and `mux skill import <folder|git-url>` brings in Claude-format skills, normalizing paths and Claude-specific references. [BUILTIN_SKILLS.md](BUILTIN_SKILLS.md) lists every built-in skill and pack skill by category. It spans git and GitHub (`git-status-vs-head`, `git-commit`, `git-sync`, `git-secret-scan`, …); code review and debugging (`code-review`, `security-review`, `simplify`, `pr-comments`, `test-gap-review`, `debug`, `git-bisect`, `init`, `explain-codebase`); loops (`loop-until`, `fix-until-green`, `ci-watch`, `flaky-test-hunt`); toolchains for .NET, JavaScript and TypeScript, Python, React, Java, C and C++, Go, Rust, Ruby, and PHP (`js-test`, `py-lint`, `java-build`, `cpp-sanitize`, `cargo-clippy`, `ruby-test`, …); mobile builds for Swift and Xcode, Android, and Flutter; runtime upgrades (`dotnet-upgrade`, `node-upgrade`, `py-upgrade`); web frameworks and Storybook (`web-framework`, `storybook`); runtime diagnosis (`log-triage`, `port-inspect`, `bench`); Ansible and Bicep (`ansible`, `bicep`); API contracts (`openapi`, `openapi-client`); containers, Kubernetes, Helm, OpenStack, Terraform, Pulumi, and the major clouds (`k8s-inspect`, `helm`, `aws-ec2`, …), each listed only in projects where it applies; databases, with read-only skills for SQLite, PostgreSQL, MySQL and MariaDB, SQL Server, Oracle, MongoDB, Redis, DynamoDB, Cassandra, Neo4j, and LiteGraph plus `db-migrate`; dependency audits and SBOMs (`deps-audit`, `sbom`); script linting (`shell-lint`); plus repository hygiene, scaffolding, documentation, and developer workflow; on upgrade, mux tops up your `~/.mux/skills` with any newly shipped defaults (tracked in a `.seeded-defaults` manifest) without resurrecting ones you deleted or overwriting your edits.

The `/skills` command (alias `/skill`; also on the `F1` menu under **Model**) opens the manager. The inventory lists each skill with a state glyph — `●` enabled, `○` disabled, `⚠` invalid (the detail view shows why) — its command count, and its tags. Per-skill actions cover view, in-app edit (a near-full-screen `SKILL.md` editor — `Ctrl+S` saves and re-validates, `Esc` cancels), enable/disable, duplicate, and remove; a **+ New skill…** wizard walks you through id, title, description, read-only vs mutating, and interpreter, then writes a working starter skill; and **⬇ Import skill…** brings one in from a local path after validating it. Enable/disable state lives in `~/.mux/skills.json` so toggling never rewrites a hand-edited `SKILL.md`. The same operations are available non-interactively:

```text
mux skill list                       # inventory with validity and enablement
mux skill show <name>                # metadata, commands, and body
mux skill validate [<name>]          # validate one or all; nonzero exit on failure (CI gate)
mux skill run <name> <command> [--arg v ...] [--cwd dir]   # execute deterministically
mux skill new <name>                 # scaffold a skill
mux skill add <path>                 # import from a directory
mux skill eval [case-id]             # measure how well skills would be chosen for realistic prompts
```

Skills are documented in full in `SKILLS_AUTHORING.md`.

The `/borders` command (aliases `/boundaries`, `/lines`; also on the `F1` menu under **View**) toggles optional dark-grey boundary lines, off by default. When on, the shell draws a horizontal rule above the prompt input, a horizontal rule above the queued-messages strip (when one is shown), and a vertical rule in the gutter to the left of the sidebar. The choice persists to `settings.json` as `showBoundaryLines` (also settable there directly) and is applied on the next launch.

External search is configured in `settings.json` (Tavily or You.com); when at least one enabled provider is fully configured the `web_search` tool is enabled. `web_search` discovers candidate results; fetching the contents of a known URL is handled by `web_retrieve`.

### Background Tasks

When a request is large enough to need more than a couple of steps — porting a pattern across several
files, wiring an endpoint through routing and tests — `mux` lets the model break the work into a plan of
tasks and track it as it goes. The model calls two tools to do this: `plan_tasks` lays out the tasks (each
with a short id, a title, and optional `dependsOn` prerequisites), and `update_task` advances one task's
status as work starts and finishes. You do not call these tools; the model does, and the system prompt
tells it when planning is worth the effort. Task planning is on by default and can be turned off with
`taskPlanningEnabled` in `settings.json`.

In the interactive shell the plan renders as a live checklist inside the transcript, updating in place as
each task moves from pending (`◻`) to running (`◼`) to done (`✔`) — a failed task shows `✗` with the
reason, a blocked one `▦`, a skipped one `⊘`. The sidebar shows overall progress as `TASKS n/m`. Because
the checklist holds its place in the transcript, a task completing several turns later updates the original
line rather than reprinting the list. The plan is saved with the session, so resuming a session shows it
exactly where it stood.

Open `/tasks` (also on the `F1` menu under **View**) to inspect the focused job's plan and annotate it by
hand: `c` marks the selected task complete, `i` marks it in progress, `b` blocked, `k` skipped, `p` pending,
and `n` edits its note. Manual changes apply to the same plan the model edits, so they persist and show up
in the sidebar.

For automation, every plan change is a `task_plan_updated` event in `mux print --output-format jsonl`,
carrying the full task snapshot and what changed, and `run_completed` includes a `taskSummary` tally — so an
orchestrator driving `mux` non-interactively can follow subtask progress the same way it follows tool calls.
An opt-in orchestration engine, `TaskOrchestrator`, runs a task DAG as parallel jobs under the same
single-writer workspace lease that protects concurrent jobs. It is gated by `taskParallelismEnabled`
(default off) and is not yet wired into the interactive shell, so today's interactive experience tracks
one job's plan; the engine is used for programmatic orchestration.

### Interactive Input

Interactive mode works like a chat client. Prompt entry supports multi-line editing and paste. After you press `Enter` the prompt runs; you can keep typing and submitting while a turn is in flight, and those prompts queue to run in order as each turn finishes. The sidebar shows the current status and how many prompts are queued.

Each interactive session also maintains a short conversation title. By default mux asks the current model to revisit that title periodically as the discussion evolves. If you set a title manually with `/title <text>`, mux keeps that title fixed until you change it again.

While idle, `Up` and `Down` recall submitted prompts from the current session. `Shift+Enter` and `Ctrl+Enter` insert a newline so you can compose or paste multi-line prompts before submission.

`Esc` cancels the running turn. If a tool approval is needed, mux shows an approval modal — **Approve once**, **Deny**, or **Always this session** (which auto-approves the rest of the session).

New prompts are checked against the context budget before each run. When a prompt would exceed the usable context budget, mux automatically compacts older persisted history before sending the next model call, using the configured compaction strategy (`summary` uses a summary sidecar pass first and trims only if needed; `trim` stays trim-only). `/clear` clears the transcript.

### Interactive Examples

```text
mux> read README.md and suggest improvements
mux> refactor the UserService class to be async
mux> run the tests and fix failures
mux> retrieve https://example.com and summarize the returned text
mux> search the web for recent mux release notes, then retrieve the most relevant result
```

### Web Search And Retrieval

`mux` exposes two separate web tools when tool calling is enabled for the selected endpoint:

- `web_retrieve` fetches a specific HTTP or HTTPS URL with a headless Playwright browser and returns rendered text, title, final URL, status, content type, and optional HTML. It supports Chromium by default and Firefox by request. If the requested Playwright browser is not installed, mux asks Playwright to install it on demand.
- `web_search` searches the public web through configured external providers and returns structured candidate results with URLs and snippets. Tavily and You.com are supported. The tool is exposed only when external search is enabled and at least one enabled provider is fully configured.

Use `web_search` to discover what exists. Use `web_retrieve` to inspect a selected URL or any URL you already know.

Enterprise TLS inspection can cause errors such as `SELF_SIGNED_CERT_IN_CHAIN` while mux connects to LLM endpoints, calls external search providers, retrieves web pages, or downloads Playwright browsers. Use `--ignore-cert-errors` or its `--insecure` alias to disable TLS certificate validation for mux-owned network requests for that run. The same behavior can be enabled with `settings.json` field `ignoreCertErrors: true` or environment variable `MUX_IGNORE_CERT_ERRORS=1`. mux prints a warning when this mode is active. This does not change TLS behavior for commands launched through `run_process` or for external processes started by MCP servers.

### Single-Shot Examples

```bash
mux print --yolo "read README.md and summarize it"
mux print --yolo --endpoint openai-gpt4o "explain this repository"
echo "refactor AuthService" | mux --print --yolo
```

## Automation Contract

Use `mux print` as the non-interactive entrypoint:

```bash
mux print --output-format jsonl --yolo "implement the feature described in TASK.md"
```

### Output Modes

`mux print` produces exactly **four output shapes**, chosen by `--output-format` and `--buffer`, each
optionally carrying token statistics via `--stats` / `--no-stats`:

| Mode | Command | Streaming | Carries stats? |
|---|---|---|---|
| **Streamed text** | `--output-format text` *(default)* | yes — as produced, to `stdout` | no on `stdout`; `--stats` adds a one-line footer to **stderr** |
| **Buffered text** | `--output-format text --buffer` | no — whole answer in one write | no on `stdout`; `--stats` adds a footer to **stderr** |
| **Streamed JSONL** | `--output-format jsonl` | yes — one JSON event per line | **yes by default**; `--no-stats` drops the `usage`/metrics block |
| **Buffered JSON** | `--output-format json` | no — one JSON object at the end | **yes by default**; `--no-stats` drops the `usage`/metrics block |

The rules that make this predictable:

- **Text output never carries statistics on `stdout`.** `stdout` is exactly the assistant's answer, so it
  stays clean for pipes. `--stats` surfaces token counts as a single `mux: tokens …` line on **stderr**.
- **`json` and `jsonl` include statistics by default.** `--no-stats` strips the `usage` object and the
  run-metrics fields, leaving `result`/`status`/`sessionId`/`contractVersion`.
- **`--buffer` (alias `--no-stream`) applies to `text` only.** `json` is always buffered; `jsonl` is always
  streamed. There is no "text with stats on stdout" — that shape does not exist by design.

One copy-paste line per mode:

```bash
# 1. Streamed text (default) — the answer streams to stdout, nothing else
mux print --yolo "summarize README.md"

# 2. Buffered text, with a token/stats footer on stderr
mux print --output-format text --buffer --stats --yolo "summarize README.md"

# 3. Streamed JSONL events (usage rides on the terminal run_completed event)
mux print --output-format jsonl --yolo "summarize README.md"

# 4. Buffered JSON, one object, stats omitted
mux print --output-format json --no-stats --yolo "summarize README.md" | jq '.result'
```

**Token usage (contract v2).** When stats are included, the `json` summary object and the `jsonl`
`run_completed` event carry a `usage` object:

```json
"usage": { "inputTokens": 1234, "outputTokens": 567, "cachedTokens": 512, "reasoningTokens": 0, "totalTokens": 1801, "estimatedTokens": 1750, "costUsd": 0.008237 }
```

`inputTokens`/`outputTokens`/`cachedTokens`/`reasoningTokens`/`totalTokens` are provider-reported (`0` when
the backend reports none); `cachedTokens` is the cache-read part of `inputTokens`. `estimatedTokens` is mux's
own heuristic and mirrors the top-level `finalEstimatedTokens`. `costUsd` is computed from `pricing.json` and
is left out when the model has no rate.

If you need a clean final-response artifact for an orchestrator, add:

```bash
mux print --output-format jsonl --output-last-message result.txt --yolo "implement the feature described in TASK.md"
```

`result.txt` contains only the final assistant response text. If the run fails, mux does not create the file.

For a single machine-readable object instead of a stream, use `--output-format json`:

```bash
mux print --output-format json --yolo "summarize README.md" | jq '.result'
```

`json` emits exactly one object at the end of the run — `result`, `status`, `sessionId`,
`iterationsCompleted`, `toolCallCount`, `errorCount`, `durationMs`, `finalEstimatedTokens`,
`compactionCount`, a `usage` object (see above),
optional `taskSummary`, and `contractVersion` — with the same secret redaction as the `jsonl` stream.
Add `--no-stats` to drop the `usage` object and the run-metrics fields, keeping only `result`, `status`,
`sessionId`, and `contractVersion`. Failures still report on `stderr` with a non-zero exit code rather than
a summary object.

Print runs can be resumed non-interactively. Capture the `sessionId` from one run and continue it in the
next:

```bash
sid=$(mux print --output-format json --session-id review-1 --yolo "start a security review" | jq -r '.sessionId')
mux print --resume "$sid" --output-format json --yolo "now scan the dependencies" | jq -r '.result'
```

Session persistence is opt-in: a plain `mux print` stays stateless, and only a session flag (`--resume`,
`--continue`, `--session-id`, or `--fork-session`) engages the store. Print sessions share the one store
with the interactive `/sessions` browser, so a session started in either surface can be continued in the
other; `--no-session-persistence` reads a session without writing the run back.

For a scripted multi-turn conversation in one process, use `--input-format jsonl`: each stdin line is a
turn record (`{"prompt":"..."}`, or `text`/`content`, or a bare JSON string) and runs against the
accumulating history, so turn N sees turns 1..N-1. Output follows `--output-format` per turn.

```bash
printf '{"prompt":"start a plan"}\n{"prompt":"now refine step 2"}\n' | mux print --input-format jsonl --output-format jsonl --yolo
```

In `jsonl` mode:
- all structured events are written to `stdout`
- each line is a complete JSON object
- default human-readable progress output is suppressed
- every event includes `contractVersion`
- `run_started` and `run_completed` include `sessionId` (empty when the run is not persisted)
- `run_started` includes `sandboxPosture` (`none`, `read-only`, or `workspace-write`); tools refused by the allow/deny lists or the posture surface as `error` events with code `tool_call_denied` (exit `2`)
- `run_started` includes effective non-interactive capability metadata such as `commandName`, `endpointSelectionSource`, `cliOverridesApplied`, built-in tool counts, and MCP support/config status
- `run_started` also includes loop/context metadata such as `maxIterations`, `contextWindow`, `contextWindowSource` (`endpoint`, `cli`, or `default`), `reservedOutputTokens`, `usableInputLimit`, `warningThresholdTokens`, `tokenEstimationRatio`, and `compactionStrategy`
- `run_started` includes `ignoreCertErrors` so consumers can detect whether certificate validation was disabled for mux-owned network requests
- `run_started` includes `reasoningEffort` (the effective level and any per-provider overrides, or `null` when off); `cliOverridesApplied` lists `reasoningEffort` when a `--effort*` flag drove the value
- `run_started` includes `showThinking`; when thinking is enabled, the model's reasoning streams as `assistant_thinking` events, and `cliOverridesApplied` lists `showThinking` when `--show-thinking` drove it
- `run_completed` also includes `finalEstimatedTokens`, `compactionCount`, and a `usage` object (see above). Its `status` is `completed`, `completed_with_errors` (the model answered but something failed along the way), `failed` (the run ended on an error before the model answered, such as a rejected API key or a model stuck repeating itself), `max_iterations_reached`, or `budget_exceeded`; see [docs/USAGE.md](docs/USAGE.md#run-statuses) for the exit code of each. `resumable` says whether a later `--resume` can continue the run (only runs started with a session flag can)
- `--no-stats` drops the run-metrics block and the `usage` object from `run_completed` (and from the `json` summary), leaving identity/status fields; `--stats` forces stats on. Structured output includes stats by default, so this only matters when you opt out
- `error` events keep `code` and also expose `errorCode`, `failureCategory`, and resolved runtime metadata when known (including `budget_exceeded`, classified as `runtime`)

Event types currently emitted:
- `run_started`
- `assistant_text`
- `assistant_thinking`
- `tool_call_proposed`
- `tool_call_approved`
- `tool_call_completed`
- `heartbeat`
- `context_status`
- `context_compacted`
- `error`
- `run_completed`
- `task_plan_updated`
- `verify_started`
- `verify_completed`
- `run_steered`

Default `text` mode for `mux print` remains:
- `stdout`: assistant text
- `stderr`: progress, denial notices, and errors

Exit codes:
- `0`: success
- `1`: config, runtime, backend, or command failure
- `2`: tool call denied

Non-interactive constraints:
- `mux print` loads MCP servers only when `--mcp-config` is supplied (opt-in); otherwise it stays hermetic. `mux probe` never loads MCP
- `--no-mcp` is interactive-only and is rejected in `print` and `probe`
- `--approval-policy ask` is rejected in `print` and `probe`; use `auto` or `--yolo`, or `deny`. The exception is `mux print --permission-prompt-tool <server.tool>`: an MCP tool from `--mcp-config` approves or denies each tool call (Claude Code's contract), and errors or timeouts deny. See the Permission prompt tool section of `docs/USAGE.md`

Two more print options for orchestrators:
- `--output-schema <path>` folds a JSON Schema directive into the prompt and validates the response recursively (`type` incl. unions/`integer`, `enum`, `required`, nested `properties`, and array `items`; value-level bounds/patterns/formats are not enforced); a non-conforming response fails with `schema_validation_failed` (exit `1`)
- `--mcp-config <path|json>` (+ `--strict-mcp-config`) connects MCP servers for the single run and disposes them on exit

### SDKs

Thin driver SDKs wrap this contract with typed events, an aggregated result, and multi-turn `Thread`s that
persist through mux sessions. Both spawn `mux print --output-format jsonl` rather than binding to internals,
so any language can integrate the same way by consuming the JSONL stream directly.

- [`@mux/sdk`](sdk/typescript/README.md) (TypeScript / Node)
- [`mux-sdk`](sdk/python/README.md) (Python)

```ts
import { Mux } from "@mux/sdk";
const mux = new Mux({ yolo: true, sandbox: "workspace-write" });
const result = await mux.run("implement the feature described in TASK.md");
console.log(result.text, result.exitCode);
```

```python
from mux_sdk import Mux, MuxOptions
mux = Mux(MuxOptions(yolo=True, sandbox="workspace-write"))
result = mux.run("implement the feature described in TASK.md")
print(result.text, result.exit_code)
```

## Probe Command

`mux probe` uses the same config resolution path as `mux print` and performs a lightweight backend validation.

Examples:

```bash
mux probe
mux probe --output-format json
mux probe -e openai-gpt4o
mux probe --output-format json --require-tools
```

`probe` verifies:
- endpoint selection and config loading
- backend reachability
- auth/header configuration
- model access through a minimal completion request

Machine-readable `probe` output also includes:
- `contractVersion` for explicit parser compatibility
- effective config/runtime metadata such as `configDirectory`, `endpointSelectionSource`, and `cliOverridesApplied`
- capability data such as `toolsEnabled`, built-in tool counts, and MCP support/config state
- classified failures via `errorCode` and `failureCategory`

Probe-specific option:
- `--probe-prompt <text>` overrides the default confirmation prompt used during backend validation
- `--require-tools` fails when the selected endpoint disables tool calling

## Endpoint Command

`mux endpoint` exposes stored endpoint configuration through a non-interactive CLI surface.

Examples:

```bash
mux endpoint list
mux endpoint ls
mux endpoint list --output-format json
mux endpoint ls --output-format json
mux endpoint show openai-gpt4o
mux endpoint show openai-gpt4o --output-format json
```

`endpoint list` and `endpoint ls` return configured endpoint names. `endpoint show` returns one configured endpoint with secret-like header values redacted, tool-calling capability, and persisted tool-approval mode. Use `--config-dir` when you need to inspect an isolated config directory.

## Configuration

Default config directory:

```text
~/.mux/
```

Override it for isolated or concurrent runs:

```bash
# Bash
export MUX_CONFIG_DIR=/tmp/mux-run-1
export MUX_IGNORE_CERT_ERRORS=1

# PowerShell
$env:MUX_CONFIG_DIR = "C:\\temp\\mux-run-1"
$env:MUX_IGNORE_CERT_ERRORS = "1"
```

Or pass a first-class CLI override:

```bash
mux print --config-dir /tmp/mux-run-1 --output-format jsonl --yolo "run the task"
mux print --ignore-cert-errors --output-format jsonl --yolo "run behind enterprise TLS inspection"
```

When both are set, `--config-dir` wins over `MUX_CONFIG_DIR`.

Main files:
- `endpoints.json`
- `mcp-servers.json`
- `settings.json`
- `system-prompt.md`

See [CONFIG.md](docs/CONFIG.md) for the full reference.

## AOT support

AOT support: **Not supported** in 3.0. No Mux project sets `PublishAot`, `IsAotCompatible`, or `IsTrimmable`, and
there is no `Test.Aot` project. The reasons: `Mux.Core` serializes settings, sessions, and wire models with
reflection-based `System.Text.Json` in about fifty files (no source-generated `JsonSerializerContext`), the web tools
drive a browser through Microsoft.Playwright, which is not trim-safe, and the desktop app and tray agent are built on
Avalonia, which would need its own trimming and AOT validation. Each of these is separate rework, and the installers
already ship self-contained JIT builds that need no .NET runtime, so native AOT buys users nothing today. If a later release takes this on, it starts with `IsAotCompatible` on `Mux.Core`, source-generated
JSON contexts, and a `Test.Aot` console project run on Linux, macOS, and Windows in CI.

## Documentation

- [Getting started](docs/GETTING_STARTED.md)
- [Model providers](docs/PROVIDERS.md)
- [Usage and interactive commands](docs/USAGE.md)
- [Configuration reference](docs/CONFIG.md)
- [Desktop app](docs/DESKTOP.md)
- [VS Code extension](docs/VSCODE.md)
- [REST API](docs/REST_API.md)
- [WebSockets API](WEBSOCKETS_API.md), including the Mux Cloud tunnel
- [MCP server API](MCP_API.md): `mux mcp serve` tools, arguments, results, and transports
- [Migrating to 3.0](docs/MIGRATING_TO_3.0.md) from 2.x
- [Mux Cloud](#mux-cloud): use mux from a browser or the Mux Cloud mobile app; service source at [jchristn/MuxCloud](https://github.com/jchristn/MuxCloud)
- [Observability](TELEMETRY.md): OpenTelemetry metrics, traces, logs, dashboards, and alerts
- [Authoring skills](docs/SKILLS_AUTHORING.md)
- [Testing](docs/TESTING.md)
- [TypeScript SDK](sdk/typescript/README.md) and [Python SDK](sdk/python/README.md)
- [Changelog](CHANGELOG.md)

## License

[MIT](LICENSE.md)
