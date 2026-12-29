#!/usr/bin/env bash
# Compatibility layer with simulated game updates. No game files needed; about 15 seconds.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
work="$(mktemp -d)";trap 'rm -rf "$work"' EXIT
fixtures=tools/compatibility-fixtures
"${compiler[@]}" "${common[@]}" -target:library -out:"$work/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -r:"$work/InfiniteWorld.Core.dll" -out:"$work/CompatibilityTests.exe" tools/CompatibilityTests.cs
"${compiler[@]}" "${common[@]}" -r:"$work/InfiniteWorld.Core.dll" -out:"$work/IWE.Compatibility.exe" tools/GameCompatibility.cs
game(){ local out="$work/$1";shift;mkdir -p "$out";local define=();for d in "$@";do define+=("-define:$d");done
 cp "$work/library/FixtureLibrary.dll" "$out/"
 "${compiler[@]}" -langversion:7.2 "-nowarn:414,649" "${common[@]:3}" -target:library -r:"$out/FixtureLibrary.dll" "${define[@]}" -out:"$out/Assembly-CSharp.dll" $fixtures/Game.cs; }
library(){ local out="$work/$1";shift;mkdir -p "$out";"${compiler[@]}" -langversion:7.2 "-nowarn:169,649,414" "${common[@]:3}" -target:library "$@" -out:"$out/FixtureLibrary.dll" $fixtures/Library.cs; }
mkdir "$work/library";mono "$work/CompatibilityTests.exe" library "$work/library"
game reference
# The same game file read in an environment with another base library gives the same print, or none at all if the method is not clear.
for other in other ambiguous static;do mkdir -p "$work/$other";cp "$work/reference/Assembly-CSharp.dll" "$work/$other/";done
library other -define:OTHER_LIBRARY;library ambiguous -define:OTHER_LIBRARY -define:AMBIGUOUS;library static -define:STATIC_LIBRARY
prints=();for place in reference other ambiguous static;do prints+=("$(mono "$work/CompatibilityTests.exe" print "$work/$place")");done
[[ "${prints[0]}" =~ ^[0-9a-f]{64}$ && "${prints[1]}" == "${prints[0]}" && "${prints[2]}" == unreadable && "${prints[3]}" == unreadable ]] || { echo "FAIL prints with another base library: ${prints[*]}";exit 1; }
echo 'PASS same print with another base library, none when unclear'
"${compiler[@]}" "${common[@]}" -target:library -r:"$work/reference/Assembly-CSharp.dll" -out:"$work/FixtureMod.dll" $fixtures/Mod.cs
modhash="$(sha256sum "$work/FixtureMod.dll")"
mono "$work/CompatibilityTests.exe" record "$work/reference" "$work/FixtureMod.dll" "$work/contract"
reference="$(sha256sum "$work/reference/Assembly-CSharp.dll" | cut -d' ' -f1)"
run(){ # NAME DEFINES EXPECTED COMPONENT EXECUTION
 local name="$1";read -ra defines <<<"$2"
 game "$name" "${defines[@]}" && mono "$work/CompatibilityTests.exe" case "$name" "$work/$name" "$work/FixtureMod.dll" "$work/contract" "$reference" "$3" "$4" "$5"; }
ok='Generation.Run=ok,Persistence.Run=ok,Map.Run=ok'
pids=();logs=()
start(){ while (( $(jobs -rp | wc -l) >= 4 ));do sleep .05;done; run "$@" >"$work/$1.log" 2>&1 & pids+=($!);logs+=("$work/$1.log"); }
start build11 "BUILD11" CompatibleCandidate - "$ok"
start rebuilt "BUILD11 REBUILT" CompatibleCandidate - "$ok"
start major4 "MAJOR4 REBUILT" CompatibleCandidate+approval ModRuntime "$ok"
start removed "BUILD11 METHOD_REMOVED" Incompatible TerrainGeneration "$ok"
start parameters "BUILD11 METHOD_PARAMETERS" Incompatible TerrainGeneration "$ok"
start returns "BUILD11 METHOD_RETURN" Incompatible TerrainGeneration "$ok"
start static "BUILD11 METHOD_STATIC" Incompatible TerrainGeneration "$ok"
start body "BUILD11 BODY_CHANGED" Unknown TerrainGeneration "$ok"
start callee "BUILD11 CALLEE_CHANGED" CompatibleCandidate+approval TerrainGeneration "$ok"
start ui "BUILD11 UI_REMOVED REBUILT" PartiallyCompatible WorldMap 'Generation.Run=ok,Persistence.Run=ok,Map.Run=TypeLoadException'
start persistence "BUILD11 PERSISTENCE_CHANGED" Incompatible ChunkAccess 'Generation.Run=ok,Persistence.Run=MissingMethodException'
start saveformat "BUILD11 SAVE_FORMAT" CompatibleCandidate+approval ChunkAccess "$ok"
start fieldprivate "BUILD11 FIELD_PRIVATE" Incompatible TerrainGeneration 'Generation.Run=FieldAccessException,Persistence.Run=ok'
start fieldtype "BUILD11 FIELD_TYPE" Incompatible TerrainGeneration 'Generation.Run=MissingFieldException,Persistence.Run=ok'
start enumshift "BUILD11 ENUM_SHIFTED" Incompatible ChunkAccess "$ok"
start enumappend "BUILD11 ENUM_APPENDED" CompatibleCandidate - "$ok"
start abstract "BUILD11 ABSTRACT_ADDED" Incompatible - "$ok"
start virtual "BUILD11 VIRTUAL_REMOVED" Incompatible - "$ok"
start interface "BUILD11 INTERFACE_ADDED" Incompatible - "$ok"
start interfacesignature "BUILD11 INTERFACE_SIGNATURE" Unknown TerrainGeneration "$ok"
start implementation "BUILD11 IMPLEMENTATION_CHANGED" CompatibleCandidate+approval TerrainGeneration "$ok"
start implementationnew "BUILD11 IMPLEMENTATION_ADDED" CompatibleCandidate+approval TerrainGeneration "$ok"
start abstractcode "BUILD11 ABSTRACT_NOW_CODE" CompatibleCandidate+approval TerrainGeneration "$ok"
start virtualcode "BUILD11 VIRTUAL_CODE" CompatibleCandidate+approval TerrainGeneration "$ok"
start genericcode "BUILD11 GENERIC_CODE" CompatibleCandidate+approval TerrainGeneration "$ok"
failed=0
for i in "${!pids[@]}";do wait "${pids[$i]}" || failed=1;cat "${logs[$i]}";done
[[ "$(sha256sum "$work/FixtureMod.dll")" == "$modhash" ]] || { echo 'FAIL mod file changed';failed=1; }
bash tools/test-interface-code.sh || failed=1
python3 tools/test-compatibility-sources.py "$work" || failed=1
(( failed == 0 )) && echo "PASS compatibility: ${#pids[@]} simulated game updates with one unchanged mod file"
exit "$failed"
