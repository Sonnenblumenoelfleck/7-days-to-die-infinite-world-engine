# Playable Preview 4 — implementation and acceptance record

**Current result:** PP4 code and Linux release are implemented; this is a partial acceptance, not a claim that every criterion is complete. The final matching build `eecd174626c021365c33abc4` has real OpenGL multiplayer evidence for the visible native finder (36 POIs) and native entering-area difficulty for tiers 1 and 2. Native server/API persistence and headless tests passed. Full controlled color comparisons, Vulkan acceptance, sleeper activation and quests remain open.

Target: original Linux V3.4.0 b10. Existing PP2/PP3 changes, reference artifacts and native saves are preserved. PP4 uses a **new generator profile**, `cities-native-pois-preview-v4`; do not install it over an existing world/profile. Native engine coordinate projection remains limited by b10's chunk formats; IWE identities and metadata use Int64.

## Native terrain investigation

The installed `terraintextures_assets_all.bundle` contains `MicroSplat/Game`. Read-only extraction of its GLCore shader segments and native `VoxelMeshTerrain.ConfigureTerrainMaterial` established the following path: `_OriginPos` restores world position, finite `_WorldDim` maps it into `_ProcTexBiomeMask`/`_ProcTexBiomeMask2`, and vertex alpha mixes block material weights with this procedural biome background. Native asphalt alpha is **0.8**, leaving 20% of that background; forest ground can leave substantially more. These colors encode material weights, not an RGB filter. PP3's `SetTopSoilBroken` fix remains necessary and retained, but does not remove this separate procedural contribution.

`NativeTerrainRendering` patches only verified b10 client methods while the IWE world and handshake are active. Asphalt uses full native asphalt weight; original texture arrays, normals, roughness and lighting remain unchanged. Native terrain renderers receive small local property-block biome masks derived from the chunk's **stored native biome IDs**, rather than the bootstrap raster. Snow/pine/burnt/wasteland/desert channels follow the actual b10 raw-provider mapping. Trees, other shaders, global material instances, atmosphere and IWE LOD are untouched. Two tiny textures per observed chunk renderer are reused and released with its object; property blocks restore original mask bindings on disable.

Current limitation: masks represent a chunk histogram, so sub-chunk biome transitions are averaged. This is an explicit approximation, not proof of pixel-perfect Vanilla gradients. OpenGL/Vulkan visual comparisons at multiple distances and identical lighting remain required. Synthetic native tests establish distance-invariant mask inputs at eight positions and actual asphalt vertex encoding, not accepted screenshots. The HUD reports observed shader, masks, vertex zero, material parameters, array name and local origin; it does not pretend vertex zero is the targeted triangle or infer pixel colors.

## POI identity and client delivery

Native `EntityPlayer.PrefabTick` calls `World.GetPOIAtPosition`; the local player's `enteredPrefab` drives `XUiC_EnteringArea` difficulty. `XUiC_PoiList.RebuildList` reads **the client decorator's world-prefab list**. A server position lookup alone therefore cannot satisfy client finder or entry UI acceptance. Native startup POI metadata responses also do not reliably cover later procedural additions.

PP4 registers original rotated prefabs on the server and streams bounded public metadata through a dedicated IWE package after the existing handshake. The client creates native lightweight `PrefabInstance` objects and registers them in its actual `DynamicPrefabDecorator`, preserving original name, dimensions, rotation, tier and tags. This does not copy blocks, load remote chunks or bypass server authority. Metadata arriving before world initialization remains queued. Native position lookup is checked after registration; duplicate matching positions/names are reconciled during application. Client and server registration are separate observable states.

A discovered b10 edge case was fixed: `FastTags.Parse("")` creates a literal empty-name tag. Truly absent original tags now use `FastTags.none`, including the tier-zero barn's empty quest tags. Unknown prefab metadata or terrain summaries fail validation rather than silently substituting data.

`PoiSpatialIndex` persists profile-scoped metadata in 1024-block regional partitions, with a bounded 32-region cache and atomic writes. Queries visit only relevant partitions (maximum public query radius 8192 m). Stable global IDs are separate from persisted native integer IDs. Native active registrations are capped at 1024; client registrations at 512, queued public frames at 128. Very long travel with simultaneous remote players still needs an active-player-aware eviction policy. Persisted native chunks remain authoritative: metadata restoration does not regenerate damaged buildings.

## Cities, terrain and roads

A seed-dependent, jittered 4096-block planning cell selects among nine terrain candidates. A 5×5 natural-height sample fits a gently sloped reference plane; excessive slope or residual rejects unsuitable terrain. Accepted hamlets, villages and small towns use half-extents 96/192/288 m and 4/16/36 lots. Density is explicit in the generator fingerprint; default 65%, development 100%. Planning is lazy and caches at most 32 city plans. This version has one global density control, not independent controls for every settlement class.

The urban height model blends continuously into natural terrain over 128 m. Individual lots flatten locally with smooth edges. Shared road planes provide consistent intersection heights; main axes and narrower residential streets form an orthogonal grid. Axis orientation can swap by 90 degrees; arbitrary-angle grids are not implemented. Grade-checked rural exits transition to dirt roads; a complete inter-city routing graph remains open. Existing regional roads continue outside settlement reservations.

Native columns, LOD, vegetation exclusions, roads and prefab foundations use the same final `AdvancedWorldGenerator` decisions. Lots use biome-appropriate base soil; explicit original prefab terrain layers override the surface using audited per-column summaries. Streets and reserved footprints exclude procedural trees. No full native chunks are generated for distant LOD.

## Original assets and gameplay scope

The installed b10 assets were loaded and audited in the actual server. The generated catalog contains metadata and reduced terrain summaries, not redistributed original prefab files:

| Prefab | Dimensions | Tier | Original category |
|---|---|---|---|
| house_old_modular_01 | 42×21×42 | 1 | countryresidential |
| house_old_modular_02 | 42×21×42 | 3 | countryresidential |
| cabin_01 | 42×16×42 | 1 | wilderness |
| store_grocery_01 | 60×14×60 | 2 | commercial |
| warehouse_05 | 42×13×42 | 3 | industrial |
| barn_01 | 60×11×60 | 0 | rural |

All use verified original `RotationToFaceNorth=2`; supported native rotations are 0/2, facing their adjacent north/south street. Selection uses zone, dimensions and deterministic variation. Original `CopyIntoChunk`/decorator paths preserve tileentities and volume data. Catalog generation is reproducible with `tools/generate-prefab-catalog.py` from the native audit JSON.

Loot storage must be inspected through actual b10 `TileEntityComposite`/`TEFeatureStorage`, not a guessed class name. The native test checks original storage features and valid loot-list references, writes a test inventory item, damages original blocks through native `DamageBlock`, and checks both after restart. This is **API-level damage and inventory testing**, not normal mouse attacks or loot generation on opening a container.

Original sleeper volumes are copied, but activation needs a live player test. Quest tags are retained; generated server POIs are deliberately excluded from quest-candidate publication until late registration, quest reset and sleeper lifecycle are validated. Full trader quests and resets are not claimed.

## HUD and snapshots

Existing controls remain: Ctrl+F8 HUD, Ctrl+F10 detail, Ctrl+F11 overlays, Ctrl+F9 JSON snapshot. Added data includes observed native material inputs, nearest settlement, fitted height plane, lots/zones and original POI metadata. Client POI identity is read from native player state. Overlays draw city streets and audited prefab footprints without loading chunks. Missing renderer, server, loot, sleeper or quest observations remain `Not instrumented`/unverified. Cached async planning and metadata snapshots avoid database scans in GUI rendering.

## Reproduction

From `/home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine`:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_PP4_PREFIX
bash tools/run-client-release-test.sh check NEW_PP4_PREFIX
bash tools/show-preview4-plans.sh NEW_PP4_PREFIX
bash tools/run-client-release-test.sh server NEW_PP4_PREFIX
bash tools/run-client-release-test.sh client NEW_PP4_PREFIX opengl
# alternative renderer, after closing the first client
bash tools/run-client-release-test.sh client NEW_PP4_PREFIX vulkan
bash tools/run-client-release-test.sh dashboard NEW_PP4_PREFIX
```

Run server, client and dashboard in separate terminals. Client/server port is 26910; dashboard uses local configuration (8081), not OpenWebUI's 8080. Check availability before starting. EAC is disabled for the isolated patched-client test. Original Steam files are not modified. The launcher follows the latest immutable source snapshot, so prepare a new prefix after rebuilding a release.

For destructive fixtures use a **separate fresh** development pair and `bash tools/test-preview4.sh PREFIX`. Historical roots are refused. This performs first/restart native API checks plus headless UI tests; it does not substitute for multiplayer or visual acceptance.

## Validation ledger

See the appended dated evidence below. A successful build or headless shader-input test does not establish correct visible terrain colors, native entry UI, finder UI, sleeper activation, ordinary attacks, driving or multiplayer synchronization. These remain separately reported acceptance categories.

### 2026-11-06 native evidence

- Full local regression suite: 21/21 commands passed in `/tmp/iwe-pp4-regression-final/results.json`; PP4 planner/catalog/index/wire checks: 12,283; M8 aggregate: 480,743 assertions. This regression snapshot preceded a test-probe-only diagnostic correction; production code is unchanged.
- Release `fd1c8ca684f5d62483172b0b`: eight ZIP/extraction/manifest/secret-path/tamper/stale-assembly checks passed.
- Fresh `pp4-native-03` pair in `artifacts/releases/client/20261106T000324Z-341dc6f9/source/artifacts/integration/`: native first and restart runs both completed gracefully with no IWE errors. Six original assets were audited; each preserved damaged blocks and original container inventory after restart. M6 four sites, M8 four biomes/five sites and four damage API fixtures passed on both runs. `tools/validate-preview4.py` passed.
- Actual original storage feature counts: house 01:30, house 02:38, cabin:8, grocery:165, warehouse:32, barn:2. All reference native loot lists. Sleeper volume counts are 6/8/4/7/13/1 respectively; these numbers demonstrate copying, not activation.
- Headless native client: eight synthetic biome-mask positions, real native shader encoding, tier 1/2/3 metadata conversion/native position queries, nine settings controls, HUD toggle/persistence/snapshot and 129 compared seam vertices with zero measured edge error passed. These are not visible rendering tests.
- Earlier `pp4-native-01` failed on empty quest-tag interpretation; `pp4-native-02` failed on an overly broad `HasTileEntity` assertion. Both references remain preserved. In the successful diagnostic run, missing optional tileentities were lights/signs/decorations with `originalSaved=False`; zero originally saved tileentities were reported missing. Seven native `TryAddPOIMultiBlock` warnings appeared on first generation, none on restart. Full multiblock/lighting behavior is not accepted as flawless. A visible client also reported missing original sign-data text for one house; this requires follow-up.
- Actual OpenGL multiplayer used the matching earlier `4798d86ae043e7b2d33546a4` pair (`pp4-live-01`); the later build changes only the native test probe. Normal Direct Connect, Steam/EOS authentication, IWE handshake, player admission, 36 client-native POI rows and native house Tier-1 recognition after a server-console test teleport were observed. An in-process Unity screenshot shows gray asphalt and visible original buildings outside the former bounds. This is a real renderer/network observation, not full color acceptance across all requested positions. The native test runner's generic `network_tested=false` remains unchanged; the separate multiplayer logs are the evidence.

### Actual development coordinates (seed 414141, density 100)

Computed by `tools/show-preview4-plans.sh`; not hand-picked fictional locations:

| Target | Global X / Y / Z | Notes |
|---|---|---|
| Small-town center / arterial crossing | 5372 / 81.40 / -7133 | Spawn at Y=84; entirely outside original 4k world |
| Further intersection | 5468 / 81.90 / -7133 | Shared urban road plane |
| Residential house 01 | 5111 / 78 / -7394 | Original origin; tier 1, rotation 2 |
| Nearby house 01 | 5303 / 81 / -7202 | Original origin; tier 1 |
| Barn | 5198 / 79 / -7403 | Original origin; tier 0, outskirts |
| House 02 | 5495 / 80 / -7394 | Original origin; tier 3 |
| Warehouse | 5591 / 81 / -7394 | Original origin; tier 3 |
| Cabin | 5111 / 79 / -7298 | Original origin; tier 1 |
| Grocery | 5390 / 82 / -7115 | Original origin; tier 2, rotation 0 |

Prefab origins are **not safe player teleport positions**. Use native ground-aware teleport or approach along the street. Vegetation is excluded from urban footprints; use the natural terrain beyond the 128 m city blend, checking the actual sampler/biome rather than assuming a plant at a guessed coordinate.

### Native finder UI refresh correction

A real OpenGL test exposed a lifecycle issue: the native finder opened with 24 entries while the client decorator subsequently reached 36. The native UI holds a rebuilt list and does not automatically observe later procedural metadata. `NativePoiSync.RefreshFinder` now coalesces metadata changes after the package pump and rebuilds the **open** native finder once per frame. It uses the verified native `LocalPlayerUI.GetUIForPrimaryPlayer()` accessor used by `ConsoleCmdTeleportPoi` and the in-game menu, not the main-menu `primaryUI`; closed menus rebuild through their normal OnOpen path. This change affects client UI only and does not change city layouts or terrain decisions. The original diagnostic observer was archived before correcting its own UI reference.

The first finder observer incorrectly labelled an Open request as an opened window. Those attempts do **not** establish visible finder acceptance: the screenshots showed the game world, not the menu. Its status now reads actual `IsWindowOpen`, and subsequent tests require an open window with rows. The native Tier-2 entering-area display was independently visible in a captured OpenGL frame (Shamway with two red difficulty symbols); this evidence remains valid. The Vulkan attempt initialized the requested API but ended with exit 137 before playable world entry; no Vulkan visual acceptance is claimed.

## Final OpenGL acceptance and usable release

Final source build: `eecd174626c021365c33abc4`, release directory `artifacts/releases/client/20261106T003530Z-04c62363/`. Read `artifacts/releases/client/latest.json` for the final ZIP (documentation revisions preserve binaries and source identity). The clean prepared pair is `pp4-live-04` in this release's immutable `source/artifacts/integration/` directory. It contains no destructive native damage fixtures. Test-only local observer mods are inactive unless explicitly enabled and are excluded from the ZIP.

The normal, untimed server launcher and isolated OpenGL client were actually run. Normal native Direct Connect authentication, the IWE handshake, native chunk admission and rejoin outside old bounds worked. The **visible original Teleport to POIs dialog** showed 36 entries, including original localized building names, coordinates, biome and tier controls. The observer read `IsWindowOpen=True`, `allEntries=36`, `filteredEntries=36`; its Unity screenshot was inspected. No finder teleport button was invoked.

Native server-console fixture teleports then placed the real network player inside the planned original Tier-1 house and Tier-2 grocery. A 500-ms observer captured the transient native `XUiC_EnteringArea` state and screenshots: **The Purser Residence, difficulty 1** and **Shamway, difficulty 2**, with the additional native biome symbol. These were not IWE HUD substitutes. The earlier five-second observer missed the short entry events and must not be used as evidence that native entry failed. No normal walking or mouse-attack acceptance is inferred from fixture teleports.

An earlier timed attempt stopped its server during client initialization because approval/startup delays separated the processes by about 84 seconds. The successful final run used the normal launcher without a short shutdown timer, then a native console shutdown. Earlier incomplete runs and the Vulkan exit-137 attempt remain preserved.

Evidence: `artifacts/validation/playable-preview-4-20261106-f4d3d199/`, including `live-acceptance.json`, `native-validation.json`, regression results, logs and screenshots. The native first/restart test build was `fd1c8ca684f5d62483172b0b`; subsequent changes were client UI only. The actual advanced profile bytes are identical between this build and the final release (recorded in `generator-profile-identity.json`). The full 21-command regression suite passed again after the finder-refresh addition; the final getter correction was compiled, packaged and exercised in the actual OpenGL client.

### Start the prepared final world

Use separate terminals, from the repository:

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
bash tools/run-client-release-test.sh server pp4-live-04
bash tools/run-client-release-test.sh client pp4-live-04 opengl
bash tools/run-client-release-test.sh dashboard pp4-live-04
```

Experimental renderer alternative, after closing the first client:

```bash
bash tools/run-client-release-test.sh client pp4-live-04 vulkan
```

The final prepared pair follows the current immutable release. Rebuilding later requires a fresh prefix; do not overwrite the prepared reference world. For another development world use `IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_PREFIX`. Dashboard configuration still uses 8081, with its existing local authentication; dashboard HTTP/login was not newly accepted in this session.

### Remaining acceptance and engineering limits

- Complete near-spawn/inside-boundary/outside/far-away forest/asphalt color comparisons under controlled lighting remain open. OpenGL gray asphalt in the actual distant desert town and distance-invariant native shader inputs are proven; full visual color acceptance is not. Chunk-averaged biome masks need refinement if visible biome-boundary artifacts occur.
- Vulkan initialized the correct API but did not achieve a playable acceptance run (exit 137). No driver fix or Vulkan compatibility guarantee is claimed.
- Actual native container inventory and restart persistence passed; normal player opening/loot-roll behavior, sleeper activation, trader quests and quest reset remain unaccepted. Quest candidates remain withheld.
- Original multi-block replacement warnings and one missing original sign-data message require follow-up. Saved native tileentities were not missing in the successful server audits.
- Large cities, arbitrary grid angles, full inter-city routes, safe eviction around all active players, long-duration resource profiling and broad multi-client load testing are future work. There is no full building proxy LOD yet.
- Ordinary mouse damage, vehicle driving, tree cutting and zombie pursuit were not reaccepted graphically by these POI tests. Existing implementation and automated/native API regressions were retained, not treated as proof of those live actions.
- The experimental server integration uses the marked wrapper root for its metadata storage; standalone deployment outside this workflow needs a separately validated persistence-root adapter.
