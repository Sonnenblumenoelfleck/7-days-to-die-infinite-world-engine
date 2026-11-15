#!/usr/bin/env python3
"""Opt-in real dashboard pipeline, native startup, then incompatible-profile rejection."""
import json,os,pathlib,subprocess,uuid
repo=pathlib.Path(__file__).resolve().parents[1]
ident=uuid.uuid4().hex;prefix='managed-'+ident
request=repo/'artifacts'/('managed-integration-'+ident+'.json')
request.write_text(json.dumps(dict(seed='1117344332',bootstrapSize=1024,shape='balanced-v2',sizes='20,30,25,20,5',options='cityDensity:95,wildernessDensity:100')))
subprocess.run(['python3','tools/create-managed-world.py',str(request),prefix],cwd=repo,check=True)
root=repo/'artifacts/integration'/(prefix+'-server')
text=(root/'logs/bootstrap-first.log').read_text()
assert 'WORLD_MANAGER_INITIALIZED' in text and 'SESSION_READY' in text
# Only this disposable test's marker changes. Never change an existing save.
marker=root/'.iwe-advanced-profile';original=marker.read_text()
marker.write_text(original.replace('implementation=','implementation=intentionally-incompatible-',1))
try:
 env=os.environ.copy();env.update(IWE_NATIVE_TERRAIN='coherent-v2',IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_FEATURES='1')
 result=subprocess.run(['bash','tools/run-server-test.sh',str(root),'incompatible-profile','offline'],cwd=repo,env=env)
 failed=(root/'logs/incompatible-profile.log').read_text()
 assert result.returncode!=0 and 'M8 generator implementation/profile mismatch' in failed
 assert '[IWE] SESSION_READY' not in failed
finally:marker.write_text(original)
print('PASS dashboard pipeline + WORLD_MANAGER_INITIALIZED + SESSION_READY + incompatible profile rejection',root)
