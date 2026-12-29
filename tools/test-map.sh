#!/usr/bin/env bash
# World map window, minimap, spawn checks. No game, no GPU. Pictures: artifacts/map-tests/pictures/*.ppm
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/map-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/MapTests.exe" tools/MapTests.cs
export build;status=0;sections="window settings layout turning tiles picture spawns pipeline"
printf '%s\n' $sections | xargs -P "${IWE_TEST_JOBS:-4}" -I{} sh -c 'timeout 200 mono "$build/MapTests.exe" {} "$build/pictures" >"$build/{}.log" 2>&1 || exit 1' || status=1
for s in $sections; do cat "$build/$s.log"; done
python3 tools/test-native-view-ui.py 2>&1 | tail -1 || status=1
exit "$status"
