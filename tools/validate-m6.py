#!/usr/bin/env python3
"""Native offline evidence. RPC execution is not proof of real player placement or graphical LOD."""
import json,pathlib,re,sys,sqlite3
s,c=map(lambda p:pathlib.Path(p).resolve(),sys.argv[1:3])
for r in (s,c):
 if not (r/'.iwe-test-environment').is_file() or not (r/'.iwe-infinite').is_file():raise SystemExit('Marked M6 roots required')
 if (r/'.iwe-playable').exists() or (r/'.iwe-expansion').exists():raise SystemExit('M6 must not use corridor mode')
if (s/'.iwe-world').read_bytes()!=(c/'.iwe-world').read_bytes():raise SystemExit('World identity mismatch')
build=json.loads((s/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())['modBuild']
for label,marker in [('m6-first','created'),('m6-restart','restored')]:
 base=json.loads((s/'logs'/(label+'-result.json')).read_text());text=(s/'logs'/(label+'.log')).read_text(errors='replace')
 if base['exit_code'] or base['iwe_errors'] or base['missing_markers']:raise SystemExit('Native lifecycle failed: '+label)
 if set(re.findall(r'PROFILE_ACCEPTED[^\n]*modBuild=([a-f0-9]{24})',text))!={build}:raise SystemExit('Evidence build mismatch')
 for index,chunk in enumerate(['0,0','128,0','384,192','-384,-192']):
  expected=f'M6_NATIVE_PROBE site={index} chunk={chunk} marker={marker} identity=true heights=true biomes=true logicalValid=true geometryReady=true nativeBlockRpc=true tileEntity={marker} renderingTested=false playerPlacementTested=false'
  if expected not in text:raise SystemExit('Missing native site/RPC/tile persistence evidence: '+label+' '+chunk)
 if 'M6_NATIVE_COMPLETE sites=4' not in text or 'PLAYABLE_ARMED' in text:raise SystemExit('Missing completion or obsolete corridor enabled')
text=(c/'logs/client-headless.log').read_text(errors='replace');client=json.loads((c/'logs/client-result.json').read_text())
if client['exit_code'] or client['missing_markers'] or 'M6_LOD_DATA_PROBE samples=578 outsideBootstrap=true nativeGraphics=false' not in text:raise SystemExit('M6 client data probe missing')
databases=list((s/'userdata/IWE').glob('*/world.sqlite'))
if len(databases)!=1:raise SystemExit('Ambiguous metadata database')
with sqlite3.connect(databases[0].as_uri()+'?mode=ro',uri=True) as db:
 if db.execute('pragma integrity_check').fetchall()!=[('ok',)]:raise SystemExit('SQLite integrity failure')
 run=db.execute('select committed_run from iwe_bootstrap').fetchone()[0]
 if run<3:raise SystemExit('Missing metadata restart commits')
result={'sourceBuild':build,'nativeSites':[[0,0],[128,0],[384,192],[-384,-192]],'nativeRpcAndTileEntityRestart':True,'lodDataOnly':True,'bootstrapDefinesValidity':False,'sqliteIntegrity':'ok','committedRun':run,'graphicalMultiplayerTested':False,'playerPlacementTested':False,'nativeLodGraphicsTested':False,'unlimitedNativeCoordinates':False}
(s/'logs/m6-validation.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
