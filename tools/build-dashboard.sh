#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
mkdir -p artifacts
serialization=System.Runtime.Serialization
xml=System.Xml
if [[ -d "$framework_reference_dir" ]]; then serialization="$framework_reference_dir/System.Runtime.Serialization.dll"; xml="$framework_reference_dir/System.Xml.dll"; fi
"${compiler[@]}" "${common[@]}" -target:library "-r:$serialization" "-r:$xml" -out:artifacts/InfiniteWorld.Admin.Core.dll InfiniteWorld.Admin.Core/*.cs
"${compiler[@]}" "${common[@]}" "-r:$serialization" -r:artifacts/InfiniteWorld.Admin.Core.dll -out:artifacts/InfiniteWorld.Admin.Tests.exe InfiniteWorld.Admin.Tests/*.cs
python3 -m py_compile InfiniteWorld.Admin.Server/core.py InfiniteWorld.Admin.Server/server.py
