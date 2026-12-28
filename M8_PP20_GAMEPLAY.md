# PP20: zombies, animals and AI in the endless world

State: the code of all six functions was read in the b10 server and fits. On a running dedicated server the patches work with real zombies and animals. The client code of
five of them is **not reviewed**, and nothing has been played.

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
(habitat from the landscape). It moves few animals: 4 of 150 samples in one landscape, none in another. If the place is not planned yet, for example
right after a restart, the animal stays where the game put it and a worker plans the place. Planning it at once would stop the server for seconds.
An error concerns one creature only and is reported.

Values in the health report: `spawnsEnemies`, `spawnsAnimals`, `spawnsRaised`, `spawnsRefused`, `animalsMovedToHabitat`, `animalsAbsentBySeason`.

If a patch cannot be installed, the log says `IWE_GAMEPLAY_UNAVAILABLE`; the world runs with the rules of the game.

A refused creature is removed after the game created it. The spawner has counted it by then, so IWE gives the count back; otherwise the biome would slowly stop producing animals.

Tested on the server without a client: positions 20,000 blocks out count as inside the world, creatures appear and stay on the ground, a zombie finds a path
and walks to a place it wants to look at, places that are not numbers are refused, water simulation and the blood moon calendar work. Without players the game itself switches light
and AI off; the test switches both on for its place ([native tests](docs/NATIVE_SERVER_TESTS.md)). Open without a client: chasing, hordes near players and the attack on a blood moon.

Tests: habitats and spawn checks in `tools/test-map.sh`; signatures in `tools/test-compatibility-sources.py`.
On the real server: `tools/test-native-server.sh --probe gameplay`.
