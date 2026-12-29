#!/usr/bin/env bash
# The code behind interfaces, found without Type.GetInterfaceMap (that call ends Mono 6.12 with SIGSEGV). No game files needed.
# With a dedicated server or client folder as argument: every interface method of the real game as well.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
work="$(mktemp -d)";trap 'rm -rf "$work"' EXIT;ulimit -c 0
# A process of its own for every part. Only exit code 0 is a success; a signal is named.
part(){ local name="$1" code=0;shift;"$@" >"$work/$name.log" 2>&1 || code=$?
 if (( code >= 128 ));then echo "FAIL $name: the process ended with signal $((code-128))";return 1;fi
 if (( code != 0 ));then echo "FAIL $name: exit code $code";head -20 "$work/$name.log";return 1;fi
 grep -E '^(PASS|INTERFACES)' "$work/$name.log" || true; }
if (part selftest bash -c 'kill -SEGV $$') >/dev/null 2>&1;then echo 'FAIL a crash is not noticed';exit 1;fi
"${compiler[@]}" "${common[@]}" -target:library -out:"$work/InfiniteWorld.Core.dll" InfiniteWorld.Core/*.cs
"${compiler[@]}" "${common[@]}" -target:library -out:"$work/Cases.dll" tools/compatibility-fixtures/Interfaces.cs
for tool in InterfaceTests InterfaceSurvey;do "${compiler[@]}" "${common[@]}" -r:"$work/InfiniteWorld.Core.dll" -out:"$work/$tool.exe" tools/$tool.cs;done
if grep -rnE '\.GetInterfaceMap\(' InfiniteWorld.*/ tools/GameCompatibility.cs --include=*.cs;then echo 'FAIL GetInterfaceMap is used again';exit 1;fi
failed=0
part cases mono "$work/InterfaceTests.exe" cases "$work/Cases.dll" || failed=1
for v in reference changed default added ambiguous missing;do mkdir "$work/$v";"${compiler[@]}" -langversion:7.2 "${common[@]:3}" -target:library "-define:${v^^}" -out:"$work/$v/Assembly-CSharp.dll" tools/compatibility-fixtures/DefaultCode.cs
 part "make-$v" mono "$work/InterfaceTests.exe" make "$work/$v/Assembly-CSharp.dll" "$v" || failed=1;done
part record mono "$work/InterfaceTests.exe" game "$work/reference" record "$work/contract" || failed=1
for v in changed default added ambiguous missing;do part "$v" mono "$work/InterfaceTests.exe" game "$work/$v" "$v" "$work/contract" || failed=1;done
if (( $# ));then
 managed="$(realpath "$1"/7DaysToDie*_Data/Managed)"
 for f in Assembly-CSharp.dll UnityEngine.CoreModule.dll MemoryPack.dll;do part "game-$f" mono "$work/InterfaceSurvey.exe" "$managed" "$f" || failed=1;done
 # Only information: whether this Mono has the fault that the check avoids.
 code=0;(cd "$work";mono InterfaceSurvey.exe "$managed" Assembly-CSharp.dll compare >"$work/runtime.log" 2>&1) 2>/dev/null || code=$?
 if (( code >= 128 ));then echo 'NOTE Type.GetInterfaceMap crashes this Mono for this game; the check does not call it'
 elif (( code == 0 ));then echo "PASS same answers as Type.GetInterfaceMap: $(tail -1 "$work/runtime.log")"
 else echo 'FAIL other answers than Type.GetInterfaceMap';head -20 "$work/runtime.log";failed=1;fi
fi
(( failed == 0 )) && echo 'PASS interface code'
exit "$failed"
