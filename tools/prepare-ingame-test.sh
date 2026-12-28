#!/usr/bin/env bash
# One matching set of server, client, terrain, world creation and dashboard tools
# from the present sources, ready for a new test world. Needs the game (client and
# dedicated server V3.4.0 b10). Creates no world and touches no existing world,
# save or release archive. Test plan: docs/INGAME_TEST_PLAN.md
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then set -a; source config/local.env; set +a; fi
server="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
for file in "$server/7DaysToDieServer_Data/Managed/Assembly-CSharp.dll" "$client/7DaysToDie_Data/Managed/Assembly-CSharp.dll"; do
    [[ -f "$file" ]] || { echo "Missing game file: $file. Set SERVER_DIR and CLIENT_DIR in config/local.env." >&2; exit 1; }
done
IWE_ASSET_PYTHON="$(bash tools/asset-python.sh)"; export IWE_ASSET_PYTHON
# Release landscapes must be proven unchanged before anything is built.
python3 tools/legacy-generator-contract.py verify
# The dashboard accepts production packages only. Both roles are always built together.
export IWE_RELEASE_BUILD=1 IWE_BUILD_ROLE=both
for step in build.sh build-mods.sh build-terrain-experiment.sh build-world-bootstrap.sh build-world-manager.sh build-dashboard.sh; do
    echo "== $step"; bash "tools/$step"
done
for package in server/InfiniteWorldEngine client/InfiniteWorldEngine experiment/ZZ_InfiniteWorldTerrain experiment-client/ZZ_InfiniteWorldTerrain; do
    python3 tools/release_policy.py "artifacts/mods/$package"
done
bash tools/check-world-build.sh
cat <<'TEXT'

Ready. Next steps:
  bash tools/start-dashboard.sh                    create a NEW world, landscape natural-v1, and select it
  bash tools/run-selected-world.sh check
  bash tools/run-selected-world.sh server
  bash tools/run-selected-world.sh client vulkan   or: opengl
TEXT
