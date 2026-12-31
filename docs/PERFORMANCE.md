# Client performance, phase 1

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

`Mesh.RecalculateUVDistributionMetrics` took three quarters of the hand-over. It advises the streaming of mipmaps and has to stay, but its value is now worked out by the worker
that builds the mesh (`TextureDensity`). The main thread hands it over with a single triangle of that density before the real contents follow. The rule was found by measuring and is
compared with Unity for every mesh of the three scenes: largest relative difference 5 / 1,000,000. Hand-over per mesh, dedicated server b10 on the 6-core VM, null graphics device:

| Scene | p50 | p95 | p99 | all meshes |
|---|---|---|---|---|
| Industrial site, before | 0.19 ms | 2.02 ms | 5.45 ms | 126 ms (223 meshes) |
| Industrial site, now | 0.08 ms | 0.17 ms | 0.46 ms | 25 ms |
| Stairs, before | 0.19 ms | 1.95 ms | 4.83 ms | 91 ms (214 meshes) |
| Stairs, now | 0.08 ms | 0.20 ms | 0.30 ms | 23 ms |
| Forest, before | 0.21 ms | 0.35 ms | 0.96 ms | 37 ms (152 meshes) |
| Forest, now | 0.09 ms | 0.13 ms | 0.21 ms | 14 ms |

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

The bookkeeping per picture, the order of building and the hand-over in the renderer need a player and a camera and have only been compiled against the game, not run.

Full run of 31 December 2026 in the real server: new world, all 14 probes, restart, all 14 probes again, no exceptions. The two warnings per start are spawns outside the world border, refused as intended.

## Not solved

- One worker still needs 10 to 14 ms per new chunk; about half of it is planning the ground, plots and trees.
- The largest single mesh cannot be divided and may cost several milliseconds in one picture.
- The effect on p95 and p99 of the real frame time, above all on the reported 21 ms, is unknown.
