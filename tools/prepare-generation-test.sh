#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
mode="${1:?Usage: prepare-generation-test.sh rwg|terrain NEW_TEST_ROOT}"
[[ "$mode" == rwg || "$mode" == terrain ]] || exit 1
if [[ "$mode" == terrain ]]; then python3 tools/package_manifest.py check artifacts/mods/experiment/ZZ_InfiniteWorldTerrain; fi
root="${2:?Fresh test root required}"
bash tools/stage-test-runtime.sh "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$root"
bash tools/install-mod.sh server "$root/runtime"
python3 - "$root" "$mode" <<'PY'
import pathlib,sys,shutil,json,xml.etree.ElementTree as E
r=pathlib.Path(sys.argv[1]).resolve();mode=sys.argv[2];build=json.loads((r/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())['profile']['build'];tree=E.parse(r/'runtime/serverconfig.xml');values={'GameName':'IWE_RWG_V340B'+str(build) if mode=='rwg' else 'IWE_TerrainLab','GameWorld':'RWG' if mode=='rwg' else 'IWE_TerrainLab','WorldGenSize':'6144','WorldGenSeed':'IWE-RWG-v340b'+str(build)+'-20261102'}
for key,value in values.items():
 node=next((x for x in tree.getroot().findall('property') if x.get('name')==key),None)
 if node is None:node=E.SubElement(tree.getroot(),'property',name=key)
 node.set('value',value)
tree.write(r/'runtime/serverconfig.xml',encoding='utf-8',xml_declaration=True)
if mode=='terrain':
 world=r/'runtime/Data/Worlds/IWE_TerrainLab';shutil.copytree(r/'runtime/Data/Worlds/Navezgane',world)
 (world/'prefabs.xml').write_text('<prefabs/>\n')
 (world/'spawnpoints.xml').write_text('<spawnpoints><spawnpoint position="500,120,8" rotation="0,90,0"/></spawnpoints>\n')
 (r/'.iwe-terrain-experiment').write_text('height-fixture-v1; finite interior experiment; not vanilla edge matching\n')
 package=pathlib.Path('artifacts/mods/experiment/ZZ_InfiniteWorldTerrain')
 if not (package/'SHA256SUMS').is_file():raise SystemExit('Build tools/build-terrain-experiment.sh first.')
 shutil.copytree(package,r/'runtime/Mods/ZZ_InfiniteWorldTerrain')
(r/'generation-test.json').write_text(json.dumps({'mode':mode,'target':'3.4.0 b'+str(build),'rwgSeed':values['WorldGenSeed'],'rwgSize':6144,'terrainRegions':[[0,0],[1,0]],'nativePlayableProven':False},indent=2)+'\n')
print('Prepared '+mode+' test. Native experiment remains disabled unless IWE_NATIVE_TERRAIN=height-v1 is set.')
PY
