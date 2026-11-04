#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
role="${1:?Usage: install-mod.sh server|client GAME_DIRECTORY}"
game_dir="${2:?Game directory required}"
[[ "$role" == server || "$role" == client ]] || { echo 'Unknown role' >&2; exit 1; }
python3 tools/inspect_integration.py "$role" "$game_dir"
python3 tools/package-profile.py check "$role" "$game_dir" "artifacts/mods/$role/InfiniteWorldEngine"
python3 tools/package_manifest.py check "artifacts/mods/$role/InfiniteWorldEngine"
python3 - "$role" "$game_dir" <<'PY'
import pathlib,shutil,sys
role=sys.argv[1];dest=pathlib.Path(sys.argv[2]).resolve()/'Mods/InfiniteWorldEngine'
source=pathlib.Path('artifacts/mods')/role/'InfiniteWorldEngine'
if not (source/'SHA256SUMS').is_file():sys.exit('Package missing: run bash tools/build-mods.sh first.')
# No merge/overwrite: accidental mixed client/server assemblies must be impossible.
if dest.exists():sys.exit('Existing IWE mod directory: move it aside before installing a fresh package.')
shutil.copytree(source,dest)
print('Installed '+role+' package: '+str(dest))
PY
