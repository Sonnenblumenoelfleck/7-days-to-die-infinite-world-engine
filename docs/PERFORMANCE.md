# Client performance

Phase 1 made building faster, [phase 2](#phase-2-the-main-thread) relieves the main thread. To measure on your own computer: [benchmark](#measuring-on-a-computer-with-a-graphics-card).

State: 31 December 2026, branch `natural-worldgen-lod-stability`. The picture is meant to stay exactly the same: no fewer triangles, no shorter
distance, no other materials.

**What is measured and what is not.** All numbers come from the real dedicated server V3.4.0 b10 in a virtual machine (QEMU, 6 cores, 12 GB memory, no graphics card).
They compare two builds on the same machine and do not tell the times of another computer. **No client has run with this version.** Frame rate, frame times,
graphics load and draw calls in the picture are open until somebody measures them with [the benchmark](#measuring-on-a-computer-with-a-graphics-card).

## Method

The probe `performance` builds the first distant level (ground, buildings, windows, water) for three fixed places of the test world `414141`, 144 chunks each: an industrial
site (-6248, 1856), flats with shops (7420, 1932) and a forest (-3808, -2176). Every place is built four times:

| Case | Block data on disk | Meshes on disk | Workers |
|---|---|---|---|
| Cold | no | no | 1 |
| Blocks on disk | yes | no | 1 |
| Meshes on disk (second visit, restart) | – | yes | 1 |
| Cold, 4 workers | no | no | 4 |

All vertices, normals, tangents, colours, texture coordinates and triangles go into one hash in full precision. The hashes of the version before are written down in the
probe; every case must give the same one. The probe also hands the meshes to Unity in the old and the new way and compares what lies in the vertex and index buffers.

```bash
tools/test-native-server.sh --probe performance-industrial     # also: performance-stairs, performance-forest, performance (all), performance-halves
```

## Result

| 144 chunks, ms | Industry before | now | Flats before | now | Forest before | now |
|---|---|---|---|---|---|---|
| Cold, 1 worker | 9,257 | **2,057** | 8,177 | **1,921** | 6,314 | **1,507** |
| Blocks on disk | 7,149 | **952** | 6,246 | **954** | 4,613 | **501** |
| Meshes on disk | 853 | **202** | 752 | **152** | 253 | **52** |
| Cold, 4 workers | 4,232 | **887** | 3,448 | **918** | 2,705 | **657** |
| Mesh memory, MB | 32.9 | **20.7** | 29.6 | **18.6** | 7.7 | **4.9** |
| Files, MB | 4.45 | **1.93** | 4.34 | **1.92** | 1.38 | **0.36** |
| Triangles | 305,750 | 305,750 | 273,791 | 273,791 | 101,564 | 101,564 |

| Industry, cold, 1 worker | Before | Now |
|---|---|---|
| First finished chunk of a job of 16 | with the last one, 1,060 ms | after about 280 ms (flats) |
| Garbage collections | 13 | 8 |
| Longest pause of the whole process | 46 ms | 12 ms |
| Reading one chunk from the disk: median / p95 / p99 | 0.96 / 23 / 63 ms | 0.56 / 4.0 / 8.5 ms |

Handing meshes to Unity on the main thread (null device, so without the transfer to a graphics card):

| All groups, ms per mesh | Median before | now | p95 before | now | p99 before | now |
|---|---|---|---|---|---|---|
| Industry | 0.200 | 0.186 | 2.85 | 2.02 | 10.5 | 5.5 |
| Flats | 0.210 | 0.187 | 3.51 | 1.95 | 8.8 | 4.8 |
| Forest | 0.217 | 0.212 | 1.17 | 0.35 | 5.3 | 0.96 |

The first large mesh after the start of the process took 30 ms before and after.

## Where the time went, and what changed

| Bottleneck | Change |
|---|---|
| Finished meshes were packed and written to the disk, with a flush, before anybody could use them (30 % of the cold time, p99 333 ms) | Meshes are handed on first and written behind the work, one after another, from a bounded queue. The files are smaller and use the fastest compression |
| A chunk in memory was an array of 65,536 records, 2 MB; building, copying and hashing it dominated | `StaticBlockSnapshot` keeps each different voxel once and a 2-byte number per place, nothing above the highest one |
| Five separate surveys of the ground per column | One survey (`SurfaceSurvey`) |
| The mesh generator of the game visits all places of a chunk and works out light even for air | IWE looks for places that can have a face at all and gives only those to the generator, in its order |
| Loaded prefabs were copied while all workers waited for one lock | Each is loaded once, copies are made without the lock |
| Unity packed the vertices on the main thread from seven arrays | A worker packs them into the final vertex format (`PackedMesh`); the main thread copies two blocks of bytes |
| All 16 chunks of a job became visible with the last one | Each is shown as soon as it is finished; what is in the picture is built and handed over first |
| The bookkeeping of the first level was built anew for every picture | It changes only with its contents. Rebuilt outside the game with 1,472 chunks (near native, native distance 8): median 1.50 → 0.11 ms, p99 2.85 → 0.16 ms, 21 → 0 collections per 1,000 pictures. Calls into Unity are not part of that |
| The models of buildings were searched for all their parts twice per picture | Once per model; the check runs when the game, a chunk or the origin changes something, at least 4 times a second |
| The name of a shader was asked for at every draw call of the ground, which creates a text each time | Once per picture |

**An error found on the way:** the tangents were calculated by a function of the game that keeps its work arrays in shared memory. With several workers the
light on some faces could be wrong. IWE now calculates them itself, with the same result as the game on one thread.

### Hand-over in small steps

`UploadPacer` learns from the measured times what a mesh of a given size costs on this computer and starts none that would not fit into the time of this picture. One always
passes. The time (0.25 to 3 ms) follows from the frame time and the wanted frame rate; ground tiles and the first level share it. The option for uploads makes it shorter or longer.
Building pauses while 128 finished chunks wait. One mesh cannot be divided.

### Files

| Folder below `userdata/IWE` | Limit | Contents |
|---|---|---|
| `StaticLodMeshes-v1/<world>/<generator>` | 512 MB, 16,384 files | Finished meshes, `.mesh4` |
| `StaticLod-v1/<world>/snapshots` | 256 MB, 8,192 files | Block data, `.blocks3`; `.blocks1` of older builds is still read |

A mesh is found by world, generator, version of the block rules, block list of the game, level, place and the contents of the nine chunks around it, so a changed block leads to
another name. Files are written whole under another name and then renamed, checked with a checksum when read, and built again if anything is wrong. They are never flushed to the disk
on purpose: after a power cut a file may be lost, which costs time but nothing else. Saves and the list of changes are written as safely as before.
All of it can be deleted at any time while the game is closed.

### Compatibility

The 32 landscape digests and the identities of the generators are unchanged, the bytes of block data in the network too. The network identity changes with the source file,
therefore **server and client need the same build**, as always.

## Draw calls and the graphics card (read from the code, not measured)

| Part of the distant view | How it is drawn | Possible step |
|---|---|---|
| First level | 1.0 to 1.5 calls per chunk: ground, blocks, now and then windows and water. The game splits the ground by textures; IWE joins parts of one material (industry 251 → 223 calls, flats 221 → 214, forest 152 → 152) | Join 4 x 4 chunks. Roughly a tenth of the calls, but coarser culling, and chunks can then no longer change hands singly. Only if the benchmark shows that calls are the limit |
| Trees and objects | Instanced per model and area of 8 x 8 chunks, at most 1,023 per call | Nothing obvious |
| Distant tiles | One call per ground material set, one each for forest, buildings and water | One texture array instead of several passes. Needs another shader, therefore a test plan and a way back |
| Shadows | First level only within the shadow distance of the game; distant tiles cast none | Measure the shadow pass alone |
| Culling | Whole chunk against the view first, then its parts. Nothing is hidden behind hills or buildings | Occlusion by the ground, if the graphics card turns out to be the limit |

Not touched in this phase: shaders, materials, graphics backend.

# Phase 2: the main thread

Three kinds of numbers appear here, none of them from a graphics card:

- **Timing without the game** (`tools/benchmark-lod-drive.sh`, allocation counts): landscape code alone.
- **Real client classes in the dedicated server** (probes `performance-client-*`): the classes of the client for tiles, trees and near meshes are compiled into a test library
  and driven along a way at 60 pictures per second. There is no player, no picture, and Unity runs with a null device, so the driver's share is missing.
- **Native server run** (`tools/test-native-server.sh`): correctness, not speed.

## What changed

| Work on the main thread | Before | Now |
|---|---|---|
| Density of the textures for mipmap streaming | Unity searched every triangle of every near mesh | A worker knows it already, see below |
| Handing over a distant tile | Copied each number into new arrays, then Unity copied again | The worker packs final bytes (`LodUpload`); two block copies |
| Shade of the ground of a distant tile | 0.7 to 1.2 ms per texture map, up to three maps per tile | On the worker |
| A chunk changes hands near the player | All four meshes of the tile got new, checked index lists | Only the meshes that show other chunks than before, from a buffer that is used again |
| The game moves its origin (while driving every few hundred blocks) | All tree areas were collected again in one picture | The finished places are moved |
| Choice of the chunks with solid trees, four times a second | Asked for the models of every single tree, sorted objects | Each chunk remembers its costs; sorted by one number |
| Status texts and stage times | Put together twice a second even if nobody read them | Only when read; half the time under the lock |

**Workers that never came.** The number of workers grew only while the frame time was below 95 % of the target. With VSync or a frame limit at the target that is never the case,
so the distant view stayed at **one worker** on any processor. Holding the target now counts as "there is room"; if the frame time rises over the target, the number falls again and waits
five seconds. With clear reserve it climbs by a quarter of the limit per second. A target above the screen and more than 4 GB of managed memory on a computer with plenty (now a quarter of
the memory, at least 4 GB) no longer count as pressure.

**Phase 1 scenes again, cold with 4 workers:** industry 887 → 741 ms, forest 657 → 506 ms; with one worker unchanged. All mesh hashes are the same as before phase 1.

**Memory.** Building a distant tile in a known region threw 30 MB away and now 0.8 MB (largest levels 183–269 → 123–182 MB; the rest is planning that belongs to the identity of the
generator). Finished tiles further away no longer keep a second copy of their meshes in main memory.

## Measured

| Real client classes, ms on the main thread | p50 before | now | p95 before | now | p99 before | now | sum before | now |
|---|---|---|---|---|---|---|---|---|
| Hand-over of one distant mesh (41 meshes, 20 tiles) | 0.24 | 0.03 | 1.84 | 0.46 | 9.6 | 1.3 | 30.1 | 4.5 |
| Shade per texture map (30 maps) | 0.73 | 0 | 1.19 | 0 | 2.28 | 0 | 22.5 | 0 |
| New choice of chunks per mesh | 0.04 | 0.01 | 0.12 | 0.03 | 0.16 | 0.09 | – | – |
| Trees, 30 m/s, picture in which the origin moves | 3.65 | 0.58 | 3.98 | 1.61 | – | – | – | – |
| Trees, 60 m/s, picture in which the origin moves | 4.58 | 0.90 | 5.04 | 0.97 | – | – | – | – |
| Trees, 60 m/s, all other pictures | 0.91 | 0.90 | 3.98 | 3.09 | 6.09 | 4.56 | 1,071 | 940 |

The probe compares every distant mesh with the old way: same layout, vertices, normals, texture coordinates, tangents, triangles and bounds. Standing still, the trees drawn before
and after are the same: 481 trees, 338 objects, 1,480,876 triangles, 893 calls. Triangle counts and draw calls are **not** lower; that was not the aim.

First level at 30 m/s with an empty cache, by workers. The front row behind the loaded chunks was never missing, and it was complete when the vehicle stopped:

| Workers | First fill | Update p50 / p95 / p99, ms |
|---|---|---|
| 1 | 11.3 s | 0.41 / 1.13 / 1.50 |
| 2 | 3.4 s | 0.41 / 1.34 / 2.14 |
| 4 | 2.0 s | 0.36 / 1.54 / 2.66 |
| 6 (all cores of the VM) | 2.0 s | 0.37 / 2.21 / 4.86 |

At 16 m/s p99 is 2.7 ms and nothing is missing. At 60 m/s with an empty cache p99 is 3.7 ms and the front row is missing for a moment
(on average 0.2 of 19 chunks; the distant tile stays visible there); with a filled cache nothing is missing. After seven jumps across the world the meshes in memory went from 44 to 17 MB, the queue stayed within its limit, and nothing was
left after the end. Single pictures of 20 to 70 ms occur with 4 and 6 workers; with one worker the longest was 4 ms. The VM has only six cores for everything, so this may not happen on a
real computer, but it is **not explained for certain**. The best number of workers for a 12-core processor has to be measured there.

### Density of the textures

`Mesh.RecalculateUVDistributionMetrics` took three quarters of the hand-over. It advises the streaming of mipmaps and has to stay, but its value is now worked out by the worker
that builds the mesh (`TextureDensity`). The main thread hands it over with a single triangle of that density before the real contents follow. The rule was found by measuring and is
compared with Unity for every mesh of the three scenes: largest relative difference 5 / 1,000,000. Hand-over per near mesh, dedicated server b10 on the 6-core VM, null graphics device:

| Scene | p50 | p95 | p99 | all meshes |
|---|---|---|---|---|
| Industrial site, before | 0.19 ms | 2.02 ms | 5.45 ms | 126 ms (223 meshes) |
| Industrial site, now | 0.08 ms | 0.17 ms | 0.46 ms | 25 ms |
| Stairs, before | 0.19 ms | 1.95 ms | 4.83 ms | 91 ms (214 meshes) |
| Stairs, now | 0.08 ms | 0.20 ms | 0.30 ms | 23 ms |
| Forest, before | 0.21 ms | 0.35 ms | 0.96 ms | 37 ms (152 meshes) |
| Forest, now | 0.09 ms | 0.13 ms | 0.21 ms | 14 ms |


### Looked at and left alone

- **`Graphics.RenderMesh` instead of `DrawMesh` for the near ground.** One call with a property block costs 0.54 instead of 2.54 µs on the null device, perhaps a millisecond per picture with
  "Near native". The two differ in their defaults for light and reflection probes and motion vectors, so the picture could change. Needs a look at a real client first.
- **Shadows.** Near meshes and trees cast real shadows only within the shadow distance of the game, which mostly ends before the distant view begins. No change without a measurement.
- **Two surveys of the ground per column** when new block data is made: the other half lies in code that belongs to the identity of the generators.

## Measuring on a computer with a graphics card

`tools/client-benchmark.py` measures in the real client: frame time with median, p95, p99 and 1 % low, and where the client offers them times of the graphics card, of the main and render
thread, draw calls, triangles and memory. It is a separate test component in the isolated client. A normal start leaves it out and packages must not contain it. The mod itself has been
compiled against the libraries of the game, **but has never run**.

It moves the player and therefore refuses every world without "benchmark" in its name.

```bash
cd ~/projects/7-days-to-die-infinite-world-engine
git fetch origin && git switch natural-worldgen-lod-stability && git pull --ff-only
source config/local.env
bash tools/prepare-ingame-test.sh               # builds and checks server, client, dashboard
bash tools/start-dashboard.sh                   # http://127.0.0.1:8081: create a NEW world "Benchmark", natural-v1, seed 414141, size 1024; select it

tools/client-benchmark.py prepare
tools/client-benchmark.py cold                  # first run with empty caches
bash tools/run-selected-world.sh server         # terminal 1
tools/client-benchmark.py client vulkan         # terminal 2; join, close all windows, give the player the God buff
tools/client-benchmark.py run cold1             # terminal 3, about 20 minutes, hands off
# leave the game, start the client again the same way
tools/client-benchmark.py run warm1
tools/client-benchmark.py report cold1 warm1
tools/client-benchmark.py remove                # when finished
```

| Scenario | What happens |
|---|---|
| `forest-4km`, `city-4km`, `forest-8km`, `city-8km` | Wait until the distant view is complete, then one slow turn |
| `ride` | 1,320 blocks from the city towards the forest at 22 blocks per second, above the ground. No vehicle, because a driven way is never the same twice |
| `transitions` | Forth and back over the edge between loaded chunks and distant view |
| `balanced-forest`, `near-native-forest`, `balanced-city`, `near-native-city` | Preset Balanced against the own settings with "Near native" behind the loaded chunks |

**Short:** `run quick1 short` measures about a minute with your own settings, plus at most 90 seconds of loading per scene: city, forest, a ride at 30 blocks per second, and 60 blocks per second with sudden turns back.

**What costs how much:** `run costs1 costs` shows the same place in the city complete and then without tree models, near meshes, shadows of IWE, shadows of the game and the whole distant view.
The differences tell which part to turn down first, even if the client delivers no times of the graphics card. These are diagnoses, no results for playing.

The report also lists the main thread times of the distant view itself and the causes of long pictures: hand-over of meshes, trees, garbage collection, graphics card, or the game.

Single scenarios: `run test2 city-4km,ride`. The frame limit and VSync must be off, otherwise the report says "frame limit". Settings are put back at the end.

**Graphics card or processor?** The report names the limit only when the client delivers the times of the graphics card. Without them, measure a second time in a small window: `client vulkan --size 1280x720`. If the
frame rate stays the same, the processor is the limit; if it rises clearly, it is the graphics card.

Results lie in `userdata/IWE/Benchmark/<name>` of the client, with a picture of every scenario. The picture must show the landscape without a menu; otherwise the run does not count.

## Tests

| Test | What it covers |
|---|---|
| Probes `performance-*` | Identical meshes in all cases, also with 4 workers; same bytes in Unity as before; number of draw calls |
| Probe `performance-halves` | 240,000 numbers packed like Unity does |
| Probe `mesh-files` | Restart, 200 changed bits, cut files, wrong name, other level, limit, six workers |
| `tools/test-stability.sh caches` | Block data in every form, unchanged network bytes, files of older builds, memory limit, many workers on one folder, full queue, pacing of uploads |
| `tools/test-client-benchmark.py` | Guards and evaluation of the benchmark, with made-up numbers |
| Probes `performance-client-*` | Real client classes: distant meshes identical to the old way, ways at 16, 30 and 60 m/s, jumps, 1 to 6 workers, nothing left behind |
| `tools/test-lod.sh` | Packed tiles say the same as the lists of numbers, also after a choice of chunks |
| `tools/TestPreview11.cs` | Number of workers with VSync, frame limit, slow game, much memory |

The picture itself has never been seen with this version.

Full run of 31 December 2026 in the real server, repeated at the end of phase 2: new world, all 14 probes, restart, all 14 probes again, no exceptions. The two warnings per start are spawns outside the world border, refused as intended.

## Not solved

- One worker still needs 10 to 14 ms per new chunk; about half of it is planning the ground, plots and trees.
- The largest single mesh cannot be divided and may cost several milliseconds in one picture.
- The effect on p95 and p99 of the real frame time, above all on the reported 21 ms, is unknown.
