#!/usr/bin/env bash
# Explicitly invoked installer: refuses existing targets, then verifies exact b10.
set -euo pipefail
cd "$(dirname "$0")/.."
target="${1:?Usage: install-dedicated-isolated.sh NEW_ABSOLUTE_DIRECTORY}"
steamcmd="${STEAMCMD:-$(command -v steamcmd || true)}"
[[ -n "$steamcmd" && -x "$steamcmd" ]] || { echo 'Install SteamCMD separately or set STEAMCMD to its executable. Nothing installed.' >&2; exit 1; }
python3 - "$target" "${CLIENT_DIR:-}" <<'PY'
import pathlib,sys
target=pathlib.Path(sys.argv[1])
if not target.is_absolute() or target.exists() or target.is_symlink():
 sys.exit('A new absolute target is required; existing installations are never updated.')
target=target.resolve()
roots=[pathlib.Path.cwd().resolve()]
if sys.argv[2]:roots.append(pathlib.Path(sys.argv[2]).resolve())
if any(root==target or root in target.parents for root in roots):
 sys.exit('Server installation must be outside the repository and original client.')
PY
# The branch name is not proof of b10. The exact assembly check below is required.
"$steamcmd" +force_install_dir "$target" +login anonymous +app_update 294420 -beta v3.4.0 validate +quit
python3 tools/inspect_integration.py server "$target" "$target/IWE-server-install-profile.json"
python3 - "$target/IWE-server-install-profile.json" <<'PY'
import json,pathlib,sys
profile=json.loads(pathlib.Path(sys.argv[1]).read_text())['profile']
if profile['id']!='v340b10-server':
 sys.exit('Downloaded server is not the required b10 profile. Installation is not approved for these tests.')
PY
printf 'Verified installation: %s\n' "$target"
