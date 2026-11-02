#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
prefix="${1:?Fresh isolated prefix required}"
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/build.sh
for test in test-integration-unit test-milestone3 test-generation test-coherent test-version-compatibility test-dashboard test-world-bootstrap; do bash "tools/$test.sh"; done
python3 tools/test-world-bootstrap.py
bash tools/prepare-iwe-world.sh "$prefix" 4096 414141
export IWE_WORLD_SERVER="$PWD/artifacts/integration/$prefix-server" IWE_WORLD_CLIENT="$PWD/artifacts/integration/$prefix-client"
bash tools/run-iwe-world.sh server offline iwe-native-first created
bash tools/run-iwe-world.sh server offline iwe-native-restart restored
bash tools/run-iwe-world.sh client offline
IWE_NATIVE_TERRAIN=coherent-v2 IWE_COHERENT_PROBE=1 python3 tools/test-dashboard-native.py "$IWE_WORLD_SERVER" iwe-dashboard
python3 tools/validate-iwe-evidence.py "$IWE_WORLD_SERVER" "$IWE_WORLD_CLIENT"
