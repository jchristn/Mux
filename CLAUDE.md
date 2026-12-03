# Mux: agent instructions

Mux is an open-source AI coding agent with a terminal UI, a CLI, a desktop app, a local REST and WebSocket server with
a web dashboard, a VS Code extension, and a tray agent. Mux Cloud (`~/Code/MuxCloud`) relays a user's machines to a
browser or phone through a tunnel this repository implements.

Mux 3.0.0, the current work, is planned in `~/Code/MuxCloud/ENDPOINT_SYNC_PLAN.md`. Read its section 0 before doing
anything; the analysis behind it (compliance audits with row ids, endpoint code analysis) is in
`~/Code/MuxCloud/docs/v3/`. The requirements in `~/Code/Agents/requirements` are authoritative. The REST reference is
`docs/REST_API.md`; the WebSocket reference is `WEBSOCKETS_API.md`.

## Rules that are easy to miss

- **Git.** All work goes on `feature/v3.0.0` in both repositories (Mux and MuxCloud) until the owner approves the
  merge. Commit and push at each green milestone (a task's "Done when" met with every suite passing). Never commit to,
  merge to, or push `main`, and never force-push.
- **Versions.** The one product version is `<Version>` in `src/Directory.Build.props`; every other place that carries
  it is checked by `VersionConsistencySuite`. Never change a version number unless the owner explicitly asks
  (`~/Code/Agents/requirements/VERSIONING.md`).
- **Publishing and production.** Publish nothing (NuGet, Docker Hub, VS Code Marketplace, app stores, GitHub releases,
  package managers) and touch nothing in production (`app.usemux.ai`) without the owner's explicit go-ahead.
- **API versions.** REST is `/v3.0/api`, WebSockets `/v3.0/ws`, and the Mux Cloud tunnel protocol is version 3. They
  track the product major version.
- **Cross-repository build.** `Mux.Core` references `MuxCloud.Protocol` from a MuxCloud checkout at `MuxCloudRoot`
  (default `../MuxCloud`, set by CI) while 3.0.0 is unpublished, and falls back to the NuGet package otherwise. Keep
  both repositories on `feature/v3.0.0` side by side.
- **Parity rule.** A Mux Cloud user interacts with a remote machine exactly as if at the machine. Remote-specific
  behavior lives in Mux, applies to every caller equally, or is the `cloud.allowRemoteToolApproval` switch.
- **No em-dashes anywhere**: code, comments, docs, Postman, commit messages, UI strings.
- **Loopback** is `127.0.0.1`, never `localhost`, in binds, clients, tests, SDKs, defaults, and health probes.
- **Size budget.** No file you touch may cross 800 lines, and a file on the size baseline may not grow.
- **Tests come with the change.** A behavior change without a test is not done.

## Code style (strict)

Follows `~/Code/Agents/requirements/CODE_STYLE.md` and `BACKEND_ARCHITECTURE.md`:

- Namespace first; `using` directives inside the namespace, System usings first, alphabetical.
- XML documentation on every public member, none on private members. Document defaults, ranges, nullability, thread
  safety, and thrown exceptions. Zero build warnings.
- Private fields `_PascalCase`. No `var`. No tuples. One class or enum per file. No partial classes.
- Public properties needing validation use backing fields with null checks and `Math.Clamp`.
- Every async method takes a `CancellationToken`, and every await in library code uses `.ConfigureAwait(false)`.
- Specific exception types with contextual messages; no `Console.WriteLine` in library code.
- Hand-written SQL; no ORM.

## Build and test

```
dotnet build src/Mux.sln
dotnet run --project src/Test.Automated/Test.Automated.csproj --framework net8.0
dotnet run --project src/Test.Automated/Test.Automated.csproj --framework net10.0
dotnet test src/Test.Xunit3/Test.Xunit3.csproj
dotnet test src/Test.Nunit/Test.Nunit.csproj
(cd src/Mux.VSCode && npm ci && npm test)
(cd sdk/python && python3 -m unittest discover -s tests)
(cd sdk/typescript && npm ci && npm run build && npm test)
scripts/smoke-serve.sh dotnet src/Mux.Cli/bin/Debug/net10.0/Mux.Cli.dll
python3 scripts/tests/test-framework.py
scripts/check-source.sh
```

All suites live in `src/Test.Shared` and are registered in `MuxSuites.All`. Suite and case identifiers use letters,
digits, `_`, and `-` only.
