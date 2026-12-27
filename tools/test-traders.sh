#!/usr/bin/env bash
# Planning of traders and quest targets, without the game. Usage: tools/test-traders.sh [SECTIONS]
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/trader-tests;mkdir -p "$build";sections="${1:-balanced highlands density natural far edge quests starter1 starter2 starter3 starter4 starter5 starter6 records contract activation}"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -out:"$build/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Server.dll" -out:"$build/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -r:"$build/InfiniteWorld.Generation.dll" -out:"$build/TraderTests.exe" tools/TraderTests.cs
export build;status=0
printf '%s\n' $sections | xargs -P "${IWE_TEST_JOBS:-$(( $(nproc) > 2 ? $(nproc) - 1 : 1 ))}" -I{} sh -c 'timeout 300 mono "$build/TraderTests.exe" tools/trader-fixtures/catalogue.txt {} >"$build/{}.log" 2>&1 || exit 1' || status=1
# Alone, because it measures time.
if [[ -z "${1:-}" ]]; then sections="$sections speed"; mono "$build/TraderTests.exe" tools/trader-fixtures/catalogue.txt speed >"$build/speed.log" 2>&1 || status=1; fi
python3 tools/test_trader_catalogue.py 2>&1 | tail -3 || status=1
for section in $sections; do cat "$build/$section.log"; done
exit "$status"
