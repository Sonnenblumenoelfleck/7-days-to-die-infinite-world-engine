#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Fresh marked PP14 test server}")"
[[ -f "$root/.iwe-benchmark-environment" && -f "$root/.iwe-test-environment" && -f "$root/.iwe-advanced-profile" ]] || exit 1
server="$(head -n1 "$root/.iwe-test-environment")"
managed="$server/7DaysToDieServer_Data/Managed"
out="$root/runtime/Mods/ZZZ_Preview14NativeProbe"
[[ ! -e "$out" ]] || exit 1
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Core.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Server.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll" -out:"$out/Preview14NativeProbe.dll" tools/Preview14NativeProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_Preview14NativeProbe"/><DisplayName value="PP14 isolated native water audit"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
