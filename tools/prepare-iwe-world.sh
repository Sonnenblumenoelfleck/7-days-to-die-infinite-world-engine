#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
prefix="${1:?Usage: prepare-iwe-world.sh NEW_PREFIX [SIZE=4096] [SEED=414141]}"
[[ "$prefix" =~ ^[A-Za-z0-9_-]+$ ]] || exit 1
server="$PWD/artifacts/integration/$prefix-server"
client="$PWD/artifacts/integration/$prefix-client"
[[ ! -e "$server" && ! -e "$client" ]] || { echo 'New isolated roots required.' >&2; exit 1; }
# IWE_SERVER_ONLY=1: only for tools/native_server.py. The result has no client and is refused by the launcher and the dashboard.
[[ "${IWE_SERVER_ONLY:-0}" == 1 ]] || bash tools/check-world-build.sh
python3 tools/inspect_integration.py server "${SERVER_DIR:-$HOME/7dtd-development/server-b10}"
IWE_STAGE_NO_WORLDS=1 bash tools/stage-test-runtime.sh "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$server"
bash tools/install-mod.sh server "$server/runtime"
python3 tools/package_manifest.py check artifacts/mods/experiment/ZZ_InfiniteWorldTerrain
cp -a artifacts/mods/experiment/ZZ_InfiniteWorldTerrain "$server/runtime/Mods/"
if [[ -n "${IWE_TRADER_OPTIONS:-}" ]]; then
 # Trader places come from the installed game files only.
 export IWE_TRADER_CATALOGUE="$server/trader-catalogue.txt"
 python3 tools/trader_catalogue.py "${SERVER_DIR:-$HOME/7dtd-development/server-b10}" "$IWE_TRADER_CATALOGUE" --report "$server/trader-catalogue.json"
 [[ -z "${IWE_TRADER_EXPECTED:-}" ]] || cmp -s "$IWE_TRADER_EXPECTED" "$IWE_TRADER_CATALOGUE" || { echo 'The trader places of the game changed since the preview. Reload the dashboard page and create the world again.' >&2; exit 1; }
fi
mono artifacts/InfiniteWorld.Bootstrap.exe "$server/runtime/Data/Worlds/IWE_World_001" "${3:-414141}" "${2:-4096}"
python3 - "$server" <<'PY'
import pathlib,sys,json,xml.etree.ElementTree as E
r=pathlib.Path(sys.argv[1]);w=r/'runtime/Data/Worlds/IWE_World_001'
for file in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile'):
 if (w/file).exists():(r/file).write_bytes((w/file).read_bytes())
fields=dict(line.split('=',1) for line in (r/'.iwe-world').read_text().splitlines()[1:]);tree=E.parse(r/'runtime/serverconfig.xml')
for key,value in {'GameWorld':'IWE_World_001','GameName':'IWE_'+fields['profile'][:16],'WorldGenSeed':fields['seed']}.items():
 n=next((n for n in tree.getroot() if n.get('name')==key),None)
 if n is None:n=E.SubElement(tree.getroot(),'property',name=key)
 n.set('value',value)
tree.write(r/'runtime/serverconfig.xml',encoding='utf-8',xml_declaration=True)
(r/'coherent-test.json').write_text(json.dumps({'target':'3.4.0 b10','role':'server','algorithm':'coherent-v2','world':'IWE_World_001'},indent=2)+'\n')
PY
if [[ "${IWE_WORLD_EXPANSION:-0}" == 1 ]]; then
 [[ "${2:-4096}" == 4096 ]] || { echo 'Expansion requires a 4096 bootstrap.' >&2; exit 1; }
 printf 'IWE-EXPANSION-1\nbootstrap=4096\nsamplingMin=-3072\nsamplingMax=3072\nprobeChunkX=128\nprobeChunkZ=0\nadmission=closed\n' > "$server/.iwe-expansion"
fi
if [[ "${IWE_PLAYABLE_CORRIDOR:-0}" == 1 ]]; then
 [[ "${IWE_WORLD_EXPANSION:-0}" == 1 ]] || { echo 'Playable corridor requires expansion.' >&2; exit 1; }
 printf 'IWE-PLAYABLE-1\nminX=1888\nmaxX=2112\nminZ=-64\nmaxZ=64\nhaloChunks=1\n' > "$server/.iwe-playable"
fi
if [[ "${IWE_INFINITE_WORLD:-0}" == 1 ]]; then
 [[ "${IWE_WORLD_EXPANSION:-0}" == 0 && "${IWE_PLAYABLE_CORRIDOR:-0}" == 0 ]] || { echo 'M6 cannot share an M5 corridor profile.' >&2; exit 1; }
 printf 'IWE-INFINITE-1\nchunkSize=16\nregionSize=512\ninterestRadius=3\nmaxDesiredChunks=1024\nmaxClients=16\nnativeMapping=identity-int16\n' > "$server/.iwe-infinite"
fi
python3 tools/validate-iwe-world.py "$server" --pre-native
python3 tools/check-coherent-installation.py "$server" server
# Native genesis serializer and native derived-cache processing, before copying to client.
env -u IWE_COHERENT_PROBE IWE_NATIVE_TERRAIN=coherent-v2 bash tools/run-server-test.sh "$server" bootstrap-first offline
if [[ "${IWE_SERVER_ONLY:-0}" == 1 ]]; then python3 tools/validate-iwe-world.py "$server"; printf 'Prepared server without client: %s\n' "$server"; exit 0; fi
IWE_STAGE_NO_WORLDS=1 bash tools/stage-client-test.sh "${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}" "$client"
bash tools/install-mod.sh client "$client/runtime"
cp -a artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain "$client/runtime/Mods/"
python3 - "$server" "$client" <<'PY'
import pathlib,sys,shutil,json
s,c=map(pathlib.Path,sys.argv[1:]);shutil.copytree(s/'runtime/Data/Worlds/IWE_World_001',c/'runtime/Data/Worlds/IWE_World_001')
for file in ('.iwe-world','.iwe-coherent-profile','.iwe-advanced-profile'):
 if (s/file).exists():(c/file).write_bytes((s/file).read_bytes())
for marker in ('.iwe-expansion','.iwe-playable','.iwe-infinite'):
 if (s/marker).exists():(c/marker).write_bytes((s/marker).read_bytes())
cfg=json.loads((s/'coherent-test.json').read_text());cfg['role']='client';(c/'coherent-test.json').write_text(json.dumps(cfg,indent=2)+'\n')
PY
python3 tools/validate-iwe-world.py "$client"
printf 'Prepared standalone roots:\n%s\n%s\n' "$server" "$client"
