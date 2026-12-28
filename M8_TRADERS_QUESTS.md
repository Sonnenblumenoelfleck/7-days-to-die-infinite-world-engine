# Traders and quests in generated worlds

State: planning and storage are tested without the game. Members of the game are checked against recorded signatures. Dialogue, trade and quests have
**not** been played.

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

## Open points that only the game can answer

- The second argument of `AddWorldPrefab` and the behaviour of `SetupTraders` after the start of a world.
- `ResetPOIS` is not patched. Whether a quest reset fully restores a generated building is unknown.
- The registry holds 2048 places, plus up to 6144 that a trader near a player may have offered for quests. Those are never displaced; the 16 most recent
  traders are stored in `quest-traders` beside the index and are offered again after a restart. With more than 16 visited traders the quest places of the
  oldest are ordinary places again and are found once the area is planned anew. Which quests are really active is known only to the game, not to IWE.

Tests: `tools/test-traders.sh`. In the game: [test plan](docs/INGAME_TEST_PLAN.md), section 12.
