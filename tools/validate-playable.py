#!/usr/bin/env python3
"""Strict offline readiness evidence; never a Survival or network grant certificate."""
import json,pathlib,sys,re
root=pathlib.Path(sys.argv[1]).resolve()
configuration='IWE-PLAYABLE-1\nminX=1888\nmaxX=2112\nminZ=-64\nmaxZ=64\nhaloChunks=1\n'
if (root/'.iwe-playable').read_text()!=configuration:raise SystemExit('Playable configuration mismatch')
if (root/'userdata/IWE/playable-mode.lock').read_text()!=configuration:raise SystemExit('Persisted playable mode mismatch')
build=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())['modBuild']
for label in ('expansion-first','expansion-restart'):
 text=(root/'logs'/(label+'.log')).read_text(errors='replace')
 native=json.loads((root/'logs'/(label+'-result.json')).read_text())
 if native['exit_code']!=0 or native['missing_markers'] or native['iwe_errors']:raise SystemExit('Native lifecycle failed: '+label)
 if set(re.findall(r'PROFILE_ACCEPTED[^\n]*modBuild=([a-f0-9]{24})',text))!={build}:raise SystemExit('Evidence belongs to another mod build: '+label)
 if 'PLAYABLE_NATIVE_READY readyChunks=160 nativeSaveRequested=true noClientGrant=true outsideBoundary=0 survivalTested=false' not in text:raise SystemExit('Native corridor readiness not proven: '+label)
 rows=re.findall(r'PLAYABLE_METRIC ([^\n]*)',text)
 if not rows or any('playableActive=1' in row for row in rows):raise SystemExit('Unexpected grant without connected client')
 if 'PLAYABLE_ARMED' not in text:raise SystemExit('Missing guarded patch installation')
result={'nativeCorridorReady':True,'requiredChunks':160,'prefetchLimitChunks':216,'restartReadiness':True,'unconfirmedClientAdmission':'denied','survivalTested':False,'networkReadinessProtocolTested':False,'radiationGameplayTested':False}
(root/'logs/playable-validation.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
