#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?Usage: prepare-coherent-test.sh server|client NEW_ROOT [SERVER_ROOT]}"
root="${2:?Fresh test root required}"
[[ "$role" == server || "$role" == client ]] || exit 1
if [[ "$role" == server ]]; then
 package=artifacts/mods/experiment/ZZ_InfiniteWorldTerrain
else
 package=artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain
 [[ -f "${3:?Server test root required}/.iwe-coherent-profile" ]] || exit 1
fi
# Complete read-only preflight before creating any runtime or copying large assets.
game="${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
if [[ "$role" == client ]]; then game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"; fi
python3 tools/package_manifest.py check "artifacts/mods/$role/InfiniteWorldEngine"
python3 tools/package-profile.py check "$role" "$game" "artifacts/mods/$role/InfiniteWorldEngine"
python3 tools/package-profile.py check "$role" "$game" "$package"
python3 - "$role" "$package" "${3:-}" <<'CHECK'
import json,pathlib,sys,subprocess
role,package,peer=sys.argv[1:];p=json.loads((pathlib.Path(package)/'IWE.Package.json').read_text())
standard=json.loads((pathlib.Path('artifacts/mods')/role/'InfiniteWorldEngine/IWE.Package.json').read_text())
if p['modBuild']!=standard['modBuild']:sys.exit('Standard and terrain packages have different IWE source builds; rebuild both.')
if role=='client':
 root=pathlib.Path(peer)
 for name in ('.iwe-test-environment','.iwe-coherent-profile','coherent-test.json'):
  if not (root/name).is_file():sys.exit('Incomplete server test environment: missing '+name)
 server=json.loads((root/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
 if server['role']!='server' or server['profile']['build']!=p['profile']['build'] or server['modBuild']!=p['modBuild']:sys.exit('Client/server game build or IWE source build differs. b9/b10 mixed staging is refused; prepare a reviewed b10 server first.')
 for mod in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain'):
  path=root/'runtime/Mods'/mod
  subprocess.run([sys.executable,'tools/package_manifest.py','check',str(path)],check=True)
  meta=json.loads((path/'IWE.Package.json').read_text())
  if meta['role']!='server' or meta['profile']!=server['profile'] or meta['modBuild']!=server['modBuild']:sys.exit('Server standard/terrain packages differ; prepare a fresh server environment.')
 if not (root/'runtime/Data/Worlds/IWE_CoherentLab/map_info.xml').is_file():sys.exit('Server coherent test world assets missing.')
CHECK
python3 tools/package_manifest.py check "$package"
if [[ "$role" == server ]]; then bash tools/stage-test-runtime.sh "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$root"; else bash tools/stage-client-test.sh "${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}" "$root"; fi
bash tools/install-mod.sh "$role" "$root/runtime"
python3 - "$role" "$root" "$package" "${3:-}" <<'PY'
import pathlib,sys,shutil,xml.etree.ElementTree as E,json
role=sys.argv[1];r=pathlib.Path(sys.argv[2]).resolve();package=pathlib.Path(sys.argv[3]);shutil.copytree(package,r/'runtime/Mods/ZZ_InfiniteWorldTerrain')
if role=='server':
 world=r/'runtime/Data/Worlds/IWE_CoherentLab';shutil.copytree(r/'runtime/Data/Worlds/Navezgane',world);(world/'prefabs.xml').write_text('<prefabs/>\n');(world/'spawnpoints.xml').write_text('<spawnpoints><spawnpoint position="500,180,8" rotation="0,90,0"/></spawnpoints>\n')
 tree=E.parse(r/'runtime/serverconfig.xml')
 for n in tree.getroot().findall('property'):
  if n.get('name') in ('GameName','GameWorld'):n.set('value','IWE_CoherentLab')
 tree.write(r/'runtime/serverconfig.xml',encoding='utf-8',xml_declaration=True)
 profile='IWE-COHERENT-2\nseed=414141\nminX=0\nminZ=0\nmaxX=2048\nmaxZ=2048\nshape=balanced-v2\ncacheTiles=24\n'
else:
 peer=pathlib.Path(sys.argv[4]);profile=(peer/'.iwe-coherent-profile').read_text()
 shutil.copytree(peer/'runtime/Data/Worlds/IWE_CoherentLab',r/'runtime/Data/Worlds/IWE_CoherentLab')
(r/'.iwe-coherent-profile').write_text(profile)
(r/'coherent-test.json').write_text(json.dumps({'target':'3.4.0 b'+str(json.loads((package/'IWE.Package.json').read_text())['profile']['build']),'role':role,'algorithm':'coherent-v2','nearFarVisualValidated':False},indent=2)+'\n')
print('Prepared coherent-v2 '+role+'; inactive unless explicitly launched with the coherent wrapper.')
PY
