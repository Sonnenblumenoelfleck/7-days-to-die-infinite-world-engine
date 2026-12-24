# Natural landscapes: the `natural-v1` profile

[← Main README](README.md) · [Generation library](InfiniteWorld.Generation/README.md)

Status: implemented and tested **without the game**. Not accepted in the real client, not the
default, and not part of a release. `balanced-v2` and `highlands-v2` are unchanged.

## Why a new profile

| Problem in the release landscapes | Cause |
|---|---|
| Rectangular maze of ridges aligned to the block axes | Value noise with folded ridges |
| Salt-and-pepper biomes, snow beside desert | Independent high-frequency biome noise |
| Square trenches about 2 km wide around lakes | Lake grid border treated as shoreline |
| Straight 45° rivers, rarely more than one branch | 112-block routing lattice without curves |
| Long road detours, few rural places | Steep ground; POI entrances facing away from roads |

Fixing these changes every world, so the fixes exist only in a new profile.

## Comparison

Same seeds and coordinates, 16 km windows. Left: release, right: `natural-v1`.

![Seed 7 at 10000, 5000](docs/images/natural-v1/seed7_x10000_z5000.png)
![Seed 20261116 at 50000, 0](docs/images/natural-v1/seed20261116_x50000_z0.png)
![Seed 99 at -50000, -50000](docs/images/natural-v1/seed99_x-50000_z-50000.png)
![Seed 1234567 at 100000, 100000](docs/images/natural-v1/seed1234567_x100000_z100000.png)

Vegetation in `natural-v1`, 2 km windows: stands, clearings and denser growth at water. The release
algorithm is not shown here.

![Vegetation](docs/images/natural-v1/vegetation-2km.png)

Playability, 12 km windows, three seeds (414141 at 0,0; 7 at 10000,5000; 20261116 at −50000,−50000):

| Metric | Release | `natural-v1` |
|---|---|---|
| Drivable ground (slope below 0.55, dry) | 82% | 97–99% |
| Largest connected part of it | 94–96% | 100% |
| Regional roads routed | 89–100% | 94–100% |
| Road length compared with a straight line | 1.34–1.58 | 1.12–1.17 |
| Rural POIs in the central 4 km cell | 0–1 | 11–17 |
| Bridges in the window | 0 | 4–14 |

"Drivable" is a slope threshold, not a vehicle test.

## How it works

1. **Uplift.** Warped gradient noise forms mountain belts with massifs, spurs and old or young
   ranges. Broad saddles cross every range as passes.
2. **Regional features.** Buttes and dunes in arid lowlands, hollows in cold ones, tablelands, and
   in 62% of all 7 km cells one landmark: volcano, crater, rock domes, escarpment, basin or canyon.
3. **Valley network.** Each 4 km cell has a valley node that leads to its lowest lower neighbour.
   Valley floors only fall, so rivers can cross many cells.
4. **Erosion.** Six rounds of drainage, stream incision, slope failure and soil creep on a 32-block
   lattice. Every step reads direct neighbours only; the halo is wider than the number of steps.
   Tiles are therefore bit-identical regardless of load order.
5. **Climate.** Temperature, humidity, altitude and rain shadow choose the biome. Wasteland cores
   are surrounded by burnt forest.
6. **Water.** Rivers follow eroded valleys as curves, join at confluences and continue through water
   gaps into the next basin. Lakes fill real depressions. Banks are always higher than the water.
7. **Vegetation.** Stands, thickets and clearings depend on moisture, slope, altitude and water. The
   tree line is a temperature limit, not a contour. Only the verified Vanilla catalog is used.
8. **Places.** Settlements search further for open, dry ground. Wilderness buildings face the
   nearest road; about one in four candidates stays remote.
9. **Towns.** A main street carries the regional road through town. Blocks of different length lie on
   both sides, two rows of lots deep. Zones are connected areas: downtown in the centre, shops along
   the main street, a civic block, housing around them, industry at one edge, outskirts. Some cross
   streets are missing, but every lot keeps a street and every street stays connected. Outlines are
   irregular. Hamlets are one street with a short track.

![Natural towns by zone, from hamlet to small city](docs/images/lod/natural-towns.png)

The start area is gentle, temperate and dry for every seed. Coordinates are 64-bit throughout.

### New settings

Valid only with `natural-v1`; release profiles reject them. The existing settings also apply,
except that `riverDensity` now selects connected wet regions rather than single catchments, and
`lakeFrequency` yields fewer lakes where a river flows through a basin.

| Key | Range | Default | Effect |
|---|---|---|---|
| `erosion` | 0–200 | 100 | Depth of eroded valleys and gullies; 0 disables erosion |
| `mountainSharpness` | 0–200 | 100 | Rounded old ranges (low) or sharp young ranges (high) |
| `treeLine` | 50–150 | 100 | Lower or higher temperature-based tree line |
| `riparianVegetation` | 0–200 | 100 | Additional growth along rivers and lakes |

Select the profile in the dashboard, or set `IWE_TERRAIN_SHAPE=natural-v1` for the bootstrap tool.

## Existing worlds

World profiles store a hash of the generator sources. Adding a profile changes these files even if
release landscapes stay the same. `tools/legacy-generator-contract.py` keeps the release identity
only for source files that were reviewed: 16 digests over terrain, biomes, columns, water,
settlements, roads and vegetation must equal those recorded from the release sources. Any
unreviewed edit produces a new identity, and existing worlds are refused instead of changed.

`natural-v1` has its own identity, `NaturalGenerationId`. Every change to its generator, or to the
shared generator sources, changes that identity, so test worlds may need to be recreated until the
profile is accepted.

After editing generator sources:

```bash
python3 tools/legacy-generator-contract.py review   # fails if a release landscape changed
python3 tools/generate-build-identity.py
```

## Headless tools

These need Mono and the .NET Framework 4.7.2 reference assemblies, but no game, GPU or Unity.

```bash
tools/headless-worldgen.sh compare --seeds 414141 --x 0 --z 0 --size 16384 --resolution 512 --vegetation 0
tools/headless-worldgen.sh render  --shape natural-v1 --seeds 7,99 --x 3300 --z -3900 --size 2048 --resolution 512
tools/headless-worldgen.sh measure --shape natural-v1 --seeds 414141 --size 8192 --resolution 512
tools/headless-worldgen.sh play    --shape natural-v1 --seeds 414141 --x 0 --z 0
tools/headless-worldgen.sh bench   --shape natural-v1
tools/test-natural-worldgen.sh                # all sections; or: "land water"
```

Without `--x`/`--z`, `render`, `compare` and `measure` visit (0,0), (10000,5000), (50000,0),
(−50000,−50000) and (100000,100000). Size must be a multiple of the resolution. Each run writes PNG
and JSON files with seed, coordinates, profile, options and build to a new directory below
`artifacts/worldgen/`.

`test-natural-worldgen.sh` checks release digests, tile overlap, load order, threads, distant
coordinates, spikes, seams, repetition, biome speckling, uphill rivers, open water faces, borders
between catchments, trees in water or on rock, vegetation on roads, options, spawn and LOD meshes.

## Known gaps

- Client and server mods were not compiled here, because the game assemblies are missing. The generation
  library of both roles compiles.
- Nothing here has been seen in the game: block placement, water simulation, vehicles, visuals,
  frame rate, streaming and multiplayer are open.
- Ground is gentler overall than in the release. Whether it feels varied enough needs play testing.
- One or two of about 18 regional roads per window can still be impossible to route.
- Some rapids drop up to 1.5 blocks where a tributary joins a lower river.
- Very small lakes can look angular because the lake grid is 16 blocks.
- `tools/test-m8.sh` fails with "PP6: rural candidates exist". It also fails on the unchanged
  release: the default release profile yields no rural POIs in the 25 tested cells since the PP14 road routing.
  This cannot be fixed there without changing existing worlds.

## Performance before the optimisation phase

Measured on a 6-core CPU-only VM with Mono, single runs. These are not game frame times.

Values before the performance phase. Current ones, and what changed, are in
[M8_LOD_REWORK.md](M8_LOD_REWORK.md#part-2-performance).

| Item | Release | `natural-v1` | Note |
|---|---|---|---|
| Terrain, first chunk in a new 4 km tile | 0.4 ms | about 300 ms | See below |
| Terrain, further chunks in that tile | 0.32 ms | 0.26 ms | |
| Terrain samples for a 16 km view, first time | 35 ms | 7.6 s | Builds many tiles |
| Same view again | 20 ms | 20 ms | |
| River plan per catchment | 84 ms | 409 ms | Includes linked neighbours |
| One regional road | 2.7 s | 0.6 s | Release run had other load |
| First complete chunk with roads and POIs | 282 s | 55 s | Release run had other load |
| Retained memory | 5 MB | 49 MB | Tile caches are bounded |

**The step from 0.3 ms to about 300 ms** is a one-time cost per 4 × 4 km tile, not per chunk. It pays for
erosion on 281 × 281 nodes, of which only 129 × 129 are kept; the rest is the halo that guarantees
seamless tiles. Concurrent requests for a tile share one build, and at most 256 tiles are kept.
A stall is possible if the game asks for a new tile on its main thread. That has not been measured.

Suggestions at that time; items 6, 7 and 8 are done, item 1 only for roads and rural places:

1. Build tiles ahead of the player on a worker, in the direction of travel.
2. Store finished tiles on disk, like road plans.
3. Erode several tiles in one pass: a 2 × 2 block shares its halo and needs about half the nodes per tile.
4. Skip fine noise octaves and valley tests where they have no influence.
5. Use coarse, un-eroded terrain for very distant LOD, if the transition stays invisible.
6. Plan roads asynchronously. Road planning dominates the first complete chunk in both profiles.
7. River LOD meshes still take 1–6 s for 2–4 km tiles; most time goes into repeated height samples.
8. Vegetation LOD: evaluate instancing, impostors and a hierarchical forest representation.

Already fixed because they were defects: the river LOD mesh scanned every river segment for every cell
(21.5 s, now about 3 s for a dense 2 km tile), and distant players could evict each other's terrain tiles.

## Tests in the real game

1. Create a new 1024 world with `natural-v1`; confirm that an existing release world still opens.
2. Compare several blocks with a headless map of the same seed and coordinates.
3. Walk along a river across a 4 km border; check water, banks, a lake inlet and a rapid.
4. Drive a regional road over a pass and across a bridge into a settlement.
5. Visit a mountain, a landmark, a tree line and all five biomes; check biome tint and materials.
6. Fell trees, save, restart, and confirm that they stay removed.
7. Enter wilderness POIs and check foundations and access roads.
8. Record stalls when entering new 4 km tiles, then distant terrain and seams.
9. Repeat with two clients in distant regions.
