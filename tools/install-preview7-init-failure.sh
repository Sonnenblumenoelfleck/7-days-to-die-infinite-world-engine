#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Marked disposable client root required}")"
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-advanced-profile" ]] || exit 1
client="$(head -n1 "$root/.iwe-test-environment")"
managed="$client/7DaysToDie_Data/Managed"
out="$root/runtime/Mods/Y_Preview7InitFailure"
[[ ! -e "$out" ]] || exit 1
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/UnityEngine.ScreenCaptureModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$managed/MemoryPack.dll" "-r:$root/runtime/Mods/0_TFP_Harmony/0Harmony.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Core.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll" -out:"$out/Preview7InitFailure.dll" tools/Preview7InitFailureProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="Y_Preview7InitFailure"/><DisplayName value="IWE test-only live observations"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
