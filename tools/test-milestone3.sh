#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
# Also in a fresh checkout, where nothing has been built yet.
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Hosting.dll InfiniteWorld.Hosting/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/InfiniteWorld.Protocol.dll InfiniteWorld.Protocol/*.cs
"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -r:artifacts/InfiniteWorld.Hosting.dll -r:artifacts/InfiniteWorld.Protocol.dll -r:artifacts/InfiniteWorld.Persistence.dll -r:artifacts/InfiniteWorld.Generation.dll "-r:${SQLITE_PROVIDER_DLL:-/usr/lib/mono/4.5/Mono.Data.Sqlite.dll}" -out:artifacts/InfiniteWorld.Milestone3Tests.exe InfiniteWorld.Milestone3Tests/*.cs
mono artifacts/InfiniteWorld.Milestone3Tests.exe
