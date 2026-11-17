#!/usr/bin/env bash
# Start a previously prepared matching release pair; never install into Steam.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then source config/local.env; fi
exec python3 - "${1:?server|client|dashboard|check PREFIX}" "${2:?Prepared prefix required}" "${3:-vulkan}" "${4:-}" <<'PY'
import json,os,pathlib,re,sys,zipfile,subprocess
host_repo=pathlib.Path.cwd()
role,prefix,backend,presentation=sys.argv[1:]
if presentation not in ("", "windowed", "fullscreen", "borderless", "native"):sys.exit("Presentation must be windowed, fullscreen, borderless or native")
if backend not in ("opengl","vulkan"):sys.exit("Renderer must be opengl or vulkan")
if role not in ('server','client','dashboard','check') or not re.fullmatch('[A-Za-z0-9_-]+',prefix):sys.exit('Invalid role or prefix')
base=pathlib.Path('artifacts/releases/client').resolve();latest=json.loads((base/'latest.json').read_text());archive=pathlib.Path(os.environ['IWE_RELEASE_ZIP']).resolve() if os.environ.get('IWE_RELEASE_ZIP') else (base/latest['zip']).resolve()
if base not in archive.parents:sys.exit('Invalid release pointer')
source=archive.parent/'source'
if presentation and not (source/'InfiniteWorld.Terrain.Experiment/LinuxFullscreenCoordinator.cs').is_file():sys.exit('Selected release does not support presentation options; use the fullscreen release candidate')
server=source/'artifacts/integration'/(prefix+'-server');client=source/'artifacts/integration'/(prefix+'-client')
for root in (server,client):
 if not (root/'.iwe-test-environment').is_file():sys.exit('Matching release test roots missing; prepare a fresh prefix first')
with zipfile.ZipFile(archive) as package:release=json.loads(package.read('RELEASE.json'))
for root in (server,client):
 metadata=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
 if metadata['modBuild']!=release['source_build']:sys.exit('Prepared pair does not match pinned client release')
mode='1' if any('\nfeatures='+v+'\n' in (server/'.iwe-advanced-profile').read_text() for v in ('cities-native-pois-preview-v4','cities-native-pois-preview-v5','cities-native-pois-preview-v6')) else '0'
sys.path.insert(0,str(host_repo/'tools'))
from client_graphics import isolate_test_components
env=os.environ.copy()
if role=='server':env=isolate_test_components(server,env)
if presentation:env["IWE_CLIENT_PRESENTATION"]=presentation
for flag in ("IWE_FEATURE_PROBE","IWE_DAMAGE_PROBE","IWE_FEATURE_CHILD_AUDIT","IWE_M6_PROBE","IWE_M8_PROBE","IWE_PP4_NATIVE_PROBE","IWE_PP4_CLIENT_PROBE","IWE_PP4_CATALOG_PROBE"):env.pop(flag,None)
env.update(IWE_WORLD_FEATURES=mode,IWE_ADVANCED_WORLD='1',IWE_INFINITE_WORLD='1',IWE_WORLD_SERVER=str(server),IWE_WORLD_CLIENT=str(client))
if role=='dashboard':
 os.execvpe('bash',['bash','tools/start-dashboard.sh','--bridge-directory',str(server/'userdata/IWE/Admin')],env)
if role=='client':
 subprocess.run(['bash','tools/run-iwe-world.sh','check'],cwd=source,env=env,check=True)
 subprocess.run(['bash','tools/run-coherent-test.sh','client',str(client),'prepare-live'],cwd=source,env=env,check=True)
 env['IWE_NATIVE_TERRAIN']='coherent-v2'
 os.execvpe(sys.executable,[sys.executable,str(host_repo/'tools/client_graphics.py'),'launch',str(client),backend],env)
os.chdir(source)
script='tools/run-iwe-world.sh' if role=='check' else 'tools/run-iwe-m8.sh'
args=['bash',script,role] if role=='check' else ['bash',script,role,prefix,backend]
os.execvpe('bash',args,env)
PY
