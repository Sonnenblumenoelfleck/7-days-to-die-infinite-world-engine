# PP23: equipment systems, backups and migration

State: world-bound choice, backups, restore, migration engine and rollback are implemented and tested **with fixture files**. The classic system itself is
**not playable**: there is no item, slot, recipe, loot entry or trader offer in the game. It cannot be selected, and no direction can be migrated.

## The two systems

| | Modern / Vanilla (default) | Legacy / Classic |
|---|---|---|
| Armour | 4 places of the game, no place for legs | head, chest, hands, legs, feet |
| Clothing | the outfits of the game | eyes, shirt, overcoat; hats share the head place with helmets |
| Changed by IWE | nothing | not available yet |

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

## What is missing, and how to go on

The data recorded from the game hold no class for equipment, slots or armour items and no format of the player file. Guessing them would risk saves.
Run `bash tools/export-equipment-interfaces.sh` on the computer with the game. It writes `artifacts/equipment/members.txt` and `items.txt`. With them follow:
slots and character window, XML items with icons of the game, recipes, loot, traders, network and saving, a check of the mode when a client connects, and a
reader for player and container files. Until then `MODULES` and `READERS` in `equipment.py` and `WorldEquipment.ClassicAvailable` stay empty or false,
and everything that depends on them refuses.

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

- `tests/test_equipment.py`: 20 tests. Both directions, full backpack, offline player, damaged and unknown items, full disk, write errors, an error in each of
  seven steps, a killed process at eight points (two of them killed again during the rollback), failed target check, failed rollback, running server, double start.
- `tools/test-stability.sh equipment`: start lock, damaged choice, catalogue and wearing rules; the file is the same in C# and Python.
- `tools/test-dashboard-browser.py --part assistant`: the assistant in Firefox.

The migration tests use a stand-in format. **They prove the way of the data, not the reading of real player files, for which no reader exists.**
Backup and restore copy bytes and need no reader; their test with a real save is open (test plan 18).
