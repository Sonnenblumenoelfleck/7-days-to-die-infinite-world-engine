#!/usr/bin/env python3
"""Clone a stopped marked test pair into a new matching release; never overwrite."""
import json,os,pathlib,re,shutil,subprocess,sys,uuid
repo=pathlib.Path(__file__).resolve().parents[1]
old,new=map(lambda p:pathlib.Path(p).resolve(),sys.argv[1:3]);prefix=sys.argv[3];target_prefix=sys.argv[4] if len(sys.argv)>4 else prefix
if not all(re.fullmatch(r'[A-Za-z0-9_-]+',p) for p in (prefix,target_prefix)):raise SystemExit('Invalid prefix')
base=repo/'artifacts/releases/client'
if base not in old.parents or base not in new.parents or new.name!='source':raise SystemExit('Only isolated release test sources supported')
# Shared planner reports the compiled identities; no profile check is waived.
schema=json.loads(subprocess.check_output(['mono',str(new/'artifacts/IWE.WorldManager.exe')],input=b'{"op":"schema"}',cwd=new))
roots=[]
for role in ('server','client'):
 source=old/'artifacts/integration'/(prefix+'-'+role);target=new/'artifacts/integration'/(target_prefix+'-'+role)
 if target.exists():raise SystemExit('New unused roots required')
 if not (source/'.iwe-test-environment').is_file() or (source/'runtime').is_symlink() or (source/'runtime/Mods').is_symlink():raise SystemExit('Marked real test runtime required')
 fields=lambda file:dict(line.split('=',1) for line in file.read_text().splitlines() if '=' in line)
 if fields(source/'.iwe-world')['implementation']!=schema['terrain'] or fields(source/'.iwe-advanced-profile')['implementation']!=schema['generation']:raise SystemExit('Incompatible generator: clone refused')
 package=json.loads((new/('artifacts/mods/'+role+'/InfiniteWorldEngine/IWE.Package.json')).read_text())
 if package['modBuild']!=schema['build']:raise SystemExit('Mixed new build')
 roots.append((role,source,target))
# The caller must stop native processes first; confirm no live PID references either source root.
for proc in pathlib.Path('/proc').glob('[0-9]*/cmdline'):
 try:
  args=proc.read_bytes()
  if b'7DaysToDie' in args and any((str(source/'userdata')).encode() in args for _,source,_ in roots):raise SystemExit('Source runtime still active; save and stop it first')
 except (FileNotFoundError,PermissionError,ProcessLookupError):pass
for role,source,target in roots:
 staging=target.with_name(target.name+'.staging-'+uuid.uuid4().hex);staging.parent.mkdir(parents=True,exist_ok=True)
 def ignore(path,names):
  p=pathlib.Path(path)
  if p==source:return ['logs']
  if p==source/'runtime/Mods':return [n for n in names if n in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain') or n.startswith('ZZZ_')]
  if p==source/'userdata/IWE':return ['Diagnostics']
  return []
 shutil.copytree(source,staging,symlinks=True,ignore=ignore);(staging/'logs').mkdir()
 subprocess.run(['bash','tools/install-mod.sh',role,str(staging/'runtime')],cwd=new,check=True)
 terrain=new/('artifacts/mods/'+('experiment' if role=='server' else 'experiment-client')+'/ZZ_InfiniteWorldTerrain')
 subprocess.run(['python3','tools/package_manifest.py','check',str(terrain)],cwd=new,check=True)
 shutil.copytree(terrain,staging/'runtime/Mods/ZZ_InfiniteWorldTerrain')
 for marker in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile'):
  if (staging/marker).read_bytes()!=(source/marker).read_bytes():raise SystemExit('Profile changed during clone')
 staging.rename(target)
 subprocess.run(['python3','tools/check-coherent-installation.py',str(target),role],cwd=new,check=True)
 print('CLONED_SAVES_AND_IDENTITY',target,flush=True)
