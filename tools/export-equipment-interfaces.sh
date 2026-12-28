#!/usr/bin/env bash
# What the classic equipment module needs to know about the installed game. Run it on the computer with the game:
#   bash tools/export-equipment-interfaces.sh [--save SAVE_FOLDER]
# It reads only and writes one archive, artifacts/equipment/iwe-equipment-export.tar.gz: classes and instructions for equipment, items, containers
# and player files, the weather and region methods still open from earlier phases, and the settings of the game (Data/Config).
# --save adds players and regions of a stopped TEST world, the folder that contains "Player". It may contain player names and platform ids.
# The archive contains data of the game: for private use, never commit or publish it.
set -euo pipefail
cd "$(dirname "$0")/.."
save=""
while (($#)); do case "$1" in
 --save) [[ -d "${2:-}/Player" ]] || { echo "--save needs the folder of a save that contains Player/." >&2; exit 2; }; save="$2"; shift 2;;
 *) sed -n '2,8s/^# *//p' "$0" >&2; exit 2;;
esac; done
if [[ -f config/local.env ]]; then set -a; source config/local.env; set +a; fi
client="${CLIENT_DIR:-$HOME/.steam/debian-installation/steamapps/common/7 Days To Die}"
file="$client/7DaysToDie_Data/Managed/Assembly-CSharp.dll"; items="$client/Data/Config/items.xml"
for needed in "$file" "$items"; do [[ -f "$needed" ]] || { echo "Missing game file: $needed. Set CLIENT_DIR in config/local.env." >&2; exit 1; }; done
source tools/compiler-env.sh
cecil="${MONO_CECIL_DLL:-/usr/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll}"; out=artifacts/equipment
mkdir -p "$out"; pack="$(mktemp -d "$out/pack.XXXXXX")"; trap 'rm -rf "$pack"' EXIT
cp "$cecil" "$out/Mono.Cecil.dll"
for tool in ExportGameMembers ExportGameCode; do "${compiler[@]}" "${common[@]}" -r:"$out/Mono.Cecil.dll" -out:"$out/$tool.exe" "tools/$tool.cs"; done
# Which of these names exist is one of the questions; a missing one is written down and is no error.
mono "$out/ExportGameMembers.exe" "$file" 'Equipment*' 'ItemClassArmor*' ItemValue ItemStack ItemClass Inventory Bag PlayerDataFile 'NetPackagePlayerEquipment*' 'NetPackagePlayerInventory*' 'XUiC_Equipment*' 'XUiC_Character*' 'SlotCosmetic*' > "$pack/members.txt" || [[ $? == 1 ]]
wanted=(
 # Places, armour value, warmth, broken pieces, what others see
 'Equipment*' 'ItemClassArmor*' '@Equipment' '@EquipmentSlots' '@EquipmentSlotType' '@ItemClassArmor' SDCSUtils PassiveEffects MinEventTypes EnumDamageTypes
 # Window and mouse
 'XUiC_Equipment*' 'XUiC_Character*' XUiM_PlayerEquipment
 # Items and how they are stored and sent
 ItemValue ItemStack ItemStackGrid ItemClass Inventory Bag TypedMetadataValue StreamModeRead StreamModeWrite 'PooledBinary*' MemoryPools NetPackageDirection
 PlayerDataFile PlayerMetaInfo EntityCreationData CraftingData '@PlayerDataFile' 'NetPackagePlayerEquipment*' 'NetPackagePlayerInventory*' 'NetPackagePlayerData*'
 # Everything in a world that can hold a piece of armour
 'TileEntity*' 'TEFeature*' EntityVehicle EntityBackpack EntityLootContainer EntityItem EntityDrone EntityTrader 'TraderData*' Chunk::load Chunk::save Chunk::read Chunk::write
 # Settings: reading, mods, sending to clients
 WorldStaticData ItemClassesFromXml ItemModificationsFromXml RecipesFromXml LootFromXml TradersFromXml ProgressionFromXml XmlPatcher ModManager Mod
 # Open from earlier phases: PP20, PP22 and the lock while a region is read
 World::AdjustBoundsForPlayers World::GetWorldExtent World::SpawnEntityInWorld AIDirectorHordeComponent::FindOnGroundPos EntityVehicle::CheckPosition WaterSimulationNative::IsChunkInWorldBounds
 'WeatherManager*' 'RegionFile*' ChunkSnapshotUtil '@ChunkSnapshotUtil'
)
code(){ mono "$out/ExportGameCode.exe" "$1" "${wanted[@]}" > "$2" || [[ $? == 1 ]]; echo "$(grep -c '^method ' "$2") methods, $(grep -c '^missing ' "$2" || true) names not found: $1"; }
code "$file" "$pack/code-client.txt"
server="${SERVER_DIR:+$SERVER_DIR/7DaysToDieServer_Data/Managed/Assembly-CSharp.dll}"
if [[ -n "$server" && -f "$server" ]]; then code "$server" "$pack/code-server.txt"; else echo "No dedicated server found (SERVER_DIR); only the client is exported."; fi
python3 - "$client" "$pack" "$file" "$save" <<'PY'
import hashlib,pathlib,shutil,sys,xml.etree.ElementTree as E
client,pack,assembly,save=pathlib.Path(sys.argv[1]),pathlib.Path(sys.argv[2]),pathlib.Path(sys.argv[3]),sys.argv[4]
rows=['assembly sha256 '+hashlib.sha256(assembly.read_bytes()).hexdigest()];config=client/'Data/Config'
for item in E.parse(config/'items.xml').getroot().iter('item'):
 own={p.get('name'):p.get('value') for p in item.iter('property') if p.get('name')};name=item.get('name','')
 if 'armor' in (own.get('Class') or '').lower() or 'EquipSlot' in own or 'armor' in name.lower() or 'armor' in (own.get('Tags') or '').lower():rows.append('item '+name+' extends='+str(own.get('Extends'))+' class='+str(own.get('Class'))+' slot='+str(own.get('EquipSlot'))+' properties='+','.join(sorted(own)))
(pack/'items.txt').write_text('\n'.join(rows)+'\n',encoding='utf-8');print(str(len(rows)-1)+' armour and clothing items')
count=0
for source in sorted(config.rglob('*')):
 if source.is_file() and source.suffix.lower() in('.xml','.txt','.csv'):
  target=pack/'config'/source.relative_to(config);target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,target);count+=1
print(str(count)+' settings files')
# Names only: which pictures and bundles the game has, not their content.
(pack/'files.txt').write_text('\n'.join(p.relative_to(client).as_posix() for p in sorted((client/'Data').rglob('*')) if p.is_file())+'\n',encoding='utf-8')
if save:
 save=pathlib.Path(save);players=sorted((save/'Player').glob('*.ttp'));regions=sorted((save/'Region').glob('*.7rg'),key=lambda p:p.stat().st_size);(pack/'save/Player').mkdir(parents=True);(pack/'save/Region').mkdir()
 for i,p in enumerate(players,1):shutil.copyfile(p,pack/'save/Player'/('player-%d.ttp'%i))
 left=60<<20;taken=0
 for p in regions:
  if p.stat().st_size>left:break
  shutil.copyfile(p,pack/'save/Region'/p.name);left-=p.stat().st_size;taken+=1
 print('%d players, %d of %d regions'%(len(players),taken,len(regions)))
PY
tar -czf "$out/iwe-equipment-export.tar.gz.new" -C "$pack" .
mv "$out/iwe-equipment-export.tar.gz.new" "$out/iwe-equipment-export.tar.gz"
echo "Written: $PWD/$out/iwe-equipment-export.tar.gz ($(du -h "$out/iwe-equipment-export.tar.gz" | cut -f1))"
