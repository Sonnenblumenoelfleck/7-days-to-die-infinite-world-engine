#!/usr/bin/env python3
"""Native M8A evidence, never full M8 world/gameplay acceptance."""
import pathlib,json,re,sys,hashlib
from native_log_validation import iwe_errors
s,c=map(pathlib.Path,sys.argv[1:3])
for root in (s,c):
 if not (root/'.iwe-test-environment').is_file() or not (root/'.iwe-infinite').is_file() or not (root/'.iwe-advanced-profile').is_file():sys.exit('Marked independent M8 roots required')
if (s/'.iwe-advanced-profile').read_bytes()!=(c/'.iwe-advanced-profile').read_bytes():sys.exit('M8 profile pair differs')
a=json.loads((s/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());b=json.loads((c/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
if a['modBuild']!=b['modBuild'] or a['profile']['build']!=10 or b['profile']['build']!=10:sys.exit('Unmatched b10 package pair')
rows=[]
for label,marker in [('m6-first','created'),('m6-restart','restored')]:
 text=(s/'logs'/f'{label}.log').read_text(errors='replace');result=json.loads((s/'logs'/f'{label}-result.json').read_text())
 if result['exit_code'] or result['missing_markers'] or iwe_errors(text):sys.exit('Native lifecycle or loader failed: '+label)
 if set(re.findall(r'PROFILE_ACCEPTED[^\n]*modBuild=([a-f0-9]{24})',text))!={a['modBuild']}:sys.exit('Stale or mismatched native build: '+label)
 if 'fingerprint='+hashlib.sha256((s/'.iwe-advanced-profile').read_bytes()).hexdigest() not in text:sys.exit('M8 runtime fingerprint differs: '+label)
 if 'M8_NATIVE_COMPLETE biomes=4 sites=5' not in text:sys.exit('Five native material fixtures incomplete: '+label)
 matches=re.findall(r'M8_NATIVE_PROBE biome=(\w+) chunk=(-?\d+),(-?\d+) surface=(\w+) layers=true metadata=true partialReset=true marker='+marker+r' oreVoxels=(\d+) observedPlantBlocks=(\d+) graphicalTested=false',text)
 if len(matches)!=5 or {r[0] for r in matches}!={'Forest','Desert','Snow','Wasteland'}:sys.exit('Biome/layer/reset/restart evidence incomplete: '+label)
 if not any(r[0]=='Desert' and r[3]=='terrSand' for r in matches):sys.exit('Literal native sand not proven')
 if not any(int(r[4])>0 for r in matches):sys.exit('No native ore fixture verified')
 rows.append({'label':label,'fixtures':matches})
client=(c/'logs/client-headless.log').read_text(errors='replace')
if set(re.findall(r'PROFILE_ACCEPTED[^\n]*modBuild=([a-f0-9]{24})',client))!={a['modBuild']}:sys.exit('Stale client build evidence')
if iwe_errors(client) or 'COHERENT_ARMED role=client' not in client or 'M8_ARMED' not in client:sys.exit('Client M8 initialization not verified')
report={'build':a['modBuild'],'m8aNativeLayersResetPersistence':True,'m8ProfileHandshakeCodec':'unit-tested; live transport open','nativeFixtures':rows,'graphicalM8Tested':False,'vegetationComplete':False,'hydrologyInstalled':False,'roadsInstalled':False,'poisInstalled':False,'milestoneComplete':False}
(s/'logs/m8-validation.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
