#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
root="$(realpath "${1:?Marked isolated client root required}")"
[[ -f "$root/.iwe-test-environment" && -f "$root/.iwe-benchmark-environment" ]] || exit 1
client="$(head -n1 "$root/.iwe-test-environment")"
managed="$client/7DaysToDie_Data/Managed"
out="$root/runtime/Mods/ZZZ_Preview14StartupObserver"
[[ ! -e "$out" ]] || exit 1
mkdir "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/UnityEngine.JSONSerializeModule.dll" "-r:$managed/UnityEngine.ScreenCaptureModule.dll" "-r:$managed/Assembly-CSharp.dll" "-r:$managed/MemoryPack.dll" -out:"$out/Preview14StartupObserver.dll" tools/Preview14StartupObserver.cs
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZZ_Preview14StartupObserver"/><DisplayName value="Isolated normal-start observer"/><Author value="IWE tests"/><Version value="1.0.0"/><SkipWithAntiCheat value="true"/></xml>
XML
