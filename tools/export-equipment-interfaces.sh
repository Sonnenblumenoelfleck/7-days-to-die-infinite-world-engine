#!/usr/bin/env bash
# What the classic equipment module needs to know about the installed game: classes for equipment, items and player files, and the names and
# property names of armour and clothing in items.xml. Run it on the computer with the game. Reads only; the result stays in artifacts/equipment.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f config/local.env ]]; then set -a; source config/local.env; set +a; fi
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
file="$client/7DaysToDie_Data/Managed/Assembly-CSharp.dll"; items="$client/Data/Config/items.xml"
for needed in "$file" "$items"; do [[ -f "$needed" ]] || { echo "Missing game file: $needed. Set CLIENT_DIR in config/local.env." >&2; exit 1; }; done
source tools/compiler-env.sh
cecil="${MONO_CECIL_DLL:-/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll}"; out=artifacts/equipment
mkdir -p "$out"
cp "$cecil" "$out/Mono.Cecil.dll"
"${compiler[@]}" "${common[@]}" -r:"$out/Mono.Cecil.dll" -out:"$out/ExportGameMembers.exe" tools/ExportGameMembers.cs
# Which of these names exist is one of the questions; a missing one is written down and is no error.
mono "$out/ExportGameMembers.exe" "$file" 'Equipment*' 'ItemClassArmor*' ItemValue ItemStack ItemClass Inventory Bag PlayerDataFile 'NetPackagePlayerEquipment*' 'NetPackagePlayerInventory*' 'XUiC_Equipment*' 'XUiC_Character*' 'SlotCosmetic*' > "$out/members.txt" || [[ $? == 1 ]]
python3 - "$items" "$out/items.txt" "$file" <<'PY'
import hashlib,pathlib,sys,xml.etree.ElementTree as E
rows=['assembly sha256 '+hashlib.sha256(pathlib.Path(sys.argv[3]).read_bytes()).hexdigest()]
for item in E.parse(sys.argv[1]).getroot().iter('item'):
 own={p.get('name'):p.get('value') for p in item.iter('property') if p.get('name')};name=item.get('name','')
 if 'armor' in (own.get('Class') or '').lower() or 'EquipSlot' in own or 'armor' in name.lower() or 'armor' in (own.get('Tags') or '').lower():rows.append('item '+name+' extends='+str(own.get('Extends'))+' class='+str(own.get('Class'))+' slot='+str(own.get('EquipSlot'))+' properties='+','.join(sorted(own)))
pathlib.Path(sys.argv[2]).write_text('\n'.join(rows)+'\n');print(str(len(rows)-1)+' armour and clothing items')
PY
echo "Written: $out/members.txt $out/items.txt"
