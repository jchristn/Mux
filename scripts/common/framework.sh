#!/bin/sh
# Source this helper, then shift by FRAMEWORK_ARGS to preserve application arguments.
# Mux targets net10.0 only. A leading net10.0 (or --framework net10.0) is accepted and consumed; MUX_TFM is honored
# when it names net10.0.
# shellcheck disable=SC2034 # FRAMEWORK_ARGS and TFM are read by the scripts that source this file
resolve_framework() {
    FRAMEWORK_ARGS=0
    TFM="${MUX_TFM:-}"
    case "${1:-}" in
        --framework|-f)
            [ -n "${2:-}" ] || { echo "Missing framework value after $1." >&2; return 1; }
            TFM="$2"; FRAMEWORK_ARGS=2 ;;
        net*) TFM="$1"; FRAMEWORK_ARGS=1 ;;
        -h|--help)
            echo "Usage: $(basename "$0") [net10.0] [script arguments]"
            echo "       $(basename "$0") --framework net10.0 [script arguments]"
            echo "Mux targets net10.0 only."
            exit 0 ;;
    esac
    case "$TFM" in
        ''|net10|net10.0) TFM=net10.0 ;;
        *) echo "Unsupported framework '$TFM'. Mux targets net10.0 only." >&2; return 1 ;;
    esac
}
