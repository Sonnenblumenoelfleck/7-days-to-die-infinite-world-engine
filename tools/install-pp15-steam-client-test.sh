#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$PWD/artifacts/integration/pp15-dashboard-multiplayer-01-client"
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-benchmark-environment" ]] || exit 1
python3 - "$root" <<'PY'
import pathlib,sys,zipfile
sys.path.insert(0,'tools')
from multiplayer_client import validate
root=pathlib.Path(sys.argv[1]);archive=max(pathlib.Path('artifacts/releases').glob('IWE-Multiplayer-Client-v0.15.0-b10-*.zip'),key=lambda p:p.stat().st_mtime);validate(archive)
with zipfile.ZipFile(archive) as z:
 for name in z.namelist():
  if not name.startswith('Mods/'):continue
  target=root/'userdata'/name
  if target.exists():raise SystemExit('Refusing to overwrite installed test client package')
  target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(z.read(name))
session=root/'logs/pp15-session-02';session.mkdir(exist_ok=True);(session/'pp15-explicit-native-driver').write_text('Explicit isolated UI acceptance, not production.\n')
PY
client="$(head -n1 "$root/.iwe-test-environment")";managed="$client/7DaysToDie_Data/Managed"
out="$root/userdata/Mods/ZZZ_Preview15SteamClientProbe";mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/UnityEngine.ScreenCaptureModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$managed/MemoryPack.dll" "-r:$root/userdata/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" -out:"$out/Preview15SteamClientProbe.dll" tools/Preview15SteamClientProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_Preview15SteamClientProbe"/><DisplayName value="Isolated PP15 client acceptance driver"/><Author value="IWE test"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
