# World generation

[← Main README](../README.md)

This library decides what the world looks like. It contains no game or Unity calls. Native chunks,
distant terrain, the bootstrap world and dashboard previews all use it, which keeps them consistent.

**The central rule:** the same seed, settings and generator version must give the same result,
regardless of the order in which areas are visited. Do not use shared random state, file order or
the current time in planning code.

## Planning order

| Step | Files | What it does |
|---|---|---|
| 1. Terrain | [`CoherentTerrain.cs`](CoherentTerrain.cs) | Continuous height and landscape type |
| 2. Water | [`HydrologyPlanning.cs`](HydrologyPlanning.cs), [`LakePlanning.cs`](LakePlanning.cs) | Rivers flowing to lakes |
| 3. Settlements | [`SettlementPlanning.cs`](SettlementPlanning.cs) | Position, size, streets, zones and lots |
| 4. Regional roads | [`RegionalRoads.cs`](RegionalRoads.cs), [`TerrainRoadRouting.cs`](TerrainRoadRouting.cs), [`BridgePlanning.cs`](BridgePlanning.cs) | Connections, cuts, fills and bridges |
| 5. Rural POIs | [`RuralPlanning.cs`](RuralPlanning.cs) | Roadside and wilderness places with access roads |
| 6. Prefab footprints | [`VanillaPrefabSelection.cs`](VanillaPrefabSelection.cs) | Chooses an original POI and levels its ground |

[`AdvancedWorld.cs`](AdvancedWorld.cs) combines these steps with biomes, surface materials,
subsurface layers and ores. [`DecorationPlanning.cs`](DecorationPlanning.cs) plans vegetation.

### Terrain

Landscapes are plains, hills, highlands, mountains, valleys and gorges. The release profiles are
`balanced-v2` and `highlands-v2`. The experimental profile [`natural-v1`](../M8_NATURAL_WORLDGEN.md)
adds eroded mountains, valley networks, linked rivers and habitat-based vegetation. Its code is in
[`NaturalTerrain.cs`](NaturalTerrain.cs), [`NaturalHydrology.cs`](NaturalHydrology.cs) and
[`NaturalVegetation.cs`](NaturalVegetation.cs).

### Water

Each 4,096-block catchment is solved on a 33 × 33 grid. A shortest-path search leads its headwaters
to the lowest sink, so rivers end in a lake. River gradients are limited to 2.5%. Lake shorelines
use a 16-block field and may contain islands.

### Settlements

Each 4,096-block cell can hold one settlement: hamlet, village, small town, medium town or large
city. Lots belong to zones such as downtown, commercial, industrial and residential. A settlement
that conflicts with water is rejected as a whole. Layouts still follow a square grid.

### Roads and bridges

Neighboring cells agree on one shared route by planning only their east and north edges. The route
search follows the terrain with a grade limit of 9%, up to 4 blocks of fill and 12 blocks of cut.
Bridges need at least 4 blocks of clearance and use ramps of up to 8%. Up to 512 route plans are
stored on disk with checksums by [`RoadPlanStore.cs`](RoadPlanStore.cs).

### Original POIs

The generated catalog contains 527 eligible prefabs, each in four rotations. Selection considers lot
size, height, zone, biome, settlement size and distance to the same prefab. Bridge tiles, navigation
helpers and generator-only prefabs are excluded. The catalog holds metadata only; the prefab
files come from the installed game.

## World generation settings

Defined in [`WorldgenOptions.cs`](WorldgenOptions.cs). Changing a value changes the world's fingerprint.

| Group | Key | Range | Default |
|---|---|---|---|
| Hydrology | `riverDensity` | 0–100 | 65 |
| | `riverSize` | 25–200 | 100 |
| | `lakeFrequency` | 0–100 | 100 |
| | `lakeSize` | 25–200 | 100 |
| | `largeLakeFrequency` | 0–100 | 20 |
| | `dryRiverbeds` | 0–1 | 0 |
| Terrain | `heightVariation` | 25–175 | 100 |
| | `mountainHeight` | 0–175 | 100 |
| | `mountainFrequency` | 25–200 | 100 |
| | `hillFrequency` | 25–200 | 100 |
| | `roughness` | 0–200 | 100 |
| | `valleyDepth` | 0–175 | 100 |
| Biomes | `biomeScale` | 25–400 | 100 |
| | `forestWeight` | 1–200 | 100 |
| | `snowWeight` | 0–200 | 100 |
| | `desertWeight` | 0–200 | 100 |
| | `burntWeight` | 0–200 | 55 |
| | `wastelandWeight` | 0–200 | 75 |
| Vegetation | `vegetationDensity`, `treeDensity`, `groundDensity`, `decorationDensity`, `clustering`, `clearings` | 0–200 each | 100 each |
| Settlements | `cityDensity` | 0–100 | 65 |
| | `villageFrequency` | 0–200 | 100 |
| | `urbanDensity` | 0–100 | 85 |
| POIs | `wildernessDensity` | 0–100 | 45 |
| | `ruralDensity` | 0–100 | 50 |
| | `farmFrequency` | 0–200 | 100 |
| | `minimumPoiSpacing` | 128–512 | 256 |
| Roads | `roadConnectivity` | 0–100 | 100 |
| | `accessRoadFrequency` | 0–100 | 75 |
| Natural (`natural-v1` only) | `erosion`, `mountainSharpness`, `riparianVegetation` | 0–200 each | 100 each |
| | `treeLine` | 50–150 | 100 |

The five settlement weights run from hamlet to large city and must total 100. Their default is
`20,30,25,20,5`.

## Distant terrain data

This library also prepares LOD data on the CPU; see [LOD rework](../M8_LOD_REWORK.md). The [terrain mod](../InfiniteWorld.Terrain.Experiment/README.md)
uploads and draws it.

| Files | Purpose |
|---|---|
| `LodPlan`, `LodStreamer` | Choose tiles in a square area; schedule, cancel, show and free them |
| `LodTile`, `LodWater`, `LodForest`, `LodStructures` | Content of one tile |
| `LodMesher` | Meshes, borders, cut-outs for native chunks, saved changes, texture weights |
| `LodTileStore`, `LodEditLedger` | Tiles on disk and in memory; chunks known to be changed |
| `ProceduralLod`, `HydrologyLodMesh`, `LodSeams`, `LodSurfaceStore`, `LodRefinementStore`, `LodPreviewBuilder` | Previous pipeline, kept for older tests and benchmarks |
| `LodWorkBudget`, `LodQuality`, `LodGraphicsSettings` | Work limits and quality profiles |
| `StaticBlockSnapshot`, `BridgeLodCoverage`, `BuildingLodCoverage` | Block copies of nearby distant buildings and bridges |

## Changing the generator

1. Update the relevant algorithm version when output changes.
2. Expect existing worlds to be refused, because generator identity is part of their profile.
3. Regenerate `*.Generated.cs` files with the scripts in `tools/`; do not edit them.
4. Run `test-generation.sh`, `test-coherent.sh`, `test-hydrology.sh`, `test-pp14-roads.sh` and
   `test-m8.sh` from `tools/`.
   Also run `test-natural-worldgen.sh`.
5. If release landscapes must stay valid, run `tools/legacy-generator-contract.py review`; it fails
   when one of them changed.
6. Test in a new world and preserve existing saves.

More background: [architecture](../M8_WORLD_GENERATION_ARCHITECTURE.md),
[hydrology](../M8_HYDROLOGY.md), [roads](../M8_ROAD_NETWORK.md),
[settlements](../M8_SETTLEMENTS.md) and [PP14](../M8_PLAYABLE_PREVIEW_14.md).
