#!/usr/bin/env bash
# Reproduce in NEW disposable roots; never merge or overwrite earlier evidence.
set -euo pipefail
cd "$(dirname "$0")/.."
prefix="${1:?Usage: test-b10-offline.sh UNIQUE_DIRECTORY_PREFIX}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
export SERVER_DIR="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
export IWE_B10_SERVER_TEST="$PWD/artifacts/integration/$prefix-server"
export IWE_B10_CLIENT_TEST="$PWD/artifacts/integration/$prefix-client"
[[ ! -e "$IWE_B10_SERVER_TEST" && ! -e "$IWE_B10_CLIENT_TEST" ]] || { echo 'Choose an unused prefix.' >&2; exit 1; }
bash tools/b10-live-test.sh prepare
bash tools/build.sh
for test in test-integration-unit test-milestone3 test-generation test-coherent test-version-compatibility test-dashboard; do bash "tools/$test.sh"; done
bash tools/run-coherent-test.sh server "$IWE_B10_SERVER_TEST" offline b10-first created
bash tools/run-coherent-test.sh server "$IWE_B10_SERVER_TEST" offline b10-restart restored
bash tools/run-coherent-test.sh client "$IWE_B10_CLIENT_TEST" offline
IWE_NATIVE_TERRAIN=coherent-v2 IWE_COHERENT_PROBE=1 python3 tools/test-dashboard-native.py "$IWE_B10_SERVER_TEST" b10-dashboard
python3 tools/validate-b10-offline.py "$IWE_B10_SERVER_TEST" "$IWE_B10_CLIENT_TEST"
echo 'Offline checks passed. Vulkan rendering and real multiplayer handshake remain separate live tests.'
