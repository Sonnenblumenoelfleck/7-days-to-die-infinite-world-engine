#!/usr/bin/env bash
# Reproducible orchestration; requires a reviewed installed b10 dedicated profile.
set -euo pipefail
cd "$(dirname "$0")/.."
export SERVER_DIR="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
server_root="${IWE_B10_SERVER_TEST:-$PWD/artifacts/integration/b10-coherent-server}"
client_root="${IWE_B10_CLIENT_TEST:-$PWD/artifacts/integration/b10-coherent-client}"
case "${1:-help}" in
 prepare)
  python3 tools/inspect_integration.py server "$SERVER_DIR"
  python3 - "$SERVER_DIR" <<'PY'
import sys
sys.path.insert(0,'tools');from inspect_integration import inspect
if inspect('server',sys.argv[1])['profile']['build']!=10:sys.exit('b10 dedicated installation required; refusing b9.')
PY
  IWE_BUILD_ROLE=both bash tools/build-mods.sh
  IWE_BUILD_ROLE=both bash tools/build-terrain-experiment.sh
  bash tools/prepare-coherent-test.sh server "$server_root"
  # Native processFiles rebuilds caches after our POI-free world assets are created.
  # Finish this before copying the exact server world onto the client.
  env -u IWE_COHERENT_PROBE -u IWE_TERRAIN_PROBE IWE_NATIVE_TERRAIN=coherent-v2 IWE_TEST_ROOT="$server_root" \
    bash tools/run-server-test.sh "$server_root" b10-world-preparation offline
  bash tools/prepare-coherent-test.sh client "$client_root" "$server_root"
  python3 tools/check-b10-pair.py "$server_root" "$client_root"
  ;;
 check) exec python3 tools/check-b10-pair.py "$server_root" "$client_root" ;;
 server) python3 tools/check-b10-pair.py "$server_root" "$client_root"; exec bash tools/run-coherent-test.sh server "$server_root" live ;;
 client) python3 tools/check-b10-pair.py "$server_root" "$client_root"; exec bash tools/run-coherent-test.sh client "$client_root" live vulkan ;;
 dashboard) exec bash tools/start-dashboard.sh --bridge-directory "$server_root/userdata/IWE/Admin" ;;
 validate)
  exec python3 tools/validate-b10-live.py "${2:?Server log required}" "${3:?Graphical client log required}"
  ;;
 *) echo 'Usage: b10-live-test.sh prepare|check|server|client|dashboard|validate. Requires independently reviewed b10 server assemblies; no installation or migration of old saves.' ;;
esac
