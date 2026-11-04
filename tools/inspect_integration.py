#!/usr/bin/env python3
"""Verify exact installed client/server profiles and compare integration metadata offline."""
import hashlib,json,pathlib,sys
from assembly_inventory import Assembly
SELECTED=['Constants','IModApi','Mod','ModManager','ModEvents','GameManager','GameIO','World','WorldBase','WorldChunkCache','Chunk','Entity','DictionaryList`2','IChunkCallback','NetPackage','NetPackageManager','ConnectionManager','RegionFileManager','Origin']
def inspect(role,path):
 root=pathlib.Path(path).resolve();folder={'server':'7DaysToDieServer_Data','client':'7DaysToDie_Data'}[role];managed=root/folder/'Managed';a=Assembly(str(managed/'Assembly-CSharp.dll'))
 report=a.report(SELECTED);report['types']={k:v for k,v in report['types'].items() if k in SELECTED or k.startswith('ModEvents/')}
 fields=report['types']['Constants']['fields'];actual={f['name']:int.from_bytes(bytes.fromhex(f['constant']),'little') for f in fields if f['name'] in ['cVersionMajor','cVersionMinor','cVersionBuild']}
 profiles=json.loads((pathlib.Path(__file__).resolve().parent.parent/'Compatibility/game-profiles.json').read_text())['profiles']
 profile=next((p for p in profiles if p['role']==role and p['sha256']==report['sha256'] and actual=={'cVersionMajor':3,'cVersionMinor':40,'cVersionBuild':p['build']}),None)
 if profile is None:raise ValueError('Unreviewed '+role+' assembly: '+str(actual)+' SHA256='+report['sha256']+'. Supply actual build-specific dedicated/client assemblies for review; no fallback allowed.')
 report['profile']=profile

 for t in report['types'].values():
  for m in t['methods']:m['il_sha256']=hashlib.sha256(bytes.fromhex(m.pop('il'))).hexdigest()
 with (root/folder/'data.unity3d').open('rb') as stream:header=stream.read(128)
 report['unity_header']=header[:header.index(b'2022.3.62f2')+11].hex();report['version_constants']=actual
 report['harmony']=Assembly(str(root/'Mods/0_TFP_Harmony/0Harmony.dll')).report(['__none__'])
 report['managed_files']={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(managed.glob('*.dll'))}
 return report
if __name__=='__main__':
 if len(sys.argv) not in (3,4):sys.exit('Usage: inspect_integration.py server|client INSTALLATION [OUTPUT.json]')
 try:
  r=inspect(sys.argv[1],sys.argv[2]);text=json.dumps(r,indent=2)+'\n'
  if len(sys.argv)==4:pathlib.Path(sys.argv[3]).write_text(text)
  print('Verified '+sys.argv[1]+' '+r['profile']['id']+' SHA256='+r['sha256'])
 except (OSError,KeyError,ValueError) as e:sys.exit(str(e))
