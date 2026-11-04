#!/usr/bin/env bash
# Start a previously prepared matching release pair; never install into Steam.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?server|client|dashboard|check PREFIX}" "${2:?Prepared prefix required}" <<'PY'
import json,os,pathlib,re,sys
role,prefix=sys.argv[1:]
if role not in ('server','client','dashboard','check') or not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid role or prefix')
base=pathlib.Path('artifacts/releases/client').resolve();latest=json.loads((base/'latest.json').read_text());archive=(base/latest['zip']).resolve()
if base not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file():sys.exit('Matching release test roots missing; prepare a fresh prefix first')
mode='1' if '\nfeatures=roads-huts-native-deco-preview-v1\n' in (server/'.iwe-advanced-profile').read_text() else '0'
env=os.environ.copy();env.update(IWE_WORLD_FEATURES=mode,IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_SERVER=str(server),IWE_WORLD_CLIENT=str(client))
if role=='dashboard':
 os.execvpe('bash',['bash','tools/start-dashboard.sh','--bridge-directory',str(server/'userdata/IWE/Admin')],env)
os.chdir(source)
script='tools/run-iwe-world.sh' if role=='check' else 'tools/run-iwe-m8.sh'
args=['bash',script,role] if role=='check' else ['bash',script,role,prefix]
os.execvpe('bash',args,env)
PY
