# Infinite World Engine (IWE)

Infinite World Engine is a server and client mod for **7 Days to Die** that replaces the
finite map with deterministic terrain generated on demand. Players can walk past the original
map border: chunks, distant terrain, rivers, roads, towns and POIs are all derived from the same
world seed and settings.

| | |
|---|---|
| **Current milestone** | [Playable Preview 15](M8_PLAYABLE_PREVIEW_15.md) (mods-only multiplayer client, package 0.15.0) |
| **Target game** | 7 Days to Die **V3.4.0 b10** (reviewed build; others are examined at start) |
| **Tested platform** | Linux, OpenGL; Vulkan through a private AMDVLK setup is diagnostic only |
| **Maturity** | Development preview, not a finished release |
| **EAC** | Must be **off** on server and client |

> "Infinite" describes the IWE world model, which uses 64-bit coordinates. The game itself still
> addresses chunks with signed 16-bit numbers, so the reachable area is currently about
> **±524,288 blocks** on X and Z. See [Known limitations](#known-limitations).

## Current state of development

As of 2 January 2027, branch `integration/farming-5`, which adds four [feature branches](docs/FARMING_5.md) to [Farming 4.0](docs/FARMING_4.md), on top of `natural-worldgen-lod-stability`. This is newer than the last package, Preview 15.

| Area | State | Seen in the game client? |
|---|---|---|
| [View distance](M8_LOD_REWORK.md#same-distance-at-every-angle-near-native-first-level) | Land ends at the chosen distance in every direction, up to 16 km. Fog is measured by distance, no longer by camera depth. | The version before was played once and looked clearly better, but showed more land at the edge of the picture. The correction has not been seen yet. |
| [First level behind the loaded chunks](M8_LOD_REWORK.md#first-level-behind-the-loaded-chunks) | Ground, buildings, windows and water come from the mesh generator of the game, trees are its solid models. Width 32 to 176 blocks, option **Hinter Chunks**. | Not yet |
| [Hand-over of chunks](M8_LOD_REWORK.md#hand-over-between-loaded-chunks-and-distant-view) | Prepared before the game removes a chunk and swapped in the same picture. No soft crossfade. | Not yet with the new first level |
| [Server tests](docs/NATIVE_SERVER_TESTS.md) | The mod runs in the real dedicated server b10, with restart and all probes. One probe, the path search of a zombie, fails now and then; it did so before as well. | Server only |
| [Client performance](docs/PERFORMANCE.md) | The first level is built 4.2 to 4.5 times as fast at a new place, with bit-identical meshes. Handing meshes over costs the main thread 15 to 40 % of the time it did before. New: the workers run below the priority of the game and their number follows the reason why pictures are slow; near chunks are prepared ahead, so none is missing at 60 m/s with an empty cache. Single slow pictures became rarer but can still happen. Measured on the server without a graphics card. | Not yet. Frame rate, draw calls and graphics memory have never been measured; [`tools/client-benchmark.py`](docs/PERFORMANCE.md#measuring-on-a-computer-with-a-graphics-card) does that on a real PC |
| [Seasonal farming and greenhouses](docs/SEASONS_FARMING.md) | New, off by default. Crops grow in the forest and rest in winter; elsewhere they need a closed room with heater or cooler and electricity. Works on the real server with real crops, without a player. | Not yet |
| [Plant light, heating networks, body temperature](docs/CLIMATE_SYSTEMS.md) | New, three switches, off by default. Lamps let crops grow slowly in closed rooms (31.25 % at the best temperature), [four grow lights](docs/CLIMATE_SYSTEMS.md#lamps) from 3 × 3 to 7 × 7 plants faster, also at night. Long or hard [frost](docs/SEASONS_FARMING.md#cold-and-frost) can kill plants, a cold night cannot. Boilers, pipes, pumps, valves, radiators, thermostats and air ducts heat and cool rooms; campfires and forges do too. Cold and heat act on players, a heated room protects. Works on the real server without a player. | Not yet |
| [Fuel still](docs/FUEL_STILL.md) | New station: 100 corn give 2,500 gas in five minutes, with a fire that burns only for work, and three module slots without effect so far. Work, storage, destruction and restart checked on the real server. | Not yet, the window neither |
| [Progress of a plant](docs/PLANT_PROGRESS.md) | New, off by default, in the options. Looking at a planted plant shows its real progress from seed to ripe, its growth factor and the reason if it stands still. Numbers checked on the real server. | Not yet |
| [Seeds of destroyed plants](docs/SEED_RETURN.md) | A growing plant that a player destroys gives back exactly the seed it came from, decided by the server, never twice. Ripe harvests are unchanged. All 31 stages checked on the real server. | Not yet |
| [Rain and irrigation](docs/IRRIGATION.md) | New, off by default. Three days without rain slow crops down to 75, then 50 and 25 %. Roofs keep rain away; pipes, pump, tanks, collector, intake and sprinklers water instead. Species table with a cactus of its own; yucca no longer grows in the open desert. Checked on the real server over a restart. | Not yet, models and texts neither |
| [Extreme weather](docs/EXTREME_WEATHER.md) | New, off by default: cold snap, heatwave, drought, heavy rain, blizzard, thunderstorm, fog, dust and toxic storm, with settings for each in the dashboard. They change the weather of the game itself and act on plants, rooms and body temperature. No storm damage of its own. Checked on the real server. | Not yet |
| [Blood moon plan](docs/BLOOD_MOON.md) | New: none, a fixed distance, or a random one with a shortest break; otherwise the plan of the game. The night itself stays that of the game. | Not yet |
| [Protection against worlds of a newer build](docs/WORLD_COMPATIBILITY.md) | New: a world with blocks or data this build does not know is refused before anything is opened or written. Builds before this one cannot be protected. | Server only |
| [Seasonal trees](docs/SEASONS_FARMING.md#seasonal-trees-experiment) | New experiment, off by default: autumn colours and bare oaks, the same at every distance. Only calculated and tested without a picture. No snow cover. | Not yet |

Keep a copy of your world: once one of the new blocks stands in it or new data is stored, [older builds cannot open it](docs/FARMING_5.md#before-you-open-a-world).

What a player still has to check is listed in the [in-game test plan](docs/INGAME_TEST_PLAN.md).

**Contents:** [Current state](#current-state-of-development) · [Features](#supported-features) · [Compatibility](#compatibility) ·
[Quick start](#quick-start) · [Dashboard](#dashboard) · [Code guide](#code-guide) ·
[Milestones](#milestones) · [Known limitations](#known-limitations) · [Documentation](#documentation)

## Supported features

- ✅ **Confirmed in game**: observed in a real session, according to the linked milestone report.
- 🟡 **Implemented**: code and automated or native tests exist, but in-game acceptance is incomplete.
- ❌ **Not supported** or not accepted yet.

### World and streaming

| Feature | Status | Details |
|---|---|---|
| Travel beyond the original map border, without border radiation | ✅ | [M6](M6_VALIDATION.md) |
| Persistent block changes outside the original border | ✅ | [M6](M6_VALIDATION.md) |
| Rejoining at a saved position outside the border | ✅ | [M7](M7_PLAYER_PERSISTENCE.md) |
| Standalone worlds with seed, world ID and locked generator profile | ✅ | [World format](IWE_WORLD_FORMAT.md) |
| Bootstrap sizes 1024, 2048 and 4096 | 🟡 | [Bootstrap](IWE_WORLD_BOOTSTRAP.md) |
| Travel beyond ±524,288 blocks | ❌ | [World virtualization](M6_WORLD_VIRTUALIZATION.md) |
| Migrating a world to a changed generator | ❌ | Create a new world instead |

### Terrain, biomes and vegetation

| Feature | Status | Details |
|---|---|---|
| Seamless terrain: plains, hills, highlands, mountains, valleys, gorges | ✅ | [M4A](MILESTONE_4A.md), [M7](M7_VALIDATION.md) |
| Five biomes: forest, desert, snow, wasteland, burnt | 🟡 | [Materials](M8_BIOME_MATERIALS.md) |
| Subsurface layers and five ores: iron, lead, coal, nitrate, oil | 🟡 | [M8A](M8_VALIDATION.md) |
| Native trees, plants and ground decoration | 🟡 | [PP10](M8_PLAYABLE_PREVIEW_10.md) |

### Water, roads and settlements

| Feature | Status | Details |
|---|---|---|
| Rivers and lakes with native, persistent water | ✅ | [PP14](M8_PLAYABLE_PREVIEW_14.md); shorelines still need visual work |
| Regional roads with terrain-aware routing | 🟡 | [PP5](M8_PLAYABLE_PREVIEW_5.md), [PP14](M8_PLAYABLE_PREVIEW_14.md) |
| Bridges | 🟡 | Visible in game; **driving across them is not accepted** ([PP14](M8_PLAYABLE_PREVIEW_14.md)) |
| Five settlement sizes, from hamlet to large city, with zones | 🟡 | [PP4](M8_PLAYABLE_PREVIEW_4.md), [PP5](M8_PLAYABLE_PREVIEW_5.md) |
| Original game POIs: 527 eligible prefabs in 2,108 rotation variants | 🟡 | [PP6](M8_PLAYABLE_PREVIEW_6.md) |
| Rural and wilderness POIs | 🟡 | [PP6](M8_PLAYABLE_PREVIEW_6.md), [PP10](M8_PLAYABLE_PREVIEW_10.md) |
| Native POI finder and difficulty display | ✅ | [PP4](M8_PLAYABLE_PREVIEW_4.md) |
| Organic (non-square) city outlines | ❌ | [PP14](M8_PLAYABLE_PREVIEW_14.md) |
| Traders of the game and quests to generated POIs, option of new worlds | 🟡 | [Traders and quests](M8_TRADERS_QUESTS.md); not yet tested in the game |
| Zombies, animals, sleepers and blood moons beyond the start area | 🟡 | [PP20](M8_PP20_GAMEPLAY.md); not yet tested in the game |
| Towns with regional character, three road classes, landmark places | 🟡 | [PP21](M8_PP21_REGIONS.md); new `natural-v1` worlds, not yet tested in the game |
| Quest resets in generated POIs | ❌ | Not accepted yet |

### Rendering and client

| Feature | Status | Details |
|---|---|---|
| Distant terrain (LOD), configurable from 1 to 16 km | ✅ | [M7 LOD](M7_LOD_V2.md), [PP9](M8_PLAYABLE_PREVIEW_9.md); not every radius was accepted |
| New distant landscape: forests to the horizon, tile cache | 🟡 | [LOD rework](M8_LOD_REWORK.md); played once, acceptance still open |
| Same view distance at every camera angle | 🟡 | [LOD rework](M8_LOD_REWORK.md#same-distance-at-every-angle-near-native-first-level); not yet tested in the game |
| Near-native first level: real block shapes and solid trees behind the loaded chunks | 🟡 | [LOD rework](M8_LOD_REWORK.md#first-level-behind-the-loaded-chunks); not yet tested in the game |
| Shadows of the distant landscape | 🟡 | [LOD rework](M8_LOD_REWORK.md#shadows) |
| Distant buildings, trees, water and bridges | 🟡 | [PP7](M8_PLAYABLE_PREVIEW_7.md), [PP8](M8_PLAYABLE_PREVIEW_8.md), [PP14](M8_PLAYABLE_PREVIEW_14.md) |
| LOD profiles: Performance, Balanced, Quality, Ultra, Custom | 🟡 | [Graphics settings](LOD_GRAPHICS_SETTINGS.md) |
| In-game map for generated terrain | 🟡 | [PP7](M8_PLAYABLE_PREVIEW_7.md), [PP10](M8_PLAYABLE_PREVIEW_10.md) |
| Radius of loaded chunks, 4 to 64, changed while playing | 🟡 | [Graphics settings](LOD_GRAPHICS_SETTINGS.md); the server decides, large values fill slowly |
| Round minimap, off by default | 🟡 | [Map and minimap](M8_MAP_MINIMAP.md); not yet tested in the game |
| Diagnostic HUD | 🟡 | [Shortcuts](#hud-shortcuts) |

### Multiplayer and administration

| Feature | Status | Details |
|---|---|---|
| Dedicated server with a mods-only client, one player, Linux/OpenGL | ✅ | [PP15](M8_PLAYABLE_PREVIEW_15.md) |
| Strict version, build and world handshake | ✅ | [Compatibility](VERSION_COMPATIBILITY.md) |
| Two or more simultaneous clients | ❌ | Not tested |
| Windows client | ❌ | Not tested |
| Dashboard: status, players, regions, chunks, performance, logs | 🟡 | [Dashboard guide](DASHBOARD.md) |
| Dashboard: create, preview, import, select and start worlds | 🟡 | [PP10](M8_PLAYABLE_PREVIEW_10.md) |
| Fault isolation, health state, crash records | 🟡 | [Stability](M8_STABILITY.md); not yet tested in the game |
| Optional seasons, switched in the dashboard without a restart | 🟡 | [PP22](M8_PP22_SEASONS.md); not yet tested in the game |
| Optional seasonal farming: biomes, frost, greenhouses with heaters, coolers and electricity | 🟡 | [Seasonal farming](docs/SEASONS_FARMING.md); works on the real server, not yet tested with a player |
| Optional plant light, heating and air networks, survival in cold and heat | 🟡 | [Climate systems](docs/CLIMATE_SYSTEMS.md); works on the real server, not yet tested with a player |
| Autumn colours and bare trees at every distance, off by default | 🟡 | [Experiment](docs/SEASONS_FARMING.md#seasonal-trees-experiment); never seen in the game |
| Dashboard: backups of stopped worlds, verified restore | 🟡 | [PP23](M8_PP23_EQUIPMENT.md); not yet tested with saves of the game |
| Classic equipment (Alpha 21 style) | ❌ | Rules and migration engine only, no items or slots in the game; [PP23](M8_PP23_EQUIPMENT.md) |
| Dashboard: player slots, save, restart and shutdown | 🟡 | [PP15](M8_PLAYABLE_PREVIEW_15.md) |
| Dashboard: permission levels and kick | 🟡 | [Dashboard guide](DASHBOARD.md) |
| Dashboard: ban, unban and teleport | ❌ | Disabled |

### World generation settings

There are 33 numeric settings, plus settlement size weights, a landscape profile (`balanced-v2`
or `highlands-v2`) and the bootstrap size. The experimental profile
[`natural-v1`](M8_NATURAL_WORLDGEN.md) adds four more settings; it is not yet tested in the game.

| Group | Settings |
|---|---|
| Hydrology | river density and size, lake frequency and size, large lakes, dry riverbeds |
| Terrain | height variation, mountain height and frequency, hill frequency, roughness, valley depth |
| Biomes | biome scale; weights for forest, snow, desert, burnt and wasteland |
| Vegetation | overall, tree, ground and decoration density; clustering; clearings |
| Settlements | city density, village frequency, urban density |
| POIs | wilderness and rural density, farm frequency, minimum spacing |
| Roads | road connectivity, access road frequency |

Ranges and defaults are in the [generation guide](InfiniteWorld.Generation/README.md#world-generation-settings).

## Compatibility

| Component | Requirement |
|---|---|
| Game | Built and reviewed for V3.4.0 b10. Another build starts only if every required game interface matches; it then counts as an untested candidate. |
| Server and client | Same game build, mod version, network format, world rules, generator and world profile |
| Anti-cheat | EAC off |
| Client packages | Bound to one server world; install the package made for that server |
| Build tools | Linux, Bash, Mono with `mcs`, Python 3 |
| Shader bundles | Python environment with UnityPy and lz4 |

After a game update, run `tools/check-game-version.sh server|client GAME_DIRECTORY` before opening a world. It names every
difference that matters. No version other than b10 has been examined yet, and this check itself still needs its first run in
the game. See [VERSION_COMPATIBILITY.md](VERSION_COMPATIBILITY.md).

## Quick start

### Join a server

Use the client package supplied by the server operator and follow the
[multiplayer client installation guide](docs/MULTIPLAYER_CLIENT_INSTALLATION.md). The first load
of a world can freeze the game for several minutes; about 260 seconds was measured in PP15.

### Build from source

```bash
cp config/local.env.example config/local.env
# Edit config/local.env: CLIENT_DIR, SERVER_DIR, FRAMEWORK_REFERENCE_DIR, SQLITE_PROVIDER_DLL
source config/local.env

bash tools/build.sh                    # core libraries and core tests
bash tools/build-mods.sh               # server and client bridge mods
bash tools/build-terrain-experiment.sh # terrain mod
bash tools/build-world-bootstrap.sh    # world creation tool
bash tools/build-world-manager.sh      # dashboard world tool
```

Useful variables are `IWE_BUILD_ROLE=server|client|both`, `IWE_RELEASE_BUILD=1` for a production
build, and `IWE_ASSET_PYTHON` for the Python environment that builds the shader bundles
(`bash tools/asset-python.sh` shows the one in use, or how to create it).

| Output under `artifacts/mods/` | Contents |
|---|---|
| `server/InfiniteWorldEngine`, `client/InfiniteWorldEngine` | Bridge mod |
| `experiment/ZZ_InfiniteWorldTerrain`, `experiment-client/ZZ_InfiniteWorldTerrain` | Terrain mod for server and client |

### Create and run a world

```bash
bash tools/start-dashboard.sh --set-password
bash tools/start-dashboard.sh          # http://127.0.0.1:8081
```

Create and select a world in the dashboard, then run each role in its own terminal:

```bash
bash tools/run-selected-world.sh check
bash tools/run-selected-world.sh server
bash tools/run-selected-world.sh client opengl   # or: vulkan
```

To package a client for other players:

```bash
bash tools/build-multiplayer-client.sh --server-root /path/to/prepared/server
```

### Test

```bash
# Full regression in a new snapshot; the directory must not exist and must be outside the repository
python3 tools/local-regression.py /path/to/new-directory
```

Individual suites include `tools/test-generation.sh`, `test-coherent.sh`, `test-hydrology.sh`,
`test-m7.sh`, `test-m8.sh`, `test-pp14-roads.sh`, `test-natural-worldgen.sh`, `test-lod.sh`, `test-stability.sh`,
`test-compatibility.sh`,
`test-server-streaming.sh`, `test-dashboard.sh` and, with Firefox, `python3 tools/test-dashboard-browser.py`.
With an installed dedicated server b10, `tools/test-native-server.sh` and `tools/test-dashboard-server.py` test the mod
[in the running server](docs/NATIVE_SERVER_TESTS.md), without a client.
`python3 tools/client-benchmark.py` measures a real client in a benchmark world, see [Client performance](docs/PERFORMANCE.md#measuring-on-a-computer-with-a-graphics-card).
World generation can be rendered and measured without the game with
[`tools/headless-worldgen.sh`](M8_NATURAL_WORLDGEN.md#headless-tools). Releases must also pass
`tools/test-production-policy.py`. Read [AGENTS.md](AGENTS.md) for the test and benchmark policy.

### HUD shortcuts

| Keys | Action |
|---|---|
| `Ctrl+F8` | Show or hide the HUD |
| `Ctrl+F9` | Write a JSON snapshot |
| `Ctrl+F10` | Change the detail level |
| `Ctrl+F11` | Toggle overlays |
| `Ctrl+F7` | Show or hide the hints about plants, heating and your body |
| `Page Up`, `Page Down` | Thermostat warmer or colder, valve open or shut, while you look at it |
| `Ctrl+F6` | Seasonal trees on or off (experiment) |

## Dashboard

The dashboard is a local web interface at `http://127.0.0.1:8081`. It accepts loopback connections
only and requires a password of at least 14 characters. Its interface is currently in German.

A restart saves the world, shuts the server down normally and never force-kills it. Slots can be set
from 1 to 64. That is an administrative range, not a tested player count; the game also disables
crossplay above 8. Internals are described in the
[dashboard code guide](InfiniteWorld.Admin.Server/README.md).

## Code guide

```mermaid
flowchart LR
  Core[Core: coordinates and contracts] --> Gen[Generation: pure world planning]
  Core --> Host[Server, Persistence, Hosting]
  Host --> Bridge[Bridge mod: guard and handshake]
  Gen --> Terrain[Terrain mod: chunks, LOD, map]
  Bridge --> Terrain
  Bridge <-->|signed files| Dash[Dashboard]
  Gen --> Dash
```

| Area | Directories | Guide |
|---|---|---|
| Coordinates, regions, storage, protocol | `InfiniteWorld.Core`, `.Server`, `.Persistence`, `.Hosting`, `.Protocol` | [Core](InfiniteWorld.Core/README.md) |
| World planning and LOD data | `InfiniteWorld.Generation`, `.Bootstrap` | [Generation](InfiniteWorld.Generation/README.md) |
| Game integration: chunks, water, POIs, rendering | `InfiniteWorld.Terrain.Experiment` | [Terrain mod](InfiniteWorld.Terrain.Experiment/README.md) |
| Mod entry points, version guard, handshake | `InfiniteWorld.Bridge`, `.Bridge.Client`, `.Bridge.Server` | [Bridge](InfiniteWorld.Bridge/README.md) |
| Web dashboard and admin channel | `InfiniteWorld.Admin.Server`, `.Admin.Core` | [Dashboard](InfiniteWorld.Admin.Server/README.md) |
| Build, test and diagnostic scripts | `tools` | [Tools](tools/README.md) (German, partly outdated) |
| Reviewed game builds and patch targets | `Compatibility` | [Version compatibility](VERSION_COMPATIBILITY.md) |
| Test suites | `InfiniteWorld.*Tests` | [Test](#test) |

## Milestones

Results are those recorded in the linked reports. Older reports describe the state at that time and
may be superseded by later ones. Many are in German.

### Foundation

| Milestone | Result | Reports |
|---|---|---|
| **M1** Core | Coordinates, regions, persistence and tests | [Architecture](ARCHITECTURE.md), [validation](VALIDATION.md) |
| **M2** Engine integration | Server and client mods, handshake | [Server](SERVER_INTEGRATION.md), [client](CLIENT_INTEGRATION.md) |
| **M3** Region link | Native chunks and players mapped to IWE regions | [Validation](MILESTONE_3_VALIDATION.md) |
| **3B/4** Native terrain | Analysis and first native terrain integration | [Generation validation](WORLD_GENERATION_VALIDATION.md), [integration](NATIVE_TERRAIN_INTEGRATION.md) |
| **4A** Coherent terrain | Continuous, deterministic landscapes | [Report](MILESTONE_4A.md) |
| **b10 port** | Move to V3.4.0 b10 with strict game profiles | [Migration](B10_MIGRATION.md) |
| **4B** Standalone worlds | Own world format and bootstrap | [Format](IWE_WORLD_FORMAT.md), [bootstrap](IWE_WORLD_BOOTSTRAP.md), [validation](IWE_WORLD_GENERATION_VALIDATION.md) |

### Beyond the map border

| Milestone | Result | Reports |
|---|---|---|
| **M5** World expansion | First terrain outside the native map | [Report](MILESTONE_5.md) |
| **M5B** Playable areas | Experimental corridor, superseded by M6 | [Validation](M5B_VALIDATION.md) |
| **M6** World virtualization | Free travel outside the border, persistent blocks | [Validation](M6_VALIDATION.md), [design](M6_WORLD_VIRTUALIZATION.md) |
| **M7** Distant terrain and persistence | Procedural LOD, rejoin outside the border | [Validation](M7_VALIDATION.md), [LOD](M7_LOD_V2.md), [persistence](M7_PLAYER_PERSISTENCE.md) |

### M8: a complete world

| Milestone | Result | Report |
|---|---|---|
| **M8A** | Biomes, surface materials and ores | [Validation](M8_VALIDATION.md) |
| **M8B–M8E** | Historical notes; delivered through the previews below | [Vegetation](M8B_VEGETATION.md), [hydrology](M8C_HYDROLOGY.md), [roads](M8D_ROADS.md), [settlements](M8E_SETTLEMENTS.md) |
| **Preview 1** | Streaming fix, native vegetation, first roads and huts | [PP1](M8_PLAYABLE_PREVIEW.md) |
| **Preview 2** | Player authorization and damage fix, HUD, LOD seams | [PP2](M8_PLAYABLE_PREVIEW_2.md) |
| **Preview 3** | Native material fix, first original POI | [PP3](M8_PLAYABLE_PREVIEW_3.md) |
| **Preview 4** | Settlements, original POIs, native POI finder | [PP4](M8_PLAYABLE_PREVIEW_4.md) |
| **Preview 5** | Correct prefab rotations, regional roads, settlement sizes | [PP5](M8_PLAYABLE_PREVIEW_5.md) |
| **Preview 6** | Full prefab catalog, rural POIs, dynamic POI list | [PP6](M8_PLAYABLE_PREVIEW_6.md) |
| **Preview 7** | Distant buildings, global map | [PP7](M8_PLAYABLE_PREVIEW_7.md) |
| **Preview 8** | Rotation and LOD fixes, distant trees | [PP8](M8_PLAYABLE_PREVIEW_8.md) |
| **Preview 9** | Refined distant materials, safer region reads | [PP9](M8_PLAYABLE_PREVIEW_9.md) |
| **Preview 10** | Vegetation catalog, wilderness POIs, dashboard world creation | [PP10](M8_PLAYABLE_PREVIEW_10.md), [world creation fix](M8_PP10_WORLD_CREATION_FIX.md), [Vulkan](M8_PP10_VULKAN_COMPATIBILITY.md), [fullscreen](M8_PP10_VULKAN_FULLSCREEN_FIX.md) |
| **Preview 11** | Faster LOD generation | [PP11](M8_PLAYABLE_PREVIEW_11.md) |
| **Preview 12** | Renderer buffer reuse, gameplay-first budgets | No separate report; see [PP13](M8_PLAYABLE_PREVIEW_13.md) |
| **Preview 13** | Native display settings, radial LOD boundary, private AMDVLK option | [PP13](M8_PLAYABLE_PREVIEW_13.md) |
| **Preview 14** | Rivers, lakes, bridges, terrain-aware roads; **acceptance still open** | [PP14](M8_PLAYABLE_PREVIEW_14.md) |
| **Preview 15** (current) | Server control in the dashboard, mods-only multiplayer client | [PP15](M8_PLAYABLE_PREVIEW_15.md) |

### Open work

These items follow from the open points in the reports; they are not a dated plan.

- Smooth bridge ramps and accept vehicle driving
- Accept the [`natural-v1` landscapes](M8_NATURAL_WORLDGEN.md) and the [new distant view](M8_LOD_REWORK.md)
  with the [in-game test plan](docs/INGAME_TEST_PLAN.md)
- Organic city outlines and road decoration
- Test two or more simultaneous clients, and Windows
- Accept sleepers, quests, traders and quest resets
- Bind the classic equipment system to the game's equipment classes ([PP23](M8_PP23_EQUIPMENT.md))
- Review the six patches of PP20 and the weather names of PP22 against the game
- Accept [plant light, heating and body temperature](docs/CLIMATE_SYSTEMS.md) in the game; water for plants is open
- Accept [farming, greenhouses and seasonal trees](docs/SEASONS_FARMING.md) in the game; snow cover is open
- Announce discovered landmarks
- Shorten the first world load and prove sustained frame rates
- Travel beyond the signed 16-bit chunk range

[ROADMAP.md](ROADMAP.md) contains the original plan, but ends at Preview 5.

## Known limitations

- **World size:** native chunk coordinates limit travel to blocks −524,288 to 524,287. Precision
  far from the origin is also limited by the engine's floating-point positions.
- **World upgrades:** a world is locked to its generator. Changing the generator requires a new world.
- **First load:** a cold load can block the game's main thread for minutes.
- **Performance:** no sustained 60 FPS claim is made. The first distant level has only been measured on the processor side, without a
  graphics card.
- **First distant level:** in places nobody has visited, containers, some furniture and trees on plots can change once when the chunk
  loads, because the game draws them by chance.
- **Visuals:** foliage can disappear at some camera angles. Wrong terrain tint was reported near
  X/Z ≤ −10,000 and remains deferred.
- **Vulkan:** fullscreen is unstable with the RADV driver. OpenGL is the accepted renderer.
- **Gameplay:** see the ❌ entries under [Supported features](#supported-features).

## Documentation

| Topic | Documents |
|---|---|
| Installation | [Multiplayer client](docs/MULTIPLAYER_CLIENT_INSTALLATION.md), [Ubuntu](INSTALLATION_UBUNTU.md), [client release build](CLIENT_RELEASE_BUILD.md) |
| Architecture | [Overview](ARCHITECTURE.md), [terrain](TERRAIN_GENERATION_ARCHITECTURE.md), [streaming](M6_STREAMING_ARCHITECTURE.md), [world generation](M8_WORLD_GENERATION_ARCHITECTURE.md) |
| World generation | [Overview](M8_WORLD_GENERATION.md), [hydrology](M8_HYDROLOGY.md), [roads](M8_ROAD_NETWORK.md), [settlements](M8_SETTLEMENTS.md), [vegetation](M8_VEGETATION.md) |
| Rendering | [LOD rework](M8_LOD_REWORK.md), [LOD architecture](M7_LOD_ARCHITECTURE.md), [LOD integration](M8_LOD_INTEGRATION.md), [graphics settings](LOD_GRAPHICS_SETTINGS.md) |
| Gameplay | [Traders and quests](M8_TRADERS_QUESTS.md), [map and minimap](M8_MAP_MINIMAP.md), [zombies, animals and AI](M8_PP20_GAMEPLAY.md), [regions, roads and landmarks](M8_PP21_REGIONS.md), [optional seasons](M8_PP22_SEASONS.md), [equipment, backups and migration](M8_PP23_EQUIPMENT.md), [dashboard layout](M8_PP24_DASHBOARD.md) |
| Tests | [In-game test plan](docs/INGAME_TEST_PLAN.md), [real dedicated server](docs/NATIVE_SERVER_TESTS.md), [stability audit](docs/STABILITY_AUDIT_2.md) |
| Game internals | [Engine analysis](ENGINE_ANALYSIS.md), [Harmony patches](HARMONY_PATCHES.md), [world boundary](WORLD_BOUNDARY_ANALYSIS_B10.md) |
| Game versions | [Compatibility and update check](VERSION_COMPATIBILITY.md) |
| Contributing | [Development and benchmark policy](AGENTS.md) |

Some reports refer to files under `artifacts/`. These are generated locally and are not part of
this source tree.

## License

This repository does not currently contain a license file. 7 Days to Die and its assets belong to
their respective owners.
