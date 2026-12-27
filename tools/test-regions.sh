#!/usr/bin/env bash
# Region character of natural-v1, without the game. Usage: tools/test-regions.sh [SECTIONS]
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/region-tests;mkdir -p "$build";sections="${1:-roads marks roads2 marks2 golden towns1 towns2 towns3 order contract speed}"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/RegionTests.exe" tools/RegionTests.cs
export build;status=0
printf '%s\n' $sections | xargs -P "${IWE_TEST_JOBS:-4}" -I{} sh -c 'timeout 280 mono "$build/RegionTests.exe" {} >"$build/{}.log" 2>&1 || exit 1' || status=1
for s in $sections; do cat "$build/$s.log"; done
exit "$status"
