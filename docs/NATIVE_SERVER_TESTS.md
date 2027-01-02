# Tests in the real dedicated server

`tools/test-native-server.sh` starts the installed dedicated server V3.4.0 b10 with the IWE mods, checks functions while it runs, stops it the normal way and
starts it again with the same save. No player, no client and no other computer takes part, and no result here proves anything that a player sees.

```bash
tools/test-native-server.sh                                                        # new world, two starts, all probes
tools/test-native-server.sh --probe gameplay,traders --world NAME                  # some probes in a world of an earlier run
tools/test-native-server.sh --classic --probe equipment                            # world with classic equipment
tools/test-native-server.sh --probe streaming,storage,load --cycles 6 --load-seconds 180   # soak
tools/test-native-server.sh --strict --probe seasons                               # compares the reviewed game like an unknown version
tools/test-native-server.sh --timing                                               # names the functions behind long frames
python3 tools/test-dashboard-server.py                                             # dashboard with a real server
```

Needed: the dedicated server (default `~/7dtd-development/server-b10`), Mono with `mcs`, Python 3.

## What it does

- Everything lives in `~/7dtd-development/iwe-native`: a copy of the sources, their build, worlds, saves, logs and reports. Neither the repository nor the
  installation is changed. A successful run removes its world unless `--keep` is given; a failed run keeps world and logs.
- The compatibility check of IWE runs as for everybody: assembly hash, signatures and reviewed code.
- The server gets free ports, its own home folder and no connection to Steam or EOS. Only the process started by the script is ever stopped.
- PASS needs all of these: the start markers, every probe, no error of IWE, exit code 0 and the complete shutdown sequence. Everything else ends with FAIL and
  an exit code other than zero.
- The probes are in `tools/native-probe`. They load only in a folder that is marked as a test environment and are never part of a package.

## Probes

| Probe | Checked with the code of the game |
|---|---|
| `streaming` | Chunks at the start, in rivers, lakes, mountains, cities, on roads and at traders, at region borders, with negative and very large coordinates; terrain compared with the plan; unloading |
| `storage` | The own reader for region files against that of the game, byte by byte, and reading while the game loads and saves |
| `features` | The table that says where a block keeps its container, lock or sign: same answers as the game, and no error on four threads at once |
| `traders` | Trader building, area and protection, trader character, quest buildings by tier, reset of a quest building, leaving and coming back without duplicates |
| `gameplay` | Limits of the world, ground for hordes, water simulation, spawning, creatures in the ground, refused positions, AI task, path and steps of a zombie, day of the blood moon |
| `meshes` | Meshes of the first distant level against the ones of loaded chunks, at nine places; cost per chunk. No picture |
| `seasons` | Weather values of the server with and without seasons, the values for the clients, storage over a restart |
| `farm-biomes`, `farm-year`, `farm-house`, `farm-many` | Seasonal farming with real crops: each biome, a year, a greenhouse with generator, heater, missing wall and restart, 2,025 plants. The probe drives clock, scheduled blocks and generators |
| `grow-progress` | [Progress of a plant](PLANT_PROGRESS.md): seed to ripe over nights, lamp, power failure, winter, rules off, restart |
| `grow-light`, `grow-frost` | [Four grow lights](CLIMATE_SYSTEMS.md#lamps): lit places, watts, growth in the night; [frost](SEASONS_FARMING.md#cold-and-frost) on real crops, over a restart |
| `water` | [Rain and irrigation](IRRIGATION.md): real rain, the days after it, collector, tanks, pump with electricity, valve, cut and damaged pipes, glass roof, intake in a river, restart |
| `extreme` | [Extreme weather](EXTREME_WEATHER.md): all nine events in the weather of the game, their end, plants, conflicts, drought against the rain of the game, a storm of the game inside an event, restart, one year of the plan |
| `moon` | [Blood moon plan](BLOOD_MOON.md): every mode over many nights, a change during a blood moon, restart in the middle of one |
| `still` | [Fuel still](FUEL_STILL.md#tests): fire, work, full output, modules, destruction, 47 stations, restart |
| `seeds` | [Seeds of destroyed plants](SEED_RETURN.md#tests): all stages, double strikes, 25 at once, cases without a seed |
| `climate-light`, `climate-heat`, `climate-body`, `climate-shapes` | [Lamps, heating circuits, ducts, fires and body temperature](CLIMATE_SYSTEMS.md#tests) with real blocks, electricity and fuel; the ports of the pipe models. The probe drives clock and generators |
| `foliage` | Materials, textures and models of the trees as the installed game has them |
| `equipment` | Classic equipment: items, slots, protection, recipes. Without the option: unchanged game |
| `treasure` | The search of the game for the place of a treasure quest, directly after a restart: how long the server stands still |
| `mesh-files` | Files of finished meshes: restart, damage, wrong names, limits, six workers at once |
| `performance`, `performance-industrial`, `-stairs`, `-forest`, `-halves` | Only on request: times of the first distant level and hashes of its meshes, see [PERFORMANCE.md](PERFORMANCE.md) |
| `performance-calls` | Only on request: what single engine calls of the distant view cost (no graphics card) |
| `performance-client-tiles`, `-objects`, `-drive`, `-jumps`, `-workers` | Only on request: the real client classes for tiles, trees and near meshes, compiled into a test library and driven at 16, 30 and 60 m/s, over jumps and with 1, 2, 4 and 6 workers. There is no player, no picture and no graphics card; the times are main thread times only |
| `performance-client-scaling`, `-spikes`, `-profile`, `-control`, `-fast`, `-ways`, `-life` | Only on request: the same with a watcher for the memory of Mono (`gcwatch.c`, needs gcc): 1 to 6 workers, own threads against the pool of the runtime, where workers spend their time, no workers at all, 22 to 60 m/s with and without look-ahead, turns, thirteen stays. Run them alone, other work falsifies the times |
| `load` | Many far jumps with saving; chunks per second, waiting times, memory |

`moon`, `water` and `extreme` each leave something running for their check after the restart. Run each of them alone with `--cycles 2`; other probes move the clock by
months and would end it.

## What stands in for a player

- A chunk observer of the game makes it load chunks. It is no player: the player list stays empty.
- Without players the game lights no chunks, builds no collision meshes and lets no creature act. The probe lights the chunks around a test place with the
  functions of the game (`lightedByProbe`) and sets the AI activity of one zombie (`aiActivatedByProbe`), a value the game derives from the distance to the
  nearest player.
- Not covered: joining, chasing and attacks, blood moon attacks, hordes near players, dialogue, trade and quest progress, everything that is drawn.
  See the [ingame test plan](INGAME_TEST_PLAN.md).

## Results of 28 December 2026

Six cores, 12 GB, no player. Figures of this machine, not of a server with players.

| Test | Result |
|---|---|
| Soak: one world, six starts, about 33 minutes | PASS; no error of IWE; 2.5 to 2.7 GB; server frame P50 50 ms (its target), P95 57 to 84 ms |
| One start, 30 minutes of load, 953 far journeys, 14,628 buildings registered | PASS; 2.6 GB; managed memory 0.9 to 1.05 GB |
| The same before templates were shared | 4.7 GB, managed memory still growing at 1.6 GB; buildings read from files 14,450 times instead of 1,574 |
| Treasure search after a restart, 24 starts | PASS; 1.1 to 1.4 s once where nothing is planned, otherwise a few ms |
| The same before planning stopped waiting for helpers that had not started | 4 of 17 starts stood still for 31 to 43 s |

## Seasonal farming, 1 January 2027

| Test | Result |
|---|---|
| All standard probes, first start | PASS, except two farming probes that disturbed each other: one levelled the field that another kept for the restart. Since then each has its own place |
| `farm-biomes`, `farm-year`, `farm-house`, `farm-many`, two starts | PASS; 2,025 of 2,025 plants there after the restart |
| Mesh hashes industrial, stairs, forest | unchanged |
| Dashboard with the real server, farming rules over the bridge | PASS |

The second start of the full list was cut off by the time limit of the run after 12 passed probes; the four farming probes were then run alone.

## Plant light, heating, body temperature, 1 January 2027

| Test | Result |
|---|---|
| `still`, two starts | PASS |
| `grow-light`, `grow-frost`, `grow-progress`, two starts | PASS |
| `seeds` | PASS |
| `climate-light`, `climate-heat`, `climate-body`, two starts | PASS, values in [climate systems](CLIMATE_SYSTEMS.md#tests) |
| Unlocks, buffs, recipes and blocks as the game loaded them | present |
| Dashboard with the real server, climate switches over the bridge | PASS |
| `farm-*`, `seasons`, `foliage`, `gameplay`, `traders` with the climate switches on, two starts | PASS; a room kept its 18 °C over the restart |
| Mesh hashes industrial, stairs, forest; 32 landscape digests | unchanged |

Found by these runs and corrected: pipes and ducts carried nothing and a free run would have fallen; a thermostat missed its moment after long pauses of the server.

## Farming 5.0, 2 January 2027

World of Farming 4.0 with its blocks, opened with the new build; its plants and blocks were still there.

| Test | Result |
|---|---|
| `water`, two starts | PASS. Rain 4.5 mm an hour; 1 / 0.75 / 0.5 / 0.25 after 2.9 / 3.1 / 4.1 / 5.1 days; tank 200 litres before and after the restart |
| `extreme`, three starts | PASS. All nine events at the planned values; after the restart the same events went on; 19 events in one year of 28 days with everything switched on |
| `moon`, two starts | PASS |
| `streaming`, `storage`, `features`, `traders`, `gameplay`, `seasons`, `meshes`, `mesh-files`, `still`, `seeds`, `grow-*`, `farm-many`, `climate-heat`, `climate-body`, `climate-shapes`, two starts | PASS |
| `farm-biomes`, `farm-year`, `farm-house`, `climate-light`, two starts | PASS, run again after a correction of the probes, see below |
| Mesh hashes industrial, stairs, forest; 32 landscape digests | unchanged |
| Dashboard with the real server: farming, climate, irrigation, blood moon, extreme weather | PASS |
| A world with data of a newer build, three cases | refused, save unchanged byte for byte |

In the first full run probes disturbed each other: in the second start the older ones ran in the cold snap and drought rules the new ones had left for their own check.
They now clear that away. `farm-year` still expected corn to live through a winter in the open; since the [frost rules](SEASONS_FARMING.md#cold-and-frost) it dies, which
had not been noticed with Farming 4.0. The probe now checks that the corn is dead and a potato beside it goes on growing.

If the game thread stands still for more than three seconds, the stacks of all threads are written to `logs/*-probe.jsonl.stacks` of the test world.

Known weakness: run alone, `gameplay` sometimes ends with `the zombie does not reach its goal: path=False`. The state before the first distant level did the same in 2 of 4
runs on 2026-12-29, the present one in 1 of 4. The full runs of that day did not show it. The first animal took 0.9 and 1.3 s in two of the starts of that day; both
were measured before model loading and spawning were timed apart, so the share of each is unknown there. Since then the part after loading took 8 to 25 ms.
