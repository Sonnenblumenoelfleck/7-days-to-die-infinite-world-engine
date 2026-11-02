#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?server|client}"
root="$(realpath "${2:?Marked coherent test root}")"
mode="${3:?offline|live|prepare-live}"
[[ "$role" == server || "$role" == client ]] || exit 1
for required in .iwe-test-environment .iwe-coherent-profile coherent-test.json runtime/Mods/InfiniteWorldEngine/IWE.Package.json runtime/Mods/ZZ_InfiniteWorldTerrain/IWE.Package.json; do
 [[ -f "$root/$required" ]] || { echo "Incomplete coherent test environment: missing $root/$required. Prepare a fresh environment with prepare-coherent-test.sh; no game was started." >&2; exit 1; }
done
python3 tools/check-coherent-installation.py "$root" "$role"
export IWE_NATIVE_TERRAIN=coherent-v2 IWE_TEST_ROOT="$root"
if [[ "$mode" == offline ]]; then
 export IWE_COHERENT_PROBE=1
 if [[ "$role" == server ]]; then
  bash tools/run-server-test.sh "$root" "${4:?Unique log label}" offline
  exec python3 tools/validate-coherent-test.py "$root" "$4" --marker "${5:-any}"
 else bash tools/run-client-probe.sh "$root"; exec python3 tools/validate-coherent-test.py "$root" --client; fi
elif [[ "$mode" == live || "$mode" == prepare-live ]]; then
 unset IWE_COHERENT_PROBE
 source_dir="$(head -n1 "$root/.iwe-test-environment")"
 cp "$source_dir/platform.cfg" "$root/runtime/platform.cfg"
 if [[ "$mode" == prepare-live ]]; then echo 'Original platform configuration restored; no process started.'; exit 0; fi
 exec bash tools/run-m3-multiplayer.sh "$role" "$root" "${4:-vulkan}"
else exit 1; fi
