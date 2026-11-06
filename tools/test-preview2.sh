#!/usr/bin/env bash
# Explicit destructive fixture actions only in a freshly prepared disposable pair.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?Fresh prepared Preview-2 prefix}" <<'PY'
import json,os,pathlib,re,subprocess,sys
repo=pathlib.Path.cwd();prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid prefix')
base=repo/'artifacts/releases/client';m=json.loads((base/'latest.json').read_text());archive=(base/m['zip']).resolve()
if base.resolve() not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file() or '\nfeatures=roads-vanilla-pois-native-deco-preview-v3\n' not in (root/'.iwe-advanced-profile').read_text():sys.exit('Fresh prepared Preview-2 pair required')
for root,label in ((server,'pp2-first'),(server,'pp2-restart'),(client,'pp2-ui')):
 if (root/'logs'/(label+'.log')).exists():sys.exit('Existing evidence preserved; use fresh prefix')
if list((server/'userdata/IWE').glob('preview-felled-*')):sys.exit('Previously mutated test root; use fresh prefix')
env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_INFINITE_WORLD='1',IWE_ADVANCED_WORLD='1',IWE_WORLD_FEATURES='1')
def run(args,cwd=source,extra=None):
 e=env.copy();e.update(extra or {});subprocess.run(args,cwd=cwd,env=e,check=True)
flags=dict(IWE_FEATURE_PROBE='1',IWE_DAMAGE_PROBE='1',IWE_M6_PROBE='1',IWE_M8_PROBE='1',IWE_TEST_RUN_SECONDS='90')
run(['bash','tools/run-server-test.sh',str(server),'pp2-first','offline'],extra=flags)
run(['bash','tools/install-feature-child-audit.sh',str(server)],cwd=repo)
flags['IWE_FEATURE_CHILD_AUDIT']='1';run(['bash','tools/run-server-test.sh',str(server),'pp2-restart','offline'],extra=flags)
run(['bash','tools/run-client-probe.sh',str(client),'pp2-ui'],extra=dict(IWE_LOD_UI_PROBE='1',IWE_HUD_PROBE='1',IWE_COHERENT_PROBE='1',IWE_M7_LOD_PROBE='1'))
run([sys.executable,'tools/validate-preview2.py',str(server),str(client)],cwd=repo)
print('Native/API validation only; normal mouse, authority packets and world graphics remain separate acceptance tests.')
PY
