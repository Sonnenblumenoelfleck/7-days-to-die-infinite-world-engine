#!/usr/bin/env python3
"""Native offline evidence only. Never certifies real rejoin or GPU rendering."""
import json,pathlib,re,sys,hashlib
s,c=map(pathlib.Path,sys.argv[1:3])
for root in (s,c):
 if not (root/'.iwe-test-environment').is_file() or not (root/'.iwe-infinite').is_file():sys.exit('Marked independent M6/M7 roots required')
a=json.loads((s/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());b=json.loads((c/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
if a['modBuild']!=b['modBuild'] or a['profile']['build']!=10 or b['profile']['build']!=10:sys.exit('b10 package pair mismatch')
base=json.loads((s/'logs/m6-validation.json').read_text())
if not base['nativeRpcAndTileEntityRestart'] or base['sourceBuild']!=a['modBuild']:sys.exit('Native regression evidence missing or stale')
profile=(s/'fixtures/player.ttp').is_file()
if profile:
 for label in ('m6-first','m6-restart'):
  text=(s/'logs'/f'{label}.log').read_text(errors='replace')
  if 'M7_PLAYER_NATIVE_PROBE positions=4 nativeSaveLoad=true orientation=true clamp=true realRejoin=false' not in text:sys.exit('Native player probe missing: '+label)
client=(c/'logs/client-headless.log').read_text(errors='replace')
if not re.search(r'M7_LOD_MESH_PROBE vertices=\d+ indices=\d+ submeshes=4 outsideBootstrap=true standardShaderFound=True nativeChunksCreated=0 graphicsTested=false',client):sys.exit('Real Unity mesh API probe missing')
restart=False
if (s/'logs/m7-profile-restart.log').is_file():
 text=(s/'logs/m7-profile-restart.log').read_text(errors='replace');stamp=json.loads((s/'logs/m7-profile-restart-input.json').read_text())
 if hashlib.sha256((s/'fixtures/player.ttp').read_bytes()).hexdigest()!=stamp['sha256']:sys.exit('Native restart fixture changed')
 first=re.search(r'M7_PLAYER stage=native-profile-Load .*position=(\([^\n]+?\))',text)
 if not first or first[1]!=stamp['expectedFirstNativeLoad']:sys.exit('Native player file restart position mismatch')
 result=json.loads((s/'logs/m7-profile-restart-result.json').read_text())
 if result['exit_code'] or result['iwe_errors']:sys.exit('Native restart failed')
 restart=True
report={'build':a['modBuild'],'nativePlayerSerialization':profile,'nativePlayerFileAcrossProcesses':restart,'nativeBlockTileEntityRestart':True,'realUnityMeshApi':True,'realRejoinTested':False,'gpuRenderingTested':False,'distantEditSync':'observed-client-chunks-only','milestoneComplete':False}
(s/'logs/m7-validation.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
