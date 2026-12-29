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

## Part 1: LOD rework

### Structure

| File in `InfiniteWorld.Generation` | Task |
|---|---|
| `LodPlan.cs` | Square view area and its quadtree of tiles |
| `LodTile.cs`, `LodWater.cs`, `LodForest.cs`, `LodStructures.cs` | One tile: ground, textures, roads, rivers, lakes, trees, buildings, bridges |
| `LodMesher.cs` | Meshes, edges, cut-outs, saved changes, texture weights |
| `LodStreamer.cs` | What is built, uploaded, shown and freed, and when |
| `LodTileStore.cs` | Tiles on disk and in memory |
| `LodEditLedger.cs` | Which chunks were changed, across sessions |

None of these files uses Unity, so all of it is tested headless. The client class
`ProceduralDistantRenderer` only observes the game, uploads finished arrays and draws them.

### What changed

| Topic | Before | Now |
|---|---|---|
| Covered area | Circle (since Preview 13) | Square, at least the chosen radius in every direction |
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
| Near radius (256, 512 or 768 blocks) | The game's models, from full detail to their own picture level |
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

- Trees in the distance cast no shadows. Far away one row of pictures stands for several trees.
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
