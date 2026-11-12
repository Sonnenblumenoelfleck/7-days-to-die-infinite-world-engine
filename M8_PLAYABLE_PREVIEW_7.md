# M8 Playable Preview 7 — static block LOD

Development/validation report. This report distinguishes implementation from visible validation; it is not a claim that every PP7 acceptance criterion has passed.

## Recovery and scope

Started from commit `d5de812` with a clean working tree. Read PP6, M7 LOD architecture, integration and graphics settings documentation. Existing PP6 generation, catalog, POI synchronization and native placement remain the baseline. No historical saves, original game assemblies or test markers were replaced. Both installed b10 assembly hashes were verified by the existing build scripts. The negative X/Z terrain color issue remains deferred; no corrective tint/filter was added.

## Teleport overlap root cause

The old readiness predicate included `Chunk.HasMeshLayer()`. Inspection of the installed b10 IL shows that this method tests `m_layerIndexQueue.Count > 0`: it means pending CPU mesh layers, **not an uploaded renderer**. After successful upload, an empty queue incorrectly revoked native coverage. The first OpenGL audit reproduced zero reported ready chunks while native buildings and ground were visibly present.

Readiness now checks displayed, non-unloading/non-regenerating chunks against their actual displayed `ChunkGameObject`, active hierarchy and uploaded native mesh filters. Collision readiness and pending mesh queues no longer decide visual ownership. Coarse cells are split at native 16-block boundaries; a partially covered coarse cell cannot render over its ready native subchunks. Coverage changes only rebuild intersecting masks. A stale mask cannot draw over new coverage.

Player discontinuities over 256 blocks and origin changes invalidate tile selection, retire old presentation meshes and cancel obsolete work. Cancelled jobs remain counted until completion; old selections and results cannot publish into the new selection. Moving does not invalidate static snapshot or content-hashed geometry caches.

## Static source and authority

`StaticBlockSnapshot` stores 16×256×16 block raw values (including rotation/state), damage, signed density, painted texture payload and 256 biome IDs. It contains no entities, AI, tile-entity instances or collision objects. RLE/gzip packets have bounded strings, lengths and run counts, plus world/profile/pipeline identity validation.

Source priority:

1. Server native chunk capture under its read lock.
2. Revision-matching static snapshot, or read-only native saved-chunk extraction.
3. For chunks not known to exist, a compact deterministic snapshot from the existing AdvancedWorld columns and rotated Vanilla prefab block data.

Saved chunks are read through the native snapshot reader, without loading/subscribing a gameplay chunk or calling `World.OnLoad`. The consuming `RegionFileManager.GetChunkSync` path was explicitly avoided. Missing authoritative revisions wait for data; they do not fall back to seed-only regeneration.

The ungenerated fallback shares terrain/road/lot planners and b10 `Prefab.Load`/`RotateY`; it does not call native prefab world-copy routines, which initialize tile entities, volumes and random replacements. **Random placeholder resolution, model-entity decorations and all native placement side effects are not yet proven equivalent in this fallback.** Existing native chunks use their final actual blocks.

The authenticated package supports scoped manifests, chunk requests, snapshot replies and dirty notifications. There are 64 incoming/outgoing slots, four packet pumps per frame, two server read workers and 32 waiting read requests. Transport schema 2 adds persisted detailed-source interest to scoped manifests. Client manifests are bounded to 512 tiles / 131072 records. Requests must belong to a validated player and remain within the bounded LOD vicinity. Requests cannot write world blocks. Clients do not enumerate the infinite world.

## Terrain and building geometry

The existing quadtree remains the coverage hierarchy. Actual static chunk proxies add signed-density marching-tetrahedron terrain (including interior excavations) and native b10 block-shape emission for non-terrain structures. Shape emission supplies Vanilla roof/stair/ramp geometry, rotation, UVs and native materials. It does not activate physics or NPCs. Decoration/model shapes are currently excluded; vegetation retains its native rendering.

Distance-dependent 1/2/4/8 voxel aggregation reduces structure and volume geometry. Near geometry emits original block shapes; distant aggregates choose a deterministic dominant block state. Each chunk build has a 250,000-vertex limit. Proxy selection is nearest-first and bounded by the graphics cache budget, currently capped at 256 chunks. Native-owned chunks do not consume this budget. Selection admits complete non-native prefab footprints where they fit. **This cap can still omit distant structures; full-city hierarchical proxies are not yet implemented.** Terrain outside selected volumetric chunks still uses shared final column surfaces in the quadtree height mesh, rather than full volumetric extraction everywhere.

This is a hybrid migration, not a claim that the old heightfield pipeline has been completely replaced.

## Installed Vanilla materials

The client locates the installed MicroSplat diffuse texture array and copies required terrain layers on the GPU at runtime. Material selection uses real block terrain-array indices. Building meshes use native shape UVs, painted texture slot zero, and the native MeshFilter/material setup overload that creates no collider. Uploads publish atomically after native asynchronous completion. No copyrighted texture files are added to the release. Normal terrain rendering no longer substitutes synthetic biome colors/noise for available Vanilla textures.

The first OpenGL run bound `MicroSplatConfig_diff_tarray`, 2048×2048, seven initial material layers. This proves binding, not native shader parity. Terrain proxies use Standard shading and planar UVs; native MicroSplat normals, packed channels, blend behavior and lighting are not yet reproduced exactly. Painted texture slot zero is captured from native chunks and rotated prefab data and supplied to native shape emission. This matches b10’s verified single chunk texture channel; extended/custom multi-channel cases are unvalidated.

## Revisions and caches

A durable sparse revision/interest index uses 512m partitions (1024 chunks each), with 64 resident partitions. Accepted `GameManager.ChangeBlocks` calls coalesce dirty chunks; the server captures one pending chunk per 250ms and writes revision/snapshot before announcing the change. Unfinished dirty chunks retain a revision through shutdown. Initial decoration writes are distinguished from completed static chunks. Completed generation obtains a revision; subsequent accepted mutations advance it. Detailed-source interest is stored alongside revisions and is migrated conservatively from version 1 journals. Shapes/excavations in existing unindexed wilderness chunks are detected when those chunks are observed. Further native mutation paths still require exhaustive gameplay coverage.

Clients reject older snapshot replies. Manifests include changed neighboring chunks for boundary samples. Neighboring proxy surfaces are invalidated; content keys include the center plus the neighboring snapshots used by surface extraction. Dynamic entities do not cause invalidation.

Snapshot disk cache: 256 MiB / 4096 files. Geometry pipeline keys are versioned (`iwe-static-mesh-v3`) independently of the world generator. Derived checksummed geometry cache: 64 MiB / 1024 files. Snapshot memory cache: eight dense chunks; per-job neighbor caches are bounded. World/profile and pipeline keys prevent cross-world or stale-pipeline reuse. Durable revisions are world metadata, not evictable derived cache. Persisted native regions remain authoritative after cache eviction. Quadtree CPU data reuse is memory-cached; persistent derived geometry currently covers static chunk proxies, not every quadtree height tile.

## Manual regeneration and diagnostics

The existing IWE graphics tab has **Regenerate Loaded LOD** in both menu layouts, with English/German localization. It invalidates relevant derived meshes, bypasses proxy geometry cache, cancels obsolete work and schedules bounded replacements. It never rewrites native blocks. Repeated requests coalesce. Existing meshes remain until their replacements upload. Selection/settings changes cancel obsolete progress targets.

HUD hotkeys are unchanged. Runtime status includes selection/teleport generations, renderer-ready coverage, build/upload/stale counts, dirty/cache/revision information, snapshot payload bytes and proxy mesh memory. JSON snapshots include static-source and regeneration status. Values unavailable to the implementation are not represented as measured successes. The existing tile overlay remains available; a complete new native-overlap/dirty-region overlay is not yet implemented.

## Validation record

- Both role-specific builds compile against verified client/server b10 assemblies.
- CPU M7 snapshot/density/coverage tests passed (latest final count recorded below after final regression).
- First full regression: 20/21 commands passed. The second full run passed all 21 commands, including 7476 M7 assertions. The compiled renderer fixture initialized the old ownership field; it was updated to initialize explicit replacement coverage. A repeat of compiled legacy/V2 coverage and adapter-cache tests passed. Test reference directories are now unique per run, preserving previous artifacts.
- First isolated dedicated-server bootstrap passed its native validator (44.92s, no IWE errors).
- First real OpenGL multiplayer client joined through native Direct Connect and the IWE handshake; native city geometry and material binding were observed and screenshots captured.
- A >20 km server-authorized teleport from the city to the planner's cabin region incremented selection/teleport generations and rejected stale jobs.
- The first run reproduced the readiness and starvation problems described above. The second run retained 130 renderer-ready chunks, proving the pending-queue predicate correction in the actual client. That intermediate candidate exposed a null collision-buffer dereference in static mesh cleanup; native buffers are optional for some mesh types. Cleanup is now null-safe, retries are delayed, and both terrain and structures receive worker capacity. Successful final structure uploads still require the next audit.
- Visible Vulkan validation has not been performed. Native persistence, destruction-to-distant-mesh, exact material parity and complete manual-rebuild completion remain separate checks until evidenced below.

## Reproducible planner positions

Seed 414141, PP6 generator profile retained. These are actual planner outputs, not invented fixtures:

| Purpose | X | Y | Z |
|---|---:|---:|---:|
| Small town / Snow spawn | 10544 | 69 | 5255 |
| Village | 15316 | 84 | 5890 |
| Large city | 10387 | 84 | -1864 |
| Medium town | -1784 | 87 | 1561 |
| Residential lot `lot_countryres_09` | 10424 | 73 | 5215 |
| Commercial `store_hardware_02` | 10744 | 59 | 5455 |
| Rural cabin `cabin_10` | -9018 | 69 | -5512 |
| Cabin dirt/asphalt junction | -9018 | 72 | -5672 |
| Farm `farm_10` | -3876 | 49 | -5772 |
| Forest sampler point | -1792 | 153 | -4096 |
| Snow sampler point | -768 | 147 | -4096 |
| Earlier PP7 audit: modified `roadside_strip_01` block | 10328 | 65 | -6216 |

The city and rural cabin are more than 20km apart. Medium-distance transitions and regeneration can be inspected along the town streets; the modified roadside-strip coordinate is an actual native destruction fixture in the preceding PP7 audit save, not yet reproduced in the corrected fresh save. Forest/Snow points were calculated from the matching sampler; they have not both been visually visited. The cabin junction is a real planned asphalt/dirt intersection.

## Additional native evidence

The later OpenGL audit reached 104 active quadtree tiles with zero pending builds at stabilization. A real client-versus-server comparison checked 65536 complete voxel states with zero mismatches. A separate native fixture audit compared/round-tripped 786432 block states across twelve damaged Vanilla POIs and confirmed their removed blocks remain air.

The first restart attempt exposed an audit-driver ordering error: old fixture files existed before the world/source service was bound. The helper now waits for the actual bound world. The corrected native restart pass and static snapshot audit succeeded; the failed attempt and its logs remain archived.

Native material binding and placement offsets were audited against installed b10 IL: `CopyToMesh` uploads geometry but does not initialize material references; the no-collider `CreateMeshFilter` overload performs that setup. Native shape generation uses a zero mesh offset, not a one-block padding offset. Legacy cube corner arrays are initialized from b10’s own cube data. These corrections await the final visible structure audit.

Known limits: model/decorative block shapes are omitted, full-city hierarchical proxies are not implemented, and the native MicroSplat shading/blending pipeline is not reproduced by Standard terrain shading. A maximally dense manifest over 65536 changed chunks requires finer subdivision; the current implementation rejects that case rather than truncating authority data. Previously saved wilderness constructions without revision metadata are indexed when observed; there is no full legacy-world background migration. These are not claimed as completed acceptance criteria.

## Release / final audit

Current candidate: source build `9210f006642af78e74a7dc6f`.

ZIP: `artifacts/releases/client/20261106T224730Z-a4c7c754/IWE-Client-v0.1.0-b10-linux-9210f006642af78e74a7dc6f.zip` (adjacent SHA256 file). Matching roots are under that directory's `source/artifacts/integration/pp7-live-01-{server,client}`. Earlier roots with the same prefix in older candidate source snapshots remain intact.

Preparation used the existing `prepare-client-release-test.sh`, with world features enabled and density 100. The isolated bootstrap ran the existing native damage/prefab fixtures. Earlier PP7 candidates contain the twelve destroyed-block persistence fixtures. The corrected candidate is a separate fresh save; no previous PP5/PP6 save was copied or overwritten.

Confirmed on the corrected candidate: all 21 regression commands (7482 M7 assertions in the expanded suite) and all eight release integrity tests. The preceding `aa6d3dc46c00061b3898b0db` candidate passed the dedicated bootstrap/native twelve-prefab fixtures, independent Python inspection of twelve destroyed-block snapshots and a dedicated restart with twelve native persistence/static-source comparisons. Those earlier native results are supporting evidence, not a rerun of every fixture on the corrected candidate. The headless UI probe initially failed during sandbox audio initialization; its approved repeat passed the nine existing controls, persistence, HUD and regeneration-button invocation. Dashboard launch responded HTTP 200 at port 8081. Visible Vulkan testing is not performed.

Use the repository root. Pin this release so later builds cannot redirect the launcher:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261106T224730Z-a4c7c754/IWE-Client-v0.1.0-b10-linux-9210f006642af78e74a7dc6f.zip"
bash tools/run-client-release-test.sh server pp7-live-01
bash tools/run-client-release-test.sh client pp7-live-01 opengl
bash tools/run-client-release-test.sh dashboard pp7-live-01
# Optional renderer; preserved, not visually validated:
bash tools/run-client-release-test.sh client pp7-live-01 vulkan
```

Server port 26910; dashboard `http://127.0.0.1:8081`. Run server/client/dashboard in separate terminals. The OpenGL command has been started against the matching server; final scene/regeneration observations are recorded below after completion.

For future compatible releases:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_UNUSED_PREFIX
```

Preparation refuses existing roots. Re-pin the resulting ZIP explicitly; do not assume a later `latest.json` identifies this test save.


## Yellow LOD regression during PP7 testing

A later visible OpenGL run at positive coordinates reproduced yellow LOD while native ground remained normal. Its log reported `Graphics.CopyTexture source and destination have different mipmap limits. Source 0, Destination 2`. The installed terrain array ignores the global mip limit, while newly allocated Texture2D copies inherited the native texture-quality limit. Copying failed, leaving invalid material texture contents. Both terrain layer copy paths now set `Texture2D.ignoreMipmapLimit=true` before copying. This preserves the user's native texture quality and does not alter global colors, biome tint or the deferred negative-coordinate issue. The corrected candidate compiles and passes the eight release package checks; visible verification is recorded below.

The native block-shape audit also showed that `BlockShapeNew.IsRenderDecoration()` is true for ordinary structural shapes. Excluding that flag had incorrectly removed normal building geometry from proxies. Eligibility now explicitly admits native New/Cube block shapes while excluding child/sleeper/terrain blocks. Native marching-cubes output was measured against the shared sampler: its positions include a +0.5 voxel offset and approximately +1 surface-height offset. LOD geometry now matches those measured conventions; world blocks and world-generation profiles are unchanged.

The mipmap correction was then visibly checked in OpenGL with native texture quality **2** and `MicroSplatConfig_diff_tarray_2` (512×512). The prior CopyTexture mismatch did not recur, and the first visible terrain scene showed normal ground/rock textures rather than yellow LOD. Evidence: preceding terrain-only audit `20261106T215121Z-a3d4baa7/source/artifacts/integration/pp7-live-01-client/userdata/IWE/Diagnostics/pp7-scene-20261106T224624.png`. That audit accidentally used the supported terrain-only profile; it does not validate city/building LOD. It also exposed a missing feature-disabled guard in static lot discovery, now corrected. The final city candidate is prepared explicitly with `IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100`.

## Final corrected city audit (source 9210f006642af78e74a7dc6f)

- Fresh marked `pp7-live-01` pair prepared with features enabled, city density 100; original Steam/server assemblies and all older saves retained. Dedicated bootstrap exited 0 after 43.99s with no missing markers or IWE errors.
- Final source regression snapshot `/tmp/iwe-pp7-regression-07`: all 21 commands passed; M7 7482 assertions, LOD V2 1185 checks, graphics budgets/settings 1006 checks. Eight release ZIP/integrity checks passed.
- Actual OpenGL multiplayer join used normal Direct Connect, authentication, source handshake and native first-spawn UI. Native texture quality remained 2. Installed array `MicroSplatConfig_diff_tarray_2`, 512×512, seven initial layers. No CopyTexture mip-limit errors recurred.
- Visible city screenshot: `artifacts/releases/client/20261106T224730Z-a4c7c754/source/artifacts/integration/pp7-live-01-client/userdata/IWE/Diagnostics/pp7-scene-20261106T225525.png`. Terrain and buildings are visible with normal material colors; the newly introduced global yellow LOD regression is corrected in this case. This does not resolve the deferred negative-coordinate native tint.
- Client/server comparison: 65536 complete block states, revision 1, zero mismatches, authoritative source `native-server`.
- Stabilized observed state at (10542,67,5280): 54 renderer-ready native chunks; 78 active quadtree tiles; 189 selected/present static proxies; 1786148 proxy vertices; 137952788 bytes tracked proxy mesh storage; zero pending jobs/uploads. Snapshot cache 8 / 12582912 payload bytes. No static source or proxy build errors. These are one observed workload, not a long-travel memory benchmark; tracked mesh bytes are not total VRAM.
- Dashboard for this matching pair returned HTTP 200 on 8081.
- In-game automated regeneration attempt did **not** pass: the observer queried `optionsVideo` on the in-game XUi, where that menu group was unavailable. The earlier headless/menu invocation passed; a real in-game button-driven completed rebuild is still unverified. No claim of completed gameplay regeneration validation is made.
- Final-candidate rapid distant teleports, origin rebasing, modified-building proxy visuals after restart, comprehensive mining/explosion invalidation, and Vulkan visuals remain unverified. Earlier native persistence audits remain supporting evidence only.

The implementation is a working PP7 candidate with a verified yellow-texture regression fix, **not full completion of every PP7 acceptance criterion**. In particular, distant city coverage is budget-limited, model/decorative shapes are omitted, Standard terrain shading differs from native MicroSplat, and legacy unindexed wilderness modifications require observation before indexing. Visible native/LOD transition quality still needs further work.

After the final audit the client and dedicated server were shut down cleanly (`SESSION_SAVED`, `SHUTDOWN_COMPLETE sessionClosed=True`). The two client UI/observation test mods were archived outside `runtime/Mods`; the final ordinary launch has no automatic join or 15-minute test shutdown. The test dashboard was also stopped. All evidence and saves remain intact.


## PP7 finalization recovery — 2026-11-12 (candidate, validation in progress)

Recovered committed baseline `58e276c`. Existing saves, packages and artifacts were preserved. This section supersedes completion claims for the new changes only; historical tests above remain historical evidence.

### Building LOD duplication and missing-model regression

The renderer had two competing building paths: native `PrefabLODManager` imposters and the custom authoritative per-chunk block meshes. Their simultaneous presentation could produce overlapping models. A first attempted correction suppressed native IWE imposters indiscriminately. That was incorrect: the bounded custom chunk budget cannot immediately replace every whole building. The user reported missing distant buildings after that attempt. The intermediate `133b555dd97822f1629e6108` package is **not the final fix**.

`BuildingLodOwnership` now keeps native model assets resident. `NativePoiSync` supplies the existing stable global POI IDs, including weak identity references to replaced native instances. `BuildingLodCoverage` groups POIs sharing source chunks and transfers whole footprint groups together. Complete coverage requires actual renderer-ready native chunks or committed custom chunk meshes. Where a complete replacement is unavailable, an available native model remains the fallback and competing custom structure fragments are suppressed. Known modified chunks prohibit a pristine procedural/native imposter fallback. Models with the same stable POI ID are deduplicated. No POI metadata, finder entry or tier is removed.

Custom geometry remains spatially clipped to its source chunks rather than creating a complete building per terrain tile. Draws reject chunks outside the current selected set and duplicate mesh references. Owned proxy meshes are destroyed after detaching instead of being returned to a shared native pool. Floating-origin terrain offsets subtract global integer coordinates before float conversion.

Diagnostics report actual native model IDs, duplicate registrations, hidden models, complete/fallback/pending building groups, ownership switches and custom mesh reference counts. These counters do not by themselves prove visual correctness. Custom distant-city coverage is still budget-limited; native imposters are a transitional fallback, not proof of authoritative edits at every arbitrary distance.

### Radiation-border regression

The new map/ownership patches initially targeted methods absent from the reviewed RuntimeGuard allowlist. RuntimeGuard correctly rejected initialization, but the generator identity had already been published, allowing a half-initialized client to join without its infinite native-world adapter. The finite radiation edge returned.

Thirteen exact b10 client method signatures and original IL hashes were independently audited against the pinned client assembly and added to the reviewed profile; see `Compatibility/PP7_FINAL_PATCH_AUDIT.json`. Generator identity is now published only after required patching and event registration finish. The coherent-world handshake requires that ready identity. Other core fixture identities retain their existing behavior. No global radiation/hazard exemption or weakened patch guard was introduced.

Native OpenGL multiplayer on the intermediate initialized package measured sixteen actual radiation queries around both finite edges and ±12000: zero radiation, player InWorldPercent=1, adapters bound. The intentional initialization-failure test initially ran too late because of helper mod ordering; that run is **not a passing negative test**. The isolated helper ordering was corrected. The final negative run below verifies the actual rejection.

### Infinite map adapter

The b10 finite pan/recenter path calls `World.ClampToValidWorldPosForMap`, based on the original world extent. Scoped patches replace map pan/recenter and projection while retaining the native map UI and exploration database. `GlobalMapViewport` stores an Int64-capable decimal logical center and a small render-relative anchor. Negative tile division uses floor semantics. Marker deltas are computed before float conversion; offscreen UI coordinates are bounded without limiting the logical map center.

The native 2048-square map texture is filled cooperatively, at most 32 tiles or 2 ms per UI update. Visible enumeration is bounded to 16384 tile positions. An additional 512-entry color LRU uses at most 2 MiB of raw tile colors, with short expiry and database identity checks. This does not claim to bound every internal native exploration database allocation. No distant gameplay chunks or procedural exploration are generated by scrolling. Native `updateMapSection` retains actual fog masks and installed material colors. Unsupported native database addresses remain unknown rather than wrapping.

Native marker lists and dynamic POI registration remain the source of metadata. Practical waypoints outside old WorldBounds use normal native persistence. **Native waypoint serialization and server teleport destinations are still Int32**: enormous logical map positions are browseable but unsafe native world actions are rejected. Full unrestricted Int64 waypoints/teleport transport remains an acceptance gap, not an implemented feature.

Visible OpenGL tests on the intermediate package opened the native map outside old bounds, created a waypoint at (12000,63,-12000), browsed a logical center near (2^54,-2^54), preserved unknown fog, and used the native player-center control. A previously created waypoint at (12230,69,-12685) was restored on rejoin. Screenshots/logs remain in the `20261111T234802Z-fedc6023` isolated source tree. Restart persistence and all marker classes have not been fully revalidated on the latest candidate.

### Manual derived-LOD rebuilding

A real native settings-button test invoked Regenerate Loaded LOD twice without changing world blocks. It exposed progress stuck at 170/171 after the selected tile set moved. `LodRebuildTracker` now retires targets no longer relevant separately from completed uploads; repeated requests replace the bounded target set and duplicate completions do not advance it twice. The proxy tracker uses the same rule. CPU regression covers the obsolete-last-target case. Actual completion on the latest candidate still needs visible verification.

### Automated evidence and release candidate

`/tmp/iwe-pp7-handoff-regression-01`: all 21 regression commands passed, including 24124 M7 CPU assertions, 1185 LOD V2 checks and 1006 settings/budget checks. These tests do not establish visible fidelity. Earlier finalization suites are preserved. Role-specific builds and all eight release integrity checks passed.

Current candidate source build: `1e8b39c4bb0f4ce034195429`.
ZIP: `artifacts/releases/client/20261112T002528Z-a95a3878/IWE-Client-v0.1.0-b10-linux-1e8b39c4bb0f4ce034195429.zip`.
Fresh matching terrain-only roots were prepared as `pp7-final-02`; their native OpenGL settings-button test completed 98/98 rebuilt tiles after two presses. Their actual radiation query test passed sixteen positions. This terrain-only run is not building evidence. A second fresh pair, `pp7-final-03`, was prepared with `IWE_WORLD_FEATURES=1` for native POIs, settlements and regional roads. Older same-prefix roots in other release snapshots were not reused or overwritten. Native dedicated bootstrap completed and shut down cleanly. Building validation is in progress.

Pin the release when launching, especially after building another release:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261112T002528Z-a95a3878/IWE-Client-v0.1.0-b10-linux-1e8b39c4bb0f4ce034195429.zip"
bash tools/run-client-release-test.sh server pp7-final-03
bash tools/run-client-release-test.sh client pp7-final-03 opengl
bash tools/run-client-release-test.sh dashboard pp7-final-03
# Alternative renderer; not visibly validated in this finalization:
bash tools/run-client-release-test.sh client pp7-final-03 vulkan
```

Server 26910; dashboard 8081. Test helper mods are isolated and must be archived outside Mods after automated live observations. They are not packaged in the client ZIP. `bash tools/build-client-release.sh` remains the release entry point; the wrapper now finds the persistent local asset Python environment when present. This environment currently contains UnityPy 1.25.4 and lz4 4.4.5.

Deferred: the original negative-coordinate native terrain tint; unrestricted Int64 waypoint transport; full long-travel/performance and multiplayer marker coverage; native DynamicMeshManager interaction for claimed bases. No visible Vulkan result is claimed.


For a future fresh matching city test pair (choose an unused prefix in that release snapshot):

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh NEW_PREFIX
```

The current planner's unchanged seed 414141 locations are listed in the PP6 coordinate table: town frontage (10544,69,5255), large city (10387,84,-1864), rural cabin frontage (-9018,70,-5541), cabin road junction (-9018,72,-5672). These are existing actual deterministic planner outputs, not manually added content. A new destruction fixture has not been established in the fresh finalization save; the historical modified-building fixture is not claimed as a fresh test.


### Latest candidate: visible city and teleport evidence

`20261112T002528Z-a95a3878/source/artifacts/integration/pp7-final-03-client/logs/manual-client-20261112-014458.log` records actual OpenGL multiplayer on source build `1e8b39c4bb0f4ce034195429`, with native POIs and roads enabled. Server-authorized travel visited the actual town (10544,90,5255), the cabin approach (-9018,90,-5541), then the town again. Native-ready counts recovered (100–180 in sampled observations), tile selection advanced on both long transfers, and stale async results were rejected. Native/cached model counts returned correctly: 32 unique native POI models in the town, one in the rural window, then 32 after return. Duplicate native IDs and duplicate custom mesh references remained zero in the recorded observations. No ownership exceptions occurred. This sampled test is not an exhaustive guarantee for every prefab, quality setting or floating-origin magnitude.

The city visibly contains buildings again. `userdata/IWE/Diagnostics/pp7-scene-20261112T004649.png` and `pp7-city-handoff-reviewed.png` were inspected. Whole-building fallback is measurable: initially 31 native fallback groups remained while one custom building took over; later 20–24 fallback groups remained as more complete block footprints became ready. Native models are hidden individually when replacement coverage is complete. The known small magenta native object/decorative-material artifact remains visible in one scene; the separate global negative-coordinate tint was not investigated.

The actual native settings button was invoked in the city via the isolated UI driver (`PP7_LIVE_REGENERATE nativeButton=true`). Progress reached `Completed 223/223 (retired 29)`; the 29 retired targets were no longer relevant, not rebuilt world content. The independent terrain-only test completed 98/98 after two native button presses. Proxy source blocks were not regenerated/reset. During the city-to-rural transfer, the sampled custom visible mesh memory metric fell from about 97 MB to about 22 MB, then rebuilt on return; this is a tracked mesh measurement, not a total VRAM/memory endurance benchmark.

The all-in-one map UI driver was interrupted in the city when the server teleport closed its map window, so its later city map phases are not counted as passing. The independent terrain-only native map/waypoint/huge-center tests and previous waypoint rejoin evidence remain separate. The visible city evidence does not complete unrestricted Int64 waypoint support or the entire PP7 acceptance matrix. Vulkan, every graphics quality transition, actual demolished-building restart rendering and long-duration memory stability were not newly established by this run.


### Initialization rejection and delivery cleanup

`pp7-final-03-client/logs/manual-client-20261112-015217.log`: the deliberately installed isolated failure fixture ran **before** terrain initialization, threw `Intentional isolated terrain initialization failure`, and the actual client transport reported `HANDSHAKE_REJECTED` with the required-adapters-not-initialized reason. No `COHERENT_ARMED` or admitted player followed. An authenticated native server `lp` query returned `Total of 0 in the game`. This is a passing negative native integration test; the earlier late-fixture run is still a test-harness failure, not retroactively a pass.

All autojoin, observation, UI-driver and failure-injection helper folders were archived outside the new roots' Mods directories after the test clients exited. They are not active in normal launches. Original user game processes were not closed. The native server saved and logged `SHUTDOWN_COMPLETE sessionClosed=True` in `manual-server-20261112-014435.log`. The final launcher `check pp7-final-03` passed for both installed roles after test-helper archival; this static check is separate from the observed multiplayer handshake. The prepared city pair remains `pp7-final-03` in the pinned candidate source tree. No full PP7 completion is claimed: the explicit acceptance gaps above remain.
