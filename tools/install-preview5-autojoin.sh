#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Marked disposable client root}")"
[[ -f "$root/.iwe-benchmark-environment" ]] || { echo "Explicit isolated benchmark marker required" >&2; exit 1; }
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-advanced-profile" ]] || exit 1
client="$(head -n1 "$root/.iwe-test-environment")"
managed="$client/7DaysToDie_Data/Managed"
out="$root/runtime/Mods/ZZZ_Preview5AutoJoin"
[[ ! -e "$out" ]] || exit 1
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Core.dll" "-r:$root/runtime/Mods/InfiniteWorldEngine/InfiniteWorld.Bridge.dll" -out:"$out/Preview5AutoJoin.dll" tools/Preview5AutoJoinProbe.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_Preview5AutoJoin"/><DisplayName value="IWE loopback test UI driver"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
