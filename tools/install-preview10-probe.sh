#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Marked fresh test root required}")"
role="${2:?server|client}"
[[ "$role" == server || "$role" == client ]]
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-advanced-profile" ]] || exit 1
game="$(head -n1 "$root/.iwe-test-environment")"
managed="$game/7DaysToDie_Data/Managed"
[[ "$role" == server ]] && managed="$game/7DaysToDieServer_Data/Managed"
out="$root/runtime/Mods/ZZZ_Preview10Native"
[[ ! -e "$out" ]] || exit 1
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/MemoryPack.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/UnityEngine.ScreenCaptureModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Core.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll" -out:"$out/Preview10Native.dll" tools/Preview10NativeProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_Preview10Native"/><DisplayName value="IWE PP10 test-only native observations"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
