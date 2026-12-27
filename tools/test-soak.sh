#!/usr/bin/env bash
# Long run of the IWE server and client logic with simulated players. No game, network or GPU.
#   tools/test-soak.sh [SECONDS=60] [SEED=414141] [PLAYERS=16]     long run with faults, teleports and three restarts
#   tools/test-soak.sh scale [SEED]                                cost of one server pulse with 2 to 64 players
# The process may use at most IWE_SOAK_MEMORY_MB (default 3072) of address space for its heap.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build="${IWE_SOAK_BUILD:-artifacts/soak-tests}"
sqlite="${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}"
mkdir -p "$build"
refs=()
for part in Core Server Persistence Protocol Generation Hosting; do
    "${compiler[@]}" "${common[@]}" -optimize+ -target:library "${refs[@]}" -out:"$build/InfiniteWorld.$part.dll" InfiniteWorld.$part/*.cs
    refs+=("-r:$build/InfiniteWorld.$part.dll")
done
"${compiler[@]}" "${common[@]}" -optimize+ "${refs[@]}" "-r:$sqlite" -out:"$build/SoakTests.exe" tools/SoakTests.cs
export MONO_GC_PARAMS="max-heap-size=${IWE_SOAK_MEMORY_MB:-3072}m"
if [[ "${1:-}" == scale ]]; then exec mono "$build/SoakTests.exe" scale "${2:-414141}"; fi
seconds="${1:-60}"
exec timeout $((seconds + 180)) mono "$build/SoakTests.exe" soak "$seconds" "${2:-414141}" "${3:-16}"
