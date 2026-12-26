# mux Usage Guide

This file focuses on practical usage patterns, backend examples, and orchestration scenarios.

## Common Command Patterns

Interactive:

```bash
mux
mux --endpoint ollama-qwen32
mux --model codellama:34b
mux --prompt "summarize README.md"   # skip the splash and run this prompt, then stay interactive
```

Single-shot:

```bash
mux print --yolo "add error handling to ParseConfig"
mux print --yolo --endpoint openai-gpt4o "explain the architecture"
mux print --output-last-message result.txt --yolo --endpoint openai-gpt4o "explain the architecture"
echo "refactor AuthService" | mux --print --yolo
```

Structured automation:

```bash
mux print --output-format jsonl --yolo "implement the feature described in TASK.md"
mux print --ignore-cert-errors --output-format jsonl --yolo "run behind enterprise TLS inspection"
```

Health checks:

```bash
mux probe
mux probe --output-format json
mux probe -e vllm-deepseek
mux probe --output-format json --require-tools -e vllm-deepseek
```

Endpoint inspection:

```bash
mux endpoint list --output-format json
mux endpoint ls --output-format json
mux endpoint show openai-prod --output-format json
```

Interactive endpoint management:

```bash
/endpoint
/model
/endpoint ls
/model ls
/endpoint show openai-prod
/model show openai-prod
/endpoint add
/model add
/endpoint edit openai-prod
/model edit openai-prod
/endpoint remove old-endpoint
/endpoint delete old-endpoint
/endpoint rm old-endpoint
/model remove old-endpoint
/model delete old-endpoint
/model rm old-endpoint
```

External search management:

```bash
/search
/search ls
/search add
/search show tavily-primary
/search edit tavily-primary
/search remove tavily-primary
/search delete tavily-primary
/search rm tavily-primary
```

Notes:
- `/endpoint`, `/endpoint list`, `/endpoint ls`, `/model`, `/model list`, and `/model ls` show the configured endpoints and highlight the active session endpoint
- `/model` is an alias for `/endpoint` and supports the same `<name>`, `show`, `add`, `edit`, and `remove`/`delete`/`rm` forms
- `/endpoint show <name>` runs a lightweight connectivity probe and reports whether the endpoint is reachable
- `/endpoint add` launches a guided creation wizard that prompts for the adapter, base URL, model, auth mode, default status, endpoint-scoped tool auto-approval, and optional advanced settings before probing and saving
- `/endpoint edit <name>` launches the same guided workflow for an existing endpoint; editing the active endpoint clears the current conversation state after the update is saved
- Endpoint configs can persist `autoApproveTools: true` so tool calls auto-approve whenever that endpoint is active unless CLI approval flags override it
- Endpoint configs can set nullable `maxAgentIterations`; when set it overrides `settings.json.maxAgentIterations` for that endpoint, and when omitted or `null` it inherits the global default
- Auth modes are `none`, `bearer token`, and `custom headers`; for auth values you can store either a discrete value in `endpoints.json` or an environment-variable reference
- The wizard accepts bare environment variable names plus `${VAR}`, `%VAR%`, `$VAR`, and `$env:VAR`, then stores environment references canonically as `${VAR}`
- `/endpoint remove <name>`, `/endpoint delete <name>`, and `/endpoint rm <name>` ask for confirmation and refuse to remove the endpoint currently active in the session; switch first if you need to delete it
- `/search` and `/search list` show global external-search status and configured providers
- `/search ls` is an alias for `/search list`
- `/search add [name]` configures Tavily or You.com and enables `web_search` when the provider is usable
- `/search show`, `/search edit`, and `/search remove`/`delete`/`rm` inspect and maintain stored search providers

## Interactive UI (TUIKit)

Running `mux` with no non-interactive command launches the TUIKit shell.

> **Note:** As of v0.4.0 the interactive shell connects to configured MCP servers, discovers their tools,
> exposes those tools to the model, and shows per-server connectivity; manage servers with `/mcp` or in
> `mcp-servers.json`.

The screen has a single transcript holding the whole conversation, a sidebar showing the active
endpoint and per-turn / session telemetry (status, timings, token counts), a multi-line composer, and
a footer with key hints. It behaves like a chat client: you type a prompt and it runs; typing another
while a turn is in flight queues it to run when the current turn finishes.

### Keys

| Key | Action |
|---|---|
| `Enter` | Submit the prompt (queued if a turn is already running) |
| `Alt+Enter` / `Shift+Enter` | Insert a newline in the composer |
| `Up` / `Down` | Recall prompt history at the composer edges |
| `Esc` | Cancel the running turn (or dismiss a modal) |
| `Ctrl+End` | Jump to the bottom of the transcript after scrolling up (or click **Jump to bottom** above the key hints) |
| `Ctrl+B` | Toggle the sidebar (auto-collapses below 100 columns) |
| `Ctrl+E` | Open the endpoints / models picker |
| `Ctrl+L` | Clear the transcript |
| `Ctrl+S` | Save the session |
| `F1` | Command menu |
| `F12` | Toggle mouse capture (on by default; toggle off to hand the mouse back for native selection) |
| `Ctrl+Q` / double `Ctrl+C` | Quit |

### Slash commands

Type a leading `/` in the composer to run a command instead of submitting a prompt. Every command is
also reachable by key and the menu (one catalog, three surfaces):
`/endpoint` (`/model`), `/effort` (`/reasoning`), `/settings` (`/config`, `/preferences`, `/prefs`),
`/help` (`/?`), `/clear`, `/sidebar`, `/save`, `/export` (`/share`), `/undo`, `/redo`, `/sessions`, `/rename` (`/title`),
`/label` (`/labels`), `/tag` (`/tags`), `/tasks`, `/usage` (`/stats`, `/spend`), `/theme`, `/mouse`,
`/menu`, `/quit` (`/exit`), `/trust`, `/permissions` (`/approval-rules`), `/routing`, `/loop`, `/loops`, `/processes` (`/ps`), `/memory`, `/plan`. Any custom commands from `hooks.json` also appear here as `/<name>`.
Anything else that names an enabled skill runs that skill: `/code-review main` submits the skill's
instructions with `main` as its arguments (see [Skills](#skills)). Built-in commands win, then custom
commands, then skills.

Key chords for these commands can be rebound in `~/.mux/keybindings.json`, see
[CONFIG.md](CONFIG.md#keybindingsjson-custom-key-chords). `/help` lists the current command ids.

`/theme` (or `/palette`) opens the color palette picker: fourteen built-in palettes plus your own, with
actions to create, edit, or delete a custom palette and to turn the caret blink on or off. The whole UI,
including the panes behind the text, takes the palette's colors, and the prompt caret blinks in its cursor
color. The choice is saved as `colorPalette` in `settings.json`, which the desktop app and web dashboard
share. See [Color palettes](CONFIG.md#color-palettes).

In the endpoints picker (`/endpoints`, `/models`, Ctrl+E), `+` adds an endpoint from any row, and on an
endpoint row `e` edits, `v` validates, and `d` or Delete removes it. The picker adds and edits endpoints of every adapter: `ollama`,
`ollama-cloud`, `openai`, `openai-compatible`, `vllm`, `anthropic`, `gemini`, `azure-openai`, `vertex`,
`bedrock`, and `xai`. The form shows only the fields the selected adapter uses: an API key (named with its
environment fallback), key placement for the Chat Completions adapters, a region for Vertex and Bedrock, and a
project for Vertex. **Import models from an endpoint…** asks an endpoint's backend which models its
credentials can use and adds the ones you pick as copies of that endpoint.

`/effort` (`/reasoning`) opens a reasoning-effort picker, Off, None, Minimal, Low, Medium, High, Extra
high, Max, for the active endpoint. The choice persists to `endpoints.json` and applies to the next turn,
and the sidebar's `EFFORT` line shows the active level. Off sends no reasoning field; None asks the provider
to turn reasoning off; Extra high and Max map to a provider's highest level where it lacks them. Selecting a
level drives provider-appropriate defaults: OpenAI `reasoning.effort` (or `reasoning_effort` on Chat
Completions servers), a Gemini thinking budget, or the Ollama `think` value. Not every model supports every
level; the usage call details show the value that was actually sent. Headless runs set it with
`--effort <off|none|minimal|low|medium|high|xhigh|max>` (since 1.8, `none` is a level rather than an alias
for `off`) and tune the per-provider values with `--effort-openai-value`,
`--effort-gemini-budget`, and `--effort-ollama-think`. Per-endpoint tuning is also available in the
endpoint Add/Edit form (a **Reasoning effort** field plus an advanced **Gemini thinking budget** field).

`/thinking` (`/think`) toggles whether the model's reasoning ("thinking") is displayed for the active
endpoint. The choice is a per-endpoint property (`showThinking`), persists to `endpoints.json`, and applies
to the next turn; the sidebar's `THINK` line shows `on`/`off`, and the endpoint form has a **Show thinking
(reasoning)** checkbox. When on, thinking streams into the transcript under a dim `💭 thinking` header,
kept separate from the answer and never fed back to the model. Headless runs surface it with
`--show-thinking`: as `assistant_thinking` events in `jsonl`, or on stderr in `text` mode so stdout stays
the answer.

`/settings` (`/config`, `/preferences`, `/prefs`) opens a global settings editor over `settings.json`.
It covers the agent-loop run limits, **max agent iterations** (the 1–1024 cap on model turns per run, default 256; each iteration may issue several tool calls) and an optional **max token budget**, plus max concurrency, the default approval and enqueue behaviors, tool/process timeouts (`processTimeoutMs` is the default `run_process` timeout; an explicit per-call `timeout_ms` wins, both capped at one hour), the context and compaction tuning, the skills and task-planning toggles, and the cert-error and boundary-line flags. Save (Enter) persists to
`settings.json`; the run-affecting values (iteration cap, token budget, compaction, context tuning, cert
errors) apply on the next turn, while concurrency and startup-only wiring apply on the next launch. This
editor sets the **global** defaults, a per-model iteration override lives in the endpoint Add/Edit form
(the **Max agent iterations (blank = global)** field) and wins over the global value for that endpoint.

`/help` (`/?`) opens the keybinding/command reference in a modal; `F1` opens the command menu (the same
catalog as a pick-and-run list). On startup mux shows a splash box that closes by itself after about 2.5 seconds (any key closes it sooner). Pass `--prompt "<text>"` (or a bare
positional prompt) to skip the splash and submit that prompt as the first turn before dropping into the
usual interactive shell. Quitting (`Ctrl+Q` / `/quit`) asks for confirmation.

### Choosing, adding, and removing models/endpoints

`/endpoint` (alias `/model`) opens a modal listing your configured endpoints; pick one to switch the
active endpoint for subsequent prompts. The same modal offers **+ Add endpoint…** (a short wizard for
name, adapter type, base URL, and model) and **- Remove endpoint…** (with a confirmation), both persist
to `endpoints.json`. You can still select an endpoint at launch with `--endpoint <name>` or an ad-hoc
`--base-url`/`--model`/`--adapter-type`, and inspect with `mux endpoint list` / `mux endpoint show`.

### Mentioning files with @

Type `@` in the composer to attach a file or folder to the prompt. Suggestions appear in the footer as you type
(file names that start with what you typed rank first, then paths, then names and paths that contain it, then
fuzzy matches); `Tab` or `Enter` accepts the highlighted one, the arrow keys move the highlight, and `Esc`
dismisses the list for that mention. Accepting a folder keeps the mention open so its contents are offered next.
Dependency and build folders (`node_modules`, `.git`, `bin`, `obj`, and similar) are never suggested.

When the prompt is sent, each mention is resolved against the working directory:

- `@src/app.ts` attaches the file with line numbers. A file larger than 64 KB is attached as a structural map with
  line ranges (as `read_file` does), so the model can read the exact ranges it needs instead of losing the tail.
- `@src/` attaches a listing of the folder (folders first, then files with their sizes).
- `@"My Docs/notes.md"` quotes a path that contains spaces.
- `user@example.com` is not a mention, and `@@` writes a literal `@`.

The files reach the model in a `<mentioned-files>` block after your text; the transcript keeps the prompt as you
typed it and a notice lists what was attached. A path outside the working directory, a missing path, or a binary
file is left as typed and reported. The attached text is capped by `fileMentionMaxBytes` (default 256 KB): a large
file falls back to its map to fit, and a mention that still does not fit is left out with a note. `0` turns
attachments off. `mux print "summarize @notes.txt"` resolves mentions the same way (notices go to stderr), and so do
the desktop app, the web dashboard, and VS Code, whose chats are resolved by the server.

### Queueing prompts

Submitting while a turn is running queues the new prompt; queued prompts run in order as each turn
finishes, like a chat client. The sidebar shows the current status and how many prompts are queued.

### Steering a running turn

To change what the agent does without stopping it, send the message into the running turn instead of queueing it:
press `Ctrl+Enter` (the `mux.steer` command, rebindable in `keybindings.json`) or type `/steer <message>` (or
`/now <message>`), which works on terminals that do not report modifiers. The message is added to the conversation as
a user message before the agent's next model call, never in the middle of a tool call, and the transcript shows it as
`↳ Steering: ...`. A message that arrives while the model writes its final answer keeps the run going so the model
answers it. The sidebar shows how many steering messages are waiting. If the turn ends before a message reaches it (it
was cancelled, failed, or hit the iteration limit), the message runs next as a queued prompt. Steering is saved in the
session as a user message marked `steering: true`.

The desktop app, the web dashboard, and the VS Code chat show a **Send now** button next to Stop while a run is busy
(`Ctrl+Enter` does the same there). Other clients use `POST /v3.0/api/runs/{runId}/steer` or the WebSocket `steer`
action; see [REST_API.md](REST_API.md). A run mirrored from another process (a terminal or desktop run shown in the
dashboard) cannot be steered from there: steer it where it runs.

### Tool approval

Under the default policy, read-only tools run automatically and mutating tools prompt with an approval
modal (Approve once / Deny / Always this session / Always allow this tool / Always allow a suggested pattern such as
`dotnet test *`). The last two save an approval rule to `settings.json`, so later calls are approved with no prompt,
in every surface. Use `--yolo` (or `--approval-policy auto`) to auto-approve, or `--approval-policy deny` to block
all tools.

### Approval rules (`/permissions`)

Approval rules decide tool calls by tool and pattern before any prompt (see `docs/CONFIG.md`, Approval rules). The
last matching rule wins; a hard deny always wins.

```
/permissions                                  list user rules, project rules, and warnings
/permissions add allow run_process dotnet test *
/permissions add deny run_process git push*
/permissions add hard-deny run_process rm -rf *
/permissions add ask read_file .env*
/permissions move 3 1                         move rule 3 to position 1
/permissions remove 2
/permissions test run_process git push origin main
```

`test` shows the subject the call is matched on and the rule that decides it. Project rules from
`.mux/settings.json` are listed read-only; their allow rules apply only after `/trust all`. The desktop app has the
same `/permissions` command, which opens its **Permissions** window.

### Model routing and spend caps

Routing rules send each model call to an endpoint picked by what the call is. Profiles live in `routing.json` in the
config directory (see `docs/CONFIG.md`, Model routing); the first rule whose `when` conditions all hold wins, and a
final rule with no conditions catches the rest. A rule can match the mode (`plan` or `normal`), a subagent name
glob, the call kind (`main`, `compaction`, `summary`, `title`), context use over a percent, or today's spend over an
amount.

```
/routing                 list the profiles and their rules, the spend caps, and today's spend
/routing frugal          make the frugal profile active (saved to routing.json)
/routing off             turn routing off
mux --routing frugal     use a profile for this session only (mux print --routing frugal for one run)
```

When the endpoint changes the transcript shows `Routing: profile frugal, rule 2: haiku (claude-haiku)`, and every
usage record carries the rule. The sidebar shows the active profile and today's spend while routing or a cap is on.

Spend caps are settings: `limits.maxRunUsd` (per run) and `limits.maxDailyUsd` (per local day, across every run on
this machine, read from usage telemetry). Both are off by default. Before each model call the run checks them and,
once one is reached, stops cleanly with the error `spend_cap_reached` and status `budget_exceeded` (`mux print`
exits `3`). Cost comes from the effective pricing table; a model with no price counts as $0 and the run shows a
warning once while a cap is set.

### Sessions

The session autosaves at each turn boundary. `Ctrl+S` / `/save` saves on demand; `/sessions` lists and
resumes saved sessions (under `~/.mux/sessions`). A resumed session shows the completed conversation
read-only and marks an interrupted turn as re-run-required, it never silently re-runs it.

`/rename <name>` (or `/title <name>`) names the current session and shows the name in the terminal tab. A bare
`/rename` asks for the name, and `/rename --reset` drops it and gives the tab its original title back. The name is
saved with the session, so the desktop app, the web dashboard, and the session browser show it too, and automatic
titling leaves it alone. Resuming a named session puts its name back in the tab, and a rename made on another
surface reaches the tab of a terminal that has the session open. When Mux exits, the terminal's own title is
restored (in terminals that support the xterm title stack, such as iTerm2, kitty, WezTerm, GNOME Terminal, and
xterm; elsewhere the name stays until the shell sets a title). Inside tmux the name becomes the pane title; the
outer tab follows only with `set -g set-titles on`.

### Labels and tags

Attach metadata to a session so you can group and filter it later. **Labels** are freeform strings
(`wip`, `customer-acme`); **tags** are `key: value` pairs (`env: prod`, `sprint: 42`). Both persist with
the session and propagate across every surface, and both are filterable in the usage analytics.

In the terminal:

```
/label wip                 add a label            /labels        list current labels
/label rm wip              remove a label         /tags          list current tags
/tag env: prod             set (upsert by key)    /tag rm env    remove a tag
```

At launch, `mux --label wip --tag env:prod` seeds the session (repeatable). Headless scripts use the
`mux session` verb:

```bash
mux session <id> label wip
mux session <id> tag env:prod
mux session <id> unlabel wip
mux session <id> untag env
mux session <id> show          # or --json
mux session --list             # id, labels, tags per session
```

Tag **keys** are normalized, trimmed, lowercased, and slugified to `[a-z0-9._-]` (so `Env` and `env` are
one facet), while tag **values** and labels are free-form UTF-8. Labels dedupe case-insensitively. The
same edits are available from the Desktop app and VS Code (right-click a session → Edit labels / Edit
tags) and from the web dashboard's **Sessions** page.

### Exporting / sharing a session

`/export` (`/share`) writes the current session to a self-contained **HTML** file and a **Markdown**
file in the working directory, a local, server-free way to share a transcript. The HTML is a single
file with inline styles and no external requests. From the command line, `mux export <session-id>`
renders a saved session; `--format md|html` picks the format, `--output <path>` writes to a file (else
stdout), and `mux export --list` lists saved session ids. Titles work in place of ids.

```bash
mux export --list
mux export my-session --format html --output session.html
mux export "Refactor auth" --format md > transcript.md
```

### Undo / redo (git checkpoints)

When the working directory is a git repository, mux snapshots the working tree before each turn, so
`/undo` rolls the tree back to the state before the last turn and `/redo` re-applies it. A snapshot
captures tracked and untracked (non-ignored) files: undo reverts modifications, restores deletions, and
removes files created during the turn. It uses git plumbing only, it never touches your branch, commit
history, stash, or staged index. Its reach is the git working tree: it cannot reverse effects outside it
(spawned processes, network calls, `.gitignore`d files). Outside a git repository the commands report the
feature is unavailable.

### Background tasks

For a request that spans several steps or files, the model decomposes the work into a plan of tasks
(through the `plan_tasks` and `update_task` tools it calls on its own) and advances them as it goes. The
transcript shows a live checklist that updates in place, `◻` pending, `◼` running, `✔` done, `✗` failed,
`▦` blocked, `⊘` skipped, and the sidebar shows overall progress as `TASKS n/m`. The plan is saved with
the session and restored on resume.

`/tasks` opens a viewer for the focused job's plan. Inside it, arrow keys move the selection and single
keys annotate the highlighted task: `c` complete, `i` in progress, `b` blocked, `k` skipped, `p` pending,
`n` edit note. Those manual edits change the same plan the model works from, so they persist and update the
sidebar. Turn the feature off with `taskPlanningEnabled: false` in `settings.json`.

### Loops

`/loop` repeats a prompt across turns. With an interval it is a fixed loop; without one it is self-paced:

```text
/loop 5m check the deploy and report anything new     # every 5 minutes
/loop 1h30m --max 4 summarize new issues              # at most 4 iterations
/loop keep fixing failing tests until they pass       # self-paced
```

Intervals combine `s`, `m`, `h`, and `d` (`90s`, `1h30m`). The first iteration starts as soon as the shell is
idle; loop iterations never run while a turn is in flight or prompts are queued, so they never interleave with
what you type. Each iteration is an ordinary turn: the same approvals, write lease, transcript, and hooks.

In a self-paced loop the model ends each iteration by calling the `schedule_next` tool with `delay_seconds`
(from `loopMinIntervalSeconds` up to 3600) and a one-line reason, or with `stop: true`. An iteration that does
not call it stops the loop, so a model that never decides cannot run away. The tool is offered only while a
self-paced iteration is running.

Every loop has an iteration cap (`--max N`, default and maximum `loopMaxIterations`, 50 unless configured). A
fixed loop's next fire time is measured from when the iteration started; if an iteration runs past one or more
fire times, those are skipped rather than replayed in a burst. A turn you cancel (or one that fails) pauses its
loop.

`/loops` lists every loop with its pacing, iterations, and state; `/loops cancel <id>` (or `all`), `/loops pause
<id>`, and `/loops resume <id>` manage them. The sidebar's LOOPS section shows each active loop and when it
fires next. Active loops are saved with the session; resuming the session restores them paused, so nothing runs
until you `/loops resume` it.

Headless: `mux print --loop 5m "<prompt>"` (or `--loop self`) runs the loop in one process, one turn per
iteration against the growing conversation, and exits when the loop completes, stops, or a turn fails (exit code
of the failing turn). `--loop-max N` sets the cap. Progress lines go to stderr; each iteration's output goes to
stdout in the chosen `--output-format`. `--loop` cannot be combined with `--input-format jsonl`.

For loops inside a single turn, use the skills: `loop-until` (retry a command until it succeeds),
`fix-until-green` (build and test, fix one failure at a time), `ci-watch` (GitHub Actions status, waiting, and
failed-step logs), and `flaky-test-hunt` (run a test many times and report how often it fails).

### Plan mode

Plan mode lets the model explore before it changes anything. Press Shift+Tab to cycle the turn mode (normal
approvals, auto-approve, plan; the footer shows the mode), type `/plan` to toggle plan mode, or `/plan <prompt>` to
enter it and submit the prompt.

In plan mode every turn uses the read-only sandbox posture: tools that write files, run processes, or otherwise
change state are neither offered to the model nor run if it asks for them, and the system prompt tells the model to
investigate and then present a plan. The model ends planning by calling the `exit_plan` tool with the plan in
Markdown and an optional list of steps. The terminal shows the plan and asks:

- **Approve and auto-accept edits**: leave plan mode in auto-approve and carry the plan out.
- **Approve (ask before edits)**: leave plan mode with normal approvals and carry the plan out.
- **Keep planning (give feedback)**: type what should change; the model gets the feedback in the same turn and
  presents a revised plan.

On approval the next turn starts with the plan as its prompt, and the plan's steps become the task list (the
checklist and `/tasks`). `mux print --plan "<prompt>"` runs one plan-mode turn and prints the plan as the result
(`result` in `--output-format json`) without carrying it out.

### Verify after changes

Set a verify command, such as `dotnet test` or `npm run lint && npm test`, and mux runs it when a run that changed
files is about to finish. Set it in `settings.json` (`verify.command`), the TUI and desktop settings, or the
dashboard's Settings page; `mux print --verify "<command>"` sets it for one run and `--no-verify` turns it off.

- It runs only after a mutating tool succeeded in the run, never in plan mode or a read-only sandbox, in the run's
  working directory, through `/bin/sh -c` (or `cmd.exe /c` on Windows), with no input.
- It is your own configured command, so it runs without an approval prompt.
- When it fails, its exit code and the last part of its output (`verify.outputBytes`) go back to the model, which
  fixes the cause and finishes. After `verify.maxAttempts` hand-backs (default 2) a further failure is only
  reported. With `maxAttempts` 0 a failure is reported and never handed back.
- A command that runs past `verify.timeoutMs` (default 10 minutes) is killed and counts as a failure.
- Every surface shows it: a notice line in the TUI, `mux print` text mode (stderr), the desktop app, the dashboard
  chat, and the VS Code chat; `verify_started` and `verify_completed` events in JSONL, WebSocket, and SSE.
- Stop hooks run after verify passes or gives up.
- A project can check in its own command as `verify` in `.mux/settings.json`. It applies only after you trust the
  project with `/trust all`, and then replaces your own `verify` settings in that project; `mux print --verify`
  still wins.

### Updating

`mux update` brings the command up to date; `mux update --check` only reports (add `--json` for the details), and
`mux update --version 3.1.0` installs that release, newer or older.

- **One-line installs** (`curl ... | sh`, `irm ... | iex`) update themselves. mux downloads the release's
  `SHA256SUMS` and `SHA256SUMS.minisig`, refuses the release unless the signature verifies against the key built into
  mux ([SECURITY.md](../SECURITY.md#release-signatures)) and the archive matches its signed SHA-256, unpacks it to
  `~/.mux/cli/<version>`, and switches `~/.local/bin/mux` to it (on Windows it swaps the files in
  `%LOCALAPPDATA%\Programs\mux-cli`, moving the running ones aside). It keeps the previous version for a rollback
  and changes nothing when any step fails.
- **Everything else** is told how it updates: `brew upgrade mux`, `sudo apt install --only-upgrade mux`,
  `sudo dnf upgrade mux`, `scoop update mux`, `choco upgrade mux`, `winget upgrade jchristn.mux`,
  `dotnet tool update -g Mux.Cli`, or a download link for the installers and the macOS app.
- **A daily check** looks for a new release, by default only on one-line installs, and the interactive terminal
  prints one line when there is one. Set `update.autoCheck` to `on` or `off` in settings
  ([CONFIG.md](CONFIG.md#update)), or set `MUX_NO_UPDATE=1`. A failed check (offline) is silent.
- The tray agent, desktop app (Help, Check for Updates, or the command palette), and dashboard Home page show
  "Update available" with a link to the release. They never install. The dashboard reads `GET /v3.0/api/update`.

Exit codes: `0` done (or nothing to do), `1` the check or install failed, `2` a usage error.

### Questions from the model

When a decision is genuinely yours, the model can ask with the `ask_user` tool: a question with 2 to 4 options, and
optionally several choices at once. The terminal shows it as a list (Space checks options when several are
allowed); the last entry, **Other**, lets you type your own answer, and cancelling the turn dismisses the question.
A yes/no or true/false question (`kind: "confirm"`) shows **Yes**, **No**, and **Other**: press `y` or `n` to answer
at once, or `o` to type an answer; the model receives `confirmed: true` or `false`.
`ask_user` and `exit_plan` never need tool approval, even under the `deny` policy. Where nobody can answer (`mux
print`, the web dashboard), the tool tells the model to choose a sensible default, state the assumption, and
continue; for a yes/no question it is told to take the safer choice (usually no).

### Block-character art

The wordmark and the faint MUX artwork are drawn with block characters (`█ ▀ ▄`). Terminals that draw those
characters themselves (iTerm2, and most others) show them as glyphs. macOS Terminal.app draws them from the
font, which leaves thin gaps between rows, so there mux draws the art as filled cells at twice the size instead.
Set `MUX_BLOCK_ART=cells` or `MUX_BLOCK_ART=glyphs` to choose for any terminal.

### Usage analytics

Every model call, interactive, `print`, subagent, or dashboard chat, is recorded to a local SQLite
database (`~/.mux/usage.db`) with its token counts, time-to-first-token, streaming time, latency,
throughput, and the reasoning effort actually sent (shown in the web dashboard's call details, as a tooltip on
each row of the desktop app's call table, and in the REST call records). Mux 1.8 migrates an existing database
in place. The sidebar shows the running session cost (once there is spend), and `/usage` (`/stats`,
`/spend`) opens full-screen usage charts read from the shared database, so they reflect every mux instance
on the machine, not just the current one. (With telemetry disabled it shows the plain summary instead.)
The terminal, desktop app, web dashboard, and VS Code panel share one query service and show the same
charts:

| Page | Shows |
|---|---|
| Calls | Succeeded and failed calls per bucket, with a failure-reasons list (error codes by count) |
| Tokens | Uncached input, cached input, and output tokens per bucket |
| Metric by | Tokens, calls, or cost per bucket split by model, endpoint, provider, or call kind (top 6 plus Other); "Calls by call kind" shows interactive, subagent, and chat activity |
| Cost | US dollars per bucket |
| Latency, TTFT, Streaming, Throughput | Box plots per bucket: min-max wick, avg-p95 box, avg mark, p99 tick |
| Usage by | One bar per model, endpoint, provider, or call kind over the range (top 10), sorted by the chosen metric |
| Heatmap | Token volume on a grid in your local time, with time running left to right: hours of the day across and quarter-hours down for a day, days across and two-hour steps down for a week, weeks across and weekdays down for a quarter or year (daily cells, like a contribution graph), and a calendar for a month (days across as AM/PM pairs, five or six weeks down). Four shades of green each hold about a quarter of the used cells (the peak is always the darkest); cells with no usage are light grey (dark grey on a dark theme; a dim dot in the terminal) |

Ranges are Hour (60 x 1 minute), Day (96 x 15 minutes), Week (84 x 2 hours), Month (60 x 12 hours),
Quarter (91 x 1 day), Year (52 x 1 week), and All (from the oldest call, about 90 buckets).

Every surface can export a chart's data as CSV (one row per bucket, ISO local times with offsets, invariant
numbers; cells that a spreadsheet would run as formulas get a leading `'`), and the web dashboard, desktop app,
and VS Code also save a PNG. The heatmap's month view is a calendar of five Monday-start weeks by half-days.

Keys in the terminal charts:

| Key | Action |
|---|---|
| `←` / `→`, `Tab` / `Shift+Tab` | Previous or next page |
| `1`-`7` | Hour, Day, Week, Month, Quarter, Year, All |
| `d` / `D` | Cycle the dimension (model, endpoint, provider, call kind) for Metric by and Usage by |
| `m` / `M` | Cycle the metric (tokens, calls, cost) for Metric by and Usage by |
| `l` | Switch Calls, Tokens, Metric by, and Cost between stacked bars and lines |
| `e` | Export the current page as CSV to `~/.mux/exports/` (the path is shown in the footer) |
| `[` / `]`, `Home` / `End` | Move the bucket cursor |
| `Enter` | List the calls in the selected bucket (Calls through Throughput); `Esc` or `Enter` goes back |
| `PgUp` / `PgDn` | Scroll buckets, heatmap rows, or usage-by rows |
| `↑` / `↓` | Scroll the failure reasons, legend, or usage-by rows |
| `Esc` | Close the charts |

The web dashboard (`mux serve`, **Usage** page) adds endpoint, model, **label**, and **tag** filters and a
paginated per-call history; clicking a column there filters the history to that bucket. Edit per-model
rates on its **Pricing** page. Filtering by label or tag joins
each usage row to its session's *current* metadata, so relabeling a session refilters its whole history
retroactively. A session that carries several labels counts under each in a label breakdown, so per-label
totals can add up to more than the grand total. In the terminal, `/usage label <label>` or
`/usage tag <key:value>` opens the charts scoped to that label or tag, including the drill-down lists.
Cost is derived from `pricing.json` at read time, so correcting a rate re-values history. To have prices kept
current for you, switch the pricing source to a provider such as Weathertop (see [Pricing sources](#pricing-sources)). Disable capture with `telemetry.enabled: false` (or the
`MUX_TELEMETRY_ENABLED` environment variable). See [CONFIG.md](CONFIG.md#usage-telemetry-settingsjson-telemetry).

### Pricing sources

By default usage cost comes from `pricing.json`. `mux pricing` shows and changes where prices come from:

```bash
mux pricing                              # source, freshness, model count, last error
mux pricing providers                    # registered sources (file, weathertop)
mux pricing source weathertop            # switch and fetch now (--no-refresh to skip the fetch)
mux pricing refresh                      # fetch the configured provider's prices now
mux pricing show claude-opus-5-5         # one model's effective price and where it came from
mux pricing show --adapter Vertex        # the table as a Vertex endpoint sees it
mux pricing estimate --provider anthropic --model claude-opus-5-5 --input 120000 --output 4000
mux pricing source file                  # back to pricing.json only
```

Every verb takes `--output-format json`. In the terminal, `/pricing` (alias `/prices`) shows the status and
`/pricing refresh` or `/pricing source <name>` act on it. Entries you add or edit in `pricing.json` stay as overrides
on top of the provider's prices, and a refresh runs in the background so a turn never waits for it. See
[CONFIG.md](CONFIG.md#pricing-sources-settingsjson-pricing).

Interactively, the model works one job's plan at a time (it keeps a single task `in_progress`), so the
checklist tracks progress rather than fanning out to concurrent jobs. The opt-in `taskParallelismEnabled`
(default off) gates the `TaskOrchestrator` engine, which runs a task DAG as parallel jobs under the shared
write lease for programmatic orchestration; it is not yet wired into the interactive submit path.

### Subagents

Define named subagents in `~/.mux/subagents.json` (see
[CONFIG.md](CONFIG.md#subagentsjson-subagent-delegation)) and the model can delegate a self-contained
sub-task to one via the `spawn_subagent` tool. A subagent runs in an **isolated conversation**, it never
sees or mutates the parent's history, and returns only its final answer, so delegating focused work (a
review, a scoped search, a mechanical change) keeps the primary agent's context clean. Each subagent can
have its own system prompt, endpoint, tool allow-list, and iteration cap; the tool is offered only when
at least one valid subagent is defined. A subagent cannot spawn further subagents.

### Worktree isolation

A subagent (or a job) can work in its own git worktree instead of the shared working tree, so its edits never
collide with yours or with another run's. Set `"isolation": "worktree"` on a subagent in `subagents.json`, or let
the model pass `isolation: "worktree"` to `spawn_subagent` for one call (`"none"` overrides a definition's
setting).

An isolated run gets `git worktree add` on a new branch, `mux/<kind>/<name>` (for example
`mux/subagent/reviewer`; a taken name gets `-2`, `-3`, and so on), created from the current `HEAD` in a folder
under the repository's git directory (`.git/mux-worktrees/`), so it never appears in your working tree. It
starts in the same subdirectory you were in, and it does not take the shared write lease. When it ends:

- If it changed nothing, the worktree and its branch are removed.
- If it changed something, any uncommitted changes are committed onto its branch (with your git identity, or
  `mux <mux@localhost>` when none is configured; commit hooks and signing are skipped for that automated commit),
  and the worktree is kept. `spawn_subagent` returns the branch, worktree path, commits, and `git diff --stat`, so
  you can review the work, `git merge` the branch, or discard it.

The worktree always starts from the last commit: uncommitted changes in your working tree are **not** copied into
it (the result reports `base_had_uncommitted_changes` when you had some), and they are never touched. mux never
checks out, resets, stashes, or commits on your branch; it only creates and deletes `mux/` branches and worktrees
it made. Isolation needs a git repository with at least one commit; otherwise `spawn_subagent` returns
`isolation_unavailable` and nothing runs.

Kept worktrees stay until you deal with them:

```bash
mux worktree list                         # mux worktrees with branch, state, and path
mux worktree remove <name>                # refuses to drop uncommitted changes or unmerged commits
mux worktree remove <name> --keep-branch  # remove the folder, keep the branch to merge later
mux worktree remove <name> --force        # discard everything
mux worktree prune                        # remove unchanged worktrees, forget ones whose folder is gone
```

`/worktrees` (with `list`, `prune`, and `remove <name> [--force] [--keep-branch]`) does the same in the terminal and
the desktop app, `scripts/<os>/worktrees.sh` (or `.bat`) runs the verb from a source checkout, and the REST server
offers `GET /v3.0/api/worktrees`, `POST /v3.0/api/worktrees/prune`, and `DELETE /v3.0/api/worktrees?name=` (see
[REST_API.md](REST_API.md#worktrees)). The desktop subagent editor has an Isolation choice for the same setting.
Developers embedding `Mux.Core` can isolate jobs too: `JobManager.EnqueueAsync(..., IsolationModeEnum.Worktree, ...)`
runs a job in a `mux/job/<id>` worktree and reports the result on `Job.WorktreeOutcome`, and
`TaskOrchestrator.IsolateTasks` does it for every task of a plan.

`/cloud` shows this machine's Mux Cloud connection; `/cloud login` opens a sign-in form (the password is masked and
never stored), `/cloud logout` signs out, and `/cloud remote-approval on|off` allows or refuses tool approvals that
come through Mux Cloud. The settings modal (`/settings`) has a Mux Cloud section for the server URL, machine name,
connect switch, and remote approval. From a shell, `mux cloud login|logout|status|remote-approval` does the same.

### Plugins: hooks and custom commands

The plugin system extends mux with out-of-process **event hooks** and **custom slash commands**,
configured in `~/.mux/hooks.json` (see [CONFIG.md](CONFIG.md#hooksjson-plugin-system-hooks--custom-commands)).
Hooks run on `session-start`, `user-prompt-submit` (which a blocking hook can veto to refuse a prompt),
and `session-end`; the event payload arrives on the hook's stdin and its stdout is surfaced into the
transcript.

Tool-level hooks run inside every agent turn on every surface (terminal, `mux print`, desktop, and the web
dashboard), with Claude Code's contract:

- `pre-tool-use` runs after a tool call is approved and before it runs. Exit 2 blocks the call; the hook's stderr
  becomes the tool result the model reads.
- `post-tool-use` runs after the call. Its stdout (exit 0) or stderr (exit 2) is appended to the tool result.
- `stop` runs when the model finishes. Exit 2 sends the hook's stderr back as a new message and the model keeps
  going, at most three times per run.

A `matcher` (glob, `|` between alternatives) limits tool hooks to some tools, for example
`"matcher": "write_file|edit_file"`. The payload on stdin has `hook_event_name`, `session_id`, `cwd`, `tool_name`,
`tool_input`, and (after the call) `tool_response`. Any other exit code, a timeout, or a missing command is a
warning and the turn continues. Outcomes appear as `hook` events in `jsonl` output. See
[CONFIG.md](CONFIG.md#hooksjson-plugin-system-hooks--custom-commands) for the full schema. Custom commands register as `/<name>` and run an external command, posting its output. Both
run as a literal argument vector, never through a shell. Inspect what is configured with
`mux plugin list` (add `--output-format json` for machine-readable output).

## Built-In Process Execution

The built-in `run_process` tool executes commands using the host shell for the current operating system:
- Windows: `cmd.exe /c`
- Linux and macOS: `/bin/sh -c`

`run_process` now exposes runtime metadata in its tool description and schema so the model can see:
- the operating system
- the platform family
- the shell program
- the shell invocation form

This matters for command generation. For example, a Windows runtime should use `dir`/`type`/`copy` style commands, while a Unix runtime should use `ls`/`cat`/`cp`.

### Memory

mux keeps facts you want carried across sessions: the test command, a port, a preference, a decision. Each memory
is a small Markdown file under `~/.mux/memory/` (the config directory's `memory` folder), in a folder per project
(keyed by the repository root, or the working directory outside a repository) or in `global/` for facts that apply
everywhere. Each folder has a `MEMORY.md` index. Edit or delete the files by hand if you like; files without the
frontmatter are ignored.

Every turn's system prompt lists the project's memories and then the global ones as `name: description`, newest
first, within `memoryMaxBytes` (default 16384 bytes); older entries that do not fit are left out with a note. The
model has three tools:

| Tool | Kind | What it does |
|---|---|---|
| `remember` | mutating | Saves `name`, `description`, optional `content`, and `scope` (`project` or `global`). Saving an existing name updates it. |
| `recall` | read-only | Reads one memory in full by `name`, searches by `query` (every word must match), or lists all. |
| `forget` | mutating | Deletes a memory by `name` (optionally in one `scope`). |

In the terminal and the desktop app, a prompt that starts with `#` saves the rest of the line as a project memory
without a model call (`#global ...` saves a global one); a Markdown heading (`##`) is sent as a normal prompt.
`/memory` lists memories, `/memory show <name>` and `/memory delete <name>` act on one, `/memory edit <name>` (terminal)
opens the content in the editor, and `/memory clear [global]` asks for `--yes` before deleting a scope. Outside a
session: `mux memory list [--query <words>] [--output-format json]`, `mux memory show <name>`, `mux memory add <text>
[--name <name>] [--global]`, and `mux memory delete <name> [--global]`, each with `--cwd <dir>` to pick the project.
Turn the feature off with `memoryEnabled: false`.

### Background processes

Commands that keep running (a dev server, `docker compose up`, a watch-mode test runner) do not fit
`run_process`, which waits for the command to finish. The model uses four tools for them instead:

| Tool | Kind | What it does |
|---|---|---|
| `process_start` | mutating | Starts `command` through the same shell as `run_process` and returns an id (`p1`, `p2`, ...) at once. With `wait_for` (a regular expression) and `timeout_ms` (default 30000, at most 3600000, one hour; a wait that times out never stops the process) it first waits for a ready line, such as `Local:\s+(\S+)`. Optional `working_directory` and `name`. |
| `process_output` | read-only | Returns only the output produced since the previous read, with `running` and `exit_code`. With `wait_for` it waits until that pattern appears, the process exits, or the timeout passes (`matched`, `timed_out`). |
| `process_list` | read-only | Lists every process with its id, command, pid, state, and unread output. |
| `process_stop` | mutating | Stops a process and its children and returns its last output. `id: "all"` stops every one. |

stdout and stderr are interleaved by line, ANSI color codes are removed, and each process keeps its newest
`backgroundProcessOutputBytes` of output (default 1 MB); a read reports how much was dropped. At most
`backgroundProcessMaxConcurrent` processes (default 8) run at once. Processes belong to the session: closing the
terminal, ending a `mux print` run, closing the desktop app, or stopping `mux serve` kills every process tree.
`process_start` and `process_stop` go through the approval policy like `run_process`; the read-only posture hides
them.

`/processes` (alias `/ps`) in the terminal and the desktop app lists the processes; `/processes output <id>` shows
recent output without consuming it, `/processes stop <id>` (or `all`) stops one, and `/processes clear` removes
exited ones. The terminal sidebar's PROCESSES section shows each process with `●` while it runs and `○` after it
exits. The `react-dev-server` skill detects the dev script, framework, port, and ready line and starts the server
this way.

## Web Search And Retrieval

Mux has two distinct web-facing tools:

| Tool | Purpose | Configuration |
|---|---|---|
| `web_retrieve` | Fetch a known HTTP or HTTPS URL and return rendered page data | Always available when built-in tools are enabled for the selected endpoint |
| `web_search` | Discover public web results and return URLs/snippets | Requires external search to be enabled with a configured Tavily or You.com provider |

`web_retrieve` runs in a headless Playwright browser. Chromium is the default browser and Firefox is also supported. If the requested browser binary is missing at runtime, mux invokes Playwright's installer on demand.

If enterprise TLS inspection causes certificate failures such as `SELF_SIGNED_CERT_IN_CHAIN`, run mux with `--ignore-cert-errors` or the shorter `--insecure` alias. This disables TLS certificate validation for mux-owned network requests, including LLM HTTP calls, external-search provider calls, `web_retrieve` browser navigation, and the Playwright browser installer. The same behavior can be enabled with `ignoreCertErrors: true` in `settings.json` or `MUX_IGNORE_CERT_ERRORS=1`. mux emits a warning when this mode is active.

`web_search` is provider-backed discovery. It does not fetch arbitrary local URLs such as `http://localhost:11434`; use `web_retrieve` when you already have a URL and want its contents.

Example prompts:

```text
mux> retrieve https://example.com and display the returned title and text
mux> search the web for mux GitHub releases, then retrieve the most relevant result
```

## Output Formats

`mux print` supports:
- `text` (default): assistant text on stdout, progress and errors on stderr
- `json`: a single summary object on stdout at the end of the run
- `jsonl`: one structured event per stdout line

These give four output shapes when combined with `--buffer`:

| Mode | Flags | Streaming | Stats |
|---|---|---|---|
| Streamed text | `--output-format text` (default) | yes | never on stdout; `--stats` → stderr footer |
| Buffered text | `--output-format text --buffer` | no | never on stdout; `--stats` → stderr footer |
| Streamed JSONL | `--output-format jsonl` | yes | on by default; `--no-stats` omits |
| Buffered JSON | `--output-format json` | no | on by default; `--no-stats` omits |

Two flags control statistics and buffering:
- `--stats` / `--no-stats`: include or omit run statistics and the token `usage` block. Default is **off for
  `text`** (where stats can only appear as an opt-in one-line `mux: tokens …` footer on **stderr**, never on
  stdout) and **on for `json`/`jsonl`**.
- `--buffer` (alias `--no-stream`): for `text`, hold the answer and emit it in one write at the end instead of
  streaming it. Ignored for `json` (always buffered) and `jsonl` (always streamed).

The `json` object carries `result`, `status`, `sessionId`, `iterationsCompleted`, `toolCallCount`,
`errorCount`, `durationMs`, `finalEstimatedTokens`, `compactionCount`, a `usage` object
(`inputTokens`/`outputTokens`/`totalTokens`/`estimatedTokens`), an optional `taskSummary`, and
`contractVersion`, with the same secret redaction as the `jsonl` stream. With `--no-stats` the run-metrics
fields and `usage` are omitted, leaving `result`, `status`, `sessionId`, and `contractVersion`. A failed run
reports on `stderr` with a non-zero exit code rather than emitting a summary object.

`mux print --output-last-message <path>` optionally writes only the final assistant response text to a file. If the run fails, mux does not create the file.

`mux print --input-format jsonl` switches the prompt source from a single argument to a stream of stdin turn records (see [Multi-Turn Input](#multi-turn-input---input-format-jsonl)); the default `--input-format text` is the single-prompt behavior described above.

`mux probe` supports:
- `text` (default)
- `json`

## Structured JSONL Contract

`mux print --output-format jsonl` emits newline-delimited JSON with stable top-level fields such as:
- `contractVersion`
- `eventType`
- `timestampUtc`

Depending on the event, additional fields may include:
- `runId`
- `sessionId`
- `endpointName`
- `adapterType`
- `baseUrl`
- `model`
- `approvalPolicy`
- `commandName`
- `workingDirectory`
- `configDirectory`
- `endpointSelectionSource`
- `cliOverridesApplied`
- `toolCall`
- `toolCallId`
- `toolName`
- `result`
- `code`
- `errorCode`
- `failureCategory`
- `message`
- `status`
- `durationMs`
- `maxIterations`
- `contextWindow`
- `contextWindowSource`
- `reservedOutputTokens`
- `usableInputLimit`
- `warningThresholdTokens`
- `tokenEstimationRatio`
- `estimatedTokens`
- `remainingTokens`
- `remainingPercent`
- `messageCount`
- `trigger`
- `warningLevel`
- `scope`
- `mode`
- `strategy`
- `messagesBefore`
- `messagesAfter`
- `estimatedTokensBefore`
- `estimatedTokensAfter`
- `summaryCreated`
- `reason`
- `finalEstimatedTokens`
- `compactionCount`
- `usage` (on `run_completed`: `inputTokens`, `outputTokens`, `cachedTokens`, `reasoningTokens`, `totalTokens`, `estimatedTokens`, and `costUsd` when the model has a rate in `pricing.json`)
- `builtInToolCount`
- `effectiveToolCount`
- `ignoreCertErrors`
- `sandboxPosture`
- `mcp`

Current event types:
- `run_started`
- `assistant_text`
- `tool_call_proposed`
- `tool_call_approved`
- `tool_call_completed`
- `heartbeat`
- `context_status`
- `context_compacted`
- `error`
- `run_completed`
- `task_plan_updated`
- `hook` (a `pre-tool-use`, `post-tool-use`, or `stop` hook blocked a call, added to a result, made the model continue, or failed)
- `verify_started` and `verify_completed` (the verify command ran after the run changed files; see [Verify after changes](#verify-after-changes))
- `run_steered` (a message sent into the running turn was added before the next model call: `steeringId`, `text`, `source`, `iteration`, `receivedUtc`; see [Steering a running turn](#steering-a-running-turn))
- `route_selected` (a routing rule chose the endpoint for the next model call: `profile`, `rule`, `endpointName`, `model`, `callKind`, and a `warning` when the rule's endpoint could not be used; see [Model routing and spend caps](#model-routing-and-spend-caps))
- `spend_status` (after each model call while a spend cap is set: `runUsd`, `todayUsd`, `maxRunUsd`, `maxDailyUsd`; and once with `unpricedModel` when a model has no price and counts as $0)

A `task_plan_updated` event carries `changeKind` (`plan_created`, `plan_replaced`, `task_status_changed`,
`task_note_updated`, or `plan_cleared`), an optional `changedTaskId`, `totalCount`/`completedCount`, and a
`tasks` array (each with `id`, `title`, `status`, `dependsOn`, and any `note`/`failureMessage`).
`run_completed` additionally carries a `taskSummary` tally when the run had a task plan.

Example:

```bash
mux print --output-format jsonl --yolo "read README.md"
```

Example JSONL lines:

```json
{"contractVersion":2,"eventType":"run_started","timestampUtc":"2026-03-31T20:00:00Z","runId":"...","endpointName":"ollama-local","model":"qwen2.5-coder:7b","maxIterations":256}
{"contractVersion":2,"eventType":"assistant_text","timestampUtc":"2026-03-31T20:00:01Z","text":"Here is the summary..."}
{"contractVersion":2,"eventType":"run_completed","timestampUtc":"2026-03-31T20:00:02Z","runId":"...","status":"completed","durationMs":1042,"usage":{"inputTokens":1234,"outputTokens":567,"cachedTokens":512,"reasoningTokens":0,"totalTokens":1801,"estimatedTokens":1750,"costUsd":0.008237}}
```

Notes:
- machine-readable output is on `stdout`
- secret-like values in structured payloads are redacted on a best-effort basis
- default text mode is unchanged
- `run_started.mcp.enabled` says whether MCP is turned on for this run: `false` in `print` unless `--mcp-config` is supplied; with it, `mcp.configured`/`mcp.serverCount` reflect the loaded servers. `mcp.supported` is a deprecated alias of `enabled` and will be removed in a later release
- `run_started` and `run_completed` carry `sessionId` (empty when the run is not associated with a persisted session)
- `run_completed.status` is one of the values in [Run statuses](#run-statuses); the matching `error` event code `budget_exceeded` is classified as `runtime`
- `run_started.contextWindowSource` says where `contextWindow` came from: `endpoint` (set in `endpoints.json`), `cli` (`--context-window`), or `default` (neither, so the built-in 32768 applies)
- an endpoint value (`apiKey`, a header, `apiVersion`, `project`, `region`) that references an unset environment variable fails before any request with an `error` event of code `config_unresolved_env` (category `configuration`) naming the variable; the literal `${VAR}` is never sent
- `run_started` now includes `maxIterations`, context-budget metadata, and `ignoreCertErrors`, and `run_completed` includes `finalEstimatedTokens`, `compactionCount`, and a `usage` object (`inputTokens`/`outputTokens`/`cachedTokens`/`reasoningTokens`/`totalTokens`/`estimatedTokens`, plus `costUsd` when the model is priced)
- `--no-stats` omits the run-metrics fields and the `usage` object from `run_completed` (and from the `json` summary); `--stats` forces them on. Structured output includes them by default
- `context_status` and `context_compacted` are additive event types; consumers should ignore unknown event types in a known contract version
- `error` events retain `code` for backward compatibility and also expose `errorCode` plus `failureCategory`
- `contractVersion` is shared across `print` JSONL events and `probe` JSON payloads

## Run statuses

`run_completed.status` (and `status` in the `json` summary) is one of:

| Status | Meaning | `mux print` exit code |
|---|---|---|
| `completed` | The model answered and nothing failed. | `0` |
| `completed_with_errors` | The model answered, but something along the way failed, for example a denied or hook-blocked tool call. | `1`, or `2` when a tool call was denied |
| `failed` | The run ended on an error before the model answered: a failed model request (an authentication error, a timeout, a dropped stream), a context limit that compaction could not get under, or a model stuck repeating itself (`degenerate_output`, see below). | `1` |
| `max_iterations_reached` | The iteration limit stopped the run while tool calls were still pending. | `1` |
| `budget_exceeded` | `--max-token-budget` stopped the run (error code `budget_exceeded`), or a spend cap did (`limits.maxRunUsd` or `limits.maxDailyUsd`, error code `spend_cap_reached`). | `1` for the token budget, `3` for a spend cap |

The exit code is the primary signal: any non-zero exit means the run did not produce a result you should
trust, whatever the status says. Errors that stop `mux print` before the run starts (bad flags, an unknown
endpoint, `config_unresolved_env`) emit only an `error` event, with no `run_started` or `run_completed`, and
exit `1`.

**Repetition guard.** Some models fall into a loop and stream the same few characters (`"* \n* \n..."`) or the same
sentence until they hit the token limit. mux stops the stream when the last 2,000 characters of the answer
repeat one unit of up to 64 characters, or when the last 1,000 characters contain no letters or digits, and
ends the run `failed` with an `error` event of code `degenerate_output` (category `backend`). The guard is on
by default everywhere; turn it off with `"repetitionGuardEnabled": false` in `settings.json` or for one run with
`--no-repetition-guard`.

## Exit Codes

`mux print`:
- `0`: success
- `1`: config, runtime, backend, or command failure
- `2`: tool call denied
- `3`: a spend cap stopped the run (`spend_cap_reached`; see [Model routing and spend caps](#model-routing-and-spend-caps))

`mux probe`:
- `0`: probe succeeded
- `1`: probe failed

## Approval Policy

Policies:

| Flag | Behavior |
|---|---|
| default interactive | ask before each tool call |
| `--yolo` | auto-approve all tool calls |
| `--approval-policy ask` | explicit ask mode |
| `--approval-policy auto` | explicit auto-approve mode |
| `--approval-policy deny` | deny all tool calls |

Notes:
- `mux print` defaults to `deny` unless `--yolo`, `--approval-policy`, or the selected endpoint's `autoApproveTools` setting overrides it
- interactive mode typically uses ask semantics
- interactive mode also honors endpoint-scoped `autoApproveTools` unless CLI approval flags override it
- `mux print` and `mux probe` reject `--approval-policy ask`, except `mux print` with `--permission-prompt-tool` (below)
- approval rules apply in every mode: under `deny` (the `mux print` default), a matching allow rule is the only way a
  call runs, so a rule list such as `{"tool": "run_process", "pattern": "dotnet test *", "action": "allow"}` gives a
  headless run a safe list; under `--yolo` only hard deny rules apply. A call refused by a rule fails with
  `tool_call_denied` and a message naming the rule (`denied by approval rule #2 ...`)

### Permission prompt tool (`--permission-prompt-tool`)

`mux print --permission-prompt-tool <server.tool>` lets an MCP tool approve or deny tool calls, so a headless run
can use the `ask` policy. It follows the contract of Claude Code's `--permission-prompt-tool`, so a prompt tool
written for Claude Code works unchanged:

- The tool comes from a server in `--mcp-config` (required). Its name is `server.tool`; Claude Code's
  `mcp__server__tool` form is accepted too. The tool is hidden from the model.
- With the flag, `ask` is allowed and is the default policy (`--yolo`, `--approval-policy auto` or `deny`, and an
  endpoint's `autoApproveTools` still win). `ask` runs like the interactive shell: read-only tools run, and every
  other tool call is sent to the prompt tool.
- The prompt tool receives `{"tool_name": "...", "input": {...}, "tool_use_id": "..."}` and answers with text (or
  `structuredContent`) holding `{"behavior": "allow"}` or `{"behavior": "deny", "message": "..."}`. A denial's
  message is the tool result the model sees, and the call is reported as `tool_call_denied` (exit `2`).
- Anything else denies the call: an error result, a timeout, a server that is not connected, or an answer without a
  recognized `behavior`. A broken prompt tool never lets a tool run.
- `--permission-prompt-timeout <seconds>` bounds the wait for each answer (10 to 86400, default 900), since a prompt
  tool may wait for a person.
- `--auto-approve-tools <patterns>` names tools that run without asking: names or globs (`*`, `?`), separated by
  commas or `|`, for example `--auto-approve-tools "write_file,edit_file,armada.*"`.

```bash
mux print --mcp-config ./mcp-servers.json --strict-mcp-config \
  --permission-prompt-tool armada.cli_permission_prompt --auto-approve-tools "armada.*" \
  --output-format jsonl "fix the failing test"
```

## Structured Output (`--output-schema`)

`mux print --output-schema <path>` points at a JSON Schema file. mux folds a directive into the system
prompt telling the model to return a single JSON value conforming to that schema, and after the run it
validates the response recursively. It enforces the widely-used keywords, `type` (including union type
arrays and `integer`), `enum`, `required`, `properties` (validated recursively into nested objects), and
array `items` (validated recursively per element), reporting the first violation with a JSON path (for
example `$.user.id`). Value-level constraints such as numeric bounds, string patterns, and formats are not
enforced. mux does not use provider-native structured-output APIs: its LLM layer (PolyPrompt) does not
expose a `response_format`/`json_schema` request field, so mux stays backend-agnostic by constraining via
the prompt and validating the result itself, which works identically against any model.

```bash
mux print --yolo --output-schema ./person.schema.json "extract the person from bio.txt" | jq .
```

A response wrapped in a Markdown code fence is unwrapped before validation. A response that is not JSON, is
the wrong top-level type, or is missing a required property fails the run with a `schema_validation_failed`
error (exit `1`), and no `--output-last-message` artifact or `json` summary is written.

## Headless MCP (`--mcp-config`)

MCP is off by default in `print` so a plain run stays fast and hermetic. Supplying `--mcp-config` turns it
on for that run: mux connects the servers, waits (bounded) for tool discovery, exposes the discovered tools
to the model, and disposes the connections when the run ends. The value is a file path or inline JSON in
the same `{ "servers": [ ... ] }` shape as `mcp-servers.json`.

```bash
mux print --yolo --mcp-config ./mcp-servers.json "use the database tool to list users"
mux print --yolo --mcp-config '{"servers":[{"name":"ctx","transport":"stdio","command":"npx","args":["-y","@upstash/context7-mcp"]}]}' "look up the docs"
```

By default the `--mcp-config` servers are merged with the config directory's `mcp-servers.json`; add
`--strict-mcp-config` to use only the servers from the flag. The active MCP state is reported on
`run_started` under `mcp` (`enabled`/`configured`/`serverCount`; `supported` is a deprecated alias of `enabled`). `--no-mcp` remains interactive-only.

## Tool Governance and Sandbox

Between "deny every tool" and `--yolo`, mux offers a middle ground for unattended runs. Two independent
controls layer on top of the approval policy, so they take effect once a tool would otherwise run
(typically under `--yolo` or `--approval-policy auto`).

Allow/deny lists filter which tools exist for a run. `--allow-tools` takes comma-separated tool-name
globs (`*` and `?`); when set, only matching tools are advertised to the model and permitted to execute.
`--deny-tools` removes tools, and a deny match always wins over an allow match. A tool excluded this way is
never offered to the model, and if the model calls it anyway the call is refused with a `tool_call_denied`
error (exit `2`) before it runs.

```bash
mux print --yolo --allow-tools "read_file,grep,glob" "summarize the code"   # read-only-ish, explicit
mux print --yolo --deny-tools "delete_file,run_process" "tidy up imports"    # everything but these two
```

The `--sandbox` posture is an application-level confinement over mux's built-in tools. It is not an
operating-system sandbox: it governs mux's own tools, not arbitrary subprocesses.

| Posture | Effect |
|---|---|
| `none` (default) | No confinement beyond the approval policy and allow/deny lists |
| `read-only` | Every mutating tool (write/edit/delete/manage-directory/run-process) is refused; reads and searches run |
| `workspace-write` | Built-in file writes are confined to the working directory plus any `--add-dir` roots; a write whose path escapes them is refused |

```bash
mux print --yolo --sandbox read-only "audit this repo and report findings"
mux print --yolo --sandbox workspace-write --add-dir ../shared "apply the refactor"
```

Under `workspace-write`, `run_process` is still allowed (subject to approval) because mux cannot
OS-sandbox an arbitrary subprocess; confine those with `--deny-tools "run_process"` when needed. The
active posture is reported as `sandboxPosture` on the `run_started` event, and governance refusals use the
`tool_call_denied` error code (exit `2`), the same as an interactive denial.

## Multi-Turn Input (`--input-format jsonl`)

By default `mux print` runs one prompt. With `--input-format jsonl`, stdin becomes a stream of turn
records, one JSON value per line, and each runs as a turn against the accumulating conversation, so turn
N sees turns 1..N-1. A record is an object with a `prompt` (or `text`, or `content`) string, or a bare
JSON string. Blank lines are skipped; a malformed record is reported and skipped without ending the stream.

```bash
printf '{"prompt":"summarize README.md"}\n{"prompt":"now list the risks you found"}\n' \
  | mux print --input-format jsonl --output-format jsonl --yolo
```

Output follows `--output-format` per turn: `jsonl` streams each turn's events (so there is one
`run_started`/`run_completed` pair per turn), `text` prints each turn's assistant text, and `json` emits
one summary object per turn. `--output-last-message` captures the final turn's response. Combined with a
session flag, the whole multi-turn conversation persists as one session; MCP servers from `--mcp-config`
connect once and are shared across every turn.

## Print Sessions (Headless Resume)

`mux print` is single-shot, but a run can continue an earlier one. Persistence is opt-in: a plain
`mux print "..."` stays stateless and writes nothing, and only a session flag engages the store.

| Flag | Behavior |
|---|---|
| `--resume <id\|title>` | Continue a persisted session, matched first by id and then by title |
| `--continue` | Continue the most recently updated persisted session in the active config directory |
| `--session-id <id>` | Run under a specific id, creating the session if it does not exist |
| `--fork-session` | Persist the resumed run under a new id instead of overwriting the source |
| `--no-session-persistence` | Read the resumed session but do not write the run back to disk |

The run's session id is surfaced on `run_started` and `run_completed` (and in the `json` summary), so an
orchestrator can capture it from one run and feed it to the next. `run_completed.resumable` (and `resumable` in
the `json` summary) says whether this run was saved so a later `--resume` can continue it. It is `false` for a
plain `mux print`, which has an empty `sessionId` and cannot be resumed, and for `--no-session-persistence`. If
you might need to resume a run (for example to ask the model to fix output that failed validation), start it
with `--session-id <id>`:

```bash
sid=$(mux print --output-format json --session-id build-42 --yolo "start the migration" | jq -r '.sessionId')
mux print --resume "$sid" --output-format json --yolo "continue where you left off" | jq -r '.result'
```

Print sessions live in the same store as the interactive shell, so a session started with `mux print` is
resumable from the interactive `/sessions` browser and vice versa. On resume, mux replays the saved
conversation history and re-applies the current system prompt, so switching endpoints or prompts between
runs is safe. The stored history excludes the system message (it is rebuilt each run from the effective
system prompt).

> Concurrency note: print sessions and the interactive shell share one on-disk store. Each save is atomic,
> but two processes writing the **same** session id concurrently (for example `mux print --resume X` while
> the interactive shell has session `X` open) is last-writer-wins. Use distinct session ids, or
> `--fork-session`, when running print against a session that may be open elsewhere.

## Interactive Features in Print Mode

`mux print` runs the same agent as the interactive shell, so these features apply to headless runs too. For
automation you may want some of them off; set them in the `settings.json` of the config directory the run
uses (`--config-dir` or `MUX_CONFIG_DIR`):

| Feature | In print mode | Turn off |
|---|---|---|
| Persistent memory (`remember`, `recall`, `forget`, and the memory index in the system prompt) | on | `"memoryEnabled": false` |
| Skills (`skill`, `run_skill`, and the skills list in the system prompt) | on | `"skillsEnabled": false` (`"projectSkillsEnabled": false` for the project's own skills only) |
| Project instructions (`MUX.md`, `AGENTS.md`, `CLAUDE.md`) | on | `"projectInstructionsEnabled": false`, or `--no-project-instructions` for one run |
| Task planning (`plan_tasks`, `update_task`) | on | `"taskPlanningEnabled": false` |
| Tool and stop hooks from `hooks.json` | on when configured | remove them from `hooks.json` |
| Background processes (`process_start`); they end with the command | on | not configurable; deny the tools with `--deny-tools` |
| Repetition guard | on | `"repetitionGuardEnabled": false`, or `--no-repetition-guard` for one run |
| MCP servers | off | on only with `--mcp-config` |
| Sessions | off | on only with a session flag (see [Print Sessions](#print-sessions-headless-resume)) |

## Config Isolation

Use `--config-dir` or `MUX_CONFIG_DIR` when running under automation or when multiple processes need isolated configs.

```bash
# Bash
export MUX_CONFIG_DIR=/tmp/mux-job-123
export MUX_IGNORE_CERT_ERRORS=1
mux print --output-format jsonl --yolo "run the task"

# PowerShell
$env:MUX_CONFIG_DIR = "C:\\temp\\mux-job-123"
$env:MUX_IGNORE_CERT_ERRORS = "1"
mux probe --output-format json

# CLI override
mux print --config-dir /tmp/mux-job-123 --output-format jsonl --yolo "run the task"
```

When config isolation is used:
- config is loaded from that directory
- first-run seeding happens in that directory
- `mux` does not fall back to the user-home config directory for those config reads
- `--config-dir` takes precedence over `MUX_CONFIG_DIR`
- `--ignore-cert-errors` takes precedence over `settings.json` for the current run; `MUX_IGNORE_CERT_ERRORS` can also enable or disable the loaded setting for automation

## Backend Examples

### Ollama

Mux's `ollama` adapter speaks Ollama's **native** API (`/api/chat`), which lives at the server root, so the base URL is just `http://localhost:11434`, no `/v1`. (A trailing `/v1` targets Ollama's separate OpenAI-compatible surface and is tolerated, mux strips it for this adapter, but the canonical form omits it. If you specifically want Ollama's OpenAI-compatible surface, use `adapterType: "openai-compatible"` with `http://localhost:11434/v1`.)

```json
{
  "endpoints": [
    {
      "name": "ollama-gemma",
      "adapterType": "ollama",
      "baseUrl": "http://localhost:11434",
      "model": "gemma3:4b",
      "isDefault": true
    },
    {
      "name": "ollama-qwen32",
      "adapterType": "ollama",
      "baseUrl": "http://localhost:11434",
      "model": "qwen2.5-coder:32b",
      "maxAgentIterations": 60
    }
  ]
}
```

```bash
mux
mux --endpoint ollama-qwen32
mux print --yolo --endpoint ollama-qwen32 "refactor UserService"
```

### vLLM

```json
{
  "endpoints": [
    {
      "name": "vllm-deepseek",
      "adapterType": "openai-compatible",
      "baseUrl": "http://localhost:8000/v1",
      "model": "deepseek-ai/DeepSeek-Coder-V2-Instruct",
      "maxAgentIterations": 80,
      "headers": { "Authorization": "Bearer sk-local-dev" },
      "quirks": {
        "assembleToolCallDeltas": true,
        "supportsParallelToolCalls": true,
        "stripRequestFields": ["stream_options"]
      }
    }
  ]
}
```

```bash
mux --endpoint vllm-deepseek
mux print --yolo --endpoint vllm-deepseek "refactor UserService to be async"
mux probe -e vllm-deepseek --output-format json
```

### OpenAI

```json
{
  "endpoints": [
    {
      "name": "openai-gpt4o",
      "adapterType": "openai",
      "baseUrl": "https://api.openai.com/v1",
      "model": "gpt-4o",
      "maxAgentIterations": null,
      "headers": { "Authorization": "Bearer ${OPENAI_API_KEY}" }
    }
  ]
}
```

```bash
mux --endpoint openai-gpt4o
mux print --yolo -e openai-gpt4o "explain the architecture of this project"
mux probe -e openai-gpt4o
```

### Ad-Hoc CLI-Only Usage

```bash
mux --base-url http://localhost:11434 --model gemma3:4b --adapter-type ollama
mux --base-url https://api.openai.com/v1 --model gpt-4o --adapter-type openai
mux --base-url http://localhost:8000/v1 --model deepseek-coder-v2 --adapter-type openai-compatible
```

CLI overrides always win over endpoint config values.

## External Search Configuration

External search providers are stored in `settings.json` under `externalSearch`. Supported provider types are `tavily` and `you`.

Tavily example:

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

You.com example:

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

The interactive `/search add` wizard writes the same structure for you.

## MCP Tool Servers

Example `mcp-servers.json`:

```json
{
  "servers": [
    {
      "name": "github",
      "transport": "stdio",
      "command": "npx",
      "args": ["-y", "@modelcontextprotocol/server-github"],
      "env": { "GITHUB_TOKEN": "${GITHUB_TOKEN}" }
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

Runtime management:

```text
/mcp list
/mcp ls
/mcp add
/mcp remove myserver
/mcp delete myserver
/mcp rm myserver
```

`/mcp add` now runs a guided wizard similar to `/endpoint add`. The wizard lets you choose `stdio` or HTTP transport, and successful adds are saved to `mcp-servers.json` as well as connected for the current session. HTTP MCP currently uses the streamable HTTP path, usually `/mcp`.

Skip MCP startup:

```bash
mux --no-mcp
```

Important:
- interactive mode loads MCP servers from `mcp-servers.json` automatically; `mux print` loads them only when `--mcp-config` is supplied (see [Headless MCP](#headless-mcp---mcp-config)); `mux probe` never loads MCP
- `--no-mcp` is interactive-only and, in `print`/`probe`, returns a structured configuration error rather than silently implying MCP support
- an MCP tool result marked `isError: true` (the tool failed, or its arguments did not match the tool's input schema) is recorded as a failed tool call; the transcript shows the server's message as the failure reason, and the model still receives the full result so it can correct itself and retry

## Importing MCP Servers from Other Tools (`mux mcp import`)

`mux mcp import` brings MCP servers you already set up in Claude Desktop, Claude Code, Cursor, VS Code, Codex, or
Gemini CLI into `mcp-servers.json`. It reads only when you run it; mux never scans on its own.

```bash
mux mcp import                          # list what is found, grouped by source, and ask once per source
mux mcp import --source cursor          # import Cursor's new servers without asking
mux mcp import --all --dry-run          # show what every source would import, save nothing
mux mcp import --all --project          # also import the current project's checked-in files
mux mcp import --output-format json     # list sources and candidates as JSON (never prompts)
mux mcp import --forget --source cursor # forget the remembered answer for Cursor
```

| Option | Meaning |
|---|---|
| `--source <id>[:project]`, `-s` | Import from a source (repeatable, or comma separated): `claude-code`, `claude-desktop`, `cursor`, `vscode`, `codex`, `gemini`. A bare id means your own file; add `:project` for the project's file. |
| `--all` | Every source of your own with something new. Project files only with `--project`. |
| `--project` | With `--all`, include the project's files (`.mcp.json`, `.cursor/mcp.json`, `.vscode/mcp.json`, `.gemini/settings.json`). |
| `--include-secrets <server>\|all` | Copy the literal secrets of the named server (or all) instead of saving environment references. |
| `--dry-run` | Show what would be imported; save and remember nothing. |
| `--list` | Only list what was found. |
| `--forget` | Forget remembered answers (for the named sources, or all). |
| `--cwd <dir>` | The project directory (default: the current directory). |
| `--output-format text\|json` | Output format. JSON never prompts. |

How it decides:
- Where it looks: Claude Desktop `claude_desktop_config.json`; Claude Code `~/.claude.json` (top-level and the current project's entry) and the project's `.mcp.json`; Cursor `~/.cursor/mcp.json`; VS Code `mcp.json` and `settings.json` (`mcp.servers`) for stable and Insiders; Codex `$CODEX_HOME/config.toml` (`[mcp_servers.*]`); Gemini CLI `~/.gemini/settings.json`. The application-data folder is `~/Library/Application Support` on macOS, `%APPDATA%` on Windows, and `$XDG_CONFIG_HOME` or `~/.config` on Linux.
- In a terminal it asks once per source: Enter means yes for your own files and no for a project file, which anyone who can commit to the project can change. Answers are remembered in `mcp-import.json` in the configuration directory, so it never asks twice.
- A server is skipped when mux already has one with the same name, or the same command and arguments, or the same URL, and when an earlier source offers the same server. Disabled servers, the legacy SSE transport, and incomplete entries are listed with the reason and skipped.
- `${VAR}` references are kept. VS Code's `${env:VAR}` becomes `${VAR}`, `${input:id}` becomes `${ID}`, and `${userHome}` and (in project files) `${workspaceFolder}` are expanded.
- A literal secret (a value under a name like `TOKEN`, `API_KEY`, or `PASSWORD`, or a value shaped like a token) is saved as an environment reference such as `${GITHUB_TOKEN}` unless you agree to copy it for that one server. mux tells you which variables to set.

The same import is in the TUI (`/mcp`, then **Import from other tools**), the desktop app's MCP servers window
(**Import...**), the dashboard's MCP servers page (**Import**), and the REST API
(`GET /v3.0/api/mcp/import/candidates`, `POST /v3.0/api/mcp/import`).

## mux as an MCP Server (`mux mcp serve`)

`mux mcp serve` turns mux into an MCP server, so Claude Code, Codex, an editor, or another mux can hand it a task.
It speaks stdio by default, which is what MCP clients launch, and Streamable HTTP with `--http <port>`. The protocol
comes from the Voltaic package mux already uses for its MCP client. Status lines go to stderr; stdout carries only
the protocol.

| Tool | What it does |
|---|---|
| `run` | Runs `prompt` as one headless agent turn, resolved like `mux print` (endpoint, system prompt, project instructions, skills, hooks, background processes), and returns `answer` plus `status`, `endpoint`, `model`, `iterations`, `tool_calls`, `errors`, `duration_ms`, and token counts. Optional `endpoint`, `working_directory`, `approval_policy` (`deny`, `auto-safe`, `auto`), and `max_turns`. |
| `list_sessions` | Recent sessions from the shared session store, newest first (`limit`, default 20). |
| `get_session` | One session's metadata and newest messages (`max_messages`, default 50; long messages are cut at 8000 characters). |
| `list_endpoints` | Endpoint names, adapters, models, and base URLs with embedded credentials masked. API keys and headers are never returned. |
| `list_skills` | The skills available in a working directory. |
| `run_skill` | Runs one skill command deterministically. Registered only with `--allow-skills`. |
| `bash` | Executes a Bash script directly, without an LLM turn. Registered only with `--allow-bash`. Takes `command`, optional `working_directory`, and optional `timeout_ms` (1–3,600,000; default 120,000). Returns `stdout`, `stderr`, `exit_code`, `timed_out`, and `output_truncated`. |
| `powershell` | Executes a PowerShell script directly. Registered only with `--allow-powershell`. Takes the same arguments and returns the same execution fields as `bash`, plus `executable`, the resolved PowerShell executable path. |

The operator decides how much a caller may do. `--approval-policy deny|auto-safe|auto` (or `--yolo` for `auto`) is
a ceiling, `deny` by default: a `run` call may ask for a stricter policy but never a looser one, and `ask` is refused
because no person is attached. `auto` means the calling model can make mux edit files and run commands on this
machine, so pass it deliberately. Runs are serialized (one at a time) so two turns never write the same tree at
once; the read-only tools are never blocked. Progress notifications are sent after each tool call and step when the
client supplies a `progressToken`, and cancelling the request cancels the turn.

```bash
mux mcp serve                                         # stdio, deny ceiling
mux mcp serve --approval-policy auto-safe -e big      # default endpoint "big"
mux mcp serve --allow-skills -w ~/src/app             # expose run_skill; default working directory
mux mcp serve --http 8811 --api-key "$MUX_MCP_KEY"    # http://127.0.0.1:8811/mcp, bearer key required
```

Bash is a separate execution opt-in: `--allow-bash` permits direct commands with
the server account's filesystem and environment access, independently of the
`run` tool's `--approval-policy` ceiling. It is not a sandbox. A Bash call does not
open a local approval prompt; use the calling MCP client's approval controls.
Captured output is limited to 65,536 characters per stream while both streams
continue to drain. A timeout reports `timed_out: true`; cancellation cancels the
request. Both attempt to terminate the process tree. Calls use a fresh shell,
closed stdin, and `--noprofile --norc`; `BASH_ENV`/`ENV` startup overrides are removed.
Shell state does not persist between calls.

```bash
mux mcp serve --allow-bash --working-directory ~/src/app
```

An MCP `tools/call` request can then use:

```json
{"name":"bash","arguments":{"command":"git status --short","timeout_ms":10000}}
```

On **Windows**, install Git for Windows. mux discovers Git Bash in standard Git
installation locations and on PATH. For a custom installation, pass the executable
explicitly (PowerShell example):

```powershell
mux mcp serve --allow-bash --bash-path "C:\Program Files\Git\bin\bash.exe" --working-directory "C:\src\app"
```

`working_directory` is a native Windows path; commands use Git Bash syntax and
its Unix-style paths (for example `/c/src/app`). If you prefer **WSL**, install and
run mux inside the WSL distribution, using Linux paths such as `/mnt/c/src/app`.
mux does not silently substitute PowerShell, cmd, or the legacy Windows WSL Bash
launcher. Missing Bash produces an actionable error. On macOS and Linux, mux
uses native Bash; `--bash-path` also works there.

**PowerShell** is enabled independently with `--allow-powershell`. It uses `pwsh`
from PATH first. On Windows it also checks the standard PowerShell 7 installation,
then falls back to Windows PowerShell (`powershell.exe`). macOS/Linux require
`pwsh` on PATH or an explicit executable path. A configured path takes precedence;
a missing executable produces an actionable error without changing shells.

```powershell
mux mcp serve --allow-powershell --working-directory "C:\src\app"
mux mcp serve --allow-powershell --powershell-path "C:\Program Files\PowerShell\7\pwsh.exe"
```

To select Windows PowerShell explicitly:

```powershell
mux mcp serve --allow-powershell --powershell-path "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
```

An MCP `tools/call` request uses PowerShell syntax:

```json
{"name":"powershell","arguments":{"command":"Get-ChildItem -Name","timeout_ms":10000}}
```

The result's `executable` field identifies the selected executable, so callers can
distinguish `pwsh` from Windows PowerShell. Commands run in a fresh process with
`-NoLogo -NoProfile -NonInteractive`, closed stdin, and UTF-8 captured output.
Scripts are passed with UTF-16LE `-EncodedCommand` to preserve Unicode, quotes, and
newlines; see Microsoft's [PowerShell command-line reference](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_pwsh).
Leading `using` and `param` declarations remain valid. Progress output is suppressed.
Normal PowerShell exit semantics apply; use `exit <code>` to set the result explicitly,
or `exit $LASTEXITCODE` after a native command to preserve that command's exit code.

Like Bash, this is a direct execution opt-in independent of the `run` approval
ceiling, with no local approval countdown. It runs with the server account's access,
limits captured stdout/stderr to 65,536 characters each, and attempts to terminate
the process tree on timeout or cancellation. Enable both shell tools with
`mux mcp serve --allow-bash --allow-powershell`; each retains its own shell syntax.

Over HTTP the server binds `127.0.0.1` (loopback clients only) unless `--host` says otherwise; a non-loopback host
without a key prints a warning. The key can also come from the `mcpServeApiKey` setting.

Over stdio, the underlying Voltaic server logs every message to stderr, and MCP clients keep that log. mux shortens
those lines to the method, request id, and size (`Received: tools/call (id 2, 412 bytes)`), so prompts and answers
stay out of client logs; `--log-messages` restores the full log for debugging. Each `run` records usage telemetry
like `mux print`, so MCP-driven turns appear in `/usage` and the dashboard.

To serve the build from a source checkout, use `scripts/macos/run-mcp-server.sh` (or the `linux`, `windows`, `wsl` or `wsl2`
equivalent). It builds quietly, then runs `mux mcp serve` with the arguments you pass, so it can be registered
directly: `claude mcp add mux -- /path/to/mux/scripts/macos/run-mcp-server.sh --approval-policy auto-safe`.
Under WSL, register `scripts/wsl2/run-mcp-server.sh` (`scripts/wsl/` on WSL 1) with a Claude Code installed inside
the distro; from Claude Code on Windows, use `claude mcp add mux -- wsl.exe -d <distro> --exec /path/to/mux/scripts/wsl2/run-mcp-server.sh`.

Client configuration:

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
{
  "servers": [
    { "name": "mux-reviewer", "transport": "stdio", "command": "mux", "args": ["mcp", "serve", "--endpoint", "big-model"] }
  ]
}
```

The last block is a `mcp-servers.json` entry that lets one mux delegate work to another, for example one pinned to
a larger model. The full reference (tools, arguments, results, errors, transports) is [MCP_API.md](../MCP_API.md); the
design is in `archive/MCP_SERVER_PLAN.md`.

## Skills

Skills are versioned Markdown-plus-code capabilities under `~/.mux/skills` (and, per project, in the repository; see below). Each is a folder with a `SKILL.md` (frontmatter plus a body). A command skill's commands run a fenced code block or a bundled script through an allowlisted interpreter with a timeout and captured output, turning a request into a fixed, deterministic procedure. A playbook skill declares no commands: its body is a procedure the model follows with its normal tools. Every surface, including `mux print`, discovers skills, lists the relevant enabled ones in the system prompt, and exposes `skill` (read a skill's instructions) and `run_skill` (execute a command, gated by the approval policy and the write lease). A curated default set is seeded on first run and preserved on upgrade.

Manage skills in-app with `/skills` (aliases `/skill`; also on the `F1` menu under **Model**): the inventory shows a state glyph (`●` enabled, `○` disabled, `⚠` invalid), command counts, and tags; per-skill actions cover view, enable/disable, duplicate, and remove; a **+ New skill…** wizard scaffolds a working skill; and **⬇ Import skill…** brings one in from a local path. Enablement lives in `~/.mux/skills.json`, separate from each `SKILL.md`.

The same operations run non-interactively:

```bash
mux skill list                       # inventory with validity and enablement
mux skill show <name>                # metadata, commands, and body
mux skill validate [<name>]          # validate one or all; nonzero exit on failure (CI gate)
mux skill run <name> <command> [--arg v ...] [--cwd dir]   # execute deterministically
mux skill new <name>                 # scaffold a skill
mux skill add <path>                 # import from a directory
mux skill trust [all|playbooks|ignore|reset] [--cwd dir]   # record or report project skill trust
mux skill list --category review     # only the skills in one category (list shows a CATEGORY column)
mux skill category <name> [<category>|--clear]   # print, set, or clear a skill's category override
mux skill categories                 # categories in use with their skill counts
mux skill eval [case-id] [--top n] [--cases file] [--live [--endpoint name]] [--output-format json]   # measure how well skills would be chosen
mux skill pack list                  # opt-in skill packs with installed/total counts
mux skill pack install <pack> [--skill <id>] [--force]   # install a pack or one skill from it
mux skill pack remove <pack> [--skill <id>] [--force]    # remove what the pack installed (never your own skills)
mux skill import <folder|git-url> [--pack <id>] [--dry-run] [--force]   # import Claude-format skills with normalization
```

In the interactive shell, `/packs` lists the packs and opens a picker; `/packs show <pack>`, `/packs install <pack> [skill]`, and `/packs remove <pack> [skill]` work as typed commands, as does `/skills pack ...`. Skills can bundle `scripts/`, `references/`, and other files and refer to them as `${SKILL_DIR}/...`; see [SKILLS_AUTHORING.md](SKILLS_AUTHORING.md#folder-skills-and-skill_dir) for placeholders, packs, and the importer's rules.

`mux skill run` returns the same `stdout`/`stderr`/`exit_code` contract the agent sees, so a Git hook or CI job can invoke a curated procedure with no model in the loop. The full authoring reference is in `SKILLS_AUTHORING.md`.

### Running a skill by name

Type `/<skill> [arguments]` in the terminal, the desktop app, or the web dashboard, or pass it as the prompt to
`mux print "/<skill> args"`. mux replaces the slash text with the skill's instructions: `$ARGUMENTS` becomes the
whole argument text and `$1` through `$9` the positional arguments (quotes group words), substituted in prose
but never inside fenced code blocks. When the body has no placeholder, the arguments are appended on their own
line. A skill with commands also tells the model to run them through `run_skill`. A skill can opt out with
`userInvocable: false`, and `argumentHint` documents what it expects. A skill whose name matches a built-in
command is shadowed by that command; `/skills` flags the collision.

### Project skills and trust

Skills can live in the repository as well as in `~/.mux/skills`. mux also searches `.mux/skills`,
`.claude/skills`, and `.agents/skills` under the repository root (or the working directory outside a
repository), so a project that already ships Claude Code or Codex skills works unchanged. A project skill
shadows a user skill with the same id. Claude Code frontmatter is understood: `allowed-tools`,
`argument-hint`, `user-invocable`, and `disable-model-invocation` map onto mux's fields, YAML block scalars
(`description: >`) are read, and fields mux does not know are reported as warnings rather than errors.

A project skill with runnable commands is code from the repository, so it stays blocked until you decide
to trust that project. Playbook skills (instructions only) load immediately. The terminal tells you when a
project ships blocked skills; decide with `/trust all`, `/trust playbooks`, `/trust ignore`, or `/trust reset`
(bare `/trust` reports the current level). The desktop app has the same `/trust` command, and the
`/skills` inventory lists project skills with their state and a **Trust this project's skills** action.
Decisions are stored per repository root in `~/.mux/trusted-projects.json`. Headless runs use
`mux skill trust <level> [--cwd dir]` to record a decision, or `--trust-project-skills` to trust the
project for one run without recording anything.

### Skill categories

Every skill has a category (`review`, `testing`, `cloud`, and so on) from its `SKILL.md`, inferred from its tags,
or `general`. The `/skills` inventory shows it on each row (`*` marks your own override), **▾ Filter by category…**
narrows the list, and each skill's actions include **Set category…** (pick a canonical category, type your own, or
clear the override). From the composer, `/skills category <name> <category>` sets one, `--clear` removes the
override, `/skills filter <category>` opens the inventory filtered, and `/skills categories` lists the categories
with counts. Overrides live in `skills.json`, so `SKILL.md` is never rewritten. The CLI, the web dashboard, the
desktop app, VS Code, the REST API, and MCP `list_skills` show and edit the same value. See
[SKILLS_AUTHORING.md](SKILLS_AUTHORING.md#categories).

### Which skills the model sees

With 100+ skills installed, listing all of them on every turn would crowd a small model's context. A skill
can declare `appliesTo` globs (for example `[package.json]` or `[pyproject.toml, requirements*.txt]`), and
in the default `relevant` listing mode it is advertised only when a glob matches a file in the project. A
footer tells the model how many skills were left out and that `skill` with the name `list` shows them all;
every enabled skill stays callable either way. Set `skillListingMode` to `all` or `none` to change this.

Settings in `settings.json`: `skillsEnabled` (default `true`), `skillRefreshIntervalSeconds` (default `30`),
`skillsDirectory` (override the default `~/.mux/skills`), `projectSkillsEnabled` (default `true`),
`projectSkillRoots`, and `skillListingMode` (default `relevant`). See [CONFIG.md](CONFIG.md).

### Database skills

Every database skill except `db-migrate` is read-only, and each platform enforces it in the strongest way its
client allows: SQLite opens the file `-readonly`, Postgres sets `default_transaction_read_only`, MySQL and
MariaDB run in a read-only transaction, SQL Server rolls its transaction back, Oracle sets `SET TRANSACTION READ
ONLY`, and Neo4j uses read access mode. The SQL skills also accept only read statements (SELECT, WITH, SHOW,
EXPLAIN, and similar), one at a time, and the NoSQL and LiteGraph skills offer only read operations. Connection
strings are read from an environment variable, and only its name ever appears in output; pass `--url-env
<VARIABLE>` to use a different one.

| Skill | Platform | Connection | Commands |
|---|---|---|---|
| `sql-sqlite` | SQLite | the file path | ping, tables, describe, query |
| `sql-postgres` | PostgreSQL | `$DATABASE_URL` | ping, tables, describe, query |
| `sql-mysql` | MySQL, MariaDB | `$DATABASE_URL` (mysql://...) | ping, tables, describe, query |
| `sql-sqlserver` | SQL Server, Azure SQL | `$SQLSERVER_CONNECTION_STRING` | ping, tables, describe, query |
| `sql-oracle` | Oracle | `$ORACLE_CONNECT` (user/password@//host:1521/service) | ping, tables, describe, query |
| `nosql-mongodb` | MongoDB | `$MONGODB_URI` | ping, databases, collections, find, count, indexes |
| `nosql-redis` | Redis, Valkey | `$REDIS_URL` | ping, info, keys, get |
| `nosql-dynamodb` | DynamoDB | your AWS CLI credentials | tables, describe, scan, get |
| `nosql-cassandra` | Cassandra, ScyllaDB | `$CASSANDRA_HOST`, `$CASSANDRA_USERNAME`, `$CASSANDRA_PASSWORD` | keyspaces, tables, describe, query |
| `graph-neo4j` | Neo4j | `$NEO4J_URI`, `$NEO4J_USERNAME`, `$NEO4J_PASSWORD` | ping, labels, relationships, query |
| `graph-litegraph` | LiteGraph | `$LITEGRAPH_ENDPOINT`, `$LITEGRAPH_API_KEY` | ping, tenants, graphs, stats, nodes, edges, query |

A platform skill is listed when its client is on PATH (`psql`, `mysql`, `sqlcmd`, `mongosh`, and so on);
`graph-litegraph` talks to LiteGraph's REST API from PowerShell, so it needs no client. `db-migrate` finds EF
Core, Prisma, Alembic, Django, Rails, Flyway, or golang-migrate migrations and offers `detect`, `status`,
`plan` (a preview that changes nothing), and `apply`. Apply is refused with exit 3 when the target environment
(MUX_DB_ENVIRONMENT, ASPNETCORE_ENVIRONMENT, RAILS_ENV, NODE_ENV, and similar, or else the database URL's
host) matches the production pattern, unless `--confirm <environment>` repeats it.

### Dependency, SBOM, and script skills

`deps-audit audit` runs the vulnerability auditor for each ecosystem it finds (npm, pnpm, or yarn 1;
pip-audit; cargo-audit; `dotnet list package --vulnerable`; govulncheck), or osv-scanner for all of them, and
prints one report that exits 1 at or above `--min-severity` (default high). `sbom write [file]` writes a
CycloneDX SBOM with syft. `shell-lint check [path]` and `shell-lint changed [base]` run shellcheck on shell
scripts and PSScriptAnalyzer on PowerShell scripts. A tool that is not installed is noted and skipped.

### Upgrade skills

`dotnet-upgrade`, `node-upgrade`, and `py-upgrade` take the target (`net10.0`, `22`, `3.12`). `plan` lists every
edit and changes nothing; `apply` makes exactly those edits and keeps each file's encoding and line endings.
They cover project files and global.json; .nvmrc, .node-version, and package.json `engines.node`;
`requires-python`, ruff and black `target-version`, mypy `python_version`, .python-version, and runtime.txt;
and, for all three, `node-version` or `python-version` in GitHub workflows and `FROM node:` or `FROM python:` in
Dockerfiles. What they cannot edit safely (version matrices, classifiers, `@types/node`, framework packages
still on the old major) is printed as a note. `dotnet-upgrade apply` builds afterwards unless `--no-build`.

### Web framework and diagnosis skills

`web-framework` covers Next.js, Nuxt, SvelteKit, Angular, Astro, Remix, Svelte, Vue, and Vite apps (`detect`,
`build`, `lint`, `test`, `dev`, `upgrade-check`), preferring the project's own scripts and falling back to the
framework's tools; `storybook` builds and tests stories. Dev servers are described for `process_start`, not
started by the skill. `log-triage summarize <file>` groups a log's errors and keeps their stack traces,
`port-inspect [port]` shows what is listening and which process owns it, and `bench time "<command>"
["<other>"]` times commands (hyperfine when installed), with `bench dotnet` for BenchmarkDotNet projects and
`bench k6 <script>` for load tests.

### Ansible, Bicep, and OpenAPI skills

`ansible` and `bicep` follow the Terraform pattern: lint and preview freely (`ansible check` runs
`--check --diff`, `bicep what-if` previews a resource-group deployment), show the user the result, then
`ansible apply` or `bicep deploy`, which are refused for a production-looking target unless `--confirm
<target>` repeats it. Neither has a destroy command. `openapi lint` uses Redocly or Spectral, `openapi diff
[spec] [base-ref]` compares the spec with the base branch through oasdiff and exits 1 on breaking changes,
and `openapi-client generate <generator> <dir>` writes a client with openapi-generator into a relative folder.

### Evaluating skill selection

The model picks a skill from one line per listed skill, `- name: description`, without reading anything else
first. So a skill can be missed in two ways: it is not listed for a project where it belongs (a gating
problem), or it is listed but its name and description do not match how people ask for it (a wording
problem). `mux skill eval` measures both without calling a model.

Each evaluation case is a prompt, a few project files, the skills that should handle it, and optionally
skills that must not be listed there. For every case mux builds the files in a temporary directory, lists your
installed skills exactly as the system prompt would, and ranks that listing against the prompt with BM25 over
each skill's name and description. A case passes when every expected skill is listed, no `absent` skill is,
and an expected skill ranks in the top three (`--top` changes the cutoff). Tools in `requiresTools` count as
installed, so results are the same on every machine.

```bash
mux skill eval                       # the built-in cases: failures, then the top-1 and top-3 rates
mux skill eval go-run-tests          # one case, with its ranking
mux skill eval --cases my-cases.json # your own cases, for skills you write
```

A case file is a JSON array of objects with `id`, `prompt`, `files` (relative paths; a trailing `/` makes a
directory), `expect`, and optional `absent`. The command exits 1 when any case fails, so it works as a CI gate
for a team's own skills. It also lists pairs of skills whose descriptions are similar enough to be confused.

The ranking is a lexical proxy for the model's choice, so treat a miss as a prompt to reread the description
the way the model would, not as a reason to stuff it with keywords.

`--live` asks a real model instead. For each case mux sends the same skill listing and the same `skill` and
`run_skill` tool definitions the agent uses, makes one call to the default endpoint (or `--endpoint <name>`),
and records the skill named by the first `skill` or `run_skill` call. Nothing runs. A case passes when the model
picks an expected skill, so `--top` does not apply. It costs one model call per case (120 for the built-in
set), so it is a manual check rather than a CI gate; run it when you change descriptions or switch models.

### Review, debugging, and codebase skills

These default skills cover the review and investigation workflows of other agent harnesses. Run them by name:

```text
/code-review                       # uncommitted changes, untracked files included
/code-review branch [base]         # this branch against its merge base (default branch when omitted)
/code-review commit <sha> deep     # one commit; quick or deep sets the effort
/code-review pr 42                 # a pull request (needs gh)
/code-review file src/app.ts       # one file in full
/security-review [uncommitted|branch|pr <n>]
/simplify [base]                   # behavior-preserving cleanup of changed files
/pr-comments [n]                   # review threads, unresolved first (needs gh)
/test-gap-review [base]            # changed source files with no matching test change
/debug <symptom>                   # reproduce, isolate, fix, verify
/git-bisect start <good> [bad]     # then: run <test command>; reset
/init                              # survey the project and draft AGENTS.md
/explain-codebase [depth]          # tree map (depth 1-4) with entry points
```

Review findings use one format: `[severity: high|medium|low] path:LINE`, then `Failure:` (the concrete input or
state that goes wrong) and `Fix:`, or `No findings.`. `security-review` adds `Attack:` and prints a secret scan of
added lines (values masked) and the audit command for each changed dependency manifest. Diffs longer than
`MUX_SKILL_DIFF_MAX_BYTES` (default 200000) are cut with a note. `git-bisect run` always resets the bisect and
restores HEAD, even when the test command fails. The git-based skills are listed only inside a repository, and
`pr-comments` only when `gh` is installed.

### Loop skills

```text
/loop-until 10 6 curl -sf http://localhost:8080/health   # retry until it exits 0 (attempts, seconds apart)
/fix-until-green 5                                        # check, fix the first failure, repeat (budget 5)
/ci-watch                                                 # status, then watch [run-id], failed-logs [run-id]
/flaky-test-hunt 20 ParserTests                           # run a test filter 20 times; or 20 -- <command>
```

`fix-until-green check` detects .NET, JavaScript (npm, pnpm, yarn, bun), Python, Go, Rust, Maven, Gradle, and
CMake, runs the build and then the tests, and prints PASS or FAIL for each with the tail of the failing output.
Its playbook forbids weakening or skipping tests to get green. `ci-watch` needs `gh` and is listed only in
repositories with GitHub workflows; its commands accept `--from-file` with a saved `gh` JSON response or log for
offline use. Commands that wait (`loop-until run`, `fix-until-green check`, `ci-watch watch`, `flaky-test-hunt
run`) have a 30-minute timeout.

## Project Instructions (MUX.md, AGENTS.md, CLAUDE.md)

mux reads project instruction files into the system prompt on every surface (terminal, `mux print`, desktop,
web, and VS Code through the server). Starting at the repository root and walking down to the working
directory, it takes the first of `MUX.md`, `AGENTS.md`, or `CLAUDE.md` found in each directory, so a
repository written for Codex or Claude Code needs no changes. Outside a repository only the working directory
is read. A user-level `MUX.md` in the config directory (`~/.mux/MUX.md`) comes first, for preferences that
apply everywhere. Outer files come before inner ones, and the model is told that a later (nearer) file wins
on conflict.

The terminal lists the loaded files at startup and after `/cwd`; the desktop app shows them with
`/instructions` and after `/cwd`; the REST server exposes them at `GET /v3.0/api/context/instructions`. The
combined size is capped by `projectInstructionsMaxBytes` (default 32 KB); over the cap, the files farthest from
the working directory are dropped first. Turn the feature off with `projectInstructionsEnabled: false`, or skip
it for one run with `--no-project-instructions`.

## Orchestrator Integration

Recommended command forms:

```bash
mux print --output-format jsonl --yolo "implement the feature described in TASK.md"
mux print --config-dir /tmp/mux-job-123 --output-format jsonl --output-last-message result.txt --yolo "implement the feature described in TASK.md"
mux print --output-format jsonl --yolo --endpoint vllm-deepseek --working-directory /tmp/worktree-abc "fix the bug"
mux print --output-format jsonl --yolo --system-prompt /path/to/persona.md "do the thing"
mux probe --output-format json --require-tools --endpoint vllm-deepseek
mux endpoint list --output-format json
mux endpoint ls --output-format json
mux endpoint show vllm-deepseek --output-format json
```

Recommendations:
- set `--config-dir` per run when you can; otherwise set `MUX_CONFIG_DIR`
- prefer `--output-format jsonl` for `print`
- prefer `--output-format json` for `probe`
- prefer `--output-last-message` when the caller needs a clean final answer artifact
- use explicit `--endpoint` in production automation
- use `--yolo` or `--approval-policy auto` only when automatic tool execution is intended
- use `--require-tools` when validating captain endpoints
- rely on `run_started` and `probe` JSON metadata instead of inferring tool/MCP capability from docs alone
- rely on `contractVersion` for parser compatibility gating
- treat `print.errorCode`/`print.failureCategory` and `probe.errorCode`/`probe.failureCategory` as the stable failure classification surface
- treat `mux endpoint list`, `mux endpoint ls`, and `mux endpoint show <name>` with `--output-format json` as the supported endpoint inspection surface

## Contract Compatibility

Structured non-interactive output uses a shared `contractVersion`, currently **`2`**. Version `2` added the
token `usage` object to the `json` run summary and the `jsonl` `run_completed` event, and introduced the
`--stats` / `--no-stats` toggle (stats remain on by default for `json`/`jsonl`, so existing consumers keep
working).

Compatibility rules:
- additive fields are non-breaking within a contract version
- consumers should ignore unknown fields within a known contract version
- a contract-version bump is required for removals, renames, type changes, or semantic changes to required fields

## Idle TUI artwork and approval countdowns

Before the first prompt, the conversation pane shows a barely visible dark-grey
MUX wordmark built from the banner's `█`, `▀`, and `▄` characters. It scales to fit
within one third of the pane's width and height while preserving the original
proportions. Filled half-cells become continuous block strokes as the logo grows.
Any draft text hides it; clearing an unsent draft restores it. Sending
a prompt hides it for that conversation, including after clearing the displayed
transcript. The artwork is never saved as a conversation message.

Set **Tool auto-approve seconds** in `/settings`, or override it in the endpoint
form. `0` waits for your decision; `10` shows a ten-second countdown before approving
the pending call once. A blank endpoint value inherits global settings. See
[Timed tool approval](CONFIG.md#timed-tool-approval) for policy and cancellation behavior.
