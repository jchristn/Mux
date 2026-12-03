#!/usr/bin/env bash
# Source guardrails: file size budget, em-dashes, and localhost (ENDPOINT_SYNC_PLAN.md task P0.5). The rules and
# options are documented at the top of check-source.cs; extra arguments (--ratchet, --quiet) pass through.
# Needs the .NET 10 SDK. Exit code 0 means no violations.
set -euo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec dotnet run --file "$DIR/check-source.cs" -- --root "$DIR/.." "$@"
