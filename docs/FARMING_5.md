# Farming 5.0

Irrigation, extreme weather, a plan for blood moons, and protection against worlds of a newer build. Base: `integration/farming-4` at `d168871`.

| Branch | Content | Built on | Last commit |
|---|---|---|---|
| `feature/bloodmoon-scheduler` | [plan of the blood moon](BLOOD_MOON.md) | `integration/farming-4` | `b17d6e6` |
| `feature/world-compat-hardening` | [refuses worlds of a newer build](WORLD_COMPATIBILITY.md) | `feature/bloodmoon-scheduler` | `6692a81` |
| `feature/farming-irrigation-rain` | [rain, moisture, irrigation, species](IRRIGATION.md) | `feature/world-compat-hardening` | `5ec67c0` |
| `feature/extreme-weather-events` | [nine weather events](EXTREME_WEATHER.md) | `feature/farming-irrigation-rain` | `396f1b1` |
| `integration/farming-5` | all four, documentation, joint tests | the four commits above | its own head |

The branches stand on top of each other, they are not independent: the list of stored data, the small state files and the common part of the dashboard pages come from the
first two, and a drought only means something with the rain rules. Whoever takes one branch takes those before it. Nothing is merged into
`natural-worldgen-lod-stability` or `main`.

## Before you open a world

- **Keep a copy.** A world in which one of the new blocks stands or which has new IWE data cannot be opened with an older build. Builds from here on refuse it before anything is
  written; builds before that cannot be warned afterwards.
- Everything new is off in every world: irrigation, all nine events, the blood moon plan. Existing plants, progress and settings are taken over.
- Yucca no longer grows in the open desert, and snowberry no longer in the snow. Plants that stand there stay. This acts only with seasonal farming.
- Server and all clients need the same build.

## Checked

| What | How | Result |
|---|---|---|
| Rules without the game | `test-irrigation.sh`, `test-extreme-weather.sh`, `test-blood-moon.sh`, `test-world-features.sh`, and every older suite for farming, climate, seasons, map, streaming, regions, stability, dashboard | pass |
| Everything at once, as a model on one thread | 21,000 plants, 117 greenhouses, 10 networks, 300 sprinklers, 5 weather regions, 168 events of all 9 kinds, 16 simulated questioners, 4 seasons, 4 restarts | 1.3 ms a tick on average, worst 24 ms |
| Irrigation alone, as a model | 20,000 plants, 60 greenhouses, 10 networks, 400 sprinklers | 0.28 ms a tick on average, worst 5 ms |
| Dashboard | Firefox with fixture data: 15 pages, 10 window sizes, 5 zoom steps, forms, requests | pass |
| Dashboard and server together | signed interface to a running server, all five groups of settings, old revision refused, put back | pass |
| Real dedicated server V3.4.0 b10 | a world of Farming 4.0 with its blocks: 24 kinds of probes over restarts, see [table](NATIVE_SERVER_TESTS.md#farming-50-2-january-2027) | pass |
| World generation | 32 digests and the three mesh hashes | unchanged |

The sixteen questioners are questions to the model, not players. No player has joined, and **nothing of this was seen in the game client**: models, colours, texts, windows,
weather, sound, frame rate. What to look at there: [test plan](INGAME_TEST_PLAN.md#16g-blood-moon-plan), sections 16g to 16i.

## Found by the tests

- A storm of the game ordered by an event began only after the event, because the event had put off all storms at the same moment.
- The pump carried nothing, so pipes beside it fell down.
- Worlds whose identity file names no ID could not be started after the new check of saves.
