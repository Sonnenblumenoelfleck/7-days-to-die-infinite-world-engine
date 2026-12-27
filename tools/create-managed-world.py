#!/usr/bin/env python3
"""Trusted fixed entrypoint into the existing isolated native preparation pipeline."""
import json,os,pathlib,re,subprocess,sys
from release_policy import check_directory
repo=pathlib.Path(__file__).resolve().parent.parent
request=pathlib.Path(sys.argv[1]);prefix=sys.argv[2]
if not re.fullmatch(r'managed-[a-f0-9]{32}',prefix):raise SystemExit('Invalid managed prefix')
subprocess.run(['bash','tools/check-world-build.sh'],cwd=repo,check=True)
# Dashboard-created worlds are ordinary gameplay runtimes, never development
# packages with dormant embedded probes. Fail before creating any output.
for package in ('server/InfiniteWorldEngine','client/InfiniteWorldEngine','experiment/ZZ_InfiniteWorldTerrain','experiment-client/ZZ_InfiniteWorldTerrain'):
 try:check_directory(repo/'artifacts/mods'/package)
 except ValueError as error:raise SystemExit('Dashboard requires production-clean client/server packages: '+str(error)+'. Build matching roles with IWE_RELEASE_BUILD=1; existing worlds are unchanged.')
body=json.loads(request.read_text());options=dict(p.split(':') for p in body['options'].split(',') if p)
# Reuse the same validation and canonical settings as the preview, including defaults.
r=subprocess.run(['mono',str(repo/'artifacts/IWE.WorldManager.exe')],input=json.dumps(dict(body,op='validate')),text=True,capture_output=True,check=True);validated=json.loads(r.stdout)
env=os.environ.copy()
for key in ('IWE_TRADER_OPTIONS','IWE_TRADER_EXPECTED'):env.pop(key,None)
if validated.get('traders'):
 # The preparation reads the game again; the world is refused if its traders differ from those of the preview.
 expected=request.with_name(request.stem+'-traders.txt');expected.write_text(body['traderCatalogue']);env.update(IWE_TRADER_OPTIONS=validated['traders'],IWE_TRADER_EXPECTED=str(expected.resolve()))
env.update(IWE_WORLDGEN_OPTIONS=validated['options'],IWE_REGIONAL_SETTINGS=validated['regional'],IWE_CITY_DENSITY=str(options.get('cityDensity',65)),IWE_TERRAIN_SHAPE=body['shape'],IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1')
# This script may invoke only this fixed, reviewed pipeline. User data is never shell code.
command=['bash','-c','if [[ -f config/local.env ]]; then source config/local.env; fi\nexec bash tools/prepare-iwe-world.sh "$1" "$3" "$2"','iwe-managed-create',prefix,body['seed'],str(body['bootstrapSize'])]
subprocess.run(command,cwd=repo,env=env,check=True)
