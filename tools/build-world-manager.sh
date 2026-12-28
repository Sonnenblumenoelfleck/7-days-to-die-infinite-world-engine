#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh
"${compiler[@]}" "${common[@]}" -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/IWE.Compatibility.exe tools/GameCompatibility.cs
"${compiler[@]}" "${common[@]}" "-r:$framework_reference_dir/System.Web.Extensions.dll" -r:artifacts/InfiniteWorld.Core.dll -r:artifacts/InfiniteWorld.Generation.dll -out:artifacts/IWE.WorldManager.exe tools/WorldManager.cs
"${compiler[@]}" "${common[@]}" "-r:$framework_reference_dir/System.Xml.dll" -r:artifacts/InfiniteWorld.Core.dll -out:artifacts/IWE.ClassicEquipment.exe tools/ClassicEquipmentMod.cs
