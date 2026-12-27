"""Pin the minimal host launcher/oracle for a prepared managed runtime.
This is a local development/runtime snapshot, not a distributable release.
No benchmark source, probe assembly or test driver is copied.
"""
import hashlib,json,pathlib,shutil,tempfile
TOOLS=('run-iwe-world.sh','check-coherent-installation.py','inspect_integration.py','assembly_inventory.py','package_manifest.py','validate-iwe-world.py','run-coherent-test.sh','run-m3-multiplayer.sh','client_graphics.py','vulkan_backend.py','vulkan_probe.py','install-private-amdvlk.py','game_compatibility.py')
FILES=tuple('tools/'+n for n in TOOLS)+('Compatibility/game-profiles.json','InfiniteWorld.Generation/CoherentTerrain.cs','InfiniteWorld.Core/BuildIdentity.Generated.cs','artifacts/VerifyBootstrapSource.exe','artifacts/InfiniteWorld.Core.dll','artifacts/InfiniteWorld.Generation.dll','artifacts/InfiniteWorld.Server.dll','artifacts/InfiniteWorld.Persistence.dll','artifacts/IWE.Compatibility.exe')
# Runtimes pinned before the compatibility check keep their own launcher and list.
EARLIER_FILES=tuple(n for n in FILES if n not in ('tools/game_compatibility.py','artifacts/IWE.Compatibility.exe'))
def digest(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def runtime_source(root):
 root=pathlib.Path(root);marker=root/'.iwe-runtime-source.json'
 if not marker.exists():return root.parents[2]
 data=json.loads(marker.read_text());source=pathlib.Path(data['source']);manifest=json.loads((source/'RUNTIME-PIN.json').read_text());package=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
 if manifest['modBuild']!=package['modBuild'] or data['modBuild']!=package['modBuild']:raise ValueError('Pinned launcher/runtime build mismatch')
 if set(manifest['files']) not in (set(FILES),set(EARLIER_FILES)):raise ValueError('Pinned launcher allowlist differs')
 for name,expected in manifest['files'].items():
  if digest(source/name)!=expected:raise ValueError('Pinned launcher file changed: '+name)
 return source

def pin_runtime(repo,root,client):
 repo,root,client=map(pathlib.Path,(repo,root,client));package=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());build=package['modBuild']
 if (root/'.iwe-runtime-source.json').exists():return runtime_source(root)
 files={name:digest(repo/name) for name in FILES};identity=hashlib.sha256(json.dumps(files,sort_keys=True).encode()).hexdigest()[:16]
 base=repo/'artifacts/managed-runtimes';base.mkdir(exist_ok=True);target=base/(build+'-'+identity)/'source'
 manifest={'format':1,'kind':'local-pinned-runtime-not-release','modBuild':build,'files':files}
 if target.exists():
  if json.loads((target/'RUNTIME-PIN.json').read_text())!=manifest:raise ValueError('Existing immutable launcher snapshot differs')
  for name,expected in files.items():
   if digest(target/name)!=expected:raise ValueError('Existing launcher snapshot is corrupt')
 else:
  with tempfile.TemporaryDirectory(prefix='pin-',dir=base) as temp:
   stage=pathlib.Path(temp)/'source';stage.mkdir()
   for name in FILES:
    out=stage/name;out.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(repo/name,out)
    if digest(out)!=files[name]:raise ValueError('Source changed during runtime pin: '+name)
   (stage/'RUNTIME-PIN.json').write_text(json.dumps(manifest,sort_keys=True,indent=2)+'\n');target.parent.mkdir(exist_ok=False);stage.rename(target)
 for folder in (root,client):
  marker=folder/'.iwe-runtime-source.json'
  if marker.exists():raise ValueError('Refusing to overwrite an existing runtime pin')
  marker.write_text(json.dumps({'source':str(target),'modBuild':build},indent=2)+'\n')
 return runtime_source(root)
