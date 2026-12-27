#!/usr/bin/env bash
# Members of the game's weather class, for review of the season adapter. Needs the game client; changes nothing in it.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then set -a; source config/local.env; set +a; fi
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
file="$client/7DaysToDie_Data/Managed/Assembly-CSharp.dll"
[[ -f "$file" ]] || { echo "Missing game file: $file. Set CLIENT_DIR in config/local.env." >&2; exit 1; }
source tools/compiler-env.sh
cecil="${MONO_CECIL_DLL:-/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll}"
mkdir -p artifacts/weather
cp "$cecil" artifacts/weather/Mono.Cecil.dll
"${compiler[@]}" "${common[@]}" -r:artifacts/weather/Mono.Cecil.dll -out:artifacts/weather/ExportGameMembers.exe tools/ExportGameMembers.cs
mono artifacts/weather/ExportGameMembers.exe "$file" WeatherManager | tee artifacts/weather/members.txt
