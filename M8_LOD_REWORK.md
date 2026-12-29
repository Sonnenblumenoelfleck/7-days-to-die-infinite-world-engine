# Distant landscape rework and performance

State of the sources after Preview 15. **Not yet tested in the game or on a GPU.** Everything below was
measured or rendered headless; open checks are in the [in-game test plan](docs/INGAME_TEST_PLAN.md).
Release landscapes and worlds are unchanged. This page replaces the renderer parts of
[M7_LOD_V2.md](M7_LOD_V2.md) and of the Preview 9 to 13 reports.

![8 km forest view](docs/images/lod/forest-8km.png)

The pictures come from `tools/headless-lod.sh`: real tiles, meshes and coverage; colours, light and fog
are stand-ins for the game's materials.

Below: 2 km in full detail (top) and as LOD (bottom). 0.02% of the pixels differ visibly, with half
the triangles.

![Full detail and LOD](docs/images/lod/full-detail-vs-lod-2km.png)

## LOD 2.0: distance, levels, shadows, hand-over

Status: the generation part is tested headless, the server part in the real dedicated server. **The client part is type-checked only; picture
and frame rate in the game are open.**

![Town with real shapes and shadows, computed headless](docs/images/lod/town-shapes-and-shadows.png)

### Why the chosen distance had no effect

| Seen in the game | Cause | Now |
|---|---|---|
| Further view at the sides than ahead | `SkyManager.Update` sets the far plane of the camera every frame, at most 2,800 blocks. A far plane limits depth, not distance: at the edge of a wide picture that is about 1.4 times as far. The covered area was also a square | The far plane follows the chosen distance (`Camera.onPreCull`, no patch) and the covered area is a circle |
| 4096, 8192 and 16384 look the same | The same limit, and the haze of the game, which leaves under 2% of the light at 4 km | Same fix; "Haze: Clear" thins the haze in good weather. Rain, storms, water and fog commands stay as the game wants them |
| Native distance 32 hardly larger | Three causes: the value was only negotiated while joining; the server lit about 40 chunks per second and player and makes about 45 new ones; 32 needs 4,489 chunks, thus about two minutes standing still | Changes apply while playing, and lighting and sending get extra rounds while a large radius fills. New land is still made at about 45 chunks per second, saved land came at about 180. While driving through new land the outer ring cannot fill. The distant view starts behind what is really loaded |

The size 1024 of a world is only its start area. The generator has no border there, and the real server confirms it (`fixedSize=false`).

### Levels

Every level is a real mesh of its own. The error limit is in pixels of the screen (3, 1.5 or 0.75).

| Level | Distance from | Ground grid, Balanced | Trees | Buildings |
|---|---|---|---|---|
| Loaded chunks | 0 | the game | the game | the game |
| Real blocks | edge of the loaded chunks | – | the game's models with their own levels | the game's block shapes and textures, 192 to 768 blocks |
| L0 | 0 | 1 m | four crossing pictures per tree | block outlines with sloped roofs, ramps and stairs, recessed windows |
| L1 | 256 | 2 m | four, then two pictures | outline in 2 m steps |
| L2 | 512 | 4 m | two pictures | coarser outline |
| L3 | 1,024 | 8 m | two pictures | coarser outline |
| L4 | 2,048 | 16 m | rows for groups | tall silhouettes |
| L5, L6, L7 | 4,096, 8,192, 16,384 | 32 m and more | rows for groups | tall silhouettes |

4 km uses L0 to L5, 8 km L0 to L6, 16 km L0 to L7. Shapes of blocks are read from the block meshes of the game, so a roof block is a slope and
not a cube. All 2,108 buildings were read that way in the real server.

### Shadows

| Setting | Effect |
|---|---|
| Off | No additional shadow |
| Low | Hills shade the land (ray along the real heights) |
| Medium | Also trees and buildings of the distant view |
| High | Also real shadows of near buildings, as far as the game draws shadows |
| Ultra | Also of near trees |

The distant shade is computed on a worker from the direction of the sun and mixed into the ground. It is renewed as the sun moves, tile by tile.
Where the chunk is loaded only the game draws, so there is no double shadow. Buildings and crowns themselves receive no distant shadow.

### Hand-over between loaded chunks and distant view

Before, the distant ground had a hole under every loaded chunk. When the game removed one, a worker had to build a new mesh first.
Tiles near the player now hold every chunk, sorted. Showing or hiding one selects finished triangles (0.03 to 0.07 ms) before the same
picture is drawn. A chunk replaces the distant form only after its last mesh is there. Tiles, near models and trees are prepared inside of the
loaded edge and in the direction of travel; what lies behind stays.

`tools/test-lod.sh 414141 natural-v1 driving` drives with real tiles and a model of the loaded chunks:

| Case | Chunks handed over | Gaps now | Gaps with the old method |
|---|---|---|---|
| 16 m/s | 85 | 0 | 85, up to 0.29 s |
| 30 m/s | 170 | 0 | 169, up to 0.25 s |
| 60 m/s | 322 | 0 | 322, up to 0.26 s |
| Turn round at 60 m/s | 218 | 0 | 218, up to 0.27 s |
| Every third chunk never arrives | 234 | 0 | 233, up to 0.28 s |
| No work possible for 3 s | 93 | 0 | 93, up to 0.23 s |

After a teleport ground stood everywhere nearby after 0.7 to 1.5 s. That wait remains, because nothing can be prepared for an unknown place.

There is no soft blend between two levels: the materials of the game offer none, and a new shader cannot be built or checked here.

### Cost

| Balanced, 4 km | Triangles before | Now | Mesh memory before | Now |
|---|---|---|---|---|
| Forest | 486,000 | 471,000 | 30 MB | 29 MB |
| Centre of a large city | 1,129,000 | 1,358,000, of these 795,000 buildings | 67 MB | 84 MB |

The step on the main thread took under 2.3 ms in 99% of the frames; single steps took 11 to 19 ms with four tests running at once. Shade costs about 12 ms of a worker per tile. The shapes of all buildings take 91 MB instead of 46 MB.

### Diagnostics

`PP7_LOD_STATE` in the client log and the HUD (`Ctrl+F8`) show: chosen and visible distance, far plane, fog, land shown in eight directions,
native distance wanted, granted and displayed, waiting chunks, tiles per level, `chunksHandedToLod`, `visibleGaps`, `longestGapMs` and whether the
world has a border.

### Existing worlds

The generator and all 32 reference digests are unchanged. A world stays bound to the build it was made with, so an older test world keeps the
older distant view. Create a new test world for this version; nothing is converted.

## Part 1: LOD rework

### Structure

| File in `InfiniteWorld.Generation` | Task |
|---|---|
| `LodPlan.cs` | Round view area and its quadtree of tiles |
| `LodTile.cs`, `LodWater.cs`, `LodForest.cs`, `LodStructures.cs` | One tile: ground, textures, roads, rivers, lakes, trees, buildings, bridges |
| `LodMesher.cs` | Meshes, edges, cut-outs, saved changes, texture weights |
| `LodSwitch.cs`, `LodShade.cs` | Hand-over of single chunks, look-ahead, count of gaps; shade |
| `LodStreamer.cs` | What is built, uploaded, shown and freed, and when |
| `LodTileStore.cs` | Tiles on disk and in memory |
| `LodEditLedger.cs` | Which chunks were changed, across sessions |

None of these files uses Unity, so all of it is tested headless. The client class
`ProceduralDistantRenderer` only observes the game, uploads finished arrays and draws them.

### What changed

| Topic | Before | Now |
|---|---|---|
| Covered area | Circle (since Preview 13) | Square; since LOD 2.0 a circle again, with the chosen radius in every direction |
| Ground | Regular grid per tile | Adaptive mesh with a bounded height error; flat land costs little |
| Tile borders | Seams repaired after the fact | Same heights on both sides, plus skirts |
| Changing detail | Tile by tile | A whole branch swaps at once; no hole, no double surface |
| Rivers | Up to 256,000 triangles per far tile | Ribbons that follow the river, 19,000 triangles in a whole 8 km radius view |
| Forests | Sparse pages of real tree models within a budget | Real models near, pictures of the same models up to the horizon |
| Far trees | Dropped by budget | A fixed share, enlarged so that the forest keeps its density |
| Crown sizes | – | Measured from the installed tree models at start |
| Buildings | Block copies up to a budget | Also outlines from the real prefab blocks, at every distance |
| Bridges, roads | Partly missing far away | Bridge decks as geometry, road surfaces blended into the ground |
| Turning the camera | Could swap trees | Near trees are chosen by distance only |

### Water, trees and buildings in their real look

First seen in the game: distant water looked like a missing texture, trees like cones, and many buildings turned blue. The causes:

| Seen | Cause | Now |
|---|---|---|
| Water like a void texture | The material asked for the transparent variant of Unity's “Standard” shader. The game ships that variant only together with emission, so another one was used, with one flat dark colour | The game's own shader for distant water, `Game/Water Distant Surface`, with the textures of the game's water material |
| Trees as cones | Simple crowns were the only distant shape | The picture level every installed tree model already has (eight views of the real tree) |
| Blue buildings | Each column took the colour of its topmost block for roof and walls, and glass was a fixed blue. One glass railing coloured a whole wall, and every coarser step took the highest column | Every exposed wall block and roof column has the average colour the game stores with its texture, paint and rotation included. Coarser steps average |

**Water.** The shader lays its waves in world space, so near and far water continue each other. Far water is opaque, as the shader makes it
by itself at a distance. The meshes carry the tangents the shader needs. The shader drops pixels where the depth picture of the scene holds
no ground; distant ground is not in it on every path, so a neutral depth is bound for distant water. If the shader is missing, the ground
shader draws water in the colour of the game's map; the log then says `fallback`.

**Trees.** Near trees are the game's models with all their detail levels, as before. Beyond them the same picture is drawn from one sheet:

| Distance | Shape |
|---|---|
| Near trees, by budget | The game's models, from full detail to their own picture level |
| Tiles with every tree | Two crossing pictures per tree, same size, direction and place as the model |
| Coarser tiles | Two crossing rows of several trees for a group of trees |

At start the client reads the pictures from the installed models, one per frame, and a worker joins them to a sheet of 2048×2048 pixels
(22 MB with its smaller versions). Nothing of it is stored or part of a package. The smaller versions keep the covered area and the colour at the
leaf edges, so crowns do not get thin or dark with distance. 29 of 32 species have such a picture; azalea, stump and plains shrub keep the
simple crown. `tools/export-lod-view-assets.py` makes the same data from a local installation for the preview pictures.

**Buildings.** All tones lie in one small lookup texture, so a whole town remains one material. Equal neighbours are joined to larger faces;
the permitted difference grows with distance.

### Saved changes

A changed chunk is never drawn from the generator. Its state comes from the server snapshot; until that
arrives, the chunk stays without trees and buildings. The list of changed chunks survives a restart, so a
felled tree cannot reappear while a rejoining client waits. Change notices were lost when more than 512
chunks changed at once; the limit is now 65,536 on both sides.

### Tiles on disk

`userdata/IWE/LodTiles-v10/<world>`, at most 256 MB, oldest first out. A file is bound to world, world
profile, generator identity and tile format, and carries a checksum. Files that do not match or are
damaged are computed again. Only generated data is stored, never player changes.

## Part 2: performance

6-core VM without GPU, Mono, single runs, seed 414141. These are not frame times of the game.
"Before" is `natural-v1` before this phase; "Release" is 1.0.0 / Preview 15. Rows with two values are
two places.

### Native chunks

| Item | Release | Release profile now | `natural-v1` before | `natural-v1` now |
|---|---|---|---|---|
| First complete chunk in new land | 299 s | 9.4 s | 67 s | 2.8 s |
| First chunk after a far teleport | over 4.5 minutes | 16.3 s | not measured | 3.5–3.7 s |
| Further chunk, median | 5.1 ms | 3.7 ms | 3.6 ms | 2.2 ms |
| Further chunk, 99th percentile | 6.2 ms | 5.4 ms | 4.5 ms | 3.3 ms |
| 1024 chunks, 1 thread | 5.3 s | 3.9 s | 3.7 s | 2.3 s |
| 1024 chunks, 4 threads | not measured | not measured | 1.8 s | 0.7 s |

Checks with 16 digests show that release landscapes are bit-identical. The causes were repeated planning,
one lock for all planners, and neighbours planned one after another.

### Distant landscape, Balanced

| Item | Before | Now |
|---|---|---|
| One tile of each level 0 to 4 at 0,0 with roads, cold | 111 s | 4.9 s |
| Ground and water triangles, 2 km tile with rivers | 234,000 | 3,000 |
| Ground and water triangles, 8 km tile with rivers | 256,000 | 5,900 |
| Whole view, 8 km radius | not measured | 117 tiles, 1.23 million triangles, 955,000 of them trees |
| 4 km radius from nothing, 5 threads | not measured | 13 s |
| 1 km radius, first complete view | not measured | 5.1 s |
| Same place after a rejoin | – | 0.08 s from disk, nothing generated |
| Disk per tile | – | about 18 KB |

| Quality, 4 km radius | Triangles | Mesh memory | Time, 5 threads |
|---|---|---|---|
| Performance | 306,000 | 12 MB | 12 s |
| Balanced | 703,000 | 28 MB | 13 s |
| Quality | 838,000 | 32 MB | 17 s |
| Ultra | 838,000 | 32 MB | 21 s |

At 4 km, Quality and Ultra give the same meshes. Ultra differs through radius, near objects and cache size.

### Real look of water, trees and buildings

Computed by `tools/headless-lod.sh` with tree pictures and buildings of an installed game. Meshes and times are real, frame rates are not measured.

| Balanced | Triangles | Mesh memory |
|---|---|---|
| Forest, 4 km radius, before | 703,000 | 28 MB |
| Forest, 4 km radius, now | 486,000 | 30 MB |
| Centre of a large city (477 lots), 4 km, now | 1,129,000, of these 537,000 buildings | 67 MB |
| Same, 8 km | 1,454,000, of these 551,000 buildings | 88 MB |

There is one additional draw call per visible tile with trees. The tree sheet takes 22 MB of graphics memory, the building tones 0.25 MB.

In the dedicated server all 2,108 buildings of the catalogue were read with their real textures: 129 different tones, none with a blue average,
46 MB for all of them together, 16 ms per building including loading (on a worker, once).

### Main threads

| Item | Before | Now |
|---|---|---|
| Server, interest of 16 standing players, every 250 ms | 50 ms | 0.02 ms |
| Same, all 16 crossing chunk borders at once | 51 ms | 4 ms |
| Client scheduler per frame, 99th percentile | not measured | 0.12 ms |
| Client scheduler, longest step | not measured | 2–4 ms, when the plan changes |

- A teleport cancels useless tile work at once. The server no longer plans places everybody has left.
- The client gives planners only its current worker budget.
- Chunk numbers from clients outside the native range are refused. A cast could name a different, nearby
  chunk before.
- Mesh data is not kept a second time in main memory after the upload.

### Cost in picture quality

- Since LOD 2.0 distant trees shade the ground, but not each other. Far away one row of pictures stands for several trees.
- Far ground may be off by the set pixel error: 3, 1.5 or 0.75 pixels.
- Release landscapes and generated `natural-v1` ground were not simplified for speed.

## Tests

```bash
tools/test-lod.sh                       # all sections, 2 seeds, 2 profiles; or: "7" natural-v1 "streaming edits"
tools/test-server-streaming.sh
tools/headless-lod.sh render --x 3000 --z -2500 --yaw 45 --pitch -8 --up 70 --out view.png
tools/headless-lod.sh bench  --radius 4096 --quality Quality
tools/headless-lod.sh region natural-v1 414141 32 4
```

`test-lod.sh` checks height error, borders between all levels, cut-outs for native chunks, rivers, lakes,
forest density, tree pictures, building colours, saved changes, the tile store, buildings, bridges, streaming (first view, walking, late
answers, teleports to ±3 × 10¹², rejoin) and town layouts.

## Known limitations

- The client mod cannot be compiled on the development machine without the game client. Its sources are type-checked against
  Unity 2022.3.62, Harmony and the recorded functions of the game. The server mod is compiled and run in the real dedicated server.
- No blending between detail levels: a tile switches in one frame. That would need a new shader, which
  cannot be validated without a GPU.
- Distant buildings have the average colour per block, not the texture itself: windows and bricks are visible as areas, not as patterns.
- A first visit to new land still takes seconds until its first chunk is ready.
- Rural planning is the largest part of a cold distant view.
- Native chunks still end at blocks −524,288 to 524,287.
