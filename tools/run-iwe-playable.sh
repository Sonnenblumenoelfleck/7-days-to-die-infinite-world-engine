#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|offline|validate}"
prefix="${2:-iwe-m5b}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_PLAYABLE_CORRIDOR=1 IWE_WORLD_EXPANSION=1
if [[ "$role" == prepare ]]; then unset IWE_PLAYABLE_PROBE;exec bash tools/run-iwe-expansion.sh prepare "$prefix" "${3:-414141}";fi
for kind in server client; do
 root="$PWD/artifacts/integration/$prefix-$kind"
 [[ -f "$root/.iwe-playable" ]] || { echo "Missing playable marker: $root" >&2; exit 1; }
done
cmp "$PWD/artifacts/integration/$prefix-server/.iwe-playable" "$PWD/artifacts/integration/$prefix-client/.iwe-playable"
case "$role" in
 offline) export IWE_PLAYABLE_PROBE=1;bash tools/run-iwe-expansion.sh offline "$prefix";exec python3 tools/validate-playable.py "$PWD/artifacts/integration/$prefix-server";;
 validate) exec python3 tools/validate-playable.py "$PWD/artifacts/integration/$prefix-server";;
 server|client|dashboard) unset IWE_PLAYABLE_PROBE;exec bash tools/run-iwe-expansion.sh "$role" "$prefix";;
 *) exit 1;;
esac
