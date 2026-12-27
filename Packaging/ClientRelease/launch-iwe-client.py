#!/usr/bin/env python3
"""Linux isolated IWE client launcher. Requires Python 3 and Mono."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

RELEASE=Path(__file__).resolve().parent
sys.path.insert(0,str(RELEASE/'Tools'))
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--game',required=True,type=Path)
parser.add_argument('--world-profile',required=True,type=Path)
parser.add_argument('--root',required=True,type=Path)
parser.add_argument('--renderer',choices=('opengl','vulkan'),default='opengl')
parser.add_argument('--prepare-only',action='store_true')
parser.add_argument('--amdvlk-archive',type=Path,help='Pinned AMDVLK package for private installation, never a system install')
args=parser.parse_args()
if not sys.platform.startswith('linux'):parser.error('Only Linux is supported by this launcher')
game=args.game.resolve();root=args.root.resolve()
if args.world_profile.stat().st_size>32768:parser.error('Public world profile is too large')
metadata=json.loads((RELEASE/'RELEASE.json').read_text());profile=json.loads(args.world_profile.read_text())
own=metadata['compatibility']['contract']
if profile.get('schema')!=1 or profile.get('source_build')!=metadata['source_build'] and profile.get('contract')!=own:parser.error('Server profile and release build differ; obtain a matching release')
markers=profile.get('markers',{})
if set(markers)!={'.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile','.iwe-infinite'} or any(not isinstance(v,str) or len(v)>32768 for v in markers.values()):parser.error('Invalid bounded public world profile')
for line in (RELEASE/'FILE_SHA256SUMS').read_text().splitlines():
 sha,name=line.split('  ',1)
 if name.startswith('/') or '..' in Path(name).parts or hashlib.sha256((RELEASE/name).read_bytes()).hexdigest()!=sha:parser.error('Release integrity check failed')
if root==game or game in root.parents or root==RELEASE or RELEASE in root.parents:parser.error('Choose an independent client data directory')
if not shutil.which('mono'):parser.error('Mono is required for deterministic client bootstrap')
# The same check runs again inside the game. A different version number alone is no reason to refuse.
from game_compatibility import approval,decide,describe
try:decision=decide('client',game,[RELEASE/'Mods/InfiniteWorldEngine',RELEASE/'Mods/ZZ_InfiniteWorldTerrain'],approval(root))
except (OSError,ValueError,KeyError,subprocess.TimeoutExpired) as error:parser.error(str(error))
if not decision['worldAllowed']:parser.error('IWE start refused, '+describe(decision))
if decision['gameVersion']!=profile.get('target_game'):parser.error('Server runs V'+str(profile.get('target_game'))+', this client V'+decision['gameVersion'])
print('Compatibility:',describe(decision))
if root.exists():
 if not (root/'.iwe-release-profile.json').is_file() or json.loads((root/'.iwe-release-profile.json').read_text())!=profile:parser.error('Existing directory does not belong to this release/world; never overwrite it')
else:
 root.mkdir(parents=True);runtime=root/'runtime';runtime.mkdir()
 for path in game.iterdir():
  if path.name in ('Mods','Data','7DaysToDie_Data'):continue
  if path.is_file():shutil.copy2(path,runtime/path.name)
 (runtime/'7DaysToDie_Data').mkdir()
 for path in (game/'7DaysToDie_Data').iterdir():(runtime/'7DaysToDie_Data'/path.name).symlink_to(path,target_is_directory=path.is_dir())
 (runtime/'Data').mkdir();(runtime/'Data/Worlds').mkdir()
 for path in (game/'Data').iterdir():
  if path.name!='Worlds':(runtime/'Data'/path.name).symlink_to(path,target_is_directory=path.is_dir())
 shutil.copytree(RELEASE/'Mods',runtime/'Mods')
 shutil.copytree(game/'Mods/0_TFP_Harmony',runtime/'Mods/0_TFP_Harmony')
 for name in ('userdata','logs','home'):(root/name).mkdir()
 (root/'.iwe-test-environment').write_text(str(game)+'\n')
 for name,text in markers.items():(root/name).write_text(text)
 fields=dict(line.split('=',1) for line in markers['.iwe-world'].splitlines()[1:] if line)
 world_name=fields.get('name','')
 if not world_name.startswith('IWE_') or not all(c.isalnum() or c=='_' for c in world_name):parser.error('Invalid world name')
 env=os.environ.copy();env['MONO_PATH']=str(runtime/'Mods/InfiniteWorldEngine')+os.pathsep+str(runtime/'Mods/ZZ_InfiniteWorldTerrain')
 subprocess.run(['mono',str(RELEASE/'Tools/IWE.ClientSetup.exe'),str(root),str(runtime/'Data/Worlds'/world_name)],env=env,check=True)
 (root/'.iwe-release-profile.json').write_text(json.dumps(profile,sort_keys=True)+'\n')
for line in (RELEASE/'FILE_SHA256SUMS').read_text().splitlines():
 sha,name=line.split('  ',1)
 if name.startswith('Mods/') and (not (root/'runtime'/name).is_file() or hashlib.sha256((root/'runtime'/name).read_bytes()).hexdigest()!=sha):parser.error('Isolated mod files differ from this release; use a fresh root')
if args.amdvlk_archive is not None or (args.renderer=='vulkan' and os.environ.get('IWE_VULKAN_BACKEND','amdvlk')=='amdvlk'):
 command=[sys.executable,str(RELEASE/'Tools/install-private-amdvlk.py'),str(root/'runtime/IWE.Vulkan/amdvlk-2024.Q4.2-linux-x86_64')]
 if args.amdvlk_archive is not None:command+=['--archive',str(args.amdvlk_archive.resolve())]
 subprocess.run(command,check=True)
if args.prepare_only:
 print('Prepared isolated client:',root);raise SystemExit(0)
env=os.environ.copy()
launch_options={k:env[k] for k in ('IWE_VULKAN_BACKEND','IWE_CLIENT_PRESENTATION','IWE_VULKAN_DEVICE_INDEX','IWE_COMPATIBILITY_APPROVAL','IWE_COMPATIBILITY_STRICT') if k in env}
debug={key:env[key] for key in ('IWE_LOD_DEBUG_OVERRIDES','IWE_LOD_QUALITY','IWE_LOD_RADIUS','IWE_LOD_V2','IWE_PROCEDURAL_LOD') if key in env} if env.get('IWE_LOD_DEBUG_OVERRIDES')=='1' else {}
for key in tuple(env):
 if key.startswith('IWE_'):env.pop(key)
env.update(IWE_TEST_ROOT=str(root),IWE_NATIVE_TERRAIN='coherent-v2',IWE_INFINITE_WORLD='1',IWE_ADVANCED_WORLD='1',IWE_PROCEDURAL_LOD='1',IWE_LOD_V2='1')
env["IWE_WORLD_FEATURES"]="1" if "\nfeatures=cities-native-pois-preview-v6\n" in markers[".iwe-advanced-profile"] else "0"
env.update(debug);env.update(launch_options)
os.execvpe(sys.executable,[sys.executable,str(RELEASE/'Tools/client_graphics.py'),'launch',str(root),args.renderer],env)
