#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
server="${SERVER_DIR:-$HOME/7dtd-development/server}"
python3 tools/inspect_integration.py server "$server"
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
managed="$server/7DaysToDieServer_Data/Managed"
out=artifacts/mods/experiment/ZZ_InfiniteWorldTerrain
mkdir -p "$out"
"${compiler[@]}" -langversion:7.2 -warnaserror+ -target:library -nostdlib \
 "-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll" "-r:$managed/netstandard.dll" "-r:$managed/UnityEngine.CoreModule.dll" "-r:$managed/Assembly-CSharp.dll" \
 "-r:$server/Mods/0_TFP_Harmony/0Harmony.dll" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -r:artifacts/mods/server/InfiniteWorldEngine/InfiniteWorld.Bridge.dll \
 -out:"$out/InfiniteWorld.Terrain.Experiment.dll" InfiniteWorld.Terrain.Experiment/*.cs
cp artifacts/InfiniteWorld.Generation.dll "$out/"
cat > "$out/ModInfo.xml" <<'XML'
<xml><Name value="ZZ_InfiniteWorldTerrain"/><DisplayName value="IWE Terrain Experiment (isolated only)"/><Description value="Disabled unless explicitly enabled in a marked disposable world."/><Author value="IWE"/><Version value="0.1.0"/></xml>
XML
python3 tools/package_manifest.py write "$out"
