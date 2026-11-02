#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
root="$(realpath "${1:?Usage: run-generation-test.sh TEST_ROOT offline|live|prepare-live [LABEL]}")"
mode="${2:?offline|live|prepare-live required}"
[[ -f "$root/generation-test.json" && -f "$root/.iwe-test-environment" ]] || exit 1
if [[ -f "$root/.iwe-terrain-experiment" ]]; then export IWE_NATIVE_TERRAIN=height-v1; else unset IWE_NATIVE_TERRAIN; fi
if [[ "$mode" == live || "$mode" == prepare-live ]]; then
 unset IWE_TERRAIN_PROBE
 # Offline probes replace platform.cfg with Local. Restore the original configuration for Steam/EOS live tests.
 source_dir="$(head -n 1 "$root/.iwe-test-environment")"
 cp "$source_dir/platform.cfg" "$root/runtime/platform.cfg"
 if [[ "$mode" == prepare-live ]]; then echo "Original platform.cfg restored. No process started; use live for the actual test."; exit 0; fi
 exec bash tools/run-m3-multiplayer.sh server "$root"
elif [[ "$mode" == offline ]]; then
 if [[ -f "$root/.iwe-terrain-experiment" ]]; then export IWE_TERRAIN_PROBE=1; fi
 bash tools/run-server-test.sh "$root" "${3:?Unique evidence label required}" offline
 exec python3 tools/validate-generation.py "$root" "$3" --marker "${4:-any}"
else exit 1; fi
