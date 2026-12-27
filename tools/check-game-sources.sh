#!/usr/bin/env bash
# Checks the sources that need the game on a computer without it. It finds mistakes inside IWE itself, for example an instance
# method used from a static one or warnings that the game build treats as errors. It is NOT a game build.
#   ROSLYN_DIR         folder with Microsoft.CodeAnalysis.dll and Microsoft.CodeAnalysis.CSharp.dll and their dependencies
#   UNITY_REFERENCE_DIR folder with the UnityEngine.*Module.dll reference assemblies of Unity 2022.3
#   HARMONY_DLL        0Harmony.dll
# Without them it ends with code 3 and says so.
set -euo pipefail
cd "$(dirname "$0")/.."
for name in ROSLYN_DIR UNITY_REFERENCE_DIR HARMONY_DLL; do if [[ ! -e "${!name:-}" ]]; then echo "NOT RUN: $name is not set (see tools/check-game-sources.sh)"; exit 3; fi; done
source tools/compiler-env.sh >/dev/null
framework="$framework_reference_dir";build=artifacts/source-check;mkdir -p "$build"
cp "$ROSLYN_DIR"/*.dll "$build/"
"${compiler[@]}" -langversion:7.2 -nowarn:1701,1702 -out:"$build/GameSourceCheck.exe" "-r:$build/Microsoft.CodeAnalysis.dll" "-r:$build/Microsoft.CodeAnalysis.CSharp.dll" "-r:$build/System.Collections.Immutable.dll" "-r:$framework/Facades/netstandard.dll" tools/GameSourceCheck.cs
refs=();for name in mscorlib System System.Core System.Xml System.Data System.Runtime.Serialization Facades/netstandard; do refs+=("-r:$framework/$name.dll"); done
for name in Core JSONSerialize Terrain AssetBundle IMGUI InputLegacy; do refs+=("-r:$UNITY_REFERENCE_DIR/UnityEngine.${name}Module.dll"); done
refs+=("-r:$HARMONY_DLL");libraries=()
for part in Core Server Persistence Protocol Generation Hosting; do
 "${compiler[@]}" "${common[@]}" -target:library "${libraries[@]}" -out:"$build/InfiniteWorld.$part.dll" InfiniteWorld.$part/*.cs;libraries+=("-r:$build/InfiniteWorld.$part.dll")
done
status=0
check() { # NAME ROLE FILES...
 local name="$1" role="$2";shift 2
 python3 tools/game-api-declarations.py "$role" > "$build/api-$role.cs"
 echo "== $name";mono "$build/GameSourceCheck.exe" "-api:$build/api-$role.cs" "${refs[@]}" "${libraries[@]}" "$@" | grep -v '^  not recorded' || status=1
}
terrain() { python3 - "$1" <<'P'
import re,sys
lists=re.findall(r'sources=\(([^)]*)\)',open('tools/build-terrain-experiment.sh').read());print(lists[0 if sys.argv[1]=='server' else 1])
P
}
sqlite="${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}"
check server-bridge server "-r:$sqlite" InfiniteWorld.Bridge/*.cs InfiniteWorld.Bridge.Server/*.cs InfiniteWorld.Admin.Core/*.cs
check client-bridge client InfiniteWorld.Bridge/*.cs InfiniteWorld.Bridge.Client/*.cs
check terrain-server server -d:IWE_TERRAIN_SERVER InfiniteWorld.Bridge/*.cs $(terrain server)
check terrain-client client -d:IWE_TERRAIN_CLIENT InfiniteWorld.Bridge/*.cs $(terrain client)
exit "$status"
