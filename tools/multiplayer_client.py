"""Server-bound Mods-only client candidate. Building does not imply native acceptance."""
import argparse,hashlib,json,pathlib,re,shutil,subprocess,sys,tempfile,zipfile,datetime
from release_policy import check_directory
from assembly_inventory import Assembly
REPO=pathlib.Path(__file__).resolve().parents[1]
NAMES=('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile','.iwe-infinite')
CORE=('ModInfo.xml','InfiniteWorld.Core.dll','InfiniteWorld.Protocol.dll','InfiniteWorld.Bridge.dll','InfiniteWorld.Bridge.Client.dll','IWE.Package.json','IWE.GameContract','SHA256SUMS','Config/blocks.xml','Config/recipes.xml','Config/progression.xml','Config/buffs.xml','Config/Localization.csv','Config/XUi_InGame/xui.xml','Config/XUi_InGame/windows.xml')
TERRAIN=('ModInfo.xml','InfiniteWorld.Generation.dll','InfiniteWorld.Terrain.Experiment.dll','IWE.Package.json','IWE.GameContract','SHA256SUMS','Config/blocks.xml','Config/Localization.txt','Config/XUi_Menu/windows.xml','Rendering/terrain.bundle','Rendering/terrain.json','Rendering/lod-forward.bundle')
def sha(raw):return hashlib.sha256(raw).hexdigest()
def verify_package(path,role):
 check_directory(path)
 subprocess.run([sys.executable,str(REPO/'tools/package_manifest.py'),'check',str(path)],check=True)
 value=json.loads((path/'IWE.Package.json').read_text())
 if value['role']!=role or value.get('buildFlavor')!='release':raise ValueError('Verified production package role required')
 for file in path.glob('InfiniteWorld*.dll'):
  reader=Assembly(str(file));key=b'IWE.SourceBuild';build=value['modBuild'].encode();attribute=b'\x01\x00'+bytes([len(key)])+key+bytes([len(build)])+build+b'\x00\x00'
  if not any(row[0]==46 and reader.blob(row[2])==attribute for row in reader.tables.get(12,[])):raise ValueError('Unstamped/mixed assembly: '+file.name)
 return value

def validate(path):
 with zipfile.ZipFile(path) as archive:
  names=archive.namelist()
  if len(names)!=len(set(names)):raise ValueError('Duplicate ZIP entries')
  expected={'INSTALLATION.md','RELEASE.json','FILE_SHA256SUMS'}|{'Mods/InfiniteWorldEngine/'+n for n in CORE}|{'Mods/ZZ_InfiniteWorldTerrain/'+n for n in TERRAIN}|{'Mods/ZZ_InfiniteWorldTerrain/ClientWorld/'+n for n in (*NAMES,'radiation.png')}
  # Older candidates were made without game contracts.
  if 'compatibility' not in json.loads(archive.read('RELEASE.json') if 'RELEASE.json' in names else b'{}'):expected={n for n in expected if not n.endswith('/IWE.GameContract')}
  # Candidates made before the greenhouse devices have no configuration in the core module.
  farming=json.loads(archive.read('RELEASE.json') if 'RELEASE.json' in names else b'{}').get('farming',0)
  if farming<1:expected={n for n in expected if not n.startswith('Mods/InfiniteWorldEngine/Config/')}
  else:
   if farming<2:expected-={'Mods/InfiniteWorldEngine/Config/progression.xml','Mods/InfiniteWorldEngine/Config/buffs.xml'}
   if farming<3:expected={n for n in expected if not n.startswith('Mods/InfiniteWorldEngine/Config/XUi_InGame/')}
  if set(names)!=expected:raise ValueError('Client file allowlist differs: '+str(set(names)^expected))
  files={n:archive.read(n) for n in names}
  for n,raw in files.items():
   if (archive.getinfo(n).external_attr>>16)&0o170000==0o120000:raise ValueError('Symlinks forbidden')
   if any(p in raw or p.decode().encode('utf-16le') in raw for p in (b'/home/',b'/mnt/',b'/tmp/',b'C:\\Users\\')):raise ValueError('Private path in '+n)
  sums={n:h for h,n in (line.split('  ',1) for line in files['FILE_SHA256SUMS'].decode().splitlines())}
  if set(sums)!=set(files)-{'FILE_SHA256SUMS'} or any(sha(files[n])!=h for n,h in sums.items()):raise ValueError('Checksum mismatch')
  meta=json.loads(files['RELEASE.json'])
  with tempfile.TemporaryDirectory() as temp:
   for folder in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
    base=pathlib.Path(temp)/folder
    for n,raw in files.items():
     prefix='Mods/'+folder+'/'
     if n.startswith(prefix):
      target=base/n[len(prefix):];target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(raw)
    package=verify_package(base,'client')
    if package['modBuild']!=meta['sourceBuild']:raise ValueError('Mixed client build')
  return meta

def build(root,output,acceptance=None):
 root=root.resolve();world=(root/'.iwe-world').read_text();fields=dict(line.split('=',1) for line in world.splitlines()[1:] if '=' in line)
 core=REPO/'artifacts/mods/client/InfiniteWorldEngine';terrain=REPO/'artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain';cm=verify_package(core,'client');tm=verify_package(terrain,'client')
 server=verify_package(root/'runtime/Mods/InfiniteWorldEngine','server');st=verify_package(root/'runtime/Mods/ZZ_InfiniteWorldTerrain','server')
 if len({x['modBuild'] for x in (cm,tm,server,st)})!=1:raise ValueError('Server and client packages differ; prepare a matching pair explicitly. No runtime was updated.')
 advanced=(root/'.iwe-advanced-profile').read_text();identity=(REPO/'InfiniteWorld.Core/BuildIdentity.Generated.cs').read_text()
 generation='NaturalGenerationId' if '\nversion=natural-terrain-' in advanced else 'AdvancedGenerationId'
 if 'implementation='+re.search(generation+r'="([a-f0-9]+)"',identity)[1]+'\n' not in advanced:raise ValueError('Generator identity differs')
 radiation=root/'runtime/Data/Worlds'/fields['name']/'radiation.png'
 if sha(radiation.read_bytes())!='b044152915ed6e34cd342174a7d462451ea9089d252ea369c566dfa50ba27ffe':raise ValueError('Unknown radiation contract')
 stamp=datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%SZ');output=output or REPO/'artifacts/releases'/('IWE-Multiplayer-Client-v0.15.0-b10-'+cm['modBuild']+'-'+stamp+'.zip')
 output=output.resolve();output.parent.mkdir(parents=True,exist_ok=True)
 if output.exists():raise ValueError('Refusing to overwrite existing artifact')
 files={}
 for source,folder,allow in ((core,'InfiniteWorldEngine',CORE),(terrain,'ZZ_InfiniteWorldTerrain',TERRAIN)):
  for n in allow:
   if n=='SHA256SUMS':continue
   files['Mods/'+folder+'/'+n]=(source/n).read_bytes()
 base='Mods/ZZ_InfiniteWorldTerrain/'
 for n in NAMES:files[base+'ClientWorld/'+n]=(root/n).read_bytes()
 files[base+'ClientWorld/radiation.png']=radiation.read_bytes()
 for folder in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
  prefix='Mods/'+folder+'/'
  files[prefix+'SHA256SUMS']=''.join(sha(raw)+'  '+n[len(prefix):]+'\n' for n,raw in sorted(files.items()) if n.startswith(prefix)).encode()
 meta={'milestone':'PP15','artifact':'multiplayer-client-candidate','sourceBuild':cm['modBuild'],'game':'3.4.0 b10','farming':3,'compatibility':{'reference':'3.4.0 b10','contract':cm['contract']},'worldId':fields['id'],'worldProfile':fields['profile'],'protocol':'strict matching server/client build','nativeAcceptance':'PENDING; not a validated public release','windowsValidation':False,'gpuDriverIncluded':False}
 instructions=(REPO/'docs/MULTIPLAYER_CLIENT_INSTALLATION.md').read_text()
 if acceptance is not None:
  proof=json.loads(acceptance.read_text())
  if proof.get('sourceBuild')!=cm['modBuild'] or proof.get('worldId')!=fields['id'] or any(proof.get(k) is not True for k in ('steamNativeModsStart','strictHandshake','visibleWorldInspected','godBuffConfirmed','noAutojoin','nativeRestartReady')):raise ValueError('Native acceptance evidence is incomplete or belongs to another build/world')
  meta['nativeAcceptance']='Linux/OpenGL, one Steam client, visible world and matching dedicated server; see native acceptance report';meta['nativeEvidenceSha256']=sha(acceptance.read_bytes());meta['artifact']='multiplayer-client-linux-validated'
  instructions=instructions.replace('Native acceptance is pending. Do not distribute this candidate as validated.','Linux/OpenGL start and one-client server join are validated for the exact build/world in RELEASE.json. Two simultaneous clients and Windows remain unvalidated.')
 files['RELEASE.json']=(json.dumps(meta,indent=2)+'\n').encode();files['INSTALLATION.md']=instructions.encode();files['FILE_SHA256SUMS']=''.join(sha(raw)+'  '+n+'\n' for n,raw in sorted(files.items())).encode()
 with zipfile.ZipFile(output,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
  for n,raw in sorted(files.items()):
   info=zipfile.ZipInfo(n,(2026,1,1,0,0,0));info.external_attr=0o100644<<16;info.compress_type=zipfile.ZIP_DEFLATED;archive.writestr(info,raw)
 validate(output);output.with_suffix(output.suffix+'.sha256').write_text(sha(output.read_bytes())+'  '+output.name+'\n');print(output)

if __name__=='__main__':
 parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--server-root',type=pathlib.Path);parser.add_argument('--output',type=pathlib.Path);parser.add_argument('--check',type=pathlib.Path);parser.add_argument('--acceptance-proof',type=pathlib.Path);a=parser.parse_args()
 try:
  if a.check:print(json.dumps(validate(a.check),indent=2))
  elif a.server_root:build(a.server_root,a.output,a.acceptance_proof)
  else:parser.error('--server-root is required; no dashboard selection is changed')
 except (ValueError,KeyError,OSError,subprocess.CalledProcessError) as e:raise SystemExit('Multiplayer package refused: '+str(e))
