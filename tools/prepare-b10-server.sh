#!/usr/bin/env bash
# Run on Ubuntu outside the sandbox. No original installation is overwritten.
set -euo pipefail
cd "$(dirname "$0")/.."
mode="${1:-info}"
steamcmd="${STEAMCMD:-/usr/games/steamcmd}"
[[ -x "$steamcmd" ]] || { echo 'Install SteamCMD on the Ubuntu host; no system packages are changed by this script.' >&2; exit 1; }
if [[ "$mode" == info ]]; then
 exec "$steamcmd" +login anonymous +app_info_update 1 +app_info_print 294420 +quit
fi
[[ "$mode" == install ]] || { echo 'Usage: prepare-b10-server.sh info | install NEW_DIRECTORY EXACT_BRANCH' >&2; exit 1; }
dest="$(realpath -m "${2:?New separate installation directory required}")"
branch="${3:?Inspect app_info branches first; explicitly provide the verified b10 branch (or public)}"
[[ "$branch" =~ ^[A-Za-z0-9_.-]+$ ]] || exit 1
[[ ! -e "$dest" ]] || { echo 'Destination already exists; refusing overwrite.' >&2; exit 1; }
[[ "$dest" != "$HOME/7dtd-development/server" ]] || exit 1
"$steamcmd" +force_install_dir "$dest" +login anonymous +app_update 294420 -beta "$branch" validate +quit
python3 - "$dest" <<'PY'
import pathlib,sys
sys.path.insert(0,'tools');from assembly_inventory import Assembly
root=pathlib.Path(sys.argv[1]);file=root/'7DaysToDieServer_Data/Managed/Assembly-CSharp.dll';report=Assembly(str(file)).report(['Constants']);fields=report['types']['Constants']['fields'];v={f['name']:int.from_bytes(bytes.fromhex(f['constant']),'little') for f in fields if f['name'] in ('cVersionMajor','cVersionMinor','cVersionBuild')}
if v!={'cVersionMajor':3,'cVersionMinor':40,'cVersionBuild':10}:sys.exit('Installed branch is NOT V3.4.0 b10: '+str(v)+'. Installation retained separately, not activated.')
print('b10 candidate SHA256='+report['sha256'])
print('Candidate only: supply Managed/, Mods/0_TFP_Harmony/, appmanifest and version log for independent patch/profile review. Not automatically trusted or started.')
PY
