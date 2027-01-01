# Farming 4.0

Four branches with one topic each, from the same base `437cc25` (Seasons 3.0), and one branch that joins them.

| Branch | Content | Needs | Last commit |
|---|---|---|---|
| `feature/seasons-growlights-daynight` | [four grow lights, growth day and night](CLIMATE_SYSTEMS.md#lamps), [frost](SEASONS_FARMING.md#cold-and-frost) | base | `cd9131f` |
| `feature/biofuel-distillery` | [fuel still](FUEL_STILL.md) | base | `2a35ed6` |
| `feature/farming-growth-inspection` | [progress display](PLANT_PROGRESS.md) | `feature/seasons-growlights-daynight` at `cd9131f` | `f1c79d8` |
| `feature/farming-seed-recovery` | [seeds of destroyed plants](SEED_RETURN.md) | base | `d87034f` |
| `integration/farming-4` | all four | the four commits above | its own head |

Nothing is merged into `natural-worldgen-lod-stability` or `main`. To take only one part, merge its branch; `InfiniteWorld.Core/BuildIdentity.Generated.cs` conflicts every time and is made again with `python3 tools/generate-build-identity.py`.

## Before you open a world

- **Keep a copy.** A world in which one of the new blocks stands (grow lights I to IV, large generator, fuel still) cannot be opened with a build that does not know them, such as the base or another of the four branches. In a test the game then stopped while loading the electricity and never finished.
- If that has happened: stop the server, do not save again, and put back the copy. The game writes `power.dat` anew when it stops.
- Server and all clients need the same build; the version check refuses others.
- Files of farming progress from Seasons 3.0 are taken over. The way back needs the copy.

## Checked on the joined branch

- Real dedicated server V3.4.0 b10, one world: `grow-progress`, `still`, `seeds`, `grow-light`, `grow-frost` together over two starts; then the older probes for streaming, storage, traders, gameplay, seasons, farming, climate. All pass.
- 32 worldgen digests and the three mesh hashes are unchanged.
- No player and no graphics: windows, tab, texts, models, and two real players are [open](INGAME_TEST_PLAN.md#16c-plant-light-heating-and-body-temperature) (sections 16c to 16f).

## Found by joining the branches

- Growth is now added up in fixed quarters of an hour of the world. Before, the moment of a look could change the result by less than a tenth of a percent; that became visible with the progress display.
- A frozen plant is dead for the farming rules, but for the seeds still a growing plant: it gives back its seed.
