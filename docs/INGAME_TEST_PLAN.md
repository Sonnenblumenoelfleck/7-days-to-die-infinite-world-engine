# In-game test plan: natural landscapes and the new distant view

Nothing in this list has been tested yet. The plan needs the main PC with the game (V3.4.0 b10), the
dedicated server and Linux. Existing worlds, saves and release archives are not touched.

## 1. Build

```bash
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

`Ctrl+F8` shows the HUD, `Ctrl+F9` writes a snapshot. The log lines `PP7_LOD_STATE` contain tile numbers,
memory, `failed=`, `failedUploads=` and `lastFailure=`; both counters should stay 0.

## 5. Performance

The frame probe belongs only into a marked isolated client copy, never into a package.

```bash
bash tools/install-preview12-probe.sh /path/to/marked/isolated/client
python3 tools/analyze-frame-benchmark.py --help
```

Record average FPS, 1% low, 95th and 99th percentile, resolution, renderer, driver, cache state, camera
position and settings. Run each case three times, with Vulkan and OpenGL:

| Case | Path |
|---|---|
| Standing | Hill with a view over forest and town, 60 s |
| Running | 500 m through forest, 60 s |
| Driving | Regional road, 60 s |
| Cold cache | Rename `userdata/IWE/LodTiles-v10` of the test client first |
| Warm cache | Rejoin at the same place |
| Baseline | Same cases with the previous release in its own world |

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
10. In the copy of the world, with the server stopped, move `world.sqlite` away: the log shows `WORLD_DATABASE_MISSING`; blocks, chests and players are unchanged. Stop the server and move the old file back.
11. Fell trees and place blocks for five minutes while the server saves (`saveworld` every 30 s). The server must not freeze: this checks the order of the engine's save locks.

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

## 12. Finish

Save, stop client, server and dashboard normally, check that the ports are free, keep logs and world.
Report each number as passed, failed or not tested.
