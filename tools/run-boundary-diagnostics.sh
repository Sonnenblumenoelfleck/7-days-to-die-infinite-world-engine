#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|validate NEW_PREFIX}"
prefix="${2:?Use a fresh isolated prefix, for example iwe-boundary-fix}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_BOUNDARY_DIAGNOSTICS=1
case "$role" in
 prepare|server|client|dashboard) exec bash tools/run-iwe-infinite.sh "$role" "$prefix";;
 validate) exec python3 tools/validate-boundary-diagnostics.py "artifacts/integration/$prefix-server" "artifacts/integration/$prefix-client";;
 *) echo 'Unknown diagnostic role' >&2; exit 1;;
esac
