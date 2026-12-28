#!/usr/bin/env bash
# The exporter for the equipment of the game, with a small library made here. It does not prove that the names exist in the game.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/compiler-env.sh >/dev/null
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
game="$work/game"; mkdir -p "$game/7DaysToDie_Data/Managed" "$game/Data/Config/XUi" "$work/save/Player" "$work/save/Region" "$work/repo/config"
cat >"$work/game.cs" <<'CS'
public enum EquipmentSlots{Head,Chest,ClothingHead=8,Count=13}
public class Equipment{public const int CurrentSaveVersion=4;public static bool Armor(EquipmentSlots s){try{return s<EquipmentSlots.ClothingHead;}finally{System.Console.WriteLine("a\nmethod b");}}}
public class Unrelated{public int Slots(){return new Inner().Get((EquipmentSlots)2)?1:0;}public int Nothing(){return 5;}class Inner{public bool Get(EquipmentSlots s){return Equipment.Armor(s);}}}
public class Chunk{public void load(){}public void other(){}}
CS
"${compiler[@]}" "${common[@]}" -target:library -out:"$game/7DaysToDie_Data/Managed/Assembly-CSharp.dll" "$work/game.cs"
printf '<items><item name="armorA"><property name="EquipSlot" value="Head"/></item><item name="stone"/></items>' >"$game/Data/Config/items.xml"
printf '<windows/>' >"$game/Data/Config/XUi/windows.xml"
printf player >"$work/save/Player/EOS_secret.ttp"; printf region >"$work/save/Region/r.0.0.7rg"
cp -r tools "$work/repo/"; out="$work/repo/artifacts/equipment"
run(){ CLIENT_DIR="$game" SERVER_DIR="" bash "$work/repo/tools/export-equipment-interfaces.sh" "$@" >"$work/log" 2>&1; }
run || { cat "$work/log"; exit 1; }
mkdir "$work/a"; tar -xzf "$out/iwe-equipment-export.tar.gz" -C "$work/a"; code="$work/a/code-client.txt"
has(){ grep -qF -- "$1" "$code" || { echo "FAIL: missing in export: $1"; exit 1; }; }
not(){ ! grep -qF -- "$1" "$code" || { echo "FAIL: not expected: $1"; exit 1; }; }
has 'EquipmentSlots ClothingHead = 8'; has 'CurrentSaveVersion = 4'; has 'Unrelated::Slots()'; has 'Unrelated/Inner::Get(EquipmentSlots)'; has 'Finally try='
has 'ldstr "a\nmethod b"'; has 'Chunk::load()'; not 'Unrelated::Nothing()'; not 'Chunk::other()'; has 'missing PlayerDataFile'
[[ $(grep -c '^method .*Equipment::Armor' "$code") == 1 ]] || { echo 'FAIL: method printed twice'; exit 1; }
[[ -f "$work/a/config/XUi/windows.xml" && ! -e "$work/a/save" ]] || { echo 'FAIL: settings or an unwanted save'; exit 1; }
run --save "$work/save"; tar -tzf "$out/iwe-equipment-export.tar.gz" >"$work/list"
grep -q 'save/Player/player-1.ttp' "$work/list" && grep -q 'save/Region/r.0.0.7rg' "$work/list" && ! grep -q secret "$work/list" || { echo 'FAIL: save'; exit 1; }
! run --save "$work" || { echo 'FAIL: folder without players accepted'; exit 1; }
[[ "$(find "$out" -name 'pack.*' | wc -l)" == 0 && "$(cat "$work/save/Player/EOS_secret.ttp")" == player ]] || { echo 'FAIL: leftovers or a changed save'; exit 1; }
echo 'PASS equipment export'
