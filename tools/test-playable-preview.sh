#!/usr/bin/env bash
# Destructive fixture actions are confined to a NEW matching disposable world.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?Fresh prepared release test prefix required}" <<'PY'
import json,os,pathlib,re,subprocess,sys
repo=pathlib.Path.cwd();prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid prefix')
base=repo/'artifacts/releases/client';latest=json.loads((base/'latest.json').read_text());archive=(base/latest['zip']).resolve()
if base.resolve() not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file() or '\nfeatures=roads-vanilla-pois-native-deco-preview-v3\n' not in (root/'.iwe-advanced-profile').read_text():sys.exit('Fresh prepared preview release pair required')
for root,label in ((server,'preview-first'),(server,'regressions-first'),(server,'regressions-restart'),(client,'ui-first'),(client,'ui-restart')):
 if (root/'logs'/(label+'.log')).exists():sys.exit('Existing evidence preserved; use a fresh prefix')
if list((server/'userdata/IWE').glob('preview-felled-*')):sys.exit('Previously modified fixture; use a fresh prefix')
env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_INFINITE_WORLD='1',IWE_ADVANCED_WORLD='1',IWE_WORLD_FEATURES='1',IWE_FEATURE_PROBE='1')
def run(args,cwd=source,extra=None):
 process_env=env.copy();process_env.update(extra or {});subprocess.run(args,cwd=cwd,env=process_env,check=True)
run(['bash','tools/run-server-test.sh',str(server),'preview-first','offline'],extra={'IWE_TEST_RUN_SECONDS':'45'})
run(['bash','tools/install-feature-child-audit.sh',str(server)],cwd=repo)
for label in ('regressions-first','regressions-restart'):
 run(['bash','tools/run-server-test.sh',str(server),label,'offline'],extra={'IWE_FEATURE_CHILD_AUDIT':'1','IWE_M6_PROBE':'1','IWE_M8_PROBE':'1','IWE_TEST_RUN_SECONDS':'90'})
for label in ('ui-first','ui-restart'):
 run(['bash','tools/run-client-probe.sh',str(client),label],extra={'IWE_LOD_UI_PROBE':'1'})
 if 'IWE_LOD_UI_PROBE controls=9 open=true applied=true persisted=true' not in (client/'logs'/(label+'.log')).read_text():sys.exit('Native UI control test did not complete')
run([sys.executable,'tools/validate-playable-preview.py',str(server),'preview-first','regressions-restart'],cwd=repo)
print('PASS native offline preview and UI/persistence; Vulkan and multiplayer remain separate acceptance tests')
PY
