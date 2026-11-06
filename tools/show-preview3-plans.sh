#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?Prepared Preview-3 prefix required}" <<'PY'
import json,pathlib,re,subprocess,sys,uuid,os
repo=pathlib.Path.cwd();prefix=sys.argv[1]
if not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid prefix')
base=repo/'artifacts/releases/client';m=json.loads((base/'latest.json').read_text());archive=(base/m['zip']).resolve()
if base.resolve() not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source';root=source/'artifacts/integration'/(prefix+'-server')
if not (root/'.iwe-test-environment').is_file() or '\nfeatures=roads-vanilla-pois-native-deco-preview-v3\n' not in (root/'.iwe-advanced-profile').read_text():sys.exit('Prepared Preview-3 world required')
out=repo/'artifacts/diagnostics'/('pp3-plans-'+uuid.uuid4().hex);out.mkdir(parents=True)
subprocess.run(['mcs','-langversion:7.2','-r:'+str(source/'artifacts/InfiniteWorld.Core.dll'),'-r:'+str(source/'artifacts/InfiniteWorld.Generation.dll'),'-out:'+str(out/'Plans.exe'),str(repo/'tools/DumpPreview3Plans.cs')],check=True)
env=os.environ.copy();env['MONO_PATH']=str(source/'artifacts')
text=subprocess.check_output(['mono',str(out/'Plans.exe'),str(root/'.iwe-coherent-profile')],env=env,text=True);json.loads(text);(out/'plans.json').write_text(text);print(text,end='');print('PLAN_JSON='+str(out/'plans.json'))
PY
