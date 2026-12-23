#!/bin/sh
# Check that a website checkout serves byte-identical copies of the one-line installers.
#
#   scripts/check-install-scripts.sh ~/Websites/usemux.ai
#   scripts/check-install-scripts.sh ~/Websites/usemux.ai --fix   # copy the repository's scripts over the site's
#
# scripts/install/install.sh and install.ps1 in this repository are the source of truth. usemux.ai serves
# them at /install.sh and /install.ps1, and every release attaches the same files. The site copies are never
# edited by hand: run this before deploying the site, and with --fix after changing a script here.
# Exit codes: 0 identical (or fixed), 1 a copy differs or is missing, 2 bad usage.

set -eu

usage() {
    echo "usage: $0 <website directory> [--fix]" >&2
    exit 2
}

[ $# -ge 1 ] || usage
SITE="$1"
FIX=0
if [ $# -ge 2 ]; then
    [ "$2" = "--fix" ] || usage
    FIX=1
fi
[ -d "$SITE" ] || { echo "check-install-scripts: $SITE is not a directory" >&2; exit 2; }

REPO="$(cd "$(dirname "$0")/.." && pwd)"
status=0
for name in install.sh install.ps1; do
    source_file="$REPO/scripts/install/$name"
    site_file="$SITE/$name"
    if [ -f "$site_file" ] && cmp -s "$source_file" "$site_file"; then
        echo "check-install-scripts: $name matches"
        continue
    fi

    if [ "$FIX" = "1" ]; then
        cp "$source_file" "$site_file"
        echo "check-install-scripts: $name copied to $site_file"
    elif [ -f "$site_file" ]; then
        echo "check-install-scripts: $site_file differs from scripts/install/$name (run with --fix to copy it)" >&2
        status=1
    else
        echo "check-install-scripts: $site_file is missing (run with --fix to copy it)" >&2
        status=1
    fi
done

exit $status
