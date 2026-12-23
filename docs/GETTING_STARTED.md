# Getting Started with mux

## Prerequisites

- .NET 10 SDK
- A model runner installed and running separately
- Ollama is the easiest local first-run option

## Install

The quickest way, with no .NET SDK needed (it installs a released build of the `mux` command for your user):

```bash
curl -fsSL https://usemux.ai/install.sh | sh        # macOS and Linux
```

```powershell
irm https://usemux.ai/install.ps1 | iex             # Windows (PowerShell)
```

See [INSTALL.md](../INSTALL.md) for what the script does, its options, and the full installers (desktop app and tray
agent included).

From source:

```bash
cd c:\code\mux

# Windows
scripts\windows\install-tool.bat

# Linux (use scripts/macos/ on macOS)
./scripts/linux/install-tool.sh

# WSL 2 (use scripts/wsl/ on WSL 1)
./scripts/wsl2/install-tool.sh
```

If mux is already installed, use `reinstall-tool` instead; `remove-tool` uninstalls it.

The install scripts build for `net10.0`, the only target framework. An optional leading `net10.0` argument is accepted.

Verify:

```bash
mux --version
```

## Pull a Model

Example with Ollama:

```bash
ollama pull qwen2.5-coder:7b
ollama serve
```

## First Run

```bash
mux
```

By default, first run creates `~/.mux/endpoints.json` with a local Ollama endpoint.

If you want an isolated config directory instead:

```bash
# Bash
export MUX_CONFIG_DIR=/tmp/mux-first-run

# PowerShell
$env:MUX_CONFIG_DIR = "C:\\temp\\mux-first-run"
```

Then run `mux` or `mux probe`.

## Verify It Works

Interactive test:

```text
mux> create a file called hello.py that prints "hello world", then read it back to verify. if the file already exists, overwrite it.
```

You should see tool calls such as `write_file` and `read_file`.

Web retrieval test:

```text
mux> retrieve https://example.com and summarize the returned text
```

You should see a `web_retrieve` tool call. The first retrieval may download the Playwright browser used for headless page rendering.

If your enterprise network intercepts TLS and mux reports `SELF_SIGNED_CERT_IN_CHAIN`, retry with `mux --ignore-cert-errors` or `mux --insecure`. This disables certificate validation for mux-owned network requests and prints a warning while active.

## Useful First Commands

Interactive:

```text
/endpoint
/model
/search
/tools
/label wip
/tag env: prod
/clear
/exit
```

`/label` and `/tag` annotate the current session so you can filter the usage analytics by label or tag
later (see [USAGE.md](USAGE.md#labels-and-tags)).

Single-shot:

```bash
mux print --yolo "read README.md and summarize it"
```

Structured automation:

```bash
mux print --output-format jsonl --yolo "read README.md"
```

### Choosing an output mode

`mux print` has four output shapes. Pick by whether you want **text or structured JSON**, and **streamed or
all-at-once**. Token statistics are optional on each:

```bash
# Streamed text (default): the answer streams to stdout, nothing else.
mux print --yolo "read README.md and summarize it"

# Buffered text: same answer, emitted once at the end instead of streaming.
mux print --output-format text --buffer --yolo "read README.md and summarize it"

# Streamed JSONL: one JSON event per line; the final run_completed event carries token usage.
mux print --output-format jsonl --yolo "read README.md and summarize it"

# Buffered JSON: a single JSON object at the end with result + usage.
mux print --output-format json --yolo "read README.md and summarize it" | jq
```

Rules worth knowing up front:

- **Text answers stay clean on `stdout`** — they never include statistics inline. Add `--stats` to print a
  one-line token summary to **stderr** (`stdout` remains exactly the answer, safe to pipe).
- **`json` and `jsonl` include token usage by default**; add `--no-stats` to omit it.
- `--buffer` (alias `--no-stream`) only affects `text`; `json` is always one object, `jsonl` always streams.

See the [Output Modes](README.md#output-modes) section of the README for the full matrix and the `usage`
JSON shape.

Health check:

```bash
mux probe
mux probe --output-format json
```

## Approval Policy

- interactive mode usually asks before tool calls
- `mux print` defaults to denied tool calls unless overridden
- `--yolo` or `--approval-policy auto` enables automatic execution
- `mux print` and `mux probe` reject `--approval-policy ask`, except `mux print` with `--permission-prompt-tool`, where an MCP tool approves or denies each call
- As of v0.4.0, the TUIKit interactive UI connects to configured MCP servers and exposes their tools to the model; manage servers with `/mcp` or in `mcp-servers.json`
- Skills (v0.4.0): open `/skills` to create, import, and manage versioned Markdown-plus-code capabilities in `~/.mux/skills`; a curated default set (git, .NET, hygiene, and utility skills) is seeded on first run. Create your first with `/skills` → **+ New skill…** or `mux skill new <id>`, then edit its `SKILL.md`. See `SKILLS_AUTHORING.md`
- Background tasks (v0.5.0): give mux a multi-step request (for example "add a field to the model, update the API, and write a test") and watch it lay out a task checklist that ticks over as it works; the sidebar shows `TASKS n/m` and `/tasks` opens a viewer where you can hand-annotate status. See the Background Tasks section of `USAGE.md`

## Configure More Endpoints

Edit `endpoints.json` in the active config directory to add more backends.

Example:

```json
{
  "endpoints": [
    {
      "name": "ollama-local",
      "adapterType": "ollama",
      "baseUrl": "http://localhost:11434",
      "model": "qwen2.5-coder:7b",
      "isDefault": true
    },
    {
      "name": "openai",
      "adapterType": "openai",
      "model": "gpt-6.1-sol",
      "maxAgentIterations": null,
      "apiKey": "${OPENAI_API_KEY}"
    }
  ]
}
```

Use one:

```bash
mux --endpoint openai
```

## Configure Web Search

`web_retrieve` works without provider configuration and fetches known URLs through a headless browser. Public web discovery uses `web_search`, which requires an external provider.

Interactive setup:

```text
/search add
```

The wizard supports Tavily and You.com. Store API keys directly or as environment-variable references such as `${TAVILY_API_KEY}` or `${YOU_API_KEY}`. After setup, prompts can combine discovery and retrieval:

```text
mux> search the web for mux GitHub releases, then retrieve the most relevant result
```

## Next Steps

- [README.md](README.md)
- [USAGE.md](USAGE.md)
- [CONFIG.md](CONFIG.md)
- [TESTING.md](TESTING.md)
