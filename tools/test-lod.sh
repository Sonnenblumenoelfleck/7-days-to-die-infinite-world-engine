#!/usr/bin/env bash
# Headless contracts of the distant landscape: geometry, seams, masks, water, forests,
# saved changes, tile store, structures, streaming and town layouts.
# Usage: tools/test-lod.sh [SEEDS] [PROFILES] [SECTIONS]   (space separated lists)
# Sections run as separate processes; IWE_TEST_JOBS limits them (default: cores-1, at most 5).
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/lod-tests
mkdir -p "$build"
rm -f "$build"/*.log
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/LodRenderingTests.exe" tools/LodRenderingTests.cs
jobs="${IWE_TEST_JOBS:-$(( $(nproc) > 6 ? 5 : $(nproc) > 2 ? $(nproc) - 1 : 1 ))}"
status=0
for profile in ${2:-natural-v1 balanced-v2}; do for seed in ${1:-414141 7}; do for section in ${3:-streaming driving geometry seams masks shade rivers forests impostors edits store structures cities ring}; do
    # Town districts exist only in natural worlds.
    [[ "$section" == cities && "$profile" != natural-v1 ]] || echo "$section $seed $profile"
done; done; done |
    xargs -P "$jobs" -L1 sh -c 'timeout 300 mono '"$build"'/LodRenderingTests.exe "$0" "$1" "$2" >'"$build"'/"$0-$1-$2.log" 2>&1 || { echo "FAIL section $0 $1 $2"; exit 1; }' || status=1
cat "$build"/*.log
exit "$status"
