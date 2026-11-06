#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Marked disposable server root required}")"
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-advanced-profile" ]] || { echo 'An already-tested disposable preview world is required.' >&2; exit 1; }
server="$(head -n1 "$root/.iwe-test-environment")"
managed="$server/7DaysToDieServer_Data/Managed"
out="$root/runtime/Mods/ZZZ_IwePreview6RuralRoad"
[[ ! -e "$out" ]] || { echo 'Existing test helper is preserved.' >&2; exit 1; }
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib \
 "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$managed/UnityEngine.CoreModule.dll" \
 "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Core.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll" "-r:$root/runtime/Mods/ZZ_InfiniteWorldTerrain/InfiniteWorld.Terrain.Experiment.dll" \
 -out:"$out/IwePreview6RuralRoad.dll" tools/Preview6RuralRoadProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_IwePreview6RuralRoad"/><DisplayName value="IWE native rural road fixture"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
