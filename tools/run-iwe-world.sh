#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?server|client|dashboard|check}"
server="${IWE_WORLD_SERVER:-$PWD/artifacts/integration/iwe-world-001-final-server}"
client="${IWE_WORLD_CLIENT:-$PWD/artifacts/integration/iwe-world-001-final-client}"
python3 tools/check-coherent-installation.py "$server" server
python3 tools/check-coherent-installation.py "$client" client
python3 tools/validate-iwe-world.py "$server"
python3 tools/validate-iwe-world.py "$client"
python3 - "$server" "$client" <<'PY'
import pathlib,sys,json
s,c=map(pathlib.Path,sys.argv[1:]);a=json.loads((s/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text());b=json.loads((c/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
if a['modBuild']!=b['modBuild']:sys.exit('IWE build mismatch')
games=[json.loads((r/'logs/compatibility-last.json').read_text())['gameVersion'] for r in (s,c)]
if games[0]!=games[1]:sys.exit('Server and client run different game versions: '+' / '.join(games))
for file in ('.iwe-world','.iwe-coherent-profile'):
 if (s/file).read_bytes()!=(c/file).read_bytes():sys.exit('World identity/profile mismatch')
PY
case "$role" in
 server|client) root="$server";[[ "$role" == client ]] && root="$client"; mode="${2:-live}";if [[ "$mode" == offline ]]; then exec bash tools/run-coherent-test.sh "$role" "$root" "$mode" "${3:-iwe-native}" "${4:-any}";else exec bash tools/run-coherent-test.sh "$role" "$root" "$mode" "${3:-vulkan}";fi;;
 dashboard) exec bash tools/start-dashboard.sh --bridge-directory "$server/userdata/IWE/Admin";;
 check) echo 'Standalone server/client identity and source files verified; no network handshake claimed.';;
 *) exit 1;;
esac
