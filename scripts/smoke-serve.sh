#!/usr/bin/env bash
# Release smoke probe (ENDPOINT_SYNC_PLAN.md task P5.5, audit row INS-9): start `mux serve` on 127.0.0.1 with a
# throwaway config directory, poll the anonymous health route until it answers, check the body, and stop the server.
#
# Usage:   scripts/smoke-serve.sh [MUX_COMMAND...]
#          MUX_COMMAND defaults to `mux` on PATH. Pass the command that runs mux, for example
#          `scripts/smoke-serve.sh dotnet src/Mux.Cli/bin/Release/net10.0/Mux.Cli.dll` or
#          `scripts/smoke-serve.sh /usr/local/bin/mux`.
# Environment (all optional):
#   MUX_SMOKE_PORT              port to bind (default: a random port from 20000 to 29999)
#   MUX_SMOKE_TIMEOUT_SECONDS   how long to wait for the health route (default 60)
#   MUX_SMOKE_EXPECT_VERSION    a version the health body must contain (default: not checked)
# Exit codes: 0 healthy, 1 the probe failed, 2 invalid usage or a missing prerequisite.
set -euo pipefail

if ! command -v curl >/dev/null 2>&1; then
  echo "smoke-serve: curl is required" >&2
  exit 2
fi

if [ "$#" -eq 0 ]; then
  set -- mux
fi

PORT="${MUX_SMOKE_PORT:-$((20000 + RANDOM % 10000))}"
TIMEOUT="${MUX_SMOKE_TIMEOUT_SECONDS:-60}"
URL="http://127.0.0.1:${PORT}/v3.0/api/health"
TEMP_ROOT="${TMPDIR:-/tmp}"
WORK="$(mktemp -d "${TEMP_ROOT%/}/mux-smoke.XXXXXX")"
LOG="$WORK/serve.log"
SERVER_PID=""

cleanup() {
  if [ -n "$SERVER_PID" ] && kill -0 "$SERVER_PID" 2>/dev/null; then
    kill "$SERVER_PID" 2>/dev/null || true
    for _ in 1 2 3 4 5 6 7 8 9 10; do
      kill -0 "$SERVER_PID" 2>/dev/null || break
      sleep 0.5
    done
    kill -9 "$SERVER_PID" 2>/dev/null || true
  fi
  rm -rf "$WORK"
}
trap cleanup EXIT

export MUX_CONFIG_DIR="$WORK/config"
mkdir -p "$MUX_CONFIG_DIR"

echo "smoke-serve: starting '$*' serve on 127.0.0.1:${PORT} (config ${MUX_CONFIG_DIR})"
"$@" serve --host 127.0.0.1 --port "$PORT" </dev/null >"$LOG" 2>&1 &
SERVER_PID=$!
# Not a shell job: cleanup kills it by pid, and the shell prints no "Terminated" notice.
disown "$SERVER_PID" 2>/dev/null || true

BODY=""
DEADLINE=$((SECONDS + TIMEOUT))
while [ "$SECONDS" -lt "$DEADLINE" ]; do
  if ! kill -0 "$SERVER_PID" 2>/dev/null; then
    echo "smoke-serve: mux serve exited before it became healthy; its output:" >&2
    cat "$LOG" >&2
    exit 1
  fi
  if BODY="$(curl -fsS --max-time 5 "$URL" 2>/dev/null)"; then
    break
  fi
  BODY=""
  sleep 1
done

if [ -z "$BODY" ]; then
  echo "smoke-serve: no healthy answer from $URL within ${TIMEOUT}s; mux serve output:" >&2
  cat "$LOG" >&2
  exit 1
fi

echo "smoke-serve: $URL -> $BODY"
case "$BODY" in
  *'"version"'*|*'"Version"'*) ;;
  *) echo "smoke-serve: the health body has no version field" >&2; exit 1 ;;
esac
case "$BODY" in
  *'"healthy"'*) ;;
  *) echo "smoke-serve: the health body does not report a healthy status" >&2; exit 1 ;;
esac
if [ -n "${MUX_SMOKE_EXPECT_VERSION:-}" ]; then
  case "$BODY" in
    *"\"${MUX_SMOKE_EXPECT_VERSION}"*) ;;
    *) echo "smoke-serve: the health body does not report version ${MUX_SMOKE_EXPECT_VERSION}" >&2; exit 1 ;;
  esac
fi

echo "smoke-serve: healthy"
