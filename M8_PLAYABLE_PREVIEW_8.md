# Playable Preview 8 — static LOD correctness and objects

Development candidate, 2026-11-12. Recovered clean baseline `9abe855` (PP7 finalization committed). No existing world, original game assembly or historical release root was overwritten. The negative-coordinate native terrain color issue remains deferred.

## Rotation

The native b10 IL was inspected locally against the verified installed client assembly. `Prefab.RotateY(false,r)` decreases `Prefab.localRotation` and rotates entity positions/orientation positively in Unity coordinates. IWE pre-rotates its owned prefab cells with this call, and registers the logical `r` in its POI metadata. `PrefabLODManager.BuildGameObjectFromMeshInfo`, however, interprets logical rotation 1 as Unity yaw 270 and rotation 3 as yaw 90. Native blocks and the resident native imposter fallback therefore disagreed for the odd quarter turns.

`PrefabLodTransform` explicitly converts IWE logical rotation into the native visual convention. `BuildingLodOwnership` applies positive `90*r` yaw and the b10 half-cell pivot adjustment using the inverse visual quarter-turn. Global coordinate subtraction precedes final float conversion. The existing POI identity, persisted logical rotation, native block placement and block-derived snapshots are unchanged. The native child's visibility test also used its opposite rotation convention; corrected child mesh world bounds now determine renderer-ready native coverage. Whole-building ownership and deduplication remain in force.

The custom block-derived geometry already uses rotated native `Prefab.RotateY` templates and includes complete raw block states in its content hash. It does not receive a second whole-building rotation. Cache pipeline version is now `iwe-static-mesh-v6` for changed derived geometry behavior. CPU tests exercise all four visual rotation encodings and whole-building/chunk-boundary ownership. Exact native-model and visible asymmetric-prefab results are recorded below after execution; they are not inferred from CPU arithmetic alone.

## Terrain gaps, flicker and lifecycle

Two concrete PP7 defects were found in the code:

* A changed native/proxy coverage version made the draw loop skip an entire existing terrain mesh until its budgeted mask upload completed. Repeated coverage changes could repeatedly blank that tile.
* Proxy readiness included entries no longer selected for drawing. Eviction could remove the proxy while an older height mesh still contained its replacement hole.

Existing uploaded terrain stays drawable while replacement work is pending. Each uploaded tile records its actual excluded chunks. The union of those recorded exclusions retains old terrain proxies until the visible height meshes no longer require them. This separates desired coverage from actual GPU coverage. Obsolete structure draws are still rejected. Transitional proxy entries have a hard cap of twice the configured cache (maximum 512); new admissions wait if that cap is reached.

Planning retains its current center until displacement exceeds 64 blocks, reducing small-motion selection churn. Teleports and settings changes invalidate that selection state. Active parent coverage remains until a complete replacement plan is ready. A third live-discovered cause was PP7 clearing all GPU terrain on any native floating-origin shift. `LodMovement` now distinguishes stable movement, render-origin rebasing and a true global teleport: only a true position discontinuity clears old-location tile state. Tile-local meshes are reused across origin-only shifts with updated decimal-relative draw transforms. Worker/planning/upload failures retain valid old geometry and retry after bounded delays (exponential worker delay up to 30 seconds). Source-snapshot pending is treated as loading rather than a fatal build error. Derived-summary write failure is reported without terminating the renderer.

`LodStreamingPolicy.Uncovered` measures missing planned tile area against disjoint visible leaves, including parent fallbacks. It reports logical coverage, not automatic detection of pixel-level holes or visible shimmer. Runtime status includes lifetime visibility changes, failed jobs/uploads, retries, origin rebases, uncovered plan tiles and the last failure. These changes remove identified lifecycle causes; persistent visual flicker, every depth overlap and texture aliasing still require live evidence.

Installed Vanilla texture arrays, mip copying with `ignoreMipmapLimit`, trilinear filtering and anisotropy are preserved. Texture status includes source dimensions and mip count. No global depth/color correction or terrain offset was added for this milestone. Manual texture refresh now stages all layers before replacing the previous bindings. A failed copy destroys only temporary textures, retains valid old textures, reports its actual exception counter and retries after two seconds. The original mip-limit correction remains active. The counter measures thrown copy/bind exceptions, not every possible asynchronous GPU driver warning.

## Authoritative static objects

`StaticObjectLod` reads the same `StaticBlockSource.Read` priority as building proxies: known authoritative snapshots/revisions override deterministic unseen data. Procedural read-only snapshots now include the existing `IweDecorationPlanner` vegetation anchors and native IWE tree aliases, with vertical multiblock reservation and child offsets matching the native decorator. No gameplay chunk, entity, tile entity, AI or physics activation occurs. Old revision-zero procedural snapshots are regenerated as derived data under source tag `procedural-static-blocks-pp8`; authoritative saved modifications are not regenerated.

Model-entity block roots are classified from actual b10 shapes/names as trees/cacti, bushes/shrubs, or static props. Child blocks, air, terrain and sleeper blocks are excluded. Cube/new-shape fences and walls continue through the existing native block-shape mesh emitter. Model fences, lamps, poles and signs use the model path when a compatible static MeshFilter is present. Model assets lacking a suitable static mesh (including skinned-only assets) are not claimed supported.

The model path calls b10 `BlockShapeModelEntity.getPrefab`, reads static mesh/material assets and their authored LODGroups, and uses `GetRotation`/`GetRotatedOffset`. It never instantiates the prefab or invokes scripts. Shared mesh/material/submesh groups are submitted with Unity GPU instancing (up to 1023 instances per batch), with a non-instanced fallback where the GPU lacks instancing. Only cloned material wrappers are owned and disposed; installed asset meshes/textures are referenced, not packaged.

Native-ready chunks take precedence, and whole-building native fallback ownership suppresses competing object proxies in those chunks. Static changes mark only their chunk dirty; validated new roots replace old roots atomically. Changes arriving during a source job cause its obsolete result to be rejected. Teleports and quality changes use generation epochs/cancellation. Unchanged in-memory root lists are reused. Source snapshots and revisions retain their existing persistent cache; compact object draw lists themselves are currently rebuilt after restart.

## Budgets and settings

The existing graphics tab now has one additional selector, Static objects and trees: Off / Performance / Balanced / Quality. It persists as optional `objects=0..3` in the compatible `IWE-LOD-1` file. Legacy files receive defaults. Presets select a corresponding quality; explicit overrides round-trip. Runtime changes reject obsolete jobs. Both native video layouts retain Apply and Regenerate Loaded LOD.

Performance/Balanced/Quality limit object search radius to 256/512/768 blocks and compact source-cell caches to 128/384/768 chunks. Actual reach can be smaller because the nearest-cell budget is authoritative. Non-tree small objects are culled at half that radius. At most one object source task processes two chunks, only when terrain/building workers leave capacity. At most one new model asset is resolved per frame; 128 type/LOD entries, 256 material wrappers, 512 roots per source chunk and 50000/100000/200000 submitted source triangles per frame are hard limits. Trees are submitted before shrubs and small props; sub-four-pixel small parts are culled. Referenced mesh memory is sampled when assets change, not by profiling every mesh every frame. Type/LOD assets use bounded least-recent-use eviction, so new biome tree types can replace old unused props after travel. This is a bounded first implementation, not complete vegetation across the entire terrain draw distance.

Object status records submitted tree/bush/prop roots, draw calls, triangles, cached/selected source cells, failed/stale work, job count, referenced mesh bytes, raw matrix bytes and compact root payload bytes. Referenced meshes are shared installed assets; these are not total GPU/CPU memory figures. Existing HUD hotkeys and JSON export remain intact through renderer status integration. Additional graphical classification/bounds overlays are not yet complete.

## Validation and release status

Automated, native, visible and performance results will be recorded separately below. The first pre-final-mask regression snapshot passed 21 commands; it is not the final source acceptance. Eight integrity checks passed for the initial candidate, which was superseded before live testing. Native tests and final candidate results remain pending at this point in the report.

Outstanding acceptance work includes exhaustive prefab/native silhouette comparisons, intentionally injected worker/upload failures, every quality/texture combination, felled-tree/fence restart rendering, very long travel and a controlled FPS comparison against PP7. Native original materials can have unsupported shader/LOD assets; those need measured coverage. No visible Vulkan validation is claimed. PP7's unrestricted Int64 waypoint transport limitation remains unchanged.


## Executed native and intermediate visible results

The `194cf7669848d28a7e2dbd06` candidate was tested before the later client-only origin/performance/material-refresh corrections. Its native world-generation/gameplay source is unchanged in the final candidate. Supporting native fixtures were run in a separate **complete copy of the legitimately prepared marked server root**, with all absolute user-data paths rewritten and a separate server port 27110; no validation markers were fabricated. The primary playable root was not used for destructive building fixtures.

* `pp8-native-first.log`: twelve actual original POI placements spanning all four rotations; 64538 stable block comparisons, zero mismatches. Native tile entities, loot/container operations, damage and original POI identity were exercised by the existing fixture. Four biome tree roots were felled through native DamageBlock. Actual player mouse/permission interactions are not established by these server API fixtures.
* `pp8-native-restart.log`: twelve destroyed-building/container states restored; four tree roots remained felled. Both runs completed graceful shutdown with no missing required markers or reported IWE errors, in 209.01/210.82 seconds. Full child-cell persistence is not inferred from a root-only check.
* Independent `tools/validate-static-lod-fixtures.py` decoded twelve revision-2 native-server snapshots and found the tested destroyed blocks remained air. Result: `/tmp/pp8-native-snapshots.json`.
* The intermediate OpenGL client measured 31 initial odd-quarter-turn imposter corrections, later 141 accumulated corrections after a city transfer, with zero mismatching root yaw after correction. Sampled model rotation cases were principally 1/2/3; rendered rotation 0 was not separately witnessed. The independent native catalog probe loaded six asymmetric original prefab types in all four rotations and passed all 24 rotation-composition checks.
* Intermediate logical uncovered tile counts reached zero after loading; sampled parent/child overlaps, duplicate native IDs and duplicate custom mesh references remained zero. Subsequent origin-only mesh resets were discovered during longer movement and corrected afterward, so those intermediate runs are not a final gapless/flicker-free acceptance.
* Actual static model submissions included trees, bushes and props. The initial unbounded-in-time asset lockout at the fixed capacity was found and corrected with eviction. Native settings controls successfully applied Objects Off and Balanced. These intermediate observations do not replace final-source checks below.
* Intermediate smoothed frame samples had median 16.8 ms with objects off (17 samples), 21.03 ms enabled (83 samples). The scene, streaming workload and concurrent processes were uncontrolled. These values are **not** a fair PP7 comparison or proof of no FPS regression; the later screen-size culling, triangle budgets and cached memory sampling were introduced afterward.

## Final candidate

Current source build `8fe34091094366b0ff45a7ef` (supersedes the f45b3ab8478d2d0e89dee6a7 renderer candidate).

`artifacts/releases/client/20261112T030229Z-9bed1694/IWE-Client-v0.1.0-b10-linux-8fe34091094366b0ff45a7ef.zip`

All 21 regression commands passed in `/tmp/iwe-pp8-regression-07`; the source-specific M7 assertion count is recorded from that run below. All eight ZIP/extraction/manifest/privacy/tamper checks passed. The matching client/server roles were built from the immutable release source; the fresh `pp8-live-01` pair was prepared with `IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100`. Its dedicated bootstrap completed normally. Previously prepared same-prefix roots in earlier release snapshots were preserved.

Final visible tests are in progress. No successful visual absence of all flicker is claimed from screenshots alone.

Pin the candidate, because another release build changes latest.json:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261112T030229Z-9bed1694/IWE-Client-v0.1.0-b10-linux-8fe34091094366b0ff45a7ef.zip"
bash tools/run-client-release-test.sh server pp8-live-01
bash tools/run-client-release-test.sh client pp8-live-01 opengl
bash tools/run-client-release-test.sh dashboard pp8-live-01
# Available alternative; not visibly validated for PP8:
bash tools/run-client-release-test.sh client pp8-live-01 vulkan
```

Server: 26910. Dashboard: 8081. Future matching fresh pair:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_UNUSED_PREFIX
```

Actual unchanged seed-414141 test positions: town (10544,69,5255), large city (10387,84,-1864), forest sampler point (-1792,153,-4096), snow sampler point (-768,147,-4096), rural cabin (-9018,69,-5512). Sampler/planner coordinates are distinct from witnessed rendered visits. The destructive native fixture world has its own recorded positions and is not the fresh playable save. Pending final live fixture positions will be recorded separately.


## Finalization findings and additional native evidence

The f45 client visibly exercised both full-resolution native terrain textures (2048 square, twelve mips) and quarter-quality `MicroSplatConfig_diff_tarray_2` (512 square, ten mips), with the preserved mip-limit fix. An explicit isolated exception injected at IWE's copy boundary was observed once; texture binding recovered two seconds later, with the copy-exception count exactly one and no terrain build/upload failures. This is a boundary fault-injection test, not a real GPU driver failure.

The actual video-menu static-object selector applied Off and Balanced. In the forest, a generated static snapshot and native chunk had eight model roots each and zero root-state differences over 65536 examined cells. This nonzero case is separate from an earlier inconclusive empty-city-chunk comparison. Static submission samples included 31 trees with four grouped draws at the Balanced budget; these are actual submission counts, not a total-forest coverage claim.

The native live felling fixture initially asserted removal immediately after DamageBlock and reported remaining cells. That test was premature: online changes were still queued. The corrected fixture verified the next native tick: a mountain pine at **(-8216,45,-7366)** had all twelve root/child cells removed. Its client, outside native render coverage, subsequently observed authoritative air at revision 2 and an object cache at revision 2 with **zero matching object roots** (`PP8_FELLED_TREE_LOD`, 2026-11-12 03:51:51 local). This is actual server-to-client static invalidation evidence. It is not a normal mouse/permission interaction test.

Longer observation exposed three persistent source waits in the f45 forest run, with no worker exception. The stateful coverage diagnostic identified the first tile (-66,-59,L0). The existing read-only source code deliberately waited whenever data lived in `RegionFileManager.chunkMemoryStreamsToSave`; it did not deserialize that pending immutable snapshot. The new server reader copies the actual b10 `ttc` header/version payload under the native queue lock, decodes into a temporary non-activated chunk and extracts block data. It does not dequeue/free the original snapshot or call native GetChunkSync, whose native path consumes queued state. A 16 MiB payload bound applies. Existing disk/source priority and unknown/corrupt-source handling remain strict; there is no unconditional seed fallback over unknown player modifications. Native payload equality and final coverage results follow after validation.

The current matching pair was prepared as a **new complete copy** of the stopped marked f45 test pair into the new release source. Existing saved changes, world identity and generator fingerprint were retained. Only the copied role packages were replaced with matching 8fe packages, copied internal symlinks and absolute user-data paths were updated, and old packages/helpers were archived outside Mods. This is a preserved-save upgrade test rather than another empty world. Earlier source roots remain untouched.

Known visual limits include a previously visible magenta native decorative/sign material in some city scenes, omitted unsupported/animated model variants, limited object reach/density, no completed new classification/bounds overlays and no controlled PP7 performance comparison. Screenshots alone do not prove absence of temporal shimmer. The native negative-coordinate terrain tint remains deferred.


### Final candidate validation (8fe34091094366b0ff45a7ef)

The pending-save decoder passed a native 65536-cell comparison with zero differences at 04:14:24 local. The original queue object remained present and no world blocks were written. In the preserved-save upgrade client, the previously persistent missing coverage resolved: by 04:17:52, uncoveredPlanTiles=0, overlaps=0, failedBuilds=0, failedUploads=0, retries=0. Stationary samples reported zero visibility changes per second. Initial loading still has temporary incomplete coverage; these measurements do not prove every possible streaming/failure configuration gapless.

After restart/source upgrade, the felled-tree check passed again at 04:14:51: authoritative air, sourceRevision=2, objectCacheRevision=2, matchingObjectRoots=0, nativeRendererReady=false. Thus this check exercised distant cached data rather than hiding the object solely because a native renderer was active.

The final automated regression run `/tmp/iwe-pp8-regression-07` passed all 21 commands, including 24139 M7 CPU assertions, and the release passed all eight package checks. The native placement fixture independently covered twelve placed POIs and all four orientations, 64538 stable-block comparisons without mismatches, restart/container persistence and four felled roots. These are separate from visible OpenGL validation. Vulkan was not visibly tested.


The current candidate's actual native settings button started manual regeneration at 04:18:21. At 04:19:02 the status was **Completed 600/600 (retired 0)**, proxy targets 127/127, transitionTiles=0, uncoveredPlanTiles=0, overlaps=0, failedBuilds=0 and failedUploads=0. Static submissions included twenty trees and thirty-three bushes in six grouped draws. CPU frame-time EWMA was approximately 17 ms in this scene; this is neither a controlled benchmark nor a GPU frame-time measurement. Coverage remained present while replacements were built.

The pinned launcher's `check pp8-live-01` passed both role manifests, source-build identity and standalone source/world identity checks. This check alone makes no network-handshake claim; the recorded OpenGL session actually joined the dedicated server. The dashboard launcher reached its intended bind but port 8081 was already occupied (EADDRINUSE). The existing service was left untouched; the PP8 dashboard itself is therefore **not successfully live-started** in this run. Stop the prior dashboard through its normal owner/session before using the documented dashboard command. Do not substitute port 8080.

A current OpenGL capture is `source/artifacts/integration/pp8-live-01-client/userdata/IWE/Diagnostics/pp8-scene-20261112T031656.png` beneath the pinned release. It shows textured terrain/vegetation and the actual settings menu. Some existing IWE labels display localization keys in this test client; this cosmetic issue remains. Detailed city/rotation captures and runtime evidence are in earlier immutable PP8 release roots. No claim is made that a single screenshot validates temporal flicker or all object categories.

Final client and server exited normally; the server recorded SHUTDOWN_COMPLETE sessionClosed=True at 04:19:53. All active ZZZ validation/autojoin helpers in the delivered matching pair were moved intact to archived-pp8-validation-helpers outside Mods. The playable pair starts without automated movement, destructive fixtures or forced quit timers. Logs, screenshots, saved modifications and earlier release/test roots remain preserved. Final git diff --check passed.

## Motion-dependent rendering follow-up (2026-11-12)

Baseline for this follow-up is committed `bf35ef7`. The earlier zero stationary tile-switch count does **not** establish motion stability. UVs are tile-local with a 16-block repeat; all tile origins are multiples of that period. Normals originate from global central differences, not view-dependent recomputation. The current Standard material has no assigned normal map and glossiness zero. The existing full-mip copy and reduced-quality mip-limit correction remain unchanged.

A concrete suspect is the implicit shadow-receiving/casting path in the old short Graphics.DrawMesh overload. The terrain draw now explicitly excludes shadows in the normal diagnostic candidate. This is an experimental isolation/change, **not yet a proven flicker root cause**. SurfaceDiagnostic=4 restores the old shadow path for comparison. Other modes: 0 textured Standard without shadows; 1 unlit textured; 2 uniformly colored Standard; 3 unlit flat color. FreezeSelection suppresses new movement-driven plans but preserves pending completion, native coverage updates and true teleport invalidation. It does not freeze native chunks or mask changes. Diagnostic materials are cached and destroyed on world exit. Visible-per-level counts, shading path, diagnostic changes and frozen-selection state are reported in RuntimeStatus. The existing bounds/overlap/rebuild/rebase metrics remain.

The isolated Preview8ClientProbe accepts `pp8-surface-diagnostic` containing `MODE,freeze` in its Diagnostics directory, and `pp8-motion` starts a 24-second render-camera-only sequence: four seconds stationary, horizontal rotation, vertical rotation, faster horizontal rotation. It captures half-second frames. This does not move the authoritative player and is not a substitute for walking/strafe tests. The helper is not distributed in the client ZIP.

### Extended vegetation candidate

The existing Objects Off/Performance/Balanced/Quality control now also budgets distant samples up to the configured terrain radius. Near cell limits remain 128/384/768. Distant cell limits are an additional 256/768/1536, distributed over visible terrain tiles, processing farther LOD levels first and selecting high sampled positions within each tile. Every selected chunk still goes through the existing authoritative static snapshot source, and roots use native block identity, position, orientation and authored meshes. The coarsest available native MeshRenderer LOD is used at distance; a BillboardRenderer-only last authored level falls back to the coarsest actual MeshRenderer rather than silently excluding all mesh parts. There is no independently random decoration placement.

This is **sparse ridge-biased snapshot coverage, not complete forest coverage**. It does not implement a new impostor atlas or aggregate tree-cluster geometry. Selected chunks can have no trees, and native mesh cost can exhaust a band's budget. Horizon silhouette continuity therefore remains an open acceptance requirement. Diagnostics explicitly say sparse-authoritative-ridge-chunks and clusterImpostors=0. Counts per distance band are actual submitted roots; they are not a screen-space silhouette coverage metric.

Four disjoint draw-budget bands keep near geometry from consuming all distant capacity. Near gets the existing 50k/100k/200k triangle budget, each of the three farther bands at most half that amount; total maximum is 125k/250k/500k triangles. Draws remain grouped/instanced and capped at 1023 instances per mesh/material batch. Assets/materials retain existing bounded caches. Terrain jobs have priority; vegetation has one worker processing at most two snapshots per task. Pending snapshots receive per-cell retry delay, preventing one unavailable cell from blocking the entire selection. Source revisions, cache invalidation and manual regeneration apply to these cells exactly as near cells. No additional native gameplay chunk activation, entities, physics or world writes were introduced.

Fresh candidate ZIP: `artifacts/releases/client/20261112T033043Z-aeab345c/IWE-Client-v0.1.0-b10-linux-a8f556f9b7da22773b617048.zip`. Matching fresh-world prefix: `pp8-final-02` (preparation/native validation results below). Earlier worlds are unchanged.

### Interactive isolation evidence

At the user's reproducible scene near (10545,65,5327), north along the street toward the mountain skyline, normal lit terrain visibly exhibited the error with stationary tile selection (no overlaps or active terrain rebuilds). The user confirmed the error disappeared with emission-only textured Standard diagnostics. The user confirmed it returned with lit Standard even after the native camera AA state was set to None; a uniformly colored lit Standard diagnostic also retained the error. Thus texture minification and temporal AA alone do not explain this reproduction.

The actual b10 graphics command syntax is `gfx pp ao 0`, not `gfx ao 0`; initial incorrectly formed diagnostic commands are not counted as successful tests. Native IL shows this command toggles the camera's HorizonBasedAmbientOcclusion.HBAO Behaviour. With normal lit/textured terrain and AO disabled through the correct native command, the user reported the error disappeared. Re-enabling AO made it return at least lightly. TAA was separately restored to native mode 4 afterward. This establishes an AO contribution in the actual visible reproduction; exact depth/normal reconstruction precision within HBAO has not been proven.

One earlier diagnostic failed because Unlit/Texture is absent in this installed player build. Its exception reached the existing fatal-renderer latch. This invalidated that comparison and temporarily stopped LOD; it was not a settings-regeneration success. Diagnostics now use the already verified Standard shader with emission and no specular/environment reflections. Optional shader absence no longer throws from that diagnostic. The manual regeneration action now requests explicit recovery from the renderer-failed latch through a prefix on IWE's own update method; there is no automatic failure hot loop and no native block regeneration. Freeze-selection diagnostics permit initial selection and are reset by a settings change.

The candidate correction loads the installed `Legacy Shaders/VertexLit` shader from its already loaded native built-in-shader dependency if necessary. Native asset inspection verified Vertex, VertexLM and ShadowCaster passes and OpenGL/Vulkan programs, with no Deferred pass. Terrain/procedural terrain-volume materials use this forward vertex-lighting path; original block texture/mip mapping and global normal samples remain. Native AO preferences/components are not disabled by the production renderer. If the native forward shader cannot be resolved, Standard remains a logged fallback and the AO correction must be considered unavailable. Visible acceptance of this candidate follows below, not from shader metadata alone.

### PP9 region-reader safety erratum

The PP9 audit found the earlier persisted-region LOD reader called the native
ChunkSnapshotUtil.LoadChunk concurrently with native streaming. Its reader/access
instances reuse streams/decompressor state, and LoadChunk's native failure path can
remove a stored chunk. Thus the earlier “read-only” description was incomplete for
the disk path. Prior pending-save-buffer equality tests remain evidence for that
buffer decoder, not for concurrent disk-reader safety. PP9 replaces the disk call
with readIntoLoadStream + isolated temporary deserialization, without native
backup/remove handling, and serializes it against reviewed native LoadChunk calls.
Concurrent copied-region validation is documented in the PP9 report. Old worlds
and historical evidence remain preserved.
