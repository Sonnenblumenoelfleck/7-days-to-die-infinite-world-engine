#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/pp15
python3 - <<'PY'
from pathlib import Path
s=Path('InfiniteWorld.Terrain.Experiment/ProceduralDistantRenderer.cs').read_text()
s=s[s.index(' internal static class SquareTerrainBoundary'):s.rfind('\n}\n#endif')]
Path('artifacts/analysis/pp15/SquareBoundary.cs').write_text('using System;using System.Linq;using System.Collections.Generic;using UnityEngine;using InfiniteWorld.Generation;namespace InfiniteWorld.Terrain.Experiment{\n'+s+'\n}')
PY
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/TestSquareBoundary.exe tools/TestSquareBoundary.cs artifacts/analysis/pp15/SquareBoundary.cs
mono artifacts/TestSquareBoundary.exe

"${compiler[@]}" "${common[@]}" -target:library -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Server.dll -out:artifacts/analysis/pp15/InfiniteWorld.Generation.dll InfiniteWorld.Generation/*.cs
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/analysis/pp15/InfiniteWorld.Generation.dll -out:artifacts/analysis/pp15/TestSquarePlan.exe tools/TestSquarePlan.cs
MONO_PATH=artifacts mono artifacts/analysis/pp15/TestSquarePlan.exe
