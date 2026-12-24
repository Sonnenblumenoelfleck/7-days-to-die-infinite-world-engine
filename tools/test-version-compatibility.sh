#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
cecil="${MONO_CECIL_DLL:-/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll}"
"${compiler[@]}" "${common[@]}" -r:"$cecil" -out:artifacts/ExportGameMethods.exe tools/ExportGameMethods.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Protocol.dll -out:artifacts/InfiniteWorld.VersionTests.exe InfiniteWorld.VersionTests/*.cs
mono artifacts/InfiniteWorld.VersionTests.exe
python3 tools/test-version-compatibility.py
