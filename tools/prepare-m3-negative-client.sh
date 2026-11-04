#!/usr/bin/env bash
# Separate compile-time fixture; the canonical Client package is never modified.
set -euo pipefail
cd "$(dirname "$0")/.."
dest="${1:?Usage: prepare-m3-negative-client.sh NEW_TEST_DIRECTORY}"
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
python3 tools/package_manifest.py check artifacts/mods/client/InfiniteWorldEngine
bash tools/prepare-m3-test.sh client "$dest"
source tools/compiler-env.sh
game="$client/7DaysToDie_Data/Managed"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -define:IWE_NEGATIVE_HANDSHAKE_TEST -nostdlib \
    "-r:$game/mscorlib.dll" "-r:$game/System.dll" "-r:$game/System.Core.dll" "-r:$game/netstandard.dll" \
    "-r:$game/Assembly-CSharp.dll" "-r:$game/UnityEngine.CoreModule.dll" "-r:$game/LogLibrary.dll" \
    -r:artifacts/mods/client/InfiniteWorldEngine/InfiniteWorld.Core.dll \
    -r:artifacts/mods/client/InfiniteWorldEngine/InfiniteWorld.Bridge.dll \
    -out:"$dest/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.Client.dll" InfiniteWorld.Bridge.Client/*.cs
python3 - "$dest/runtime/Mods/InfiniteWorldEngine/ModInfo.xml" <<'PY'
import sys,pathlib,xml.etree.ElementTree as E
p=sys.argv[1];symbols=pathlib.Path(p).parent/'InfiniteWorld.Bridge.Client.dll.mdb'
if symbols.exists():symbols.unlink()
t=E.parse(p);t.find('Description').set('value','NEGATIVE TEST ONLY: advertises incompatible IWE reply version 0.0.0-test');t.write(p,encoding='utf-8',xml_declaration=True)
PY
python3 tools/package_manifest.py write "$dest/runtime/Mods/InfiniteWorldEngine"
printf '%s\n' 'Negative fixture built only into the marked runtime. The installed normal client package remains unchanged.'
