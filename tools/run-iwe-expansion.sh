#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|offline|validate}"
prefix="${2:-iwe-m5}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_WORLD_SERVER="$PWD/artifacts/integration/$prefix-server" IWE_WORLD_CLIENT="$PWD/artifacts/integration/$prefix-client"
export IWE_WORLD_EXPANSION=1
case "$role" in
 prepare) unset IWE_EXPANSION_PROBE; exec bash tools/prepare-iwe-world.sh "$prefix" 4096 "${3:-414141}";;
 server|client|dashboard)
  for root in "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT"; do [[ -f "$root/.iwe-expansion" ]] || { echo "Missing expansion marker: $root" >&2; exit 1; };done
  cmp "$IWE_WORLD_SERVER/.iwe-expansion" "$IWE_WORLD_CLIENT/.iwe-expansion"
  unset IWE_EXPANSION_PROBE
  exec bash tools/run-iwe-world.sh "$role" live vulkan;;
 offline)
  export IWE_EXPANSION_PROBE=1
  bash tools/run-iwe-world.sh server offline expansion-first created
  bash tools/run-iwe-world.sh server offline expansion-restart restored
  bash tools/run-iwe-world.sh client offline
  exec python3 tools/validate-expansion.py "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT";;
 validate) exec python3 tools/validate-expansion.py "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT";;
 *) exit 1;;
esac
