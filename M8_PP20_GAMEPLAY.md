# PP20: zombies, animals and AI in the endless world

State: recorded signatures match, rules are tested without the game. Six patches are **not reviewed** (no IL hash), and nothing has been played.

IWE has no zombie AI of its own. Biome spawns, sleepers, wandering hordes, blood moons, limits, path finding and despawn are those of the game.
What was missing was the world size: the game compared positions with the technical start area and refused places outside it.

| Function of the game | Change |
|---|---|
| `World.AdjustBoundsForPlayers` | Sees the playable range (±524,000) instead of the start area |
| `AIDirectorHordeComponent.FindOnGroundPos` | the same |
| `EntityVehicle.CheckPosition` | the same |
| `WaterSimulationNative.IsChunkInWorldBounds` | the same |
| `World.GetWorldExtent` | Gives the larger range only inside the four functions above; every other caller gets the real value |
| `World.SpawnEntityInWorld` | Server: checks the position of each enemy and animal |

The check at spawning refuses positions that are not numbers or outside the range, lifts a creature out of the ground, and moves a wild animal to a clearly better place nearby
(habitat from the landscape). It moves few animals: 4 of 150 samples in one landscape, none in another.
An error concerns one creature only and is reported.

Values in the health report: `spawnsEnemies`, `spawnsAnimals`, `spawnsRaised`, `spawnsRefused`, `animalsMovedToHabitat`, `animalsAbsentBySeason`.

If a patch cannot be installed, the log says `IWE_GAMEPLAY_UNAVAILABLE`; the world runs with the rules of the game.

Known risk: a refused creature is removed after the game created it. A caller that still uses it could fail; `IWE_FAULT` lines would show that.

Tests: habitats and spawn checks in `tools/test-map.sh`; signatures in `tools/test-compatibility-sources.py`.
