# Security Policy

## Supported versions

Security fixes land on the latest release line only.

| Version | Supported |
| ------- | --------- |
| Latest release (see [CHANGELOG.md](CHANGELOG.md)) | ✅ |
| Older releases | ❌ |

## Reporting a vulnerability

**Please do not open a public issue for a security vulnerability.**

Report vulnerabilities privately through
[GitHub Security Advisories](https://github.com/jchristn/Mux/security/advisories/new)
("Report a vulnerability" on the repository's Security tab).

Include:

- A description of the vulnerability and its impact.
- The mux version and surface affected (CLI, `mux serve`, desktop app, VS Code extension, SDKs).
- Steps to reproduce or a proof of concept.
- Any suggested mitigation, if you have one.

You can expect an acknowledgement within a few days. If the report is accepted, a fix is developed
privately, released as soon as practical, and credited to you in the release notes unless you prefer
to remain anonymous.

## Release signatures

Every release's `SHA256SUMS` is signed with [minisign](https://jedisct1.github.io/minisign/) into
`SHA256SUMS.minisig`. `mux update` (for installs made by the one-line installer) refuses a release unless that
signature verifies against the key below, which is built into mux (`UpdateTrust`), and the archive's SHA-256
matches its signed entry. To check a download yourself:

```bash
minisign -Vm SHA256SUMS -P RWQvSl03wtuNbxtGrEDcrmQURRbmzoxEP1INvNmAD49iZYR7YuU+AS+M
sha256sum --check --ignore-missing SHA256SUMS
```

The release public key (key id `6F8DDBC2375D4A2F`):

```text
untrusted comment: minisign public key 6F8DDBC2375D4A2F
RWQvSl03wtuNbxtGrEDcrmQURRbmzoxEP1INvNmAD49iZYR7YuU+AS+M
```

A release signed with any other key is a security issue: report it as described above.

The key pair is an Ed25519 minisign key with no password, made on 2026-12-22 by a short script that writes
minisign's own key format (the same files `minisign -G -W` writes). The secret key never enters the repository: it
lives offline with the maintainer and, for signing, in the `MINISIGN_SECRET_KEY` Actions secret that the release
workflow uses after building `SHA256SUMS`. To rotate it, make a new pair with `minisign -G -W`, replace the key in
`src/Mux.Core/Setup/UpdateTrust.cs` and here, update the secret, and release; copies older than that release keep
trusting the old key, so sign one release with each key or tell users to reinstall with the one-line installer.

## Security model worth knowing before reporting

mux is a local-first agent that executes tools on the machine it runs on, by design:

- `mux serve` binds to **loopback only** and requires an access token; the web dashboard is
  read-only by default, and mutating tools require per-call browser approval even with
  `--allow-tools`.
- Tool execution in the CLI goes through the approval prompt unless the user opts into
  auto-approval for a session.
- SDKs (`sdk/python`, `sdk/typescript`) spawn the local `mux` binary; they inherit the CLI's
  approval behavior.

Issues are most interesting when they cross these boundaries: for example, a remote party able to
reach the API without the token, approvals being bypassed, a skill or MCP server escaping its
sandbox expectations, or credentials/tokens leaking into logs, telemetry, or published artifacts.

Ordinary "the agent ran a command the user approved" behavior is a feature, not a vulnerability.

## Handling of credentials

API keys are stored in the per-user configuration directory and are never written to telemetry,
logs, or test fixtures. If you find a code path that violates this, it is a security issue — please
report it as described above.
