# Playable Preview 5 — implementation and validation record

Target: original Linux 7 Days to Die V3.4.0 b10, Unity 2022.3.62f2. OpenGL is the preferred live renderer. This record separates implementation, data checks, native API tests and visible acceptance. Pending items below are not claims of success.

## Recovery

The initial tracked working tree was clean at `be53885` (`Basic City gen (one debug city), basic poi placement and tagging`). Two untracked files survived the crash: `tools/Preview5CatalogProbe.cs` and `tools/install-preview5-catalog-probe.sh`. Both were preserved and continued. No AGENTS.md was found. Previous PP4 releases, worlds and validation directories were preserved.

The crash also left `/tmp/pp5-*` IL inspections and a `pp5-audit-01` test root in the earlier immutable PP4 source snapshot. That audit reported rotation-composition differences even at rotation zero. Those logs are failed investigations, not successful validation. The new audit removes the unnecessary deep clone and enables the original asset ID mapping.

The installed original assemblies were hashed again and match the handoff exactly:

- Client `v340b10-client`: `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`.
- Server `v340b10-server`: `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`.

No original game assembly or bundle was overwritten. The old finite-name assumption in `check-b10-pair.py` was updated to compare the actual standalone world assets as well as package identities.

## Prefab fidelity

The b10 signature is `Prefab.Load(name, applyMapping, fixChildBlocks, allowMissingBlocks, skipLoadingBlockData)`. PP4 passed false for every boolean. That skips the prefab's block-ID mapping; saved prefab-local IDs can select unrelated runtime blocks/shapes. The damage was therefore present before rotation, rather than being evidence of a newly invented rotation encoding.

Production city templates and the legacy remnant now load with mapping and child repair enabled, while missing blocks still fail. Native `Prefab.RotateY(false, rotation)`, `PrefabInstance`, and the original decorator/copy path continue to own shape orientation, coordinates, volumes, multiblocks, tileentities and bounds. No rotation bits or fake POI identities were added.

The catalog was regenerated from the actual mapped originals: six asset names × four horizontal orientations = 24 descriptors. The native read-only audit compares each direct rotation against repeated native quarter turns, with **zero block-data differences for all 24 cases**. This audit creates no native world chunks. It is distinct from placement testing.

The placement probe now selects actual regional lots covering all 24 name/orientation combinations. It compares stable nonterrain block raw data and damage at world positions, checks saved tileentity types and actual child-parent relationships, and records native transformations separately. Vanilla sleeper marker blocks become air during volume creation; native placeholder replacements and multiblock parents are explicitly counted. Terrain filler is evaluated through the final terrain sampler rather than compared to a literal filler block. Native placeholder choices and multiblock parent substitutions are not falsely described as byte-identical copies. Persistent destroyed blocks and one original storage inventory per tested placement are checked after restart.

Original identities, tags, quest tags, tiers, client replication, finder refresh and native entering-area difficulty paths remain in place. Sleeper activation, trader quests and resets remain separately unaccepted.

## Negative X blue / negative Z yellow

Read-only inspection of the installed GLCore MicroSplat/Game programs revealed an RGB multiplier equivalent to:

```
clamp(worldPosition.xyz + approximatelyOne.xyz + 9999.0, 0.0, 1.0)
```

The shader multiplies terrain albedo by that vector. At negative X around -10000 it removes the red component; at negative Z it removes blue. This accounts for the directional cyan/blue and yellow reports, including their interaction, without invoking fog or integer modulo. Plant shaders do not use this terrain-only expression.

`tools/build-preview5-shader.py` verifies the exact b10 terrain bundle SHA256 (`df42899fec3a71ba9720d810a8875b870ad4baa2072bf5153a04e6189701d537`) before creating a private shader-only bundle. It changes the sentinel to `1e20`, making the saturated multiplier the identity throughout the entire Int64 coordinate domain. This removes the erroneous coordinate-dependent multiplier; it does not apply a yellow/blue correction filter. GLCore program byte lengths and Vulkan SMOL-V literal lengths remain unchanged. Other shader program bytes and dependencies are verified unchanged. Native texture arrays, normals, roughness, lighting and atmosphere are retained.

The private bundle contains only the three shader objects and bundle index, not original texture arrays or prefab assets. It has a distinct serialized-file identity. Each observed IWE terrain renderer uses a scoped material clone and property block; disable restores its original material and releases clones. The original game bundle remains untouched. Both GLCore and Vulkan variants are patched, but binary modification is not proof of visible Vulkan correctness.

Building requires the existing UnityPy/LZ4 environment. `tools/asset-python.sh` finds it, first in `artifacts/tools/pp7-assets-env`; for another environment set `IWE_ASSET_PYTHON` to a Python executable with those modules. This supplements the existing Mono/Bash build; it does not replace it.

## Snow / Pine material transitions

PP4 supplied a single biome histogram to every fragment of a chunk. At a Snow/Pine boundary, that representation necessarily loses per-column biome information and jumps at chunk boundaries. The finite bootstrap's custom splat controls could also influence terrain outside their intended domain.

PP5 binds two 18×18 biome-mask textures per observed chunk renderer, covering its 16 columns plus a one-column halo. Stored native biome IDs are authoritative for loaded chunks. Missing halo columns use deterministic global biome sampling without generating chunks. Texture addressing uses positive modulo and a shared repeat phase with `_WorldDim=(18,18)`; world-space triplanar coordinates and lighting positions are not shifted. Bilinear interpolation sees matching globally addressed halo values across adjacent chunks. Native forest/snow/burnt/wasteland/desert channels remain unchanged.

Finite custom splat controls are replaced, in the scoped property block, by an explicitly transparent zero texture (including alpha). The original block textures and native TopSoil-broken generation fix remain active. On disable the original bindings and world dimensions are restored. A mesh upload updates masks again; this is not uncontrolled save regeneration.

Limit: a persisted neighbor whose biome differs from the generator may require a later neighbor upload to refresh a previously sampled fallback halo. Broad visible initial-mesh/hit/rebuild/reload/restart acceptance still requires recorded rendering evidence.

## Regional settlements and terrain

Lazy 4096-block planning cells use jittered candidate centers and a bounded nine-candidate terrain search. A 5×5 natural-height fit measures slope and earthworks. Rejected cells remain junction nodes in the road graph. City centers are not a hardcoded list. Plans are deterministic and limited to 32 resident cells.

There are four size classes: hamlets, villages, small towns and medium towns. Per-city street-block spacing varies between 80, 96 and 112 m. Original 42 m / 60 m prefabs must fit their lots. Orthogonal city grids choose a per-city axis orientation; lots face the corresponding street using all four audited prefab rotations. Residential, commercial, industrial and outskirts zones select from the six original assets. Configurable vacant plots remain graded open land. Arbitrary-angle grids, large metropolitan layouts and additional prefab assets remain extensions.

The fitted city surface retains gentle slopes. Lot centers receive individual integer foundation heights, smooth local leveling, and mapped prefab terrain summaries. A radial smoothstep blend around the whole urban footprint replaces the rectangular outer blend. Native generation, LOD, road columns, lot foundations and vegetation exclusion use `AdvancedWorldGenerator`'s common final sampler.

Generator-affecting parameters are persisted and fingerprinted:

- `IWE_CITY_DENSITY`: settlement candidate acceptance, 0–100.
- `IWE_REGIONAL_SETTINGS`: `sizeWeights;villageFrequency;wildernessDensity;urbanDensity;roadConnectivity`.
- Default: `25,35,30,10;100;25;100;100` (four size weights total 100; village multiplier 0–200; other densities 0–100).

Values are parsed from the saved public profile on both peers. Environment changes cannot alter a saved plan. A different implementation or settings combination requires a new world/profile; old saves are rejected rather than silently regenerated.

## Regional roads

`RegionalRoadPlanner` owns canonical east/north edges between adjacent planning cells. Every cell has a city or terrain junction node. Horizontal links provide an infinite backbone; even at minimum optional connectivity, each row has deterministic north connectors at least once per four cells. Higher connectivity adds redundant north links. This is a locally constructed connected graph, without an infinite-world MST or global enumeration.

Each edge has stable shared endpoints, a bounded terrain-cost portal search and 32 m route stations. City approaches follow the actual arterial axis; exterior elbows keep the route out of building lots. Shared approach elevations are fixed, and forward/backward envelope projection bounds the planned deck grade to 9%. Smooth road shoulders and real native `terrAsphalt`/gravel columns come from the same final sampler. Old isolated experimental corridors are now explicitly rural dirt trails; they are no longer presented as disconnected asphalt highways. Wilderness remnant placement is excluded from the new arterial reservation.

Road caches are bounded to 64 plans and 128 spatial tiles. Spatial tiles index only nearby segments; per-column sampling does not rescan the whole regional graph. Native vegetation excludes road reservations. No native chunks are generated for LOD or graph diagnostics.

Connectivity of planning nodes, final sampled asphalt, and actual native asphalt are separate checks. A 9% planned deck bound does not establish all intersections or city blends as vehicle-drivable. Earthwork maxima are exposed rather than hidden. There are no bridge or tunnel substitutes; routes can make substantial cuts/fills, and final driving/earthwork acceptance remains open until checked.

## HUD and diagnostics

Existing Ctrl+F8/F10/F11/F9 controls remain. Snapshots are under the isolated client's `userdata/IWE/Diagnostics`. Existing targeted native block ID, material, top texture, terrain-array index, stored biome, expected surface, TopSoil state, chunk readiness and observed vertex/material inputs remain available.

Added observations include per-column halo mask mode, actual property-block world dimensions, upload count/time, regional edge IDs, station count, measured planned grade and earthworks, and variable settlement spacing. Missing shader tint, exact targeted triangle vertex color, palette internals, server decisions or gameplay state remain unavailable instead of invented. Planning is bounded and runs through the existing async HUD query; overlays do not generate chunks.

## Validation ledger

- Initial recovered mapped asset audit: six prefabs × four rotations, zero native rotation-composition differences. Evidence is under the preserved `pp5-catalog-02` root in the PP4 source snapshot.
- Early full regression snapshots: 21/21 commands passed. Later relevant M8 suite: 493,426 assertions, including 1,864 PP5 checks for regional graph identity, planned grades, final native asphalt decisions, 24 catalog variants, threshold data and settings persistence. Later final runs are recorded below.
- Shader byte audit checks unchanged programs except the sentinel on GLCore and Vulkan, plus the requested coordinate matrix and Int64 endpoints. This is shader-input/compiled-data evidence, not pixels.
- Candidate `pp5-native-01` correctly failed the initial strict comparator on 41 sleeper markers in the first house. The b10 native copy routine's `Block.IsSleeperBlock` removal explains this legitimate transformation. The failed logs remain preserved.
- The first sandboxed headless client stalled at audio initialization (`Operation not permitted`). Its outside-sandbox retry exited normally, loaded the private shader, and passed native synthetic mask, metadata/tier, HUD, settings and LOD seam checks. This is headless evidence only.

Final native/restart, release, live results and deterministic coordinates are appended after execution. No visible Vulkan or full gameplay acceptance is inferred from compilation or headless tests.

### Additional failures caught before final native acceptance

The first attempt to select 24 native placements found only 23: industrial lots on the positive-X side could never choose `warehouse_05` rotation 3 in east/west-oriented cities. Industrial zoning now includes a deterministic subset of opposite-side lots; a pure regional coverage assertion proves all 24 combinations are selected by real plans in the bounded test area.

An explicit audit of the **final** terrain sampler found a 44% road step despite the graph's 9% profile bound. A collinear boundary portal made a route reverse over itself; nearest-segment sampling then chose different deck heights. Redundant/reversing collinear portals are removed while shared city gates are preserved. Arterial decks are also applied after broad city smoothing, with original POI foundation overrides retained. The updated M8 suite passed 505,374 assertions, including 13,416 PP5 checks of final sampled grades, rather than only graph grades. Nearby independently audited final route grades were approximately 9% maximum. This is still not vehicle-driving acceptance.

Native error parsing now also catches IWE ModEvent startup failures, in addition to initialization failures and explicit IWE errors. A prior low-level server runner reported normal shutdown even though the placement probe constructor failed; the stricter PP5 evidence validator correctly requires all placements and road sites.

### Mapped legacy remnant correction

The separate mapped native audit confirmed that the legacy remnant's 24 non-filler ground cells are **terrGravel**, not terrAsphalt. Their 64-cell footprint and ground heights are unchanged. The old unmapped summary had interpreted those IDs as asphalt. The remnant guard, shared material sampler and regression expectations now all use the audited gravel summary. The failed `pp5-native-03` generation run is preserved; it must not be counted as successful native placement validation.

## Final measured results and release

Final source build: `17a1dd0f85350d34f8fbbc87`.
Final immutable source/test directory: `artifacts/releases/client/20261106T034544Z-f29ba3b4/source/`.
Read `artifacts/releases/client/latest.json` for the ZIP, including any documentation-only revision.

Evidence directory: `artifacts/validation/playable-preview-5-20261106-da9d1411/`. Its suffix identifies the fully exercised generator/native build; final client-only changes are recorded separately rather than relabeling older evidence.

| Validation level | Actual result |
|---|---|
| Regression snapshot | 21/21 commands passed in `/tmp/iwe-pp5-regression-release/results.json`; M8: 505,375 assertions, including 13,417 PP5 checks |
| ZIP validation | Eight extraction, allowlist, manifest, private-path, tamper and stale-assembly checks passed for the final package |
| Compiled shader audit | 183 checks of GLCore/Vulkan program bytes and the coordinate/Int64 sentinel matrix passed; texture arrays are not copied into the shader bundle |
| Original native assets | Six mapped prefabs × four rotations; zero native rotation-composition differences |
| Native placement | 24 real regional lots, all six names × four rotations; **83,284 stable block-data/damage comparisons, zero mismatches** |
| Native multiblocks/tileentities | Actual present child-parent relationships and saved tileentity types checked; native replacement parents, removed sleeper markers and child cells counted separately |
| Native restart | All 24 destroyed-block markers and original-container inventories restored; four road sites matched 100 actual asphalt columns on first/restart runs |
| Other native regressions | M6 four sites, M8 five sites/four biomes, 1,536 finalized native/LOD columns, damage/repair/destruction fixtures, four biome tree destructions; restart audit found all native tree children air |
| Headless client | Native shader loading/encoding, metadata tiers 1/2/3, settings controls, HUD persistence/snapshot and 129 seam vertices with zero edge error; final menu-registry guard checked separately |
| Actual OpenGL multiplayer | Normal native authentication and IWE handshake; native finder visibly open with 36 entries; original Tier-1 and Tier-2 difficulty displays captured; rejoin restored the saved outside-bounds player; visiting the second city increased native client POI registrations to 52 |
| Actual OpenGL GPU matrix | **121 cases, zero failures**, using an actual uploaded native terrain mesh and original arrays under controlled synthetic coordinates; before/after PNGs inspected |
| Visible Vulkan | Not accepted in this session; launcher and compiled Vulkan shader variant retained |
| Ordinary gameplay | Normal vehicle driving, full mouse harvesting/loot behavior, sleeper activation and quests are not claimed from API fixtures |

The successful native first/restart pair is `pp5-native-04` in source snapshot `20261106T025915Z-2b1c72fc`, build `da9d141137df179d6331642f`. The final source differs only in the client renderer's biome-ID fallback and its client probe. The final and native-tested advanced profile bytes are identical (SHA256 `9fab93c1db50ca6d08d4d83d835ad35b28c130267d72f2b07144fd5d58998e4a`); all server/generator source files were compared. No mismatched client/server pair was used for a live handshake.

The GPU probe renders a borrowed real native terrain mesh twice per coordinate, with original and patched shaders, fixed biome masks and lighting. This is real GPU evidence with synthetic coordinate injection, **not** 121 player teleports. At `(0,0)` original/patched mean RGB were identical. At negative X, mean red changed from approximately `0.059` to `0.354`; at negative Z, blue changed from approximately `0.022` to `0.345`. The inspected original images show cyan/yellow and patched images show neutral ground. Positive-coordinate comparisons remain unchanged. The native finder and difficulty screenshots are separate real world/UI evidence.

A final boundary review also corrected the unloaded-halo fallback: original b10 XML uses **Snow=1, Pine Forest=3**, with red/green procedural channels respectively. Loaded chunk IDs were already authoritative; the first fallback version reversed those names. It now consults the native name registry when initialized and uses the verified b10 constants when that registry is absent in the main menu. The latter absence was caught by the headless UI assertion and guarded before final release. This is recorded as a corrected client initialization failure, not a successful earlier headless test.

### Deterministic locations

Seed `414141`, settlement density `100`, regional settings `25,35,30,10;100;25;100;100`. Values come from actual planner output or the native placement audit. Y values describe the surface/original prefab origin; use ground-aware teleport or surface Y+2 for a player.

| Target | X / Y / Z | Meaning |
|---|---|---|
| City A | 2898 / 87.76 / 2033 | Small town, 36 occupied lots; prepared spawn is Y=90 |
| City B | 7087 / 57.80 / 2054 | Village, 16 occupied lots; reached by the real OpenGL player |
| City C | -1899 / 83.21 / 2242 | Medium town, 64 occupied lots |
| Other village | 2120 / 84.97 / -1490 | Regional planner output |
| A→B arterial | 5114 / 77.23 / 1734 | `regional-v1:0:0:E` midpoint; endpoints are the actual A/B centers |
| Urban arterial crossing | 2898 / 87.76 / 2033 | Shared city-center node |
| Cross-region arterial | 2872 / sampler surface / 4096 | Native-tested 25-column asphalt site across a regional boundary |
| Complex rotated Vanilla POI | -2200 / 74 / 1941 | Original `warehouse_05` origin, rotation 3, tier 3, registered in actual medium-town lot |
| Snow/Pine boundary | -12464 / 61.10 / -16000 and -12463 / 60.90 / -16000 | Adjacent actual global biome samples; actual player visit logged; exhaustive visual reload acceptance remains open |
| Asphalt, negative X | -10461 / 67 / 11844 | Actual native-tested arterial; safe test Y=69 |
| Asphalt, negative Z | -9116 / 105.51 / -15264 | Actual planner asphalt output |
| Asphalt, both negative | -12032 / 72 / -11392 | Actual native-tested arterial; safe test Y=74 |
| Additional both-negative asphalt | -13597 / 78.32 / -14010 | Actual planner output |

Use `bash tools/show-preview5-plans.sh pp5-live-01` for the full immutable-profile JSON. Prefab origins are not safe player teleport locations. The native difficulty tests used original POI bounding-box interior fixtures, not a replacement HUD.

### Start the prepared final pair

From the repository, in separate terminals:

```bash
bash tools/run-client-release-test.sh server pp5-live-01
bash tools/run-client-release-test.sh client pp5-live-01 opengl
bash tools/run-client-release-test.sh dashboard pp5-live-01
```

Alternative renderer, after closing the first client:

```bash
bash tools/run-client-release-test.sh client pp5-live-01 vulkan
```

Server: **26910**. Dashboard: **http://127.0.0.1:8081**. The OpenGL/server/dashboard commands were exercised; Vulkan is supported by the launcher but lacks a successful visible acceptance run. Test observer mods are inactive unless their explicit environment flags are set and are excluded from the ZIP.

The final `pp5-live-01` roots are already prepared. To build a future compatible release and a new pair:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_PREFIX
bash tools/run-client-release-test.sh check NEW_PREFIX
bash tools/show-preview5-plans.sh NEW_PREFIX
```

Building another release changes `latest.json`. The root launcher then resolves that release's source directory, not an older prepared pair. Pin the recorded immutable source directory for old evidence; do not edit profile locks or copy individual DLLs between pairs.

For a destructive native fixture run, prepare another fresh prefix and run `bash tools/test-preview5.sh NEW_PREFIX`. Its labels retain `pp4-first/restart/ui` because the existing native probes and persistence markers are reused; the PP5 validator requires 24 placements and four regional road sites. Tree-child audit tooling is available separately. Never run damage fixtures against the clean exploration pair or an older save.

### Remaining limits and acceptance work

- The negative-coordinate shader root cause is reproduced and corrected on actual OpenGL GPU output. Full visible Vulkan acceptance remains open; no exit-137 cause or driver fix is claimed.
- Per-column masks, zero finite splat controls and correct Snow/Pine fallback IDs are implemented. The complete initial mesh → player hit → rebuild → unload/reload → server restart visual Snow/Pine comparison matrix remains unaccepted. Native data and GPU color evidence do not substitute for that sequence.
- Planned and final sampled road grades are tested, and actual asphalt columns persist. End-to-end vehicle driving, every intersection's physical grade and long-route earthworks remain unaccepted. Some audited routes need cuts/fills around 50–79 m; narrow shoulders and route quality need further engineering before claiming natural road corridors everywhere. No bridge/tunnel behavior is fabricated.
- The catalog still has six original asset names. Orientations, zoning and settlement sizes vary, but commercial/industrial assets can repeat. More original assets and stronger per-city repetition limits remain work.
- Vacant graded plots are configurable; dedicated park assets, arbitrary grid angles and metropolitan layouts are not implemented.
- The density-100 development-spawn search requires a suitable small town in its bounded search. Extreme custom size distributions should use a non-development density until spawn fallback is generalized.
- Native placeholder and multiblock substitutions are classified and present parent relationships checked; full comparison of every air cell, painted texture array and all optional tileentity contents is not claimed. Normal door/loot/sleeper/quest gameplay needs additional live acceptance.
- Active-player-aware long-travel POI eviction, very-large-coordinate native projection/precision, broad multi-client load and long-duration RAM/VRAM profiling retain the PP4 engineering limits. No new finite world boundary was introduced.

### Final package confirmation

Final ZIP:

`artifacts/releases/client/20261106T034544Z-f29ba3b4/IWE-Client-v0.1.0-b10-linux-17a1dd0f85350d34f8fbbc87-docs-573af346.zip`

The final `17a1dd0f85350d34f8fbbc87` client passed the corrected headless probe,
then authenticated against its matching final server. Its own OpenGL run again
reported `PP5_GPU_MATRIX_COMPLETE cases=121 failed=0`, and the original finder was
visibly open with 36 entries. The final negative/negative patched GPU image and
finder screenshot were inspected. Client shutdown and native server shutdown were
graceful. Dashboard HTTP returned 200 on port 8081; the test dashboard was stopped.
The prepared roots and saves remain intact, with no test server/client/dashboard
left occupying the documented ports. Final raw logs, diagnostics, matrix JSON,
planner JSON and `acceptance.json` are in the evidence directory above.

The full native/restart evidence remains explicitly associated with generator
build `da9d141137df179d6331642f`; the final profile bytes and server/generator source
are unchanged. Final client-only initialization fixes do not retroactively relabel
those native runs. Existing PP4 saves and all earlier failed PP5 candidate roots
remain preserved.
