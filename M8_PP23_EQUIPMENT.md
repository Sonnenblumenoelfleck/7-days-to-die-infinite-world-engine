# PP23: equipment systems, backups and migration

State: world-bound choice, backups, restore, migration engine and rollback are implemented and tested **with fixture files**. The classic system exists as a
module of settings for one world and is checked in the real dedicated server b10. It is **experimental**: nobody has worn it in a client yet, and leg armour, glasses,
shirts and coats are not visible on the body. No direction can be migrated.

## The two systems

| | Modern / Vanilla (default) | Legacy / Classic |
|---|---|---|
| Armour | head, chest, hands, feet; no place for legs | head, chest, hands, legs, feet |
| Clothing | 4 places of the game: head, chest, hands, feet | eyes, shirt, overcoat; hats share the head place with helmets |
| Changed by IWE | nothing | settings of this one world, sent by its server |

The choice is made when a world is created and stored in `.iwe-equipment` beside the world, on server and client, with world id and checksum. It is not part of
the generator profile, so it changes no landscape. A world without the file is older and uses the modern system. A damaged file is never read as
"modern"; the world does not start. The hint about the classic system appears once per planned world.

## What exists of the classic system

`InfiniteWorld.Core/ClassicEquipment.cs` (`classic-equipment-v1`): 30 armour pieces (padded, leather, military, scrap, iron, steel) and 7 clothes with armour,
critical resistance, mobility, stamina, noise, durability, warmth, recipes, repair and scrap material, and the rules for wearing and exchanging pieces.
Sources: the pages "removed in version 1.0" of [7daystodie.wiki.gg](https://7daystodie.wiki.gg/).

Decisions of IWE where the sources say nothing:
- Values are known for the lowest and highest quality only; the four between are placed evenly.
- The values of a set are used for all five pieces. For scrap only helmet and chest could be compared.
- Item names are IWE's own (`iweClassic...`). Historic item ids, mod slots, trousers, face and accessory places were not documented and are not invented.
- A worn-out piece protects no more and keeps weight and noise. Unlock levels are known (padded and scrap 1/3/5/7/10, leather and iron 11/17/24/31/38,
  military and steel 39/48/57/66/75) but not used yet.

## What the game offers (V3.4.0 b10)

From `members.txt` and `items.txt` of the client, assembly `749676b9...`, the reviewed b10 client. These are names and signatures; what the methods do is not known yet.

- `EquipmentSlots` has 13 places: Head, Chest, Hands, Feet; BiomeBadge, BiomeBadge2 to 4; ClothingHead, ClothingChest, ClothingHands, ClothingFeet; Backpack.
  `EquipmentSlotType` separates Armor, BiomeGear and Clothing. An earlier version of this page said that the game has four places only. That was wrong.
- There is no place for legs, eyes or a second layer on the body.
- Armour, clothes and backpacks are all `ItemClassArmor` with `EquipSlot`. Of 266 exported items 60 use Head, 43 Chest, 34 Hands, 35 Feet and 14 a clothing place (`clothingHeadT1` to `clothingFeetT3`).
- Of the 37 classic pieces none is in the game under its old name.
- `Equipment.Write/Read` store the places and have a version of their own. The same data go into the player file (`PlayerDataFile.equipmentData`) and to other
  players (`NetPackagePlayerEquipment`, `NetPackagePlayerInventory`).

**IWE uses the places that exist and adds none.** The classic system needs eight places, and the game has eight for armour and clothing:

| Classic | Place of the game |
|---|---|
| head, chest, hands, feet | Head, Chest, Hands, Feet |
| eyes | ClothingHead |
| shirt | ClothingChest |
| overcoat | ClothingHands |
| legs | ClothingFeet |

Badges and backpack keep their places. Player file and network stay those of the game. The code of the server confirms the way: `Equipment` asks all 13 places for
protection, damage and wear, so a leg piece in a clothing place counts like any other. Items, recipes, loot and traders are sent from the server to its players.

## The module

`tools/ClassicEquipmentMod.cs` (built as `IWE.ClassicEquipment.exe`) writes the mod folder `ZY_IweClassicEquipment` from `ClassicEquipment.cs` and the installed game:

- 37 items with protection, critical resistance, mobility, stamina, noise, durability, warmth, waterproofing, 1 to 4 places for modifications, names in English and German;
- recipes with amounts by quality, repair material, loot (`groupAllArmor`) and trader groups. Outfits of the modern system are no longer made, found or sold in this
  world, but stay known to the game. The primitive outfit can still be made, because the first challenges ask for it;
- pictures and worn models are references to files of the installation. Nothing of the game is copied into the repository.

Every name it refers to must exist in the installation, otherwise nothing is written. `militaryArmorParts`, `steelArmorParts` and `militaryFiber` no longer exist;
the armour kit and leather of the game take their place. Unlock levels are not used: every recipe is known from the start.

The dashboard writes the module into the server of a world that was created with classic equipment, and only there. A seal (`IWE.ClassicEquipment`) holds the checksums.
A classic world does not start without the intact module, a modern world does not start with it. Existing worlds are not touched.

## Checked in the running server

`tools/test-native-server.sh --classic --probe equipment`, see [native tests](docs/NATIVE_SERVER_TESTS.md): all pieces are loaded, each full set protects by the planned value,
the leg piece counts, damage is reduced, durability by quality, recipes, loot, warmth of a coat, and storing and reading of quality, wear and modification.
The same probe runs in every modern world and checks that nothing classic is there.

## What is missing

- A client: pictures, visible models, character window, names, trade, crafting and repair by a player. [Test plan](docs/INGAME_TEST_PLAN.md).
- The reader for real player files, and with it migration: `READERS` in `equipment.py` is empty and both directions refuse.
  `tools/export-equipment-interfaces.sh --save WORLD` collects what is needed on the computer with the game. The archive may contain names and platform ids of players
  and is for private use; `artifacts/` is ignored by Git.
- A migration would also have to add or remove the module. It does not, and is closed for this reason too.

## Backups

A backup needs a stopped server; the game writes all player files when it stops. It copies byte by byte:

- `userdata/Saves`: all players, also those offline (inventory, belt, equipment, mods, dyes, attributes, buffs, progress), chunks with containers, vehicles
- `userdata/IWE`: databases, seasons, places, and `.iwe-equipment`

Not included: generated rasters, `serveradmin.xml`, the bridge keys and diagnostics. Restoring old rights would be a surprise. Because the files are
not interpreted, the backup does not depend on their format.

Place: `WorldStateDirectory/snapshots/<world>/<time>-<id>/` with `data/`, `manifest.json` (time, world, mode, game version, build, players, SHA-256 of each
file) and a checksum of the manifest. The copy has a temporary name until it is flushed, read back and compared, and until the world is unchanged. Free space is checked first.
Files are read-only. The dashboard has no function to delete them. Deleting `artifacts/dashboard` by hand deletes them.

## Migration

1. A lock `.iwe-maintenance` with the journal is written into the world. Dashboard, launcher script and the mod itself refuse to start the world while it exists.
2. Backup. Without a verified one nothing continues.
3. Check: counts from the real data. An unknown or damaged item, or an unknown mod in a piece of armour, stops the migration.
4. The new state is built **beside** the world. Pieces of the old system leave their places with mods and dyes for
   `userdata/IWE/EquipmentArchive/<backup>.json`. Nothing is translated into items of the other system. Everything else keeps its place and value.
5. Check: each item exists exactly once, in its old place or in the archive.
6. Whole folders change place by renaming; the old ones stay until the result has been checked again. Then the lock is removed.

On any error the backup is restored and compared with every checksum. If the process is killed, the lock stays; "Ursprünglichen Zustand wiederherstellen" in the
dashboard does the same and may itself be interrupted and repeated. An unreadable journal is not guessed.

An old backup is restored by a separate action with its own warning and the name of the world. The present state is backed up first.

## Tests

- `tests/test_equipment.py`: 21 tests. Both directions, full backpack, offline player, damaged and unknown items, full disk, write errors, an error in each of
  seven steps, a killed process at eight points (two of them killed again during the rollback), failed target check, failed rollback, running server, double start.
- `tools/test-stability.sh equipment`: start lock, damaged choice, catalogue and wearing rules; the file is the same in C# and Python.
- `tools/test-dashboard-browser.py --part assistant`: the assistant in Firefox.
- `tools/test-equipment-export.sh`: the export script with a small library made for the test.

The migration tests use a stand-in format. **They prove the way of the data, not the reading of real player files, for which no reader exists.**
Backup and restore copy bytes and need no reader; their test with a real save is open (test plan 18).
