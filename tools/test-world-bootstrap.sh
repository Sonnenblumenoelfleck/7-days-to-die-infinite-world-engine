#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
bash tools/build-world-bootstrap.sh
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -r:artifacts/InfiniteWorld.Server.dll -r:artifacts/InfiniteWorld.Persistence.dll -r:artifacts/InfiniteWorld.Hosting.dll -r:"${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" -out:artifacts/InfiniteWorld.BootstrapTests.exe InfiniteWorld.BootstrapTests/*.cs
mono artifacts/InfiniteWorld.BootstrapTests.exe
