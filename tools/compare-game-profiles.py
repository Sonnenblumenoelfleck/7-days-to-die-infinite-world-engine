#!/usr/bin/env python3
"""Compare real installed roles; never creates a trusted profile."""
import hashlib,json,pathlib,subprocess,sys
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from assembly_inventory import Assembly
root=pathlib.Path(__file__).resolve().parents[1]
selected=['WorldChunkCache','WorldBase','ChunkManager','ChunkCluster','Entity','EntityPlayer','GameManager','Constants','AdminTools','AdminUsers','Chunk','ChunkProviderGenerateWorld','ChunkProviderGenerateWorldFromRaw','ClientInfo','ConnectionManager','ModEvents','NetPackage','NetPackageManager','RegionFileManager','TerrainFromRaw','UnityDistantTerrain','World','WorldBiomeProviderFromImage','WorldBiomes']
def capture(file):
 report=Assembly(str(file)).report(selected)
 sig={int(v.split('\t')[0]):v.split('\t')[4] for v in subprocess.check_output(['mono',str(root/'artifacts/ExportGameMethods.exe'),str(file)],text=True).splitlines()}
 methods={}
 for t,row in report['types'].items():
  if t not in selected and not t.startswith('ModEvents/'):continue
  for m in row['methods']:
   token=int(m['token'],16);signature=sig[token];methods[signature]={'type':t,'token':token,'il_sha256':hashlib.sha256(bytes.fromhex(m['il'])).hexdigest()}
 return report['sha256'],methods
oldhash,old=capture(pathlib.Path.home()/'7dtd-development/server/7DaysToDieServer_Data/Managed/Assembly-CSharp.dll')
server_b10='--server-b10' in sys.argv
newfile=pathlib.Path.home()/('7dtd-development/server-b10/7DaysToDieServer_Data/Managed/Assembly-CSharp.dll' if server_b10 else '.steam/debian-installation/steamapps/common/7 Days To Die/7DaysToDie_Data/Managed/Assembly-CSharp.dll')
newhash,new=capture(newfile)
common=old.keys()&new.keys();data={'scope':'Actual b9 dedicated versus actual b10 dedicated' if server_b10 else 'Actual b9 dedicated versus actual b10 client','b9_server_sha256':oldhash,'candidate_sha256':newhash,'methods_compared':len(common),'only_b9_server':sorted(old.keys()-new.keys()),('only_b10_server' if server_b10 else 'only_b10_client'):sorted(new.keys()-old.keys()),'token_changes':[s for s in sorted(common) if old[s]['token']!=new[s]['token']],'il_changes':[s for s in sorted(common) if old[s]['il_sha256']!=new[s]['il_sha256']],'classes':{t:{'common':sum(old[s]['type']==t for s in common),'il_changes':sum(old[s]['type']==t and old[s]['il_sha256']!=new[s]['il_sha256'] for s in common)} for t in selected}}
(root/'Compatibility'/('SERVER_B9_B10_COMPARISON.json' if server_b10 else 'API_COMPARISON.json')).write_text(json.dumps(data,indent=2)+'\n');print(json.dumps({k:v for k,v in data.items() if k!='classes'},indent=2))
