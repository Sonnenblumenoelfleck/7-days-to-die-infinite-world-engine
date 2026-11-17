#!/usr/bin/env python3
"""Explicit fresh compatible test clone with matching production packages; never update in place."""
import argparse,json,pathlib,re,shutil,subprocess,sys,uuid,os
from release_policy import check_directory
repo=pathlib.Path(__file__).resolve().parents[1];base=repo/'artifacts/integration'
p=argparse.ArgumentParser();p.add_argument('source_prefix');p.add_argument('new_prefix');a=p.parse_args()
if not re.fullmatch(r'[A-Za-z0-9_-]+',a.source_prefix) or not re.fullmatch(r'(?:pp14-native|pp15)-[A-Za-z0-9_-]+',a.new_prefix):p.error('Explicit isolated PP14 prefixes required')
schema=json.loads(subprocess.check_output(['mono',str(repo/'artifacts/IWE.WorldManager.exe')],input=b'{"op":"schema"}'))
def fields(file):return dict(line.split('=',1) for line in file.read_text().splitlines() if '=' in line)
pairs=[]
for role in ('server','client'):
 source=base/(a.source_prefix+'-'+role);target=base/(a.new_prefix+'-'+role)
 if target.exists() or source.is_symlink() or not all((source/n).is_file() for n in ('.iwe-test-environment','.iwe-world','.iwe-advanced-profile')):raise SystemExit('Stopped marked source and unused new roots required')
 if fields(source/'.iwe-world')['implementation']!=schema['terrain'] or fields(source/'.iwe-advanced-profile')['implementation']!=schema['generation']:raise SystemExit('Generator incompatibility; clone refused without modifying sources')
 packages=[repo/'artifacts/mods'/role/'InfiniteWorldEngine',repo/'artifacts/mods'/('experiment' if role=='server' else 'experiment-client')/'ZZ_InfiniteWorldTerrain']
 for package in packages:
  metadata=json.loads((package/'IWE.Package.json').read_text())
  if metadata['modBuild']!=schema['build'] or metadata.get('buildFlavor')!='release':raise SystemExit('Matching production-clean packages required')
  check_directory(package);subprocess.run([sys.executable,str(repo/'tools/package_manifest.py'),'check',str(package)],check=True)
 pairs.append((role,source,target,packages))
if (pairs[0][1]/'.iwe-world').read_bytes()!=(pairs[1][1]/'.iwe-world').read_bytes():raise SystemExit('Source world identities differ')
for file in pathlib.Path('/proc').glob('[0-9]*/cmdline'):
 try:
  parts=file.read_bytes().split(b'\0')
  if parts and pathlib.Path(os.fsdecode(parts[0])).name in ('7DaysToDie.x86_64','7DaysToDieServer.x86_64') and any(os.fsencode('-UserDataFolder='+str(source/'userdata')) in parts for _,source,_,_ in pairs):raise SystemExit('Source is still running; save and stop it first')
 except (FileNotFoundError,PermissionError,ProcessLookupError):pass
for role,source,target,packages in pairs:
 stage=target.with_name(target.name+'.staging-'+uuid.uuid4().hex)
 def ignore(path,names):
  at=pathlib.Path(path)
  if at==source:return [n for n in ('logs','test-components','.iwe-runtime-source.json','.iwe-dashboard-native-test') if n in names]
  if at==source/'runtime/Mods':return [n for n in names if n in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain') or n.startswith('ZZZ_')]
  if at==source/'userdata/IWE':return ['Diagnostics']
  return []
 shutil.copytree(source,stage,symlinks=True,ignore=ignore);(stage/'logs').mkdir()
 for package in packages:shutil.copytree(package,stage/'runtime/Mods'/package.name)
 for marker in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile'):
  if (stage/marker).read_bytes()!=(source/marker).read_bytes():raise RuntimeError('Identity changed during clone')
 (stage/'.iwe-benchmark-environment').write_text('Explicit isolated integration-test clone; not distributable.\n')
 (stage/'.iwe-dashboard-native-test').write_text(a.new_prefix+'\n');check_directory(stage/'runtime/Mods');stage.rename(target)
 print('CLONED_ISOLATED_RUNTIME '+str(target)+' build='+schema['build'],flush=True)
sys.path.insert(0,str(repo/'InfiniteWorld.Admin.Server'))
from managed_runtime import pin_runtime
pin_runtime(repo,pairs[0][2],pairs[1][2])
print('Existing source saves/settings preserved; no dashboard selection changed.')
