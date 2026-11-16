#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts/analysis/pp13
python3 - <<'PY'
from pathlib import Path
s=Path('InfiniteWorld.Terrain.Experiment/ProceduralDistantRenderer.cs').read_text()
s=s[s.index(' internal static class RadialTerrainBoundary'):s.rfind('\n}\n#endif')]
Path('artifacts/analysis/pp13/RadialBoundary.cs').write_text('using System;using System.Linq;using System.Collections.Generic;using UnityEngine;using InfiniteWorld.Generation;namespace InfiniteWorld.Terrain.Experiment{\n'+s+'\n}')
PY
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/TestRadialBoundary.exe tools/TestRadialBoundary.cs artifacts/analysis/pp13/RadialBoundary.cs
mono artifacts/TestRadialBoundary.exe
