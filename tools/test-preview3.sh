#!/usr/bin/env bash
# Explicit destructive API fixtures, only in a freshly prepared disposable pair.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?Fresh prepared Preview-3 prefix required}" <<'PY'
import json,os,pathlib,re,subprocess,sys
repo=pathlib.Path.cwd();prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid prefix')
base=repo/'artifacts/releases/client';latest=json.loads((base/'latest.json').read_text());archive=(base/latest['zip']).resolve()
if base.resolve() not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file() or '\nfeatures=roads-vanilla-pois-native-deco-preview-v3\n' not in (root/'.iwe-advanced-profile').read_text():sys.exit('Fresh matching PP3 roots required')
if (server/'logs/pp3-first.log').exists() or (server/'userdata/IWE/pp3-poi-destroyed.txt').exists():sys.exit('Existing native evidence/world is preserved; use a fresh prepared prefix')
env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1',IWE_FEATURE_PROBE='1',IWE_DAMAGE_PROBE='1',IWE_PP3_POI_PERSISTENCE='1',IWE_M6_PROBE='1',IWE_M8_PROBE='1',IWE_TEST_RUN_SECONDS='90')
def run(args,extra=None):subprocess.run(args,cwd=repo,env=env if extra is None else {**env,**extra},check=True)
run(['bash','tools/install-vanilla-poi-probe.sh',str(server)])
run(['bash','tools/run-server-test.sh',str(server),'pp3-first','offline'])
run(['bash','tools/install-feature-child-audit.sh',str(server)])
run(['bash','tools/run-server-test.sh',str(server),'pp3-restart','offline'],{'IWE_FEATURE_CHILD_AUDIT':'1'})
run(['bash','tools/run-client-probe.sh',str(client),'pp3-ui'],{'IWE_COHERENT_PROBE':'1','IWE_M7_LOD_PROBE':'1','IWE_LOD_UI_PROBE':'1','IWE_HUD_PROBE':'1'})
run(['python3','tools/validate-preview3.py',str(server),str(client)])
run(['bash','tools/show-preview3-plans.sh',prefix])
PY
