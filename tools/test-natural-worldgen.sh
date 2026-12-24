#!/usr/bin/env bash
# Contracts of natural-v1 and proof that release landscapes are unchanged.
# Sections run as separate processes; IWE_TEST_JOBS limits them (default: cores-1, at most 5).
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/natural-tests
mkdir -p "$build"
rm -f "$build"/*.log
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/NaturalWorldgenTests.exe" tools/NaturalWorldgenTests.cs
python3 tools/legacy-generator-contract.py verify
jobs="${IWE_TEST_JOBS:-$(( $(nproc) > 6 ? 5 : $(nproc) > 2 ? $(nproc) - 1 : 1 ))}"
status=0
for section in ${1:-world plants land water lod}; do for seed in 0 1 2; do echo "$section $seed"; done; done |
    xargs -P "$jobs" -L1 sh -c 'timeout 300 mono '"$build"'/NaturalWorldgenTests.exe "$0" "$1" >'"$build"'/"$0$1.log" 2>&1 || { echo "FAIL section $0 $1"; exit 1; }' || status=1
cat "$build"/*.log
exit "$status"
