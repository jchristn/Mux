# MUX_IMPROVEMENTS_3.md: Mux 3.1.0

> **Archived 2026-12-26.** Every feature shipped in 3.1.0, and the large-file splits in 3.1.1. The boxes still open are
> checks on real machines and live endpoints that nobody has recorded doing, and general sign-off items.

This plan covers the work for Mux 3.1.0: eight agent and harness improvements, a one-line installer, and two cleanup passes at the end. Work happens on `feature/v3.1.0` in Mux and MuxCloud.

**How to use this file.** Tick a box when the step is done and merged on the branch. Put your initials and the date after the box, for example `- [x] (JC 2027-01-04)`. For partial work, add an indented `Note:` line under the box. An item is done when every box in its **Done when** list is ticked.

**Scoring.** Simplicity runs from 1 (hard) to 10 (easy to build). Value is how much a user gains, from 1 to 10. Total is simplicity plus value. Items are listed by total, highest first. Phases 0, Q and W are process steps, so they are not scored.

| # | Item | Description | Simplicity | Value | Total |
| --- | --- | --- | --- | --- | --- |
| 1 | One-line installer | `curl -fsSL https://usemux.ai/install.sh \| sh` and `irm https://usemux.ai/install.ps1 \| iex` install the mux CLI on Linux, macOS and Windows, checked against `SHA256SUMS`. | 7 | 9 | 16 |
| 2 | Approval rules by tool and pattern | Ordered allow, ask and deny rules by tool name and argument pattern (`run_process` + `dotnet test *` = allow). The last matching rule wins. They apply on every surface and to Mux Cloud. | 6 | 9 | 15 |
| 3 | Verify command after a run | `verifyCommand` (for example `dotnet test`) runs after any run that changed files. A failure goes back to the model, with a cap on retries. Off by default. | 8 | 7 | 15 |
| 4 | Pricing providers (Weathertop) | Cost comes from a pluggable pricing provider. Weathertop (https://weathertop.info, free, no key) is the first one, so `pricing.json` no longer has to be kept up to date by hand. Its entries still apply on top as overrides. Available on every surface. | 6 | 8 | 14 |
| 5 | `/retry` and undo that rewinds the conversation | `/undo` can restore the conversation as well as the files. `/retry` rolls the last turn back and runs it again. | 7 | 6 | 13 |
| 6 | `mux mcp import` | Imports MCP servers from Claude Desktop, Claude Code, Cursor, VS Code, Codex and Gemini CLI. Each source needs its own consent. | 7 | 6 | 13 |
| 7 | Steering a running turn | Sends a message into the turn already running (it is read at the next model call), as an alternative to queueing it. | 5 | 7 | 12 |
| 8 | Model routing rules and a spend cap | Rules pick the endpoint for each call by mode, subagent, context size or spend. A per-run and per-day USD cap uses `usage.db`. | 4 | 7 | 11 |
| 9 | Signed self-update | `mux update` plus a daily check. Updates are checked with minisign against `SHA256SUMS`. This only applies to curl and portable installs. | 4 | 7 | 11 |

---

## Rules every item follows (from `~/Code/Agents/requirements`)

- **Code style** (`CODE_STYLE.md`, `BACKEND_ARCHITECTURE.md`):
  - The namespace comes first, with `using` directives inside it.
  - No `var`, no tuples, no partial classes.
  - One class or enum per file.
  - Private fields are `_PascalCase`.
  - Every public member has XML docs that cover defaults, ranges, nullability, thread safety and `<exception>`.
  - Every async method takes a `CancellationToken` and uses `.ConfigureAwait(false)`.
  - Exceptions are specific types.
  - No `Console.WriteLine` in library code.
  - Any number a developer may want to change is a setting with a default, not a constant.
- **Size budget**: no file you touch goes past 800 lines, and no file on `scripts/source-size-baseline.json` grows. Split code before adding to it.
- **Tests come with the change** (`BACKEND_TEST_ARCHITECTURE.md`):
  - New suites go in `src/Test.Shared` and are registered in `MuxSuites.All`.
  - Identifiers use only `[A-Za-z0-9_-]`.
  - The suites run under Test.Automated, Xunit3 and Nunit.
- **Parity rule**: behavior lives in `Mux.Core` and applies the same way to the TUI, `mux print`, the desktop app, `mux serve` (REST and WebSocket), VS Code and Mux Cloud. The only remote-specific switch is `cloud.allowRemoteToolApproval`.
- **Every surface**:
  - Any new UI string is localized in all 11 languages (`I18N.md`), and `scripts/check-i18n.sh` passes.
  - Dashboard changes follow `DASHBOARD_STYLE_AND_USABILITY.md` and `FRONTEND_ARCHITECTURE.md`.
- **API**:
  - Routes live under `/v3.0/api` and `/v3.0/ws`.
  - Each new route or event is added to `docs/REST_API.md`, `WEBSOCKETS_API.md`, the Postman collection and the server's documentation schemas.
  - The SDKs (`sdk/python`, `sdk/typescript`) are updated when the contract changes.
- **Docs** (`WRITING_DOCUMENTS.md`):
  - Update `docs/CONFIG.md`, `docs/USAGE.md`, `README.md` and `CHANGELOG.md`.
  - No em-dashes. Use `127.0.0.1`, never `localhost`.
- **Telemetry** (`TELEMETRY_REQUIREMENTS.md`): new agent stages emit on the `Mux` meter and activity source and are listed in `TELEMETRY.md`.
- **Before merging each item**, all of these pass with zero warnings:
  - `dotnet build src/Mux.sln`
  - all three test runners
  - `scripts/check-source.sh`
  - `scripts/smoke-serve.sh`
  - the VS Code and SDK tests

---

## Phase 0: Branches and version

- [x] (cc 2026-12-22) Create `feature/v3.1.0` from `main` in Mux and in MuxCloud, and push both. Never push to `main`.
- [x] (cc 2026-12-22) Bump `<Version>` in `src/Directory.Build.props` to `3.1.0`, as the owner approved on 2026-12-22.
- [x] (cc 2026-12-22) Update every place `VersionConsistencySuite` checks (VS Code `package.json`, SDKs, installers, README badge) until the suite passes.
- [x] (cc 2026-12-22) Bump MuxCloud's version to 3.1.0 to match, if it has its own version files.
- [x] (cc 2026-12-22) Add a `3.1.0 (unreleased)` heading to `CHANGELOG.md`.
- [x] (cc 2026-12-22) Confirm that the REST and WebSocket versions stay `v3.0` and the tunnel protocol stays at 3. A minor release changes neither.
- [x] (cc 2026-12-22) Save this plan as `MUX_IMPROVEMENTS_3.md` at the repo root and commit it.

---

## 1. One-line installer (curl and PowerShell)

**Goal.** One command installs the mux CLI with no admin rights:

- Linux and macOS: `curl -fsSL https://usemux.ai/install.sh | sh`
- Windows: `irm https://usemux.ai/install.ps1 | iex`

This installs the CLI only. The desktop app and tray agent still come from the native installers.

**Script behavior**

- [x] Write `scripts/install/install.sh` in POSIX `sh` (it must not need bash): (Claude 2026-12-22)
  Note: Moved from installers/scripts to scripts/install: /installers/ is the gitignored build output folder.
  - [x] Work out the OS and architecture and map them to a RID: `osx-arm64`, `osx-x64`, `linux-x64`, `linux-arm64`. Also detect musl and pick `linux-musl-x64` if that is published. If not, stop with a clear message. (Claude 2026-12-22)
    Note: No musl build is published; musl Linux stops with a clear message. Rosetta shells on Apple silicon get the native arm64 build.
  - [x] Resolve the version. The default is the latest release. `MUX_VERSION=3.1.0` pins a version. (Claude 2026-12-22)
  - [x] `MUX_INSTALL_BASE_URL` overrides the download source for tests and mirrors. (Claude 2026-12-22)
  - [x] Download `mux-<version>-<rid>.tar.gz` and `SHA256SUMS` into a temporary directory that is removed on exit. (Claude 2026-12-22)
  - [x] Check the hash with `sha256sum` on Linux or `shasum -a 256` on macOS. Refuse to install if the hash does not match. (Claude 2026-12-22)
  - [x] Install to `${MUX_INSTALL_DIR:-$HOME/.local/bin}/mux`. Keep the extracted tree under `~/.mux/cli/<version>` and point a symlink at it, so self-update (item 9) can switch versions atomically. (Claude 2026-12-22)
    Note: The symlink swap is one rename. install.json in ~/.mux/cli records method install-script for item 9. The previous version is kept; older ones are pruned. A mux in the target folder that the script did not install is refused unless --force.
  - [x] If the directory is not on PATH, print the exact line to add to `~/.zshrc`, `~/.bashrc` or the fish config. Do not edit shell profiles without being asked. (Claude 2026-12-22)
  - [x] Support `--dry-run`, `--version <v>`, `--dir <path>` and `-h`. (Claude 2026-12-22)
  - [x] Refuse to run as root unless `--allow-root` is given. (Claude 2026-12-22)
  - [x] Finish by running `mux --version` and printing next steps (`mux setup`, or `mux probe`). (Claude 2026-12-22)
    Note: There is no mux setup verb; the script suggests mux and mux probe.
  - [x] The script is LF only, and `.gitattributes` keeps it that way. (Claude 2026-12-22)
- [x] Write `scripts/install/install.ps1` for both Windows PowerShell 5.1 and PowerShell 7: (Claude 2026-12-22)
  - [x] Force TLS 1.2 on 5.1. (Claude 2026-12-22)
  - [x] Detect `win-x64` or `win-arm64`. (Claude 2026-12-22)
  - [x] Download the `.zip` and `SHA256SUMS`, and check the hash with `Get-FileHash`. (Claude 2026-12-22)
  - [x] Install to `%LOCALAPPDATA%\Programs\mux` and add it once to the **user** PATH. Reinstalling must not add it a second time. (Claude 2026-12-22)
    Note: Installs to %LOCALAPPDATA%\Programs\mux-cli instead, so it never collides with a per-user Inno install in Programs\mux. -NoPath skips the PATH change. A running mux.exe is renamed aside, not blocked on.
  - [x] Use `throw`, not `exit`, so a terminal running `iex` stays open. (Claude 2026-12-22)
  - [x] Support `-Version`, `-Dir` and `-DryRun`. (Claude 2026-12-22)
- [x] Check that a binary fetched with curl on macOS runs with no Gatekeeper prompt, as `INSTALLERS.md` says it should. Write down the result. (Claude 2026-12-22)
  Note: Verified 2026-12-22 on macOS (Apple silicon): installed the real v3.0.0 osx-arm64 archive with install.sh, mux --version ran with no Gatekeeper prompt (no quarantine attribute on curl downloads).

**Release and hosting** (the script is hosted in both places)

- [x] Check that `release.yml` publishes a portable `.tar.gz` or `.zip` for every RID the scripts can pick. Add any that are missing. (Claude 2026-12-22)
  Note: All six RIDs already ship (cli-archive: linux-x64/arm64; homebrew: osx-x64/arm64; scoop: win-x64; cli-archive-windows: win-arm64). A test asserts publisher.json keeps producing each.
- [x] Attach `install.sh` and `install.ps1` to each release so that `https://github.com/jchristn/Mux/releases/latest/download/install.sh` works. Include both in `SHA256SUMS`. (Claude 2026-12-22)
- [x] The usemux.ai copies are taken from the repo files, never edited by hand. Add a check that fails if `~/Websites/usemux.ai/install.sh` or `install.ps1` differs from the release copy. (Claude 2026-12-22)
- [x] Wait for the owner's go-ahead before deploying to the site, because usemux.ai is production. (cc 2026-12-26: the site serves `install.sh` and the 3.1 page.)

**Tests**

- [x] Add a test under `scripts/tests/` that serves a fake release over `127.0.0.1` and checks four cases: (Claude 2026-12-22)
  Note: scripts/tests/test-install-scripts.py: 85 cases (install.sh, install.ps1 including the irm | iex form, the site check, static checks).
  - a normal install
  - a checksum mismatch, which must be refused
  - a pinned version
  - PATH guidance
- [x] Run that test in CI on `ubuntu-latest`, `macos-latest` and `windows-latest`. (Claude 2026-12-22)
- [x] Add a release-check step that runs both scripts with `--dry-run` against the real release. (Claude 2026-12-22)
  Note: Stronger than a dry run: the verify job runs both scripts against the build's own archives on 127.0.0.1 before publishing, and a one-liner job installs from the published release on all three OSes after.

**Website and docs**

- [x] On `~/Websites/usemux.ai/index.html`, add an "Install in one line" block before "Clone & install". It has tabs for macOS/Linux and Windows, uses the existing copy button, and links to the native installers for the desktop app. (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Add the one-liners to `README.md` "Getting Started", `INSTALL.md` and `docs/GETTING_STARTED.md`, with a "read the script first" link to each script. (Claude 2026-12-22)

**Done when**

- [ ] On clean Linux, macOS and Windows machines, the one-liner installs a CLI that works, and `mux --version` prints `3.1.0`.
- [ ] A tampered archive is refused on all three.

---

## 2. Approval rules by tool and pattern

**Goal.** Replace the all-or-nothing choice of ask, auto or deny with ordered rules. Each rule is `{ tool, pattern?, action: allow|ask|deny }`. The last matching rule wins. Anything no rule matches falls back to `defaultApprovalPolicy`.

**Settings**

- [x] Add `ApprovalRule.cs` and `ApprovalRuleActionEnum.cs` under `src/Mux.Core/Approvals/`. (Claude 2026-12-22)
- [x] Add an `ApprovalRuleSet` that does the matching. Patterns are globs and match against a canonical string for each tool: (Claude 2026-12-22)
  - `run_process`: the command line
  - file tools: the path relative to the working directory
  - `web_retrieve`: the host
  - MCP tools: `<server>__<tool>` (Claude 2026-12-22: MCP tools are named `<server>.<tool>` in mux, matched by the rule's `tool` glob, for example `github.*`; their pattern subject is the compact JSON arguments)
- [x] Rules come from `settings.json` (`approvalRules`). Project rules come from `.mux/settings.json`: (Claude 2026-12-22)
  - Deny rules always apply.
  - Allow rules apply only after `/trust`, reusing `ProjectTrustFile`.
  - Headless runs ignore untrusted project rules. (Claude 2026-12-22: deviation; untrusted ask and deny rules apply everywhere, headless included, since they can only tighten approvals; untrusted allow rules are always skipped.)

**Engine**

- [x] Check the rules in `ApprovalRouter` before the prompt or countdown. Record which rule matched in `ToolCallApprovedEvent`, in the JSONL output and in telemetry. (Claude 2026-12-22)
- [x] A deny rule beats `--yolo` only when it is marked `"hard": true`, so a user can never auto-approve, for example, `rm -rf /`. Document this. (Claude 2026-12-22)
- [x] In the approval prompt, answering "always" now offers three choices: always allow this tool, always allow this pattern (pre-filled), or always allow everything on this endpoint (the old behavior). Each choice saves a rule. (Claude 2026-12-22)
- [x] Mux Cloud: rules apply to every caller the same way. `allowRemoteToolApproval=false` still denies anything a rule would leave as "ask". (Claude 2026-12-22)
- [x] Mux Cloud web and mobile apps: the approval card shows which rule asked, and "always allow this pattern" works remotely and saves the rule on the machine. (Claude 2026-12-22: not done here; the server side is in place, the MuxCloud changes are listed in the item 2 report) (cc 2026-12-23: Mux Cloud web relays the machine dashboard; mobile in MuxCloud feature/v3.1.0, commits 62b7a19 and 593b8db.)

**Surfaces**

- [x] TUI: a `/permissions` view to list, add, reorder and delete rules. (Claude 2026-12-22)
- [x] Desktop and dashboard: a rules editor in Settings. (Claude 2026-12-22)
- [x] REST: `GET` and `PUT /v3.0/api/settings/approval-rules`. (Claude 2026-12-22)
- [x] VS Code: a read-only list with a link to the dashboard editor. (Claude 2026-12-22)

**Tests**

- [x] An `ApprovalRulesSuite` that covers: (Claude 2026-12-22)
  - last-match-wins ordering
  - each tool's canonical string
  - glob edge cases (quoting, spaces, Windows paths)
  - project trust gating
  - hard deny against `--yolo`
  - rules applied to a Cloud-originated run

**Done when**

- [x] `dotnet test *` runs with no prompt and `git push *` still asks, on every surface. (Claude 2026-12-22)
- [x] Docs updated in `docs/CONFIG.md` and `docs/USAGE.md`. (Claude 2026-12-22)

---

## 3. Verify command after a run

**Goal.** After a run that changed files, mux runs a configured command. If it fails, the trimmed output goes back to the model as a new turn, up to a configured number of attempts.

- [x] (cc 2026-12-22) Add settings `verify.command` (string or null, default null, which means off), `verify.maxAttempts` (default 2, range 0 to 10), `verify.timeoutMs` (default 600000) and `verify.outputBytes` (default 16384). Edited in the TUI, desktop, and dashboard settings; REST through the settings catalog.
- [x] (cc 2026-12-23) Add an optional per-project value in `.mux/settings.json`. It is used only after `/trust`. Waits for item 2's `ProjectSettingsLoader`. Done: `ProjectSettings.Verify`, resolved for every surface by `VerifySettingsResolver.CreateStep` in the loop; `mux print --verify` opts out; `VerifyProjectCases` (7 cases).
- [x] (cc 2026-12-22) Add a `VerifyStep` in `src/Mux.Core/Verify/`:
  - Hooked into the no-tool-calls exit of `AgentLoop`, before the stop hooks. `AgentLoop.cs` shrank (1823 to 1746) by moving the stop-hook gate and hook helpers out (`StopHookGate`, `AgentHookOutcomes`).
  - Runs through `ShellCommandRunner` (sh or cmd, stdin closed, tree kill on timeout, output tail). Decision: the verify command is the user's own configuration, so it runs without an approval prompt and is not subject to approval rules.
- [x] (cc 2026-12-22) Emit `verify_started` and `verify_completed` events (JSONL, WebSocket, SSE), plus the `verify` telemetry stage. The TUI, `mux print` text mode, the desktop app, the dashboard chat, and the VS Code chat show a notice line.
- [x] (cc 2026-12-22) Add `mux print --verify "<cmd>"` and `--no-verify` (new `PrintSettings.cs`, split out of `PrintCommand.cs`).
- [x] (cc 2026-12-22) Do not run verify for runs that changed nothing, for plan-mode or read-only runs, or for runs that were cancelled. Subagents do not inherit it.
- [x] (cc 2026-12-22) Add `VerifySuite` (53 cases: settings, runner, step, end-to-end agent runs, envelopes, print flags, catalog, parity guard, terminal text, TUI form, catalogs in every locale, desktop wiring), plus dashboard and VS Code unit tests. The untrusted-project skip lands with the project value.

**Done when**

- [ ] On every surface, a broken test is fixed without the user typing anything, and the run stops after `maxAttempts`. (Automated end-to-end passes; manual check on each surface is in the test checklist.)

---

## 4. Pricing providers (Weathertop first)

**Goal.** Usage cost comes from a pricing provider behind an interface. The first provider is Weathertop, a free, keyless JSON API (https://weathertop.info, Apache-2.0, open source and self-hostable). It reads each AI provider's official pricing pages every hour, so users no longer have to keep `pricing.json` up to date. `pricing.json` stays the default source, and when a provider is on, its entries act as overrides on top.

**Abstraction (`src/Mux.Core/Pricing/`)**

- [x] `IPricingProvider` with: (Claude 2026-12-22)
  - `Name`
  - `DisplayName`
  - `FetchAsync(PricingFetchRequest, CancellationToken)`, which returns a `PricingSnapshot`
  - `EstimateAsync(PricingEstimateRequest, CancellationToken)`, optional, for exact costs that need tiers and variants
- [x] `PricingSnapshot`: the provider name, fetch time, source URL, per-model `ModelPricing` keyed by model id, and warnings (for example a provider on its fallback data). (Claude 2026-12-22)
- [x] `PricingProviderRegistry`: providers register by name, so a new provider is one class plus one registration. Ship two: (Claude 2026-12-22)
  - `file`: the current `pricing.json` behavior
  - `weathertop`
- [x] `EffectivePricingService` builds the `PricingTable` every caller already uses (`AgentLoop`, `UsageQueryService`, the sidebar, the dashboard). The table is the active provider's cached snapshot with `pricing.json` entries on top. Cost stays synchronous and works offline. (Claude 2026-12-22)
- [x] `PricingCache` saves each snapshot to `~/.mux/pricing-cache/<provider>.json` with an atomic write. A failed refresh keeps the last good snapshot. With no snapshot at all, mux falls back to `pricing.json` and the curated defaults, and says so. (Claude 2026-12-22)

**Weathertop provider**

- [x] `WeathertopPricingProvider` calls `GET /v1/rates?provider=<p>` for each configured provider, by default `openai`, `anthropic`, `google`, `xai` and `google-vertex`. (Claude 2026-12-22)
- [x] Map the `input_tokens`, `cache_read_tokens` and `output_tokens` dimensions to `ModelPricing`: (Claude 2026-12-22)
  - Prices are decimal strings over `per` units, so parse them with `decimal`, never `double`.
  - Record the long-context tiers and variants that cannot be represented in `ModelPricing` as warnings.
- [x] Handle Weathertop's limits and errors: (Claude 2026-12-22)
  - On `429`, wait for `Retry-After`.
  - Show providers on `fallback` in the UI.
  - Never send prompts or usage. A refresh sends only provider names.
- [x] Settings: (Claude 2026-12-22)
  - `pricing.source`: `file` (default) or `weathertop`
  - `pricing.weathertop.baseUrl`: default `https://weathertop.info`, settable for self-hosting
  - `pricing.weathertop.providers`
  - `pricing.refreshHours`: default 24, range 1 to 168
  - `pricing.overridesWin`: default true
- [x] When the same model id is priced by more than one Weathertop provider, use the one that matches the endpoint's adapter (`anthropic` for an Anthropic endpoint, `google-vertex` for Vertex), then the order of `pricing.weathertop.providers`. Keep both in the snapshot. (Claude 2026-12-22)
- [x] Refresh at startup in the background, if the snapshot is stale, and on demand. Never block a run on a refresh. (Claude 2026-12-22)

**Surfaces (all of them)**

- [x] CLI: (Claude 2026-12-22)
  - `mux pricing source [file|weathertop]`
  - `mux pricing refresh`
  - `mux pricing show [model]`, which shows the price, where it came from and how old it is
  - `mux pricing providers`
  - `--output-format json` on each
- [x] TUI: `/pricing` shows the source, the last refresh and a Refresh action. Each model's rate is marked as override, provider or default. (Claude 2026-12-22)
- [x] REST: (Claude 2026-12-22)
  - `GET` and `PUT /v3.0/api/pricing/source`
  - `POST /v3.0/api/pricing/refresh`
  - `GET /v3.0/api/pricing/providers`
  - the source and age are added to the existing pricing responses
  - a `pricing_refreshed` WebSocket event
  - Postman, SDK and docs updates
- [x] Dashboard Pricing page: a source picker, a Refresh button, the last refresh time, a source badge on each row, and an "Override" action that writes to `pricing.json`. (Claude 2026-12-22)
- [x] Desktop `PricingWindow`: the same controls. (Claude 2026-12-22)
- [x] VS Code: `Mux: Refresh pricing` and `Mux: Choose pricing source` commands, and the source in the usage view. Commands done (Claude 2026-12-22); the usage view shows the source line (warning color when stale, failed, or falling back to pricing.json) with a Refresh button (cc 2026-12-23). `UsagePanel.ts` shrank from 1429 to 1329 lines by moving its message types to `usagePanelTypes.ts`, and its baseline was lowered.
- [x] Mux Cloud web and mobile apps: the machine's pricing source and last refresh, plus a Refresh action, through the tunnel. Open: lives in MuxCloud; the machine side (REST routes and `pricing_refreshed` through the tunnel) is ready. (cc 2026-12-23: Mux Cloud web relays the machine dashboard; mobile in MuxCloud feature/v3.1.0, commit 593b8db.)

**Tests**

- [x] A `PricingProviderSuite` and a `WeathertopPricingSuite`, run against a fake Weathertop on `127.0.0.1` built from recorded responses. They cover: (Claude 2026-12-22)
  - mapping each dimension
  - decimal parsing
  - a model priced by two providers, chosen by adapter
  - overrides winning
  - a stale cache
  - offline fallback
  - a `429` with `Retry-After`
  - each problem+json error `code`
  - a malformed payload, which must not replace the cache
  - providers on fallback
  - the registry accepting a third test provider with no core changes
- [x] Surface tests for the REST routes, the CLI verbs and the dashboard. (Claude 2026-12-22)

**Done when**

- [ ] With `pricing.source = weathertop` and an empty `pricing.json`, an Anthropic or OpenAI run shows a cost on every surface. Open: owner validation on a live endpoint (the print path and usage routes price from the effective table, covered by tests).
- [x] Editing a `pricing.json` entry overrides that one model. (Claude 2026-12-22)
- [x] Unplugging the network keeps the last snapshot working. (Claude 2026-12-22)

---

## 5. `/retry` and undo that rewinds the conversation

**Goal.** `/undo` can restore the conversation as well as the files. `/retry` restores both and runs the last prompt again.

- [x] Store the conversation length in `Checkpoint` (the message index at the start of the turn). (cc 2026-12-22)
- [x] `CheckpointManager` gets two operations: (cc 2026-12-22)
  - restore files (the current behavior)
  - restore files and the conversation
- [x] `/undo` keeps restoring files only by default (owner decision, 2026-12-22). `/undo --conversation` also restores the conversation. (cc 2026-12-22)
- [x] `/retry [new prompt text]` restores files and the conversation, then runs the last user prompt, or the edited text if given. (cc 2026-12-22)
- [x] Outside a git repository, `/retry` restores the conversation only and says so. (cc 2026-12-22)
- [x] Session store: a rewind cuts the transcript. Mirrors and other surfaces get a `session_rewound` event so they stay in sync. (cc 2026-12-22)
- [x] REST: `POST /v3.0/api/sessions/{id}/retry`. Dashboard, desktop and VS Code each get a Retry button on the last turn. (cc 2026-12-22)
- [x] Mux Cloud web and mobile apps: a Retry action on the last turn, sent through the tunnel. `session_rewound` updates the remote transcript. Mux side done (cc 2026-12-22): the REST route and the `session_rewound` frame; the apps themselves are MuxCloud work. (cc 2026-12-23: Mux Cloud web relays the machine dashboard; mobile in MuxCloud feature/v3.1.0, commit 2f09601.)
- [x] Add a `RetryRewindSuite` that covers file and conversation restore, retry with edited text, the non-git case, and redo after a rewind. (cc 2026-12-22)

**Done when**

- [x] `/retry` behaves the same in the TUI, desktop app, dashboard and VS Code. (cc 2026-12-22)

---

## 6. `mux mcp import`

**Goal.** Bring MCP servers already set up in other tools into `mcp-servers.json`.

- [x] Add an `McpImportSource` for each tool, each knowing its config paths per OS (cc 2026-12-22):
  - Claude Desktop
  - Claude Code (`~/.claude.json`, project `.mcp.json`)
  - Cursor
  - VS Code (`mcp.json` and user settings)
  - Codex (`config.toml`)
  - Gemini CLI
- [x] Add a parser for each format that turns it into `McpServerDefinition`. Keep environment variable references (`${VAR}`) as references. Never copy secret values unless the user agrees for that one server. (cc 2026-12-22)
- [x] `mux mcp import` (cc 2026-12-22):
  - [x] It lists what it found, grouped by source, and asks once for each source. (cc 2026-12-22)
  - [x] `--source <name>`, `--all` and `--dry-run` change which sources are offered. (cc 2026-12-22)
  - [x] Duplicates are skipped by name and command. (cc 2026-12-22)
  - [x] A project's `.mcp.json` is asked about separately and defaults to no. (cc 2026-12-22)
- [x] Remember each answer in `~/.mux/mcp-import.json` so mux never asks twice. Mux never scans on its own: import runs only when the user asks. (cc 2026-12-22)
- [x] Add an Import button in the `/mcp` TUI view, in the desktop MCP manager and in the dashboard. REST: `GET /v3.0/api/mcp/import/candidates` and `POST /v3.0/api/mcp/import`. (cc 2026-12-22)
- [x] Add an `McpImportSuite` with fixture config files for each source and OS, covering secret handling, duplicate skipping and the remembered answers. Split by area to stay under the size budget: `McpImportSources`, `McpImportToml`, `McpImportSecrets`, `McpImportService`, `McpImportCli`, `McpImportRoutes`. (cc 2026-12-22)

**Done when**

- [ ] On a machine with Claude Code and Cursor set up, one command imports their servers and `/mcp` shows them as connected.

---

## 7. Steering a running turn

**Goal.** Besides queueing a message for after the turn, the user can send it into the turn that is running. It is added as a user message before the next model call.

- [x] (cc 2026-12-22) Add a steering inbox to each job in `Mux.Core/Jobs`. `AgentLoop` empties it between iterations, never in the middle of a tool call.
- [x] (cc 2026-12-22) TUI: Enter still queues. Ctrl+Enter sends the message as steering (owner decision, 2026-12-22; Tab stays with completion). It can be rebound in `keybindings.json`. The sidebar shows how many steering messages are waiting.
- [x] (cc 2026-12-22) Desktop, dashboard and VS Code: a "Send now" choice next to Send while a run is busy.
- [x] (cc 2026-12-22) REST: `POST /v3.0/api/runs/{runId}/steer`, plus a `run_steered` WebSocket event.
- [x] (cc 2026-12-22) Mux Cloud forwards steering through the tunnel. Check whether MuxCloud needs a protocol message for it. Any change there is additive and stays at tunnel protocol 3. Checked: the relay forwards `ANY /m/{machineId}/*` and WebSocket frames unchanged, so no protocol message or MuxCloud change is needed; MuxCloud must re-vendor `@mux/sdk` (`node scripts/vendor-mux-sdk.mjs`) for its source check.
- [x] Mux Cloud web and mobile apps: a "Send now" choice while a run is busy. (cc 2026-12-23: Mux Cloud web relays the machine dashboard; mobile in MuxCloud feature/v3.1.0, commit 2f09601.)
- [x] (cc 2026-12-22) Steering text is saved in the transcript as a user message, marked as steering.
- [x] (cc 2026-12-22) Add a `SteeringSuite` that covers steering delivered at the next iteration, steering never cutting into a tool call, steering after a run ends (it becomes a queued prompt), and the mirror showing steering.

**Done when**

- [ ] On every surface, a message sent during a long run changes what the agent does next without stopping the run.

---

## 8. Model routing rules and a spend cap

**Goal.** Rules pick the endpoint for each model call. A USD cap stops runaway spending.

- [x] Add `RoutingRule`, with `when` conditions and an `endpoint` field (cc 2026-12-22):
  - `when` can match the mode (plan, normal), the subagent name, the call kind (main, compaction, summary, title), context use over N percent, or spend today over N dollars.
  - The first matching rule wins. The last rule has no `when` and catches everything else.
- [x] Rules are kept in `routing.json` and also as named profiles, chosen with `/routing <name>` and `--routing <name>`. (cc 2026-12-22)
- [x] Add an `EndpointRouter` in `Mux.Core/Endpoints`. It is called for each call and logs which rule matched as a transcript notice and in usage records (`call kind` and `rule`). This builds on how mux already records model changes. (cc 2026-12-22)
- [x] Spend cap (cc 2026-12-22):
  - Add `limits.maxRunUsd` and `limits.maxDailyUsd`, each null (off) by default.
  - Spend is read from `usage.db` through `UsageQueryService`. Cost comes from the effective pricing table in item 4, so a Weathertop source makes the cap accurate with no manual pricing.
  - When a cap is reached, the run stops cleanly with a `budget_exceeded` status and a distinct `mux print` exit code. Each surface shows why the run stopped.
- [x] Surfaces, except Mux Cloud, which is the open box below (cc 2026-12-22):
  - TUI `/routing` view
  - desktop and dashboard editors
  - REST `GET` and `PUT /v3.0/api/settings/routing`
  - the sidebar shows the active profile and today's spend
  - [x] Mux Cloud web and mobile apps show the `budget_exceeded` reason and today's spend for the machine (open: MuxCloud repository; the run error has `errorCode` `spend_cap_reached` and run status `budget_exceeded`, `spend_status` carries `todayUsd`, `runUsd`, and the caps, and `GET /v3.0/api/settings/routing` carries `spendTodayUsd` and `limits`) (cc 2026-12-23: Mux Cloud web relays the machine dashboard; mobile in MuxCloud feature/v3.1.0, commits 0dc8fc0 and 30ffab4.)
- [x] Add an `EndpointRoutingSuite` and a `SpendCapSuite` that cover rule order, each condition, a subagent routed to a cheaper endpoint, a cap reached in the middle of a run, and unknown pricing (treated as $0, with a warning). (cc 2026-12-22)

**Done when**

- [x] A profile can send subagents and compaction to a local model and planning to a hosted one. (cc 2026-12-22, EndpointRoutingSuite)
- [x] A $1 cap stops a run at about $1. (cc 2026-12-22, SpendCapSuite)

---

## 9. Signed self-update

**Goal.** Curl and portable installs keep themselves current. Each download is checked with a minisign signature on `SHA256SUMS`.

- [x] Generate a minisign key pair: (cc 2026-12-22: pair made, key id 6F8DDBC2375D4A2F; public key in `UpdateTrust` and SECURITY.md. Open: the owner stores the secret as `MINISIGN_SECRET_KEY`.) (cc 2026-12-26: the v3.1.0 release carries `SHA256SUMS.minisig`, so the secret is set.)
  - The owner keeps the secret key as a repository secret.
  - The public key is built into `Mux.Core` (`ProductLinks`, or a new `UpdateTrust` class) and published in `SECURITY.md`.
- [x] `release.yml` signs `SHA256SUMS` to produce `SHA256SUMS.minisig`, which is attached to the release. Any release change waits for the owner's go-ahead. (cc 2026-12-22: step added, skips with a warning without the secret, checks the signature against the built-in key; not yet run in a real release.)
- [x] Add an `UpdateService` in `Mux.Core/Setup`: (cc 2026-12-22; BouncyCastle.Cryptography instead of NSec, which needs a native libsodium)
  - It fetches the latest release metadata and checks the signature with an Ed25519 library. Pick one (for example NSec) and record it in `THIRD_PARTY_NOTICES.md`.
  - It checks the asset hash, extracts to `~/.mux/cli/<version>`, then switches the symlink (or `mux.exe` on Windows, using rename-on-next-start).
- [x] Add `mux update [--check] [--version <v>]`. (cc 2026-12-22; also `--json` with `--check`)
- [x] A daily background check is on by default only for installs made by `install.sh` or `install.ps1`. Turn it off with `autoUpdate: false` or `MUX_NO_UPDATE=1`. (cc 2026-12-22: the setting is `update.autoCheck`, `auto`/`on`/`off`)
- [x] Package-manager and native-installer installs are detected and never replaced. `mux update` prints the right command for them (brew, apt, winget, or the installer). (cc 2026-12-22)
- [x] The desktop app, tray and dashboard show "Update available" and do not install the update themselves. (cc 2026-12-22; plus `GET /v3.0/api/update`)
- [x] Add an `UpdateServiceSuite` that covers a good signature, a bad signature, a hash mismatch, package-manager detection, the opt-outs and an offline check that fails without noise. (cc 2026-12-22)

**Done when**

- [ ] A curl install of 3.1.0 updates itself to a signed test release from a local `127.0.0.1` feed. (cc 2026-12-22: covered by `UpdateService/EndToEndUnix` and `CommandUpdatesScriptInstall` on the exact layout install.sh writes; a run with real release binaries waits for a signed release.)
- [x] A tampered feed is refused. (cc 2026-12-22)

---

## Phase Q: Code quality pass (after items 1 to 9)

- [x] Add `check-source` gates, each with a baseline, so new violations fail the build: `var`, tuples, partial classes, more than one type per file.
  - Done as the `CSharpStyle` Touchstone suite with `scripts/csharp-style-baseline.json`, not inside `check-source.cs`, because that file must stay byte-identical to the MuxCloud copy. The suite fails on a count above the baseline and on a baseline above the tree, so a fix must lower it; `MUX_STYLE_RATCHET=1` lowers it (or creates it when missing). It ignores comments and strings and has detector cases for each rule, including lambdas, casts and comparisons that must not count.
  - Starting baseline: `var` 100 lines in 26 files, tuples 114 lines in 16 files, partial types 0, extra types 125 declarations in 44 files. No file 3.1.0 touched is on it.
- [x] Fix every file this release touched, plus the 10 largest files on `source-size-baseline.json`. Split each one by responsibility: no partial classes, one class per file. Shrink the baseline as files leave it. (cc 2026-12-26: done in 3.1.1.)
  - [x] Every file 3.1.0 touched now has one type per file, no `var` and no tuples: `CliCommandAbstractions` (five types), `CommandRuntimeResolver` (three types and a tuple return, now `ProfilePrompts`), `Program.OutputSpacingWriter`, `PricingWindow.PricingRow`, `GitCheckpointService.GitResult`, `UsageQueryService` (`var` and a tuple list, now `UsageSeriesGroup`), and three nested test helpers.
  - [x] Splits: `PrintCommand` 1501 to 1028 lines (`PrintSessionResolver`, `PrintErrorReporter`); `AgentLoop` 1823 to 1626 (`AgentLoopContextHelpers`); `Program.cs` left the size baseline (826 to under 800). Size baselines lowered to the tree.
  - [x] The 10 largest files are not split yet; see follow-ups. (cc 2026-12-26: split in 3.1.1; line counts are under the follow-ups.)
- [x] Record what is left as follow-ups in `MUX_IMPROVEMENTS_3.md`, with file names and line counts (below).
- [x] In the files covered above, remove every `var`, tuple (`ValueTuple`, `Tuple<>`, `(a, b)` returns or deconstruction), partial class, and second type in a file.
- [x] Find async methods without a `CancellationToken`, awaits without `.ConfigureAwait(false)` in library code, `catch (Exception)` without a filter, and `Console.WriteLine` in libraries. Fix them.
  - Library files 3.1.0 touched: every await has `.ConfigureAwait(false)`, and there is no `Console.Write`. The async methods without a token are Watson route handlers and `DisposeAsync`, whose signatures are fixed, plus `JobManager.FinishWorktreeAsync` (follow-up).
  - The unfiltered catches in files 3.1.0 added are documented firewalls (a background refresh, event subscribers, the update poll, the daily-spend fallback); `RoutingRuntime.Resolve` now catches only `InvalidOperationException`. The 55 older unfiltered catches in touched files are a follow-up.
- [x] Architecture:
  - Look for dependency cycles between Core folders.
  - Look for duplicated logic between surfaces that belongs in `Mux.Core` (the parity rule).
  - Look for settings that are hard-coded constants and should be configurable.
  - Write down any larger refactor as a follow-up rather than doing it here.
  - The 3.1.0 features put their logic in `Mux.Core` (approval rules, verify, retry/rewind, pricing providers, routing and caps, steering, update), and the surfaces only render. Larger refactors are follow-ups below.
- [x] Check public XML docs: every public member covers defaults, ranges, nullability, thread safety and exceptions. The build has zero warnings.
- [ ] Re-run every suite, the SDK and VS Code tests, `smoke-serve.sh` and `test-framework.py`. All pass.

### Phase Q follow-ups (left for a later release)

- **Largest files:** done in 3.1.1. Lines before and after: `UsageDashboardWindow.cs` 1891 to 483, `AgentLoop.cs` 1626 to 533, `UsageChartsModal.cs` 1519 to 373, `LlmClient.cs` 1429 to 600, `UsagePanel.ts` 1329 to 264, `MuxTuiApp.cs` 1406 to 714, `UsageChartsModalSuite.cs` 1123 to 318, `MuxServerRouteSuite.cs` 1064 to 450, `JobManager.cs` 1038 to 677, `PrintCommand.cs` 1028 to 128. Eleven smaller files are still on `source-size-baseline.json` (804 to 908 lines).
- **Found during the splits, not changed:** in-run trimming reports "no older messages were eligible" when the first trim removed messages but the conversation is still over the limit (`InRunCompactor`); `PrintCommand` never removes its `Console.CancelKeyPress` handler, and its `cancellationToken` reaches only session load and save; `LlmClient`'s constructor leaks its `HttpClient` when the provider client cannot be created.
- **Style baseline:** 125 extra type declarations in 44 files (worst: `Mux.Publisher/Manifest/PublisherManifest.cs` 10, `EndpointSelectModal`, `ProbeCommand`, `McpPermissionPrompter`, `WebSearchService` 5 each), 114 tuple lines in 16 files (mostly the usage chart code: `UsageDashboardWindow`, `UsageChartsModal`, `UsageChartShaping`), 100 `var` lines in 26 files (mostly test suites). The `CSharpStyle` suite forces the baseline down as they are fixed.
- **Unfiltered catches:** 55 older `catch (Exception)` blocks in files 3.1.0 touched (`ChatStreamHandler` 8, `SessionMirrorClient` 8, `AgentLoop` 7, `MuxServer` 4, `SkillRuntime` 4, `JobManager` 4, `GitCheckpointService` 4, others). Most are deliberate firewalls; each needs a filter or a comment saying why it is total.
- **`JobManager.FinishWorktreeAsync`** takes no `CancellationToken`.
- **`ContextRoutes`** returns `await Task.FromResult(...)` twice; the await does nothing.

---

## Phase W: Website messaging pass (`~/Websites/usemux.ai`)

- [x] The hero and Get Started sections lead with the one-line install (item 1). (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Add feature cards or copy for approval rules, the verify command, live pricing (Weathertop), `/retry`, steering, routing and the spend cap, MCP import, and signed updates. Each one says plainly what the user gains. (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Update the release links (they still point at `v2.0.0`), version mentions and screenshots to 3.1.0. (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Copy follows `WRITING_DOCUMENTS.md`: no em-dashes, plain voice. (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Check it in a browser at desktop and mobile widths. (cc 2026-12-23: usemux.ai branch feature/v3.1.0, commit 1c27b54; not deployed.)
- [x] Deploy only with the owner's go-ahead. (cc 2026-12-26: the 3.1 site is merged to `main` and live.)

---

## Definition of done

- [ ] Every item's **Done when** list is ticked.
- [x] `CHANGELOG.md` 3.1.0 is complete. (cc 2026-12-26: released.)
- [ ] Docs, Postman and the SDKs are updated.
- [ ] CI is green on `feature/v3.1.0` in both repos.
- [x] Merge `feature/v3.1.0` to `main` in both repos and create the 3.1.0 GitHub releases. The owner asked for both on 2026-12-22. (cc 2026-12-26: both 3.1.0 releases were published on 2026-12-23.)
- [ ] Before tagging, confirm which channels `release.yml` publishes to beyond GitHub Releases (NuGet, package managers, stores). Anything past GitHub Releases, plus the usemux.ai deploy, still needs the owner's explicit go-ahead.
- [ ] Give the owner a checklist of what to test and validate by hand.
