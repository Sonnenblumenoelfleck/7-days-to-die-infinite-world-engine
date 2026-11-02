#!/usr/bin/env bash
# Load/data probe only. Does not create a multiplayer-ready client/server pair.
set -euo pipefail
cd "$(dirname "$0")/.."
root="${1:?Fresh artifacts/integration/b10-* directory}"
profile_source="${2:?Existing coherent profile file to copy exactly}"
game="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
[[ -f "$profile_source" ]] || { echo 'Profile file missing.' >&2; exit 1; }
for package in artifacts/mods/client/InfiniteWorldEngine artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain; do
 python3 tools/package_manifest.py check "$package"
 python3 tools/package-profile.py check client "$game" "$package"
done
bash tools/stage-client-test.sh "$game" "$root"
bash tools/install-mod.sh client "$root/runtime"
cp -a artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain "$root/runtime/Mods/"
cp "$profile_source" "$root/.iwe-coherent-profile"
python3 - "$root" <<'PY'
import json,pathlib,sys
r=pathlib.Path(sys.argv[1]);p=json.loads((r/'runtime/Mods/InfiniteWorldEngine/IWE.Package.json').read_text())
if p['profile']['build']!=10:sys.exit('Diagnostic helper requires reviewed b10 client.')
(r/'coherent-test.json').write_text(json.dumps({'target':'3.4.0 b10','role':'client','algorithm':'coherent-v2','scope':'headless diagnostic only; no multiplayer pair','nearFarVisualValidated':False},indent=2)+'\n')
PY
