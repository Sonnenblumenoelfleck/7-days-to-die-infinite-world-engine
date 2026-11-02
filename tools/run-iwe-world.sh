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
if a['profile']['build']!=10 or b['profile']['build']!=10 or a['modBuild']!=b['modBuild']:sys.exit('b10 IWE build mismatch')
for file in ('.iwe-world','.iwe-coherent-profile'):
 if (s/file).read_bytes()!=(c/file).read_bytes():sys.exit('World identity/profile mismatch')
PY
case "$role" in
 server|client) root="$server";[[ "$role" == client ]] && root="$client"; mode="${2:-live}";if [[ "$mode" == offline ]]; then exec bash tools/run-coherent-test.sh "$role" "$root" "$mode" "${3:-iwe-native}" "${4:-any}";else exec bash tools/run-coherent-test.sh "$role" "$root" "$mode" "${3:-vulkan}";fi;;
 dashboard) exec bash tools/start-dashboard.sh --bridge-directory "$server/userdata/IWE/Admin";;
 check) echo 'Standalone server/client identity and source files verified; no network handshake claimed.';;
 *) exit 1;;
esac
