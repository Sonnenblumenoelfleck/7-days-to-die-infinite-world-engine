# Traders and quests in generated worlds

State: planning and storage are tested without the game, registration and the choice of quest buildings in the real dedicated server. Dialogue, trade and
quests have **not** been played by a client.

## Traders

- The prefabs come from the installed game: `tools/trader_catalogue.py` reads them and writes them into the world's profile. No trader name or NPC id is fixed in the code.
- Traders are an option of **new** worlds. Existing worlds have no trader record and stay as they are.
- Options: `few`, `normal`, `many` (35, 65 or 100 % of the 4096-block cells try to place one), a trader near the start, quest places.
- A place must be level and dry, keep its distance to towns, buildings and rivers, and have an access track. Two traders are at least 1200 blocks apart.
- The result depends only on seed and profile, not on the order of requests.
- Dialogue, stock, prices, opening hours, protection and rewards are those of the game. They come from the original prefab and its trader area.

## Quests

IWE neither creates nor tracks quests. It offers planned buildings to the quest system of the game.

- Kinds (clear, fetch, restore power and so on) and tier are the tags of the original prefab. A building for a clear quest must have sleepers.
- For each trader up to 24 buildings of each tier within 2600 blocks are offered, nearest first.
- Choice, reservation, progress, tier and reward are saved by the game.

## In the running server

Checked with the code of the server b10 and `tools/test-native-server.sh --probe traders` ([native tests](docs/NATIVE_SERVER_TESTS.md)):

- IWE registers the trader area itself (`DynamicPrefabDecorator.AddTrader` with prefab size, protection and teleport volumes) and sends it to the clients with
  `NetPackageWorldAreas`. Protection ends at the edge of the building.
- `AddWorldPrefab` and `SetupTraders` read lists that the game fills at the start of a world only; places planned later are therefore entered one by one.
- When the set of quest buildings changes, the list that the game keeps for each trader is discarded, so that it is built again from the present places.
- Sleepers, triggers and walls of a building are stored with the save and look for their building while the game loads, before IWE has registered it. IWE
  connects them when it registers the building. Until December 2026 this step was missing: after a restart, buildings that had been visited before had no
  sleepers for quests and resets. The check uses the same building before and after the fix.
- Buildings are read from their files by one thread at a time (`NativePrefabs`). `Prefab.Load` uses shared buffers; parallel reading gave wrong or missing
  containers, doors and lights in earlier builds.
- The trader area gets its building directly from the registration. Before, the game thread could ask the registry a moment before the building was listed there;
  IWE then reported an error and tried again later. This came up once in six long native runs.

## Limits

- `ResetPOIS` is not patched; the reset for a quest is that of the game.
- The registry holds 2048 places, plus up to 6144 that a trader near a player may have offered for quests. Those are never displaced; the 16 most recent
  traders are stored in `quest-traders` beside the index and are offered again after a restart. With more than 16 visited traders the quest places of the
  oldest are ordinary places again and are found once the area is planned anew. Which quests are really active is known only to the game, not to IWE.

Tests: `tools/test-traders.sh`. In the game: [test plan](docs/INGAME_TEST_PLAN.md), section 12.
