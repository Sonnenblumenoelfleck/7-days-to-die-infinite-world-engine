#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?prepare|server|client|dashboard|offline|validate}"
prefix="${2:-iwe-m6}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export IWE_INFINITE_WORLD=1
unset IWE_WORLD_EXPANSION IWE_PLAYABLE_CORRIDOR IWE_EXPANSION_PROBE IWE_PLAYABLE_PROBE IWE_COHERENT_PROBE
export IWE_WORLD_SERVER="$PWD/artifacts/integration/$prefix-server" IWE_WORLD_CLIENT="$PWD/artifacts/integration/$prefix-client"
case "$role" in
 prepare) unset IWE_M6_PROBE;exec bash tools/prepare-iwe-world.sh "$prefix" 4096 "${3:-414141}";;
 server|client|dashboard)
  [[ -f "$IWE_WORLD_SERVER/.iwe-infinite" && -f "$IWE_WORLD_CLIENT/.iwe-infinite" ]] || exit 1
  cmp "$IWE_WORLD_SERVER/.iwe-infinite" "$IWE_WORLD_CLIENT/.iwe-infinite"
  unset IWE_M6_PROBE
  exec bash tools/run-iwe-world.sh "$role" live "${3:-vulkan}";;
 offline)
  export IWE_NATIVE_TERRAIN=coherent-v2 IWE_M6_PROBE=1
  IWE_TEST_RUN_SECONDS=45 bash tools/run-server-test.sh "$IWE_WORLD_SERVER" m6-first offline
  IWE_TEST_RUN_SECONDS=45 bash tools/run-server-test.sh "$IWE_WORLD_SERVER" m6-restart offline
  IWE_COHERENT_PROBE=1 bash tools/run-client-probe.sh "$IWE_WORLD_CLIENT"
  exec python3 tools/validate-m6.py "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT";;
 validate) exec python3 tools/validate-m6.py "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT";;
 *) exit 1;;
esac
