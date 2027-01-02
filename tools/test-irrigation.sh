#!/usr/bin/env bash
# Rain, moisture, species and water networks without the game. Without a name all parts run, several at the same time.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build=artifacts/irrigation-tests;mkdir -p "$build"
"${compiler[@]}" "${common[@]}" -optimize+ -target:library -out:"$build/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -optimize+ -r:"$build/InfiniteWorld.Core.dll" -out:"$build/IrrigationTests.exe" tools/IrrigationTests.cs
if [ $# -gt 0 ]; then exec timeout 300 mono "$build/IrrigationTests.exe" "$@"; fi
# The measurements come last and alone, so that the others do not disturb them.
printf '%s\n' curve weather roofs species sprinklers pipes tanks sources storage | xargs -P "${IWE_TEST_JOBS:-4}" -I{} timeout 300 mono "$build/IrrigationTests.exe" {}
timeout 300 mono "$build/IrrigationTests.exe" cost
timeout 300 mono "$build/IrrigationTests.exe" everything
echo "PASS irrigation, all parts"
