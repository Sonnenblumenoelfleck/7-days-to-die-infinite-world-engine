# In-game test plan: natural landscapes and the new distant view

World start, `natural-v1` and the distant terrain were seen working in the game (Linux, Vulkan). Everything else in this list is still
open, above all the corrected water, trees, buildings, map and minimap. The plan needs the main PC with the game (V3.4.0 b10), the
dedicated server and Linux. Existing worlds, saves and release archives are not touched.

## 1. Build

```bash
python3 -m venv artifacts/tools/pp7-assets-env                      # once: Python for the shader bundles
artifacts/tools/pp7-assets-env/bin/pip install UnityPy lz4          # once
source config/local.env                 # SERVER_DIR, CLIENT_DIR, FRAMEWORK_REFERENCE_DIR, SQLITE_PROVIDER_DLL
bash tools/prepare-ingame-test.sh       # server, client, terrain, bootstrap, world manager, dashboard
```

The script stops if a release landscape changed, a package contains test code, or the builds differ.
World creation also refuses packages that are older than the sources. If the client or server does not
compile, stop here: this is the first real compilation against the game.

## 2. World

```bash
bash tools/start-dashboard.sh --set-password   # first time only
bash tools/start-dashboard.sh                  # http://127.0.0.1:8081
```

Create a **new** world: landscape `natural-v1`, size 1024, seed 414141, all other values default. Select it.
The default landscape in the dashboard stays the release one.

```bash
bash tools/run-selected-world.sh check
bash tools/run-selected-world.sh server          # terminal 1
bash tools/run-selected-world.sh client vulkan   # terminal 2; repeat everything important with opengl
```

Give the test player the God buff and confirm it after every rejoin. Zombies and simulation stay on.

## 3. World generation

| # | Step | Expected |
|---|---|---|
| 1 | Open an existing release world | Loads unchanged |
| 2 | Compare ten blocks with `tools/headless-worldgen.sh render --shape natural-v1 --seeds 414141` | Same height and biome |
| 3 | Walk a river across a 4 km border, visit a lake | No water steps or open sides |
| 4 | Drive a regional road over a bridge into a town | Drivable, no steps |
| 5 | Visit a village, a small town and a medium town | Zones are recognisable, blocks with some missing cross streets, every building at a street |
| 6 | Enter several buildings and rural places | Foundations and entrances fit |

## 4. Distant view

| # | Step | Expected |
|---|---|---|
| 1 | Set 1, 2, 4 and 8 km, each quality | Square area is filled, no gaps |
| 2 | Look from a mountain across a forest | Forest up to the horizon, no missing patches |
| 3 | Walk towards a forest and a town | Crowns become real trees in place; same size and position |
| 4 | Turn on the spot | Nothing appears or disappears |
| 5 | Look along rivers, bridges and roads | Continuous, bridges level with the road |
| 6 | Watch the edge of the native chunks | No holes, no double ground, no trees inside trees |
| 7 | Fell trees, remove and build walls, walk 1 km away, look back | The changes stay visible |
| 8 | Restart client and server, look again from far away | No felled tree returns, not even briefly |
| 9 | Switch IWE distant terrain off and on, press regenerate | Clean recovery |
| 10 | Look at a lake and a river from 300 m, 1 km and 4 km, by day, at dusk and at night | Water with waves and a colour like near water. No black, dark grey, pink or missing surface. No strip or step where near water ends |
| 11 | Same places from a boat height and from a mountain, camera turning | No flicker between water and ground |
| 12 | Forest of each biome from 300 m to 2 km | Trunk, gaps between the leaves and colour of the real species. No cones except for azalea, stump and plains shrub |
| 13 | Walk towards one distant tree | It keeps position, height and picture while the game's model takes over |
| 14 | A town with glass towers and brick houses from 300 m, 1 km and 2 km | Brick stays red-brown, wood brown, concrete grey. No blue house |

Client log: `IWE_LOD_WATER game-distant-water` and `IWE_LOD_TREE_IMPOSTORS models=… species=…`. Words like `fallback`, `failed` or
`unavailable` in these lines mean that the installed shaders or models differ; please send these lines.

`Ctrl+F8` shows the HUD, `Ctrl+F9` writes a snapshot. The log lines `PP7_LOD_STATE` contain tile numbers,
memory, `failed=`, `failedUploads=` and `lastFailure=`; both counters should stay 0.

### LOD 2.0: distance, hand-over, shadows

Needs a world made with this version. Note the `PP7_LOD_STATE` line for each case.

| No. | Action | Expected |
|---|---|---|
| 15 | On a hill in clear weather, one spot, distance 4096, 8192, 16384 | Clearly further each time; `farClip=` grows |
| 16 | Turn once round, also with a landmark at the edge and then in the middle of the picture | It stays visible; `landShown=` has nearly equal values |
| 17 | Native distance 8, 12, 20, 32, standing two minutes each | `nativeGranted=` changes at once, `nativeDisplayed=` grows; no hole at the edge |
| 18 | Motorcycle and 4x4 at full speed for 3 minutes, look back, brake hard, turn round | Never empty ground; `visibleGaps=0` |
| 19 | Houses with gabled roofs, ramps, stairs from 100 m to 1 km | Slopes stay slopes; no jump in size or colour |
| 20 | Shadows Off to Ultra, morning, noon, evening | Shade turns with the sun; no double shadow at the edge of the loaded chunks |
| 21 | Each preset, then single options | Works without a restart |
| 22 | Average and 1% low FPS for 15 and 18, each preset | Please send the numbers; none were measured without a GPU |
| 23 | Dashboard: shut down with a player online, start the same world again, rejoin | `Server gestoppt`, player position, inventory and buildings unchanged |

### Same distance at every angle

Clear weather, a hill with a free view, a landmark (mountain, tower) near the chosen distance.

| No. | Action | Expected |
|---|---|---|
| 24 | Distance 4096. Landmark in the middle, then turn 10, 20, 30, 40 and 50 degrees until it is at the edge | Same visibility at each angle. Nothing appears that was hidden in the middle |
| 25 | Same with 8192 and 16384 | Same; the end of the land is a circle |
| 26 | Same with haze "As in the game", in rain and at night | The weather looks as before; no hard edge |
| 27 | Look at a lake at that distance | Water ends with the land |

### First level behind the loaded chunks

Native distance 8, so that the edge is near. Setting "Behind loaded chunks": Near native. Compare one place from outside and after walking in, each with a picture
and the `PP7_LOD_STATE` line (`ringChunks=`, `ringReady=`, `ringTriangles=`, `ringTreeTriangles=`, `slowestUploadMs=`, `lastError=none`).

| No. | Place | Compare |
|---|---|---|
| 28 | Single house, house with mansard roof | Roof, windows, doors, porch, colour |
| 29 | Tall building, factory, block of flats | Stairs, railings, glass, chimneys |
| 30 | Forest with several species | Trunks and crowns are 3D; size, place and colour stay |
| 31 | Edge between town and forest, river bank, mountain | Ground, road, shore and rock without a step or change of brightness |
| 32 | Walk slowly over the edge of the loaded chunks, forth and back | No flicker, no double surface, no hole |
| 33 | Same in the morning, at noon, at night, in rain | Same brightness on both sides of the edge |
| 34 | 4x4 at full speed through a town, all four settings | `visibleGaps=0`; note FPS and `slowestUploadMs` |
| 35 | FPS and graphics memory in a forest and in a big city, all four settings | Please send the numbers |

## 5. Performance

Use the benchmark in a new world with "benchmark" in its name; all commands are in
[PERFORMANCE.md](PERFORMANCE.md#measuring-on-a-computer-with-a-graphics-card). It covers forest and city at 4 and 8 km, a fast ride, the edge of the
loaded chunks, Balanced against Near native, and cold against warm caches.

| No. | Step | Expected |
|---|---|---|
| 35a | `run quick1 short`, then `run costs1 costs` | No "NOT VALID"; the second table says what each part of the picture costs. Please send both |
| 35c | `cold`, start the client, `run load1 stream`, then `run workers1 workers` | "missing" near 0 %; please send both tables. They decide the best number of workers |
| 35d | Border between two biomes in the first level behind the loaded chunks, and the middle of a biome | Ground looks like the loaded one on both sides of the edge |
| 35b | VSync on, new place, HUD with Ctrl+F10 | `workers=` rises above 1 while the landscape loads |
| 36 | `run cold1`, restart the client, `run warm1`, `report cold1 warm1` | No "NOT VALID"; warm loading clearly shorter. Please send the table |
| 37 | Same with `client vulkan --size 1280x720` | Shows whether processor or graphics card is the limit |
| 38 | Real 4x4 at full speed through a town, HUD with Ctrl+F10 | `visibleGaps=0`; note FPS, `slowestUploadMs`, `drawMs` |
| 39 | Places 28 to 33 once more | Picture as before; no missing face, no wrong colour or light |
| 40 | Remove a wall of a house in the first level, walk away, restart the client | The change stays visible |

`tools/install-preview12-probe.sh` with `tools/analyze-frame-benchmark.py` remains for comparisons with older builds.

## 6. Streaming and teleports

1. Teleport 2, 20 and 200 km away and back, then ten times in quick succession.
2. Note the seconds until movement is released and until the distant view is complete.
3. Memory of client and server must return to its earlier level after ten minutes.
4. Go near block 524,000 and stop before the border.

## 7. Multiplayer

1. Handshake: matching package joins; a client with a different network format or world rules is refused with a clear message.
2. Two clients together: positions, doors, block changes, felled trees also in the distant view of the other.
3. Two clients 50 km apart, both moving, for 15 minutes.
4. One client leaves, the other changes blocks at that place, the first rejoins.
5. Server restart with both clients; save, rejoin, compare.
6. Leave the server to the main menu and join again, five times without restarting the client. The distant view returns each time and no message is repeated in the log.

## 8. Server stability

Use a **copy** of the test world. Background: [Stability](../M8_STABILITY.md).

1. Teleport to (10000, 150, 5000), (50000, 150, 0), (-50000, 150, 0), (100000, 150, 100000) and (-100000, 150, -100000). Wait for release each time.
2. The same five without waiting, three rounds, then return to the start.
3. Teleport to x = 530,000: no crash, `IWE_NATIVE_RANGE` in the log, return possible.
4. Fast travel by vehicle for 10 minutes while a second player stands 50 km away; that player notices nothing.
5. Disconnect in the middle of chunk loading, rejoin; repeat five times.
6. Stop the server while chunks are being generated. `SHUTDOWN_COMPLETE` appears, the ports are free, restart works.
7. Kill the test server process once (`kill -9`). `logs/crash-*.json` exists, nothing restarts by itself, the next start works.

8. Set 17 or more player slots if enough clients are available: the 17th player can move. If not, mark it as not tested.
9. Copy the mod folder to a second name inside `Mods` of the **test** server: the start is refused with both folders in the log. Remove the copy.
10. In the copy of the world, with the server stopped, move `world.sqlite` away. The start is **refused**: the log shows `IWE_WORLD_STORE state=Missing` and the steps for recovery, no new database appears, and the supervisor does not restart. Move the file back; the world starts and is unchanged.
11. Fell trees and place blocks for five minutes while the server saves (`saveworld` every 30 s). The server must not freeze: this checks the order of the engine's save locks.
12. The same while a second player keeps teleporting into new areas, so that buildings are registered and saved chunks are read at the same time. A freeze here is the lock risk around `AddWorldPrefab` and region reading: keep the log with its `IWE_HEALTH` lines.

If the server crashes at a teleport: keep the server log and `logs/crash-*.json` before the next start. The native cause of the earlier
crash at (50000, 150, 0) is still unknown, so this evidence matters.

## 9. Data integrity

1. Fell ten trees, place and remove blocks, fill a chest. Note the places.
2. Leave by 5 km, return; rejoin; restart the server. Everything is unchanged, near and far.
3. Repeat after case 8.7. Only changes after the last save may be missing.
4. In the copy, with the server stopped, truncate one file in the static `snapshots` folder: it is rebuilt.
5. In the copy, truncate one `*.pois` file: the start is refused with the name of the file, the file stays unchanged. Restore it.

## 10. Diagnostics

1. The dashboard shows "Gesund" only when the world is ready, and "Unbekannt" when the server is stopped.
2. `IWE_HEALTH` appears every 15 s; queue lengths fall back after each teleport.
3. Search the log for `IWE_FAULT` and `IWE_SAFE_STATE`. Report every line, also when the game seemed fine.
4. The dashboard shows the last server exit with exit code after cases 8.6 and 8.7.

## 11. Game version check

Use a new test world, then a **copy** of a real one. Background: [Game versions](../VERSION_COMPATIBILITY.md).

1. b10: both build scripts print `Status: CompatibleCandidate` for their own reference. Server and client log `IWE_COMPATIBILITY_ACCEPTED status=Verified tested=True`.
2. b10 once with `IWE_COMPATIBILITY_STRICT=1`: status `CompatibleCandidate`, no `IWE_COMPATIBILITY_WARNING`. A warning means that the check reads code differently inside the game; report it. Note the additional start time.
3. b11, when it exists: `tools/check-game-version.sh` for both roles, before anything is started.
4. If b11 is accepted: start with the unchanged mod files from the b10 build and compare their checksums.
5. Every wanted Harmony patch is active; a function that was switched off is named in log and dashboard.
6. World start, save, rejoin and server restart.
7. Handshake: same versions join; different game versions are refused with the reason.
8. Native chunks: known coordinates show the same height, biome and town as on b10.
9. Changed blocks, chest and player position survive a restart. Distant view and map show them.
10. Refusal: in a disposable copy of the server, delete `IWE.GameContract` from both mod folders, correct `SHA256SUMS`, and set `IWE_COMPATIBILITY_STRICT=1`. The server must end with exit code 78 before the world opens, the save folder must be unchanged, and the supervisor must not restart it.

## 12. Traders and quests

Use a **new** world with traders (dashboard: traders on, quest places on). Background: [Traders and quests](../M8_TRADERS_QUESTS.md).

1. Create the world. The dashboard preview shows traders.
2. Find the first trader near the start.
3. The trader building is complete, on level ground, and its access is free.
4. The trader reacts to interaction.
5. The trade window opens.
6. Buy and sell; money and items are right on both sides.
7. The stock is present and is renewed after the time set in the game.
8. The quest list is offered.
9. Accept a quest.
10. Travel to the target: it is a generated building at the marked place.
11. Activate the marker. The building resets.
12. Complete one clear and one fetch quest.
13. Collect the reward.
14. The tier progress rises.
15. "Opening Trade Routes" leads to another trader.
16. Restart the server.
17. Trader, stock and quest progress are unchanged.
18. Two players accept different quests at once.
19. A party shares a quest.
20. Build and break blocks in a building, then start a quest there. The reset does what the game always does, and nothing outside the building changes.
21. Look at a trader and a quest building in the distant view.
22. The server log has no exception, `IWE_FAULT` or error for `IWE_TRADER_BINDING`, `IWE_TRADER_PREFAB` or `IWE_TRADER_STARTER`.
23. Compare Vulkan and OpenGL.

Closing time and trader protection: players are put outside, blocks cannot be damaged.

## 13. Map and minimap

Background: [World map and minimap](../M8_MAP_MINIMAP.md).

1. World map: drag for a minute, zoom fully in and out. No flicker, no jump, no repeated opposite side, no old tiles. Newly explored areas appear within seconds.
   Open it in a long explored world, close it, open it again. Send both `IWE_MAP_PERFORMANCE` lines of the client log.
   An unpaved road has the grey-brown of a gravel road. Near roads explored with an older version, walk past once first.
2. Minimap: round, no square corners, unexplored areas dark. Each size, zoom, direction and symbol group. Colours equal those of the world map.
   Esc → Options → Video → “IWE – Minimap” → “Show waypoints” off: own and quick waypoints vanish from the minimap only.
   Quests, traders, vehicles and the player arrow stay. Leave and rejoin: the choice is kept.
3. At 3840×2160 and at 1080p, with two interface scales: top right, not over quest list or other parts of the HUD.
4. Switch it off and on in the settings; the choice survives a restart of the client.
5. Compare the position with the game's coordinates in all four quadrants, also with negative X and Z and beyond 10,000.
6. Map and minimap directly after each teleport of case 8.1.
7. Everything once with Vulkan and once with OpenGL. OpenGL and Vulkan differ in how drawing is clipped.

## 14. Zombies, animals and AI

Background: [PP20](../M8_PP20_GAMEPLAY.md). Spawning on, god buff on.

1. Biome zombies appear in generated areas beyond the start area, on the ground, and despawn after leaving.
2. Sleepers wake in generated buildings and find their way to the player.
3. A wandering horde and a blood moon at more than 20 km from the origin.
4. Blood moon with two players far apart: both are attacked, and the limits of the game hold.
5. Animals stand on ground, move and flee or attack. Vehicles and water work at the same places.
6. Read `spawnsEnemies`, `spawnsRaised` and `spawnsRefused` from the health lines. Many refusals or `IWE_GAMEPLAY_UNAVAILABLE` are a finding.
7. Traders and quests as in section 12, but at more than 20 km.

## 15. Towns, roads and landmarks

New world with regional character. Background: [PP21](../M8_PP21_REGIONS.md).

1. Visit one town of each kind that the preview shows. Size and buildings fit its surroundings.
2. Drive over a highway, a country road and a dirt track, and from one to the other. No step or hole, near or far.
3. Rural buildings at landmarks and in the country: level, reachable, no overlap.
4. A landmark appears on the minimap once its middle is explored, not before.

## 16. Seasons

Background: [PP22](../M8_PP22_SEASONS.md).

1. New world: the dashboard says "AUS". Note temperature and weather at a fixed place and hour.
2. Switch on while playing, cycle 14 days. The server log says `IWE_SEASONS_WEATHER_ARMED`. The temperature on the map screen follows within seconds, for all clients alike.
3. Move the time forward to summer and winter: temperature in forest, desert and snow country; rain becomes snow in the cold; no jump between seasons.
4. Switch off while playing. Temperature and weather return to the values of case 1 on all clients; blocks and saves are unchanged.
5. Switch on again: the season goes on where it stopped.
6. Restart the server: same season, day and length.
7. Two or more clients, one of them joins later: all show the same season in the diagnostics.
8. Use the `weather` command of the game while seasons are on: it wins, and afterwards the seasons continue.
9. Damage `seasons.txt` and its `.previous` in the **copy** of the world: the world starts with normal climate, the dashboard shows the reason, the damaged file is kept.

## 16a. Farming and greenhouses

Background: [seasonal farming](SEASONS_FARMING.md). Use a new world or a copy. Note season, time, biome and the hint (Ctrl+F7) for each case.

1. Seasons on, farming off: plants grow as in the game.
2. Dashboard: farming on, cycle 28 days. Plant corn, potatoes and mushrooms in forest, desert, snow, burnt forest and wasteland. Hint and dashboard name the reason at each place.
3. Forest in summer: corn gets ripe. Move the time to autumn: slower. Winter: stops, frost damage rises, the plant stays. Spring: it grows on.
4. Burnt forest and wasteland: only mushrooms grow. Cellar in the snow: mushrooms grow.
5. Workbench: make heater, cooler and fan. Name, picture, model and placing are right; wires connect; the generator shows the load.
6. Snow in winter: glass house about 7 x 7 x 4, farm plots, light, two heaters, generator. Inside about 20 °C, corn gets ripe.
7. Switch the generator off: "no power", temperature falls within hours, growth stops. On again: it recovers.
8. Open the door, then break a wall, then close everything: the hint changes each time within seconds.
9. Very large hall with one heater: it does not get warm everywhere.
10. Desert in summer: too hot in a glass house; cooler and fan help.
11. Travel away for several days and come back: the growth of the time away is there, and only for the time with power.
12. Change the season during growth, restart the server in between, switch farming off and on: no plant disappears, progress stays.
13. Two clients at one greenhouse: same hint, same stage of the plants. A client without the devices in its `Config` must be refused by the version check.
14. Hundreds of plants and several greenhouses: server frame times with farming on and off.

## 16b. Trees through the four seasons

Ctrl+F6 switches the experiment on. Stay where broad-leaved trees stand near, behind the loaded chunks and on the horizon. Same place, camera, hour and graphics settings for all pictures.

1. Summer: no difference to the experiment switched off.
2. Spring, autumn, winter: picture each. Look for a ring where the near trees end, and where the distant forest begins.
3. Autumn: bark does not turn red in a disturbing way; firs, pines and dead trees are unchanged.
4. Winter: trunk and branches are complete, shadow and crown fit; no flicker.
5. Plant an oak and let it grow: colours as the other oaks.
6. Move the time across a change while driving: frame times (section 17) with the experiment on and off. The log line `IWE_FOLIAGE_SHOWN` gives the longest step.
7. Switch off, leave the world, join again, load another world: the original trees are back each time.
8. OpenGL and Vulkan. If anything looks wrong: Ctrl+F6, and send the log lines with `IWE_FOLIAGE`.
9. Snow: note what the game shows by itself when it snows. IWE adds no snow cover.

## 16c. Plant light, heating and body temperature

Background: [climate systems](CLIMATE_SYSTEMS.md). Use a copy of a world. Dashboard: seasons and farming on, then the three climate switches one after the other. God Mode off for items 11 to 15.

1. All three switches off: fires, lamps, plants and the body behave as in the game.
2. Workbench: all new blocks with name, picture and recipe. Electrician below 25: valve, thermostat, pump, boiler and exchanger are locked; grow lights until 25, 45, 65 and 80.
3. Dark closed house, heater, `ceilingLight01_player` above a potato, generator on, 19 to 25 °C: the hint shows temperature factor 1.25, light 0.25, total 0.3125, growth 31.25 %.
4. Lamp off; ceiling in between; lamp just out of reach; second lamp: nothing, nothing, nothing, no change.
5. Grow lights I to IV, one after the other, 3 blocks above the middle of a field: exactly 3 × 3, 5 × 5, 5 × 5 and 7 × 7 plants show 0.50, 0.75, 1.00 and 0.75, by day and at 01:00. Can they be hung
   downwards without trouble, and can they be told apart? Generator of the game: only I works. Large generator: 1,500 W with six engines, display of fuel and watts. A world with an old grow light: it still works.
   Glass roof at noon and at night with a lamp. Night without a lamp: growth 0.
   Frost: potato and coffee outside in autumn and winter. Both stand after the first frost; a frozen plant says so and can be taken away.
6. Snow: boiler, pump, valve, pipe through the wall, radiator, thermostat. Turn pipes by hand: does what looks connected count as connected? Hint at every part.
7. Look at thermostat and valve, Page Up and Page Down. From more than 8 blocks away and in the land claim of another player: nothing happens.
8. Take one pipe out, hit one below half, repair it; switch the generator off; let the fuel run out.
9. Exchanger beside campfire and forge. Campfire inside a closed wooden house without electricity.
10. Heater, fan, duct, outlet; then a cooler in the desert in summer. Long free pipes and ducts must not fall.
11. Winter outside without and with armour, in wind and rain, in water, in a cold and a heated house. Does the line on the left fit? Do the buffs of the game appear at 50 and 32?
12. Stay in extreme cold until hypothermia; go to a fire. Is there enough time to react?
13. Turn the heating off at night: the body cools slowly, no jump. Leave and join again, restart the server: same value. Die: 70 again.
14. Desert in summer with heavy armour, then a cooled room.
15. Two players, one inside and one outside: each has the own value.
16. A horde night near heaters and forges: behaviour of zombies as before.
17. Several greenhouses and houses with circuits: server frame times with the switches off and on.

## 16d. Fuel still

Background: [fuel still](FUEL_STILL.md). Copy of a world, God Mode off.

1. Creative menu and workbench: name, picture, recipe; locked below workstation magazines 46. Place it: looks like a workbench, all four directions.
2. Open it: crafting list with one recipe, queue, **three module slots**, three fuel slots with switch and time, output. Does every part lie in its place, on 16:9 and ultrawide, with mouse and controller?
3. 100 corn and 10 wood, start: 2,500 gas after 5 minutes, 6 wood used. Once with the window open all the time, once closed.
4. Switch off in between; let the fuel run out; cancel a batch (corn comes back); fill the output.
5. Leave the fire on without work for 10 minutes: no wood used. Is the burning sound all right?
6. Put items into the module slots, close, open, leave and join, restart the server: still there, no effect. Picking up is refused until they are empty.
7. Hit it, repair it, destroy it with two batches open: one container with everything, 100 corn per open batch.
8. Two players at the same still: the second one is refused while the first uses it. Both take gas one after the other.
9. The normal workbench and the chemistry station are as before.

## 16e. Seeds of destroyed plants

Background: [seeds](SEED_RETURN.md). Dedicated server, two players, God Mode off. Count the seeds before and after.

1. Destroy potato, corn, mushroom and an oak sapling in each growing stage, with fist, hoe and axe: one seed each, on the ground at the plant, nothing in the backpack at the same time.
2. Two players strike the same plant together, ten times: ten seeds in all.
3. Ripe plants: harvest as in a world without IWE, no seed on the ground from the server.
4. Destroy a plant right after joining, and after leaving and joining again: one seed.
5. Dig away the farm plot, throw a pipe bomb, let a zombie run through: no seed.
6. The same plants in a single-player world: one seed each, in the backpack.

## 16f. Progress of a plant

Background: [progress of a planted plant](PLANT_PROGRESS.md). Seasons, farming and plant light on.

1. New installation: nothing appears at plants except the diagnosis, as before.
2. Options, tab "IWE – Pflanzen", from the main menu and in the world: two switches, texts fit, both are kept after a restart of the game.
3. Progress on, diagnosis off: potato just planted 0 %. Look away: the text is gone at once. Wild plants, grass, farm plot: nothing.
4. Day, night, night with grow light III, lamp without power, winter: factor and reason fit, the number only rises or stands still.
5. Second stage starts at 50 %. Ripe: 100 %, and not before.
6. Note the number, restart the server, join again: same number.
7. Ctrl+F7 still switches the diagnosis; both at once are readable. Move the view quickly over a big field: no stutter.
8. Corn and trees: the text appears at the upper part too.
9. Seasons off: progress still rises, factor 1,00×.

## 16g. Blood moon plan

1. Page "Blutmondnacht": fixed distance of 1 day, play one evening: warning, red sky, horde and the end in the morning as in the game.
2. Mode "Keine Blutmondnacht": three evenings without a red sky; usual zombies still come.
3. Restart the server during a blood moon: it goes on, and the next day shown afterwards keeps the break.

## 16h. Rain and irrigation

Switch on seasons, seasonal farming and "Regen und Bewässerung".

1. Look at every new block in the hand, as preview, standing and turned: pipes, valve, pump, both tanks, collector, sprinkler, intake. Blue tint, no wrong faces. Sprinkler and large tanks must stand where the preview showed them.
2. Build collector, pipe, tank, pump with a generator, valve, sprinkler over a field of 5 × 5. Look at each part: the text names the network and what is missing.
3. Rain in the open: the plant says "Rain" and 1.00. Four days later without rain 0.75, then 0.50, then 0.25.
4. The same below glass: rain changes nothing, the sprinkler does.
5. Plant, harvest and destroy a cactus of your own. The three stages use models of the game.
6. Leave, save, restart, come back: level of the tanks and plants unchanged.
7. Two players at one valve and one tank: both see the same.

## 16i. Extreme weather

Switch on the seasons. Page "Extremwetter", button "Jetzt starten"; each event for 6 hours of the game.

1. All nine: does the sky, rain, snow, fog, wind and sound fit, does it grow and fade without a jump? Note what the game does not show, for example dust without a storm of the game.
2. Dense fog: turn the view slowly. A tree or house must not appear or vanish only because it moves from the middle to the edge. Look at water, distant trees and buildings, near and far.
3. Cross the border between two biomes while only one has an event.
4. Two players in one biome see the same. A third joins in the middle and sees it too.
5. Cold snap and blizzard without winter clothes: cold comes slowly and a fire or house helps.
6. Dust storm with the box for the storm of the game: warning first, damage only outside, none under a roof. Without the box: no damage.
7. Blood moon evening during a fog: the red sky of the game stays.
8. Frame rate with and without blizzard and fog, normal player, zombies, all graphics on.

## 17. Measurements

RX 7900 XTX: first Vulkan, then OpenGL. Same place, same route, same settings; zombies on, no spectator.
Record average FPS, P95 and P99 frame time and memory after 5, 30 and 60 minutes for: minimap off, minimap on, seasons off, seasons on, blood moon.

## 18. Equipment, backups and dashboard

1. While two players explore quickly in opposite directions and the world saves: no `static-lod-reader` or `static-lod-worker` fault in the server log and no pause of the server. If one appears, keep the log.
2. Accept a quest, travel at least 20 km in another direction and back, restart the server in between: the quest building can still be started.
3. Run `tools/export-equipment-interfaces.sh --save FOLDER_OF_A_TEST_SAVE` on this computer and keep the archive private. Migration of players stays closed without them.
4. New world with "Modern / Vanilla": armour, outfits, loot, crafting and traders exactly as in a world without IWE.
5. Stop the server, make a backup of a **copy** of a world in the dashboard. Play 10 minutes, stop, restore it. Check position, backpack, belt, armour with
   mods and dye, a chest, a vehicle and a placed block of two players, one of whom was offline.
6. Start the server while the backup runs: the start is refused. Kill the dashboard during a restore: the world stays closed until it is reset in the dashboard.
7. Dashboard on the real 4K, ultrawide and upright monitors and on a phone width, zoom 80 to 200 %.
8. Second new world with "Classic (experimental)". Join with a client that has no extra files. Give yourself `iweClassicIronHelmet`, `...Chest`, `...Gloves`, `...Legs`, `...Boots`
   and `iweClassicPufferCoat` in the creative menu. Check: names and pictures, every piece goes to its place (legs, glasses, shirt and coat sit in clothing places), armour value
   in the character window, damage, wear, repair, a modification, crafting by quality, trader and loot. Which pieces are visible on the body, also for a second player?
   Drop, store and trade a piece, log out and in. Then join the modern world with the same client: nothing classic may be left.

## 19. Finish

Save, stop client, server and dashboard normally, check that the ports are free, keep logs and world.
Report each number as passed, failed or not tested.
