#!/usr/bin/env python3
"""Trusted fixed entrypoint into the existing isolated native preparation pipeline."""
import json,os,pathlib,re,subprocess,sys
repo=pathlib.Path(__file__).resolve().parent.parent
request=pathlib.Path(sys.argv[1]);prefix=sys.argv[2]
if not re.fullmatch(r'managed-[a-f0-9]{32}',prefix):raise SystemExit('Invalid managed prefix')
subprocess.run(['bash','tools/check-world-build.sh'],cwd=repo,check=True)
body=json.loads(request.read_text());options=dict(p.split(':') for p in body['options'].split(',') if p)
# Reuse the same validation and canonical settings as the preview, including defaults.
r=subprocess.run(['mono',str(repo/'artifacts/IWE.WorldManager.exe')],input=json.dumps(dict(body,op='validate')),text=True,capture_output=True,check=True);validated=json.loads(r.stdout)
env=os.environ.copy();env.update(IWE_WORLDGEN_OPTIONS=validated['options'],IWE_REGIONAL_SETTINGS=validated['regional'],IWE_CITY_DENSITY=str(options.get('cityDensity',65)),IWE_TERRAIN_SHAPE=body['shape'],IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1')
# This script may invoke only this fixed, reviewed pipeline. User data is never shell code.
command=['bash','-c','if [[ -f config/local.env ]]; then source config/local.env; fi\nexec bash tools/prepare-iwe-world.sh "$1" "$3" "$2"','iwe-managed-create',prefix,body['seed'],str(body['bootstrapSize'])]
subprocess.run(command,cwd=repo,env=env,check=True)
