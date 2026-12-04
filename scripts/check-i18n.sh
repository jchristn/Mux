#!/usr/bin/env bash
# Internationalization gate for the C# surfaces (ENDPOINT_SYNC_PLAN.md task P4.2, docs/I18N.md "Checks"): catalog
# completeness and plurals, missing and orphan keys, and the hard-coded literal baseline. Options are documented at
# the top of check-i18n.cs; extra arguments (--ratchet, --list FILE) pass through. Needs the .NET 10 SDK.
set -euo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec dotnet run --file "$DIR/check-i18n.cs" -- --root "$DIR/.." "$@"
