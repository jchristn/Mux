# mux Desktop

_Introduced in mux v0.10.0._

`mux Desktop` is a cross-platform desktop client for the mux agent, built on [Avalonia](https://avaloniaui.net/). It is the third front end over the shared `Mux.Core` engine, alongside the interactive TUI and the `mux serve` web dashboard. It targets parity with the TUI's capability set and the dashboard's monitoring and reporting, plus a first-class conversation/thread experience. The full design and roadmap live in [`DESKTOP_APP.md`](../archive/DESKTOP_APP.md).

The desktop app links `Mux.Core` in-process and drives the agent the same way the TUI does — it does **not** require `mux serve` to be running. It reads and writes the same `~/.mux` configuration and session store as the CLI and tray agent, so conversations, endpoints, MCP servers, skills, and usage telemetry are shared across all three surfaces.

## Running from source

With the .NET 10 SDK installed, from a clone of the repository:

```bash
# Windows
scripts\windows\run-desktop.bat

# Linux (use scripts/macos/ on macOS)
./scripts/linux/run-desktop.sh

# WSL 2 with WSLg (use scripts/wsl/ on WSL 1 with an X server)
./scripts/wsl2/run-desktop.sh
```

On Windows, Linux and WSL the scripts run `dotnet run` against `src/Mux.Desktop`; on macOS `run-desktop.sh` builds and opens `~/Applications/Mux.app`. You can also run the project directly:

```bash
dotnet run --project src/Mux.Desktop/Mux.Desktop.csproj --framework net10.0
```

Only one desktop instance runs per config directory (a single-instance lock); launching a second time focuses the existing window.

## The window

The shell has three regions:

- **Sidebar** — your saved conversations, newest first. `+ New` starts a fresh thread; the `⟳` icon refreshes the list; each row has actions (rename, **Edit labels…**, **Edit tags…**, delete). Labels and tags attached here persist with the session and are filterable in the usage analytics on every surface. Threads created here are ordinary mux sessions, so the TUI and dashboard see them too. **Bulk delete** clears many at once.
- **Header** — the active endpoint/model selector, the About / Help button, and access to the managers and analytics described below.

On launch the About window shows as a splash for about 2.5 seconds, then closes by itself (a click closes it sooner) before the first-run setup wizard, if any, opens.
- **Workspace** — the transcript and the composer.

### Chatting

Type in the composer and press **Enter** to send (**Shift+Enter** inserts a newline). On launch, focus goes straight to the composer. While a turn is running the send button becomes a red **Stop** button that cancels the turn; a cancelled turn is dropped from the model-facing history so the next prompt is never mis-batched with an unanswered one. The transcript auto-scrolls to the newest content as it streams. Next to it, **Send now** (or **Ctrl+Enter** while a turn runs) sends the composer text into the running turn: the model reads it before its next step, the transcript shows it as a steering line, and the button counts messages still waiting. If the turn ends first, the text runs as the next prompt.

Desktop conversations start in your home directory (`~`), regardless of where the GUI launcher
starts the process. Use `/cwd` to see the active directory or `/cwd /path/to/project` to change it.
After installing a new build, quit and reopen the app: replacing its files does not update a
running process.

Prompt and skill preparation runs on a worker thread so the window remains responsive before
streaming starts. Recursive skill relevance searches are skipped when the working directory
is your home directory or a filesystem root such as `/` or `C:\`; select your project with
`/cwd` for project discovery. Direct marker checks and explicit skill invocation still work at home.

- **Turn info** — the response's info button shows, for example, `357,549 tokens processed · 4 model calls`.
  This is input plus output summed across the primary model calls in that turn, including input
  resent on subsequent calls. It is not the size of the typed prompt or the current context window.
  Click for input/output totals, timing, model-call count, tool activity, and the separate estimated context size.
  **First model call: time to first token** is measured from the first model request's start;
  **Model streaming (all calls)** sums each call's first-token-to-last-token interval. Preparation,
  approval waits, and tool execution contribute to **Total turn time**, not model streaming.
  Missing timings display as `—`; a partial sum is not shown as a complete streaming total.
  **Run errors** counts emitted run error events; recoverable failed tool results appear on their
  tool cards and can occur in a successfully completed turn.
  The call count excludes transport retries, compaction, and title generation; older completion
  events without a count omit it. MCP tool descriptions and parameter schemas remain available
  in tool definitions; the system prompt lists only their names to avoid repeating descriptions.
- **Streaming & thinking** — assistant text streams token-by-token. Models that emit reasoning show a distinct thinking section.
- **Markdown & code** — replies render as Markdown with syntax-highlighted code blocks.
- **Copy** — hovering an assistant reply reveals a copy icon in its bottom-right corner; clicking it copies the raw text and briefly flips to a green checkmark.
- **Tool calls** — each tool the model invokes is shown as a card with its name, arguments, status, and elapsed time.
- **Prompt history** — with the caret on the first line of an empty-ish composer, **Up**/**Down** recalls your previous prompts (matching the TUI).

### Tools & approvals

The desktop app runs the same agent loop as the TUI with the **auto-safe** approval posture: read-only tools run automatically, while mutating actions raise an approval dialog before they proceed. Built-in tools, MCP tools, and skills are all available to the model when enabled in settings.

### Skills and project instructions

Type `/<skill> args` to run any enabled skill by name; the composer sends the skill's instructions with your arguments filled in, and built-in commands such as `/skills` always win over a skill with the same name. Each turn also loads the project instruction files (`MUX.md`, `AGENTS.md`, or `CLAUDE.md`) for the conversation's working directory. `/instructions` lists the files that apply and any project skills waiting on a trust decision, and runs automatically after `/cwd`. `/trust all|playbooks|ignore|reset` records whether the project's checked-in skills with commands may load. See [USAGE.md](USAGE.md#project-skills-and-trust).

Type `@path` in a message to attach a file (`@src/app.ts`), a folder listing (`@src/`), or a quoted path with spaces (`@"My Docs/notes.md"`). When you send, the files are resolved against the conversation's working directory and sent to the model after your text (a large file as a structural map); the bubble shows your message as typed and a notice lists what was attached or left out. The total is capped by `fileMentionMaxBytes`. See [USAGE.md](USAGE.md#mentioning-files-with-).

Start a message with `#` to save the rest of the line as a memory for this project without a model call (`#global ...` for every project). `/memory` lists memories, `/memory show <name>` and `/memory delete <name>` act on one, and `/memory clear [global] --yes` clears a scope. See [USAGE.md](USAGE.md#memory).

`/plan` toggles plan mode (`/plan <prompt>` enters it and sends the prompt, `/plan off` also resets approvals): turns explore read-only and end with a plan card offering **Approve and auto-accept edits**, **Approve**, or **Keep planning** with feedback; an approved plan is sent as the next turn. The composer placeholder shows the current mode. When the model asks a question with `ask_user`, a dialog shows the options (radio buttons, or check boxes when several are allowed) and an **Other** box for a typed answer; **Skip** dismisses it. A yes/no question shows **Yes** and **No** buttons instead of options (type in **Other** and press Enter to answer in your own words). See [USAGE.md](USAGE.md#plan-mode).

`/processes` (alias `/ps`) lists the background processes the agent started with `process_start` (dev servers, watchers), `/processes output <id>` shows recent output, `/processes stop <id>` (or `all`) stops one, and `/processes clear` removes exited ones. Every tab shares one list, and closing the app stops them all. See [USAGE.md](USAGE.md#background-processes).

`/worktrees` lists the isolated git worktrees that subagents with worktree isolation left behind (branch and state), `/worktrees prune` removes the unchanged ones, and `/worktrees remove <name> [--force] [--keep-branch]` removes one without losing work by accident. The subagent editor's Isolation choice (shared working tree or git worktree) sets whether a subagent runs in its own worktree. See [USAGE.md](USAGE.md#worktree-isolation).

## Managers

Everything you can configure in the TUI is available here as a window, each backed by the same `Mux.Core` stores:

- **Endpoints** — add, edit, validate, and remove LLM endpoints (adapter type, base URL, auth, model).
- **MCP servers**: register stdio/HTTP MCP servers, edit them, and **validate connectivity** (a live probe of the server's tool list). When a server fails, Validate shows the cause on the first line (connection refused, host not found, TLS failure, timeout, an HTTP status such as 401, or a command not found on PATH) and the full diagnosis below it in selectable monospace text with a **Copy details** button: the URL, HTTP status, Content-Type, notable headers (WWW-Authenticate, Retry-After, Server, Mcp-Session-Id presence), the start of the response body, and for stdio servers the resolved command and the server's stderr. Auth secrets are never shown. Hovering a server's ✗ in the list shows the same text.
- **Skills**: browse, scaffold, edit, and **import** skills from a folder. A Category column (`*` marks your own override) and a category filter group the list; **Set category…** on a row, or the Category field in the SKILL.md editor, sets or clears the override, which is stored in `skills.json`. **Packs** opens the opt-in skill packs: pick a pack, then install or remove single skills or the whole pack (your own skills with the same names are never touched).
- **Subagents** — define and edit named subagents.
- **Prompts** — manage system-prompt profiles.
- **Custom commands**, **Hooks**, **Keybindings**, **Search providers**, **Pricing** — full CRUD over each, mirroring the CLI's configuration.
- **Plugins** — view installed plugins.
- **Command palette** — a searchable launcher for actions and managers.

## Analytics

- **Usage dashboard** — durable usage analytics over the shared SQLite usage store, computed by the same query service as the web dashboard, VS Code, and the terminal, so the numbers match. Ranges: Hour, Day, Week, Month, Quarter, Year, All. Tabs: **Calls** (succeeded and failed per bucket, with a failure-reasons panel), **Tokens** (uncached, cached, output), **Metric by** dimension (tokens, calls, or cost; top 6 plus Other), **Cost**, box plots for **Latency**, **TTFT**, **Streaming**, and **Throughput**, **Usage by** dimension (up to 10 bars, sorted by the metric), and a token **Heatmap** on a labelled local-time grid. **Group by** (Model, Endpoint, Provider, Call kind) and the metric picker drive both "by" tabs. A toolbar switches the stacked charts between bars and lines and exports the chart as CSV or PNG. Clicking a column or heatmap cell narrows the call table to that bucket and shows a removable chip; click × or the same column again to clear it. The endpoint and conversation boxes match by "contains"; when the endpoint text matches several endpoints the results are combined, and p95/p99 are then sample-weighted approximations (the status line says so).
- **Stats** — a JSON snapshot of the current conversation's statistics, with a copy button.

## Local server

The **Local server** window starts and stops an embedded `mux serve` instance (the REST API + web dashboard) from inside the desktop app, with a port-in-use guard. Use it to expose the dashboard without launching a separate process.

## Mux Cloud

The **Mux Cloud** window (Manage drawer, command palette, or Tools menu) signs this machine in to
[Mux Cloud](https://app.usemux.ai) so you can use it from a browser or phone, shows the connection state
(`Disabled`, `Connecting`, `Connected`, `Reconnecting`, `SignedOut`, `Revoked`), and has the remote tool approval
switch and Sign out. The tray agent runs the tunnel; when the desktop app's embedded server owns the hub port, the
app runs it instead. See [CONFIG.md](CONFIG.md#mux-cloud-settingsjson-cloud).

## Configuration

The desktop app reads the same configuration as the rest of mux, under `~/.mux/` by default. Set `MUX_CONFIG_DIR` before launching to point at an isolated config directory — endpoints, settings, sessions, and usage telemetry are all shared with the CLI and the tray agent. See [`CONFIG.md`](CONFIG.md).

The color palette is set in **View > Theme** or the **Settings** window. The choices are System (follow the
OS), the fourteen built-in palettes, or your own. **Customize palettes…** opens an editor where you can start
from any palette, change its colors (each shows a live swatch), and save or delete custom palettes. The choice
is saved as `colorPalette` in the shared `settings.json`, so the terminal UI and web dashboard use it too. Text
boxes draw their caret in the palette's cursor color. See [Color palettes](CONFIG.md#color-palettes).

## Parallel conversations

Each open conversation runs in its own tab. Tabs are independent: you can start a turn in one, switch to another, and start a turn there too — both run at the same time, each streaming into its own transcript. Switching tabs never blocks, even while a turn is in flight. (All tabs share one working directory and git history, so undo/redo apply to the working tree as a whole and file-changing turns are checkpointed one at a time.)

## Language

The header has a language selector offering the same eleven languages as the `mux serve` dashboard: English, Spanish, Portuguese, French, Italian, German, Mandarin Chinese, Arabic, Russian, Malay, and Hindi. Switching language applies immediately — the shell re-renders in the chosen language, Arabic flips the interface to right-to-left, and the choice is remembered (persisted to `desktop.json`) for next launch. Localization is comprehensive: every window, form, dialog, label, button, and tooltip across the app is translated — the chat shell, all the managers (Endpoints, MCP, Skills, Subagents, Prompts, Pricing, Search, Plugins, Hooks, Commands, Keybindings), the Usage dashboard, Stats, Settings, and About. The desktop and dashboard share the same authored translations for the same interface strings. A few things stay in English by design: brand text ("mux"), technical tokens (URLs, `settings.json`, MCP), and the playful welcome one-liners.

## Architecture

The project is split into two assemblies so the logic is testable without a display:

- **`Mux.Desktop`** — the Avalonia application: windows, controls, the transcript/composer, managers, and app lifecycle. Authored in code (no XAML), matching the tray agent's proven pattern.
- **`Mux.Desktop.Core`** — UI-framework-agnostic logic with no Avalonia dependency: localization (`ILocalizationService`, the locale registry, `LocaleFormatters`), view models, and services over `Mux.Core` (`ThreadService`, `UsageAnalyticsService`, `ConversationService`, and the `AgentLoopTurnRunner`). This library is referenced by the app and by the test project, so its behavior is verified by Touchstone suites in `Test.Shared`.

Logic shared across all three front ends (turn projection, conversation statistics, the system-prompt resolver, the external-tools binder, prompt history) lives in `Mux.Core` so the desktop, TUI, and dashboard behave identically. Both desktop assemblies target `net10.0` and are versioned in lockstep with the rest of mux.

## Building the engine on your own

The engine the desktop app uses is published as a NuGet package. `Mux.Core` (and its `Mux.Search` dependency) carry full package metadata and ship a symbol package (`.snupkg`) with SourceLink, so you can build your own experiences on top of mux:

```bash
dotnet pack src/Mux.Core/Mux.Core.csproj -c Release
```

## Packaging

To produce a self-contained, single-file build that runs without a .NET runtime installed on the target machine:

```bash
# Windows (defaults to win-x64 / net10.0)
scripts\windows\publish-desktop.bat
scripts\windows\publish-desktop.bat win-arm64

# macOS / Linux (RID guessed from the host; override as needed)
./scripts/macos/publish-desktop.sh
./scripts/macos/publish-desktop.sh osx-arm64
./scripts/linux/publish-desktop.sh linux-x64 net10.0
```

Output lands in `dist/desktop/<RID>/`. Distribute the whole folder; the launcher is `Mux.Desktop` (`Mux.Desktop.exe` on Windows).

These artifacts are **unsigned**. Shipping to end users additionally requires platform code-signing, which needs your own certificates and is not scripted here:

- **Windows** — sign `Mux.Desktop.exe` with `signtool` and an Authenticode certificate.
- **macOS** — codesign the `.app` with a Developer ID certificate and notarize it with `notarytool` before stapling.
- **Linux** — no signing is required to run; package as AppImage/`.deb`/`.rpm` as desired.

Signing, notarization, per-OS installers, and auto-update are the remaining items in the packaging phase of [`DESKTOP_APP.md`](../archive/DESKTOP_APP.md).
