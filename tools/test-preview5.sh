#!/usr/bin/env bash
# Destructive API fixtures only in a newly prepared disposable PP5 pair.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?Fresh prepared Preview-5 prefix required}" <<'PY'
import json,os,pathlib,re,subprocess,sys
repo=pathlib.Path.cwd();prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid prefix')
base=repo/'artifacts/releases/client';latest=json.loads((base/'latest.json').read_text());archive=(base/latest['zip']).resolve()
if base.resolve() not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file() or '\nfeatures=cities-native-pois-preview-v5\n' not in (root/'.iwe-advanced-profile').read_text() or '\ncityDensity=100\n' not in (root/'.iwe-advanced-profile').read_text():sys.exit('Fresh PP5 development roots (density 100) required')
if (server/'logs/pp4-first.log').exists() or list((server/'userdata/IWE').glob('pp4-poi-fixture-*')):sys.exit('Existing native evidence is preserved; use a fresh prepared prefix')
env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1',IWE_FEATURE_PROBE='1',IWE_PP4_NATIVE_PROBE='1',IWE_DAMAGE_PROBE='1',IWE_M6_PROBE='1',IWE_M8_PROBE='1',IWE_TEST_RUN_SECONDS='180')
def run(args,extra=None):subprocess.run(args,cwd=repo,env={**env,**(extra or {})},check=True)
run(['bash','tools/run-server-test.sh',str(server),'pp4-first','offline'])
run(['bash','tools/run-server-test.sh',str(server),'pp4-restart','offline'])
run(['bash','tools/run-client-probe.sh',str(client),'pp4-ui'],{'IWE_COHERENT_PROBE':'1','IWE_M7_LOD_PROBE':'1','IWE_LOD_UI_PROBE':'1','IWE_HUD_PROBE':'1','IWE_PP4_CLIENT_PROBE':'1'})
run(['python3','tools/validate-preview5.py',str(server),str(client)])
run(['bash','tools/show-preview5-plans.sh',prefix])
PY
