#!/usr/bin/env bash
# Fault injection without the game. Usage: tools/test-stability.sh [SECTIONS]
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
build="${IWE_STABILITY_BUILD:-artifacts/stability-tests}"
sqlite="${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}"
mkdir -p "$build"
refs=()
for part in Core Server Persistence Protocol Generation Hosting; do
    "${compiler[@]}" "${common[@]}" -optimize+ -target:library "${refs[@]}" -out:"$build/InfiniteWorld.$part.dll" InfiniteWorld.$part/*.cs
    refs+=("-r:$build/InfiniteWorld.$part.dll")
done
"${compiler[@]}" "${common[@]}" -optimize+ "${refs[@]}" "-r:$sqlite" -out:"$build/StabilityTests.exe" tools/StabilityTests.cs
export build status=0
run() {
    # The kernel limit stands in for a full disk; without the trap it would end the process.
    if [[ "$1" == disklimit ]]; then trap '' XFSZ; ulimit -f 1024; fi
    timeout 180 mono "$build/StabilityTests.exe" "$1" || { echo "FAIL section $1"; return 1; }
}
export -f run
printf '%s\n' ${1:-faults ledger teleport regions files database network lod disklimit runtime kill store native equipment caches} | xargs -P "${IWE_TEST_JOBS:-3}" -I{} bash -c 'run {}' || status=1
python3 tools/test-server-supervisor.py || status=1
exit "$status"
