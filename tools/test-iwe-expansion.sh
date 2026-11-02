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
python3 tools/test-expansion-evidence.py
bash tools/run-iwe-expansion.sh prepare "$prefix"
bash tools/run-iwe-expansion.sh offline "$prefix"
IWE_WORLD_EXPANSION=1 IWE_NATIVE_TERRAIN=coherent-v2 IWE_COHERENT_PROBE=1 IWE_EXPANSION_PROBE=1 python3 tools/test-dashboard-native.py "$PWD/artifacts/integration/$prefix-server" expansion-dashboard
python3 - "$prefix" <<'PY'
import json,pathlib,sys
p=pathlib.Path('artifacts/integration')/(sys.argv[1]+'-server')/'logs/expansion-dashboard-bridge.json'
r=json.loads(p.read_text());s=r['native_snapshot']['data']
assert r['passed'] and r['automaticDiscoveryVerified']
assert s['observedOutsideBootstrapChunks']>=2 and not s['playableExpansionVerified']
print('Real signed snapshot: outside native chunks observed; graphical gameplay remains untested.')
PY
