#!/usr/bin/env bash
# Square coverage of the distant view and the limits of the native view distance. No engine needed.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
out=artifacts/analysis/square;mkdir -p "$out"
"${compiler[@]}" "${common[@]}" -target:library -out:"$out/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:"$out/InfiniteWorld.Core.dll" -out:"$out/InfiniteWorld.Server.dll" InfiniteWorld.Server/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:"$out/InfiniteWorld.Core.dll" -r:"$out/InfiniteWorld.Server.dll" -out:"$out/InfiniteWorld.Generation.dll" InfiniteWorld.Generation/*.cs
for test in TestSquarePlan TestNativeViewBudget; do
 "${compiler[@]}" "${common[@]}" -r:"$out/InfiniteWorld.Core.dll" -r:"$out/InfiniteWorld.Generation.dll" -out:"$out/$test.exe" "tools/$test.cs"
 mono "$out/$test.exe"
done
