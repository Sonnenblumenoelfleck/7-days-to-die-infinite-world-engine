#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -out:artifacts/CheckWorldBuild.exe tools/CheckWorldBuild.cs
mono artifacts/CheckWorldBuild.exe artifacts/InfiniteWorld.Core.dll artifacts/mods/server/InfiniteWorldEngine/InfiniteWorld.Core.dll artifacts/mods/client/InfiniteWorldEngine/InfiniteWorld.Core.dll artifacts/InfiniteWorld.Generation.dll artifacts/mods/experiment/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/InfiniteWorld.Generation.dll
python3 - <<'PY'
import json,pathlib
packages=[pathlib.Path('artifacts/mods')/p/'IWE.Package.json' for p in ('server/InfiniteWorldEngine','client/InfiniteWorldEngine','experiment/ZZ_InfiniteWorldTerrain','experiment-client/ZZ_InfiniteWorldTerrain')]
builds={str(p):json.loads(p.read_text())['modBuild'] for p in packages}
if len(set(builds.values()))!=1:raise SystemExit('World creation build mismatch: package source builds differ; rebuild all roles and terrain together. '+str(builds))
# Equal packages can still all be older than the sources they are used with.
import subprocess,sys
current=subprocess.check_output([sys.executable,'tools/generate-build-identity.py','--print'],text=True).split()
build=next(iter(builds.values()))
if build not in current:raise SystemExit('World creation build mismatch: packages were built from older sources ('+build+', sources are '+current[0]+'). Run bash tools/prepare-ingame-test.sh; existing worlds stay on their own build.')
PY
