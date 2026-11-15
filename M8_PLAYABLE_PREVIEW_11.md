# Playable Preview 11 — LOD streaming performance

Status: performance release candidate; measured limitations below remain open. Existing
selected world and its packages have not been updated or migrated.

## Baseline and measured bottlenecks

The user's 120–180 s observation is the end-to-end baseline report, not a new
controlled measurement. Source inspection found a default two-job cap; a single
vegetation task processing two cells; a terrain-wide barrier on the reserved
vegetation slot; one asset resolution per frame; only four client metadata requests
per 250 ms; foreground requests capable of starving background canopy requests;
source memory holding only eight snapshots; a 512-manifest cap while the active canopy set requested 1,226 regions (causing repeated eviction and request churn); disk reads holding the transport lock;
and refinement cache read/write/hash/trim operations under one global lock.

Controlled CPU benchmark: seed 414141, options cityDensity:100, real advanced
terrain/roads/settlement source, eight adjacent 128 m tiles near the previously
verified development city. It builds adaptive geometry and actual material maps.
This measures CPU source/geometry work, not native server transport or GPU rendering.
Only eight tasks exist, so counts above eight do not demonstrate 12/24-way scaling.

| Worker cap | Before wall ms | PP11 wall ms | Output |
|---|---:|---:|---|
|1|3685.98|3166.94|identical SHA256|
|2|2889.56|2606.38|identical SHA256|
|4|2540.53|2333.66|identical SHA256|
|8|2434.38|2270.66|identical SHA256|
|12|2465.42|2281.34|identical SHA256|
|16|2432.22|2269.29|identical SHA256|
|24|2432.60|2277.02|identical SHA256|

Raw data: `/tmp/pp11-baseline-scaling.csv`, `/tmp/pp11-scaling-lazy-final.csv`.
SHA256 F6B1E7A055002E40BB8590D7D952CEB029151F08EC17F5681193044CFD8E38B7.
Process CPU milliseconds are recorded separately from wall time. Planner cache
locks limit this workload's scaling; PP11 does not alter worldgen algorithms or
silently change an existing world's implementation fingerprint.

## Implementation

- LodWorkBudget: Auto Low Impact/Balanced/Fast/Maximum; CPU-aware ceilings reserve
  foreground cores, one-second hysteresis, smoothed frame times, upload backpressure
  and managed-memory pressure. Manual limits 1–24 are bounded by available CPUs.
  Balanced on 24 logical CPUs has an 11-job ceiling; active work is not claimed to
  equal the ceiling. Existing Mono ThreadPool tasks are reused, no thread per tile.
- Terrain and vegetation admission share a bounded budget. Vegetation starts per
  relevant source region without waiting for the entire terrain set. Up to four
  independent vegetation tasks can run, with early canopy-page slots. Each page
  has one in-flight owner; stale epoch results cannot replace current cells.
- Asset resolution remains on Unity's thread: up to four new assets in a measured
  2 ms budget, keeping shared assets and existing instanced rendering.
- Per-job bounded immutable sample memoization reuses exact generator outputs across
  adaptive refinement passes/material maps. No approximate worldgen substituted.
- Generated snapshot single-flight uses 64 striped locks; shared source cache grows
  from eight to 32 entries (bounded approximately 48 MiB raw voxel payload on the 64-bit runtime). Native
  revisions and persisted authority still take precedence. The source representation
  remains shared with building/vegetation readers; no active distant entities.
- Eight client requests/100 ms maximum, with a background slot every four packets.
  Server requests remain bounded (128), reader cap CPU-aware and at most four.
  Native capture is not arbitrarily moved to unsafe Unity worker APIs.
- Snapshot disk reads release the transport lock. Refinement cache file operations
  use striped locks; an in-memory file index replaces directory scans per write.
  Atomic replacements, identity/revision checks, checksum and exact disk entry cap
  remain enforced. Cache schema and material representation unchanged.
- The authoritative metadata manifest index now holds at most 4,096 entries; the existing 131,072-row payload bound remains. The previous 512-entry cap was smaller than the actual selected canopy set. This was a correctness/throughput issue, rather than insufficient CPU threads.
- Vegetation model rotation and part transforms are cached using the exact native block rotation. Conservative bounds replace repeated eight-corner transforms. Candidate 8 native oracle checks: 483 OpenGL and 1,185 Vulkan poses, zero matrix-component or containment errors.
- Candidate 9 evaluates visible vegetation cells once per frame, skips absent object categories, and replaces thousands of Unity native frustum calls with an equivalent conservative plane/AABB test. Final OpenGL oracle: 24,000 cases, zero false negatives and zero conservative extras; repeated after the cold-client restart with the same result.
- Preview jobs enqueue authoritative metadata immediately and attempt a valid revision-keyed persistent mesh hit before generating fallback geometry. Cold provisional coverage uses the shared base terrain sampler; final material-aware block refinement still replaces it and uses the unchanged authoritative world source. This provisional approximation is never a saved world change.
- The final scheduler keeps loading/recovery behavior active while source/refinement/object work remains, instead of ending it when coarse coverage adopts its plan. Frame-time, upload and memory safety thresholds still apply. A two-source vegetation job pairs a horizon page with a near source while both exist; this prevents a single available slot from repeatedly choosing only horizon pages.
- Mesh uploads use smoothed frame headroom and a bounded per-frame count. Coarse
  fallback and parent/child handoff are retained. Manual completion distinguishes
  retired targets from completed relevant targets; no source world regeneration.

## Profiling and diagnostics

HUD/status carries worker ceiling, logical CPU count, frame EWMA, main-thread LOD
wall time, current upload budget, upload backlog and per-stage counts/queue time/
worker wall time/p95. Worker wall time includes blocking and is explicitly not
CPU execution time. Ctrl+F9 adds a structured `lodPerformance` object to the normal
JSON snapshot. Test-only Preview11ClientProbe writes per-second process CPU-core
usage, working set, stage data and periodic screenshots; it never ships in ZIP.

GPU compute is not enabled: no controlled end-to-end win has been demonstrated.
The measured critical path includes authoritative network metadata, CPU planning,
filesystem work and Unity asset resolution. Existing GPU instancing is preserved;
OpenGL/Vulkan capability detection is logged by the native probe. No decorative
GPU-Preferred control or unverified compute backend is advertised.

## CPU/cache and regression validation

- Adaptive expansion/throttling, low-core reserve, legacy/manual settings roundtrip,
  timing completion and rebuild retirement tests pass (`tools/TestPreview11.cs`).
- 32 cache writes including CPU data generation: 83.33 ms; 32 concurrent warm reads:
  4.58 ms, 32 hits. Corrupt entry rejected. This microbenchmark does not represent
  complete warm rejoin latency. `/tmp/pp11-cache-benchmark.log`.
- 21-command regression snapshot passes: `/tmp/iwe-pp11-regression-20261115-02/results.json`.
  First attempt had missing historical shader Python path; second uses existing
  artifacts/tools/pp7-assets-env. Earlier failed evidence retained.
- M8 suite 507,824 assertions; dashboard 29 tests; selected-world launcher two tests.
- Client ZIP integrity/extraction/private-path/tamper/stale-assembly: eight checks.
- The initial PP11 fixture completed the native bootstrap. Final package verification also starts the preserved compatible save to WORLD_MANAGER_INITIALIZED and SESSION_READY; it does not claim a second freshly regenerated world.

## Native measurements and rejected candidates

User-reported PP10 delay: 120–180 s. This was not remeasured as a controlled PP10
end-to-end baseline; the CPU benchmark above is controlled.

| Candidate / renderer / cache | First terrain | Complete coarse-or-better | All relevant refined | Notes |
|---|---:|---:|---:|---|
| PP11 candidate 5, OpenGL cold | not retained here | 22.928 s | 158.38 s | 98 tiles; intermediate bottleneck evidence |
| PP11 candidate 8, OpenGL cold | 3.085 s | 17.852 s | 95.807 s | 98 tiles, city spawn 10544/69/5255 |
| PP11 candidate 8, Vulkan warm | not a controlled baseline | not a controlled baseline | 41.204 s | 89 tiles; player moved to 10625/67/5170 |
| PP11 candidate 9, OpenGL warm | 3.035 s | 9.093 s | 13.158 s | 89 tiles; same saved 10625/67/5170 position |
| PP11 candidate 9, OpenGL cold client caches | 1.062 s | 7.289 s | 80.799 s | 89 tiles; first refined tile 7.289 s; server saves/cache retained |

Do not interpret the GL/Vulkan rows as an API performance comparison: the camera,
location and cache state differ. Native Vulkan candidate 8 showed vegetation update
20–26 ms/frame and building update about 0.95 ms/frame. Querying actual memory sizes
of 144 building meshes took 0.0552 ms, ruling that out as the dominant cost. These
substage observations motivated candidate 9. Final main-thread vegetation cost still varies with active instances, scene and loading; this is not claimed to be eliminated.

Actual native graphics-menu **Regenerate Loaded LOD** was pressed twice in the
candidate 8 OpenGL client. All 1,451 relevant targets completed, retired 0, in about
67.26 s. Earlier candidate 5 API-only rebuild completed 1,439/1,439 (~84 s). These
are separate test paths; an API call is not described as a native button test.

An initial PP11 candidate exposed a one-worker reservation deadlock and a 1 GiB
managed-heap pressure threshold that throttled the already 1.7 GiB client. Both were
corrected; those candidates are not accepted releases. Recovery can maintain a
four-worker floor while frame, memory and upload headroom permit; normal gameplay
can reduce to one. A static job is never granted unlimited CPU or upload budget.

## Release and operations

Release source: `artifacts/releases/client/20261115T211246Z-81f8f373/source`.
ZIP: `artifacts/releases/client/20261115T211246Z-81f8f373/IWE-Client-v0.1.0-b10-linux-3b2316107958a1661234769f.zip`.
Build 3b2316107958a1661234769f. New pair `pp11-lod-performance-01`, seed 414141,
cityDensity 100, profile 9077deea4953a8cabac1f63f077fb1f6611c2c195982b418f13e54a3db427b05,
world f92eb268-f398-47ca-8077-a299593b9448. Development city/spawn (10544,69,5255)
comes from the same unchanged planner profile; native registration is checked below.

```bash
# Pin this candidate when latest.json later changes:
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261115T211246Z-81f8f373/IWE-Client-v0.1.0-b10-linux-3b2316107958a1661234769f.zip"
bash tools/run-client-release-test.sh server pp11-lod-performance-01
bash tools/run-client-release-test.sh client pp11-lod-performance-01 opengl windowed
bash tools/run-client-release-test.sh client pp11-lod-performance-01 vulkan windowed
bash tools/run-client-release-test.sh dashboard pp11-lod-performance-01
```

Do not run both clients simultaneously with the same mutable client profile, or a
second dashboard on occupied 8081. Server 26910. OpenGL and windowed Vulkan tests
are separate from uncompleted fullscreen acceptance.

Normal operation remains `bash tools/run-selected-world.sh server|dashboard` and
`bash tools/run-selected-world.sh client opengl` (or vulkan). These still use the
selected world's matching existing runtime, **not this new ZIP automatically**.

Existing-world deployment is not performed. Generator implementation ID remains
65a880d3d72803002a4866eb7d0081de347b7bd8370fe6da1a8830b9d751209a. A compatible
upgrade must first stop/save the server explicitly, back up the complete prepared
pair (world markers, world directory, userdata including native Saves and IWE
revisions), verify exact generator/profile equality, and update server+client core
and terrain packages together from the matching release. Retain world identity,
configuration, saves and revision journals; run strict paired preflight before
joining. New source-build handshake is required. Never copy the new test world's
random identity or saves over an existing world, or change dashboard selection as
an implicit deployment step. Incompatible profiles remain prohibited.

## Final validation and limits

- Final candidate 9 native server accepted the preserved world identity/profile:
  `WORLD_MANAGER_INITIALIZED`, `SESSION_READY restoredRun=4 currentRun=5`.
  Native player rejoin restored X/Z 10625/5170, rather than the original finite world.
- Final OpenGL native settings button pressed twice: **1,443/1,443 relevant targets,
  retired 0**, 69.68 s. The rebuild includes actual terrain, buildings and vegetation;
  it is not labeled successful just because terrain finished.
- First tree proxies in the cold-client run appeared about 5 s after player admission,
  while 31 preview tiles and zero refined tiles were present. This directly verifies
  that vegetation is no longer behind a global terrain-completion barrier.
- Final pose oracle repeated after cold restart: 153 cases, zero matrix/containment
  errors. Earlier warm run: 465 cases, zero errors. Managed culling: 24,000 cases per
  run against actual Unity `GeometryUtility.TestPlanesAABB`, zero false negatives.
- OpenGL native screenshots and a short horizontal/vertical mouse sequence were
  inspected. These show working native terrain/roads/buildings/vegetation; snapshots
  are not proof that every known camera-angle foliage defect is gone.
- The final 21-command regression suite passes with `config/local.env` exported.
  `tools/TestPreview11.cs` passes; renderer argument tests: 10; selected-world tests: 2.
  Eight ZIP validation checks passed during the final release build. A first final
  regression invocation without local configuration passed 17/21 because four tests
  used historical installation paths; its logs are retained, not counted as passing.
  Dashboard tests note unavailable optional JS syntax checker; no dashboard JS changes
  are part of PP11.
- The cold-client benchmark retained all server native saves and static revisions.
  Only derived **new isolated client** directories `LodRefined-v9`, `StaticLod-v1`,
  `StaticLodMeshes-v1` were renamed to retained backup directories. This is not a fully
  cold server or first-ever world bootstrap. Native initial admission is excluded:
  measured times start when the real local player exists, not at launcher invocation.
- No 15–30 s cold full-refinement claim is made. Coarse coverage met 10 s in this scene;
  cold refinement remains 80.799 s. Larger worker counts are not sufficient to remove
  shared road/rural/settlement planner locks and CPU material-map work. Those worldgen
  implementation files were not altered in this compatible performance release.
- Final GL cold-client high-water process RSS about 5.03 GiB, managed heap about
  2.21 GiB in the initial measurement window; these are whole-client values, not only
  LOD memory. Snapshot payload remains bounded at approximately 48 MiB. Raw later
  per-second samples are preserved for longer-run/high-water inspection.
- The cold-client GL process disconnected cleanly from the server and then remained
  in Unity `OnApplicationQuit`/`Terminating threads` for over two minutes. SIGTERM was
  ineffective; the already-disconnected isolated process required SIGKILL. Native
  stack capture was refused by ptrace permissions. Cause is unresolved, and shutdown
  reliability is not presented as fully accepted. No active player save was killed.
- No GPU compute speedup, API FPS superiority, 1%-low or GPU frame-time result is
  claimed. Sysfs sampling measures device-total VRAM/busy percentage (desktop and
  other processes included), not game-exclusive memory/time. Actual Unity reports
  compute-shader and native-instancing support on both tested backends, but that is
  capability evidence, not an end-to-end acceleration benchmark.
- Driving, explosions, all native block-interaction permutations and a multi-hour
  leak soak were not repeated. Known foliage angle dependence, Vulkan fullscreen,
  and the deferred negative-coordinate color issue remain open. Persistent vegetation
  instance serialization was not added: existing compact authoritative canopy data,
  snapshots and derived building/terrain caches are reused.

Reproducible raw CPU CSVs, cache results, final regression logs and motion screenshots:
`artifacts/analysis/pp11/final-09/`. Live per-second data and native screenshots remain
under the final release's client `userdata/IWE/Diagnostics/`; stopped GL runs are
archived separately as `opengl-warm-complete/` and `opengl-cold-client-complete/`.

### Settings and responsibilities

The native IWE graphics menu worker selector exposes Auto Low Impact/Balanced/Fast/
Maximum and manual 1–24. Actual admission may be lower than the selected cap. On this
24-logical-CPU host Balanced ceiling is 11; Fast 14; Maximum 16. Manual maximum is
22 after reserving foreground CPUs. Two-core tests retain one background worker.
`targetFps` is persisted in the existing LOD configuration (30–144, default 60);
it is not advertised as a new dedicated native slider. Main-thread uploads are
bounded at 0.5–6 ms and at most eight uploads per frame, further bounded by settings.

The client computes deterministic unmodified LOD source geometry. Server metadata
and authoritative changed/native snapshots override procedural reconstruction;
increasing client workers cannot bypass that transport dependency. The server has
at most four CPU-aware disk/source readers, bounded request queues and native capture
on its existing safe thread. New distant LOD work does not activate gameplay chunks,
zombies, physics or tile entities. Mono ThreadPool tasks provide bounded parallel
work; this is not a newly invented dedicated work-stealing runtime.


### Final scheduler candidate (build 3b2316107958a1661234769f)

This candidate retains all candidate 9 rendering/source algorithms and adds only
loading-state lifetime and near/horizon source admission fairness. It does not
change generator identity, cache format, block state or material representation.
Candidate 9 Vulkan warm evidence: first terrain 3.774 s, coarse-or-better 4.848 s,
all 89 refined 10.904 s; all 1,223 selected vegetation sources ready at 72.927 s.
Native oracle: 993 poses and 24,000 culling cases, no mismatches/false negatives.
A real 34 km diagonal teleport to planner-derived Snow (-16000,176,-16000), then
return during active jobs, produced 2 teleport events and 3 origin rebases; 24 stale
terrain jobs were rejected. On return: 89 refined tiles, zero queued terrain builds,
zero view-missing meshes/plan holes/parent-child overlaps. Vulkan exited normally.
Final candidate native measurements follow separately; these earlier values are
not substituted for final candidate validation.

Measurement precision: candidate 5–9 terrain rows use the runtime refined counter
(non-preview data attached to an existing GPU mesh). They do not independently
prove that the very last replacement upload completed in that exact sample. The
final probe also reports `refinedMeshesReady`: current data identity equals the
uploaded mesh/material-map source, matching resolution, no pending refresh. Its
strict final-candidate measurements below are preferred for completion claims.
The actual engine reports Unity 2022.3.62f2. A first final-candidate Vulkan attempt
exited 255 with native SIGSEGV before the `[MODS] Initializing mod code` stage;
the same unchanged launch was retried. This failed launch remains recorded and
is not counted as Vulkan success or attributed to LOD without evidence.

Final-candidate Vulkan retry, Balanced, 1024×768, same saved test world (player now
around 10621/68/5168 after normal native collision/movement; 92 planned tiles):
first mesh **2.016 s**, complete coarse-or-better **11.150 s**, complete strictly
uploaded/current refinement **21.231 s**, all **1,224 selected vegetation sources
49.847 s**. Peak admitted workers 5. These are warm-cache results and are not a
controlled API FPS comparison with earlier 89-tile scenes. Native pose comparison:
1,188 cases, zero component/containment mismatches; native/managed culling: 24,000
cases, zero false negatives. Horizontal and vertical mouse sequence captured and
inspected under `artifacts/analysis/pp11/final-10/vulkan-camera/`.
Final 21-command suite and PP11 unit tests pass for this exact scheduler build.

Final Vulkan native menu regeneration: button pressed twice, **1,444/1,444 relevant
completed, retired 0**, 149.116 s (native log 188.082 → 337.198 s). This heavier
camera/load scene hit the frame-pressure policy and reduced admission to one worker.
It is slower than the earlier ~70 s scenes; regeneration reliability is verified,
but regeneration speed is **not uniformly improved**. Runtime remains bounded and
reported no build/upload failure, plan holes or parent/child overlap after settling.
The final camera sequence changes viewing direction; it is not an exact fixed-camera
performance A/B scene. No FPS uplift is claimed from these different scenes.

A subsequent GL cold-client attempt failed before world entry with "Could not
retrieve server information": port 26910 was not listening. The prior server log
shows clean native shutdown at 22:25:09, session saved, no generator rejection.
That failed connection is excluded from LOD timing. The exact same saved pair was
restarted; no new world or profile was substituted. The shutdown trigger was not
established from the game log and is not described as a fixed networking bug.

### Final OpenGL cold-client validation and current connection

The first cold-client connection attempts were excluded because the server was
not running. The same saved server was restarted in a monitored PTY session:
`WORLD_MANAGER_INITIALIZED`, `SESSION_READY restoredRun=6 currentRun=7`, native
`StartGame done`; TCP and UDP 26910 were verified listening. The real client then
joined successfully through normal authentication and matching-build IWE handshake,
restoring global X/Z **10621/5167**. No fallback test world was created.

Final Balanced OpenGL, 1024×768, 95 terrain tiles, 1,224 settled vegetation sources:

| Strict final-probe measurement | Seconds after actual player admission |
|---|---:|
|First uploaded terrain mesh|3.323|
|Complete coarse-or-better coverage|5.378|
|All current refined meshes uploaded|95.628|
|All selected vegetation sources ready|78.039|

Sampling is once per second; decimal timestamps do not imply millisecond accuracy
for the completion threshold. The server was restarted from native saves, its
in-memory planning cache was cold, and only derived client LOD caches had been
archived. This is not a new-world/full-bootstrap cold test. The viewport/position
also differs slightly from the earlier 89- and 92-tile scenes; do not infer an API
speed ratio from these rows.

Peak admitted workers 6; average whole-client CPU usage **3.20 logical cores** over
the first 110 s; peak whole-process resident memory **5,448,290,304 bytes**, managed
heap **2,427,117,568 bytes**. Vulkan warm first 100 s: mean **2.38 logical cores**,
resident peak **5,746,147,328 bytes**, managed peak **2,292,551,680 bytes**. Worker
admission and CPU utilization differ: source waits, shared planner locks and the
main-thread object path still prevent full multicore scaling. The performance
objective is therefore partially achieved, not declared fully solved. No controlled
PP10 end-to-end A/B or exact same-camera/API FPS comparison is available.

Final GL native oracle: **615 poses**, zero component/containment errors; **24,000
frustum cases**, zero false negatives. The inspected screenshot shows normal native
terrain/road/building/vegetation output. Runtime after stabilization reports zero
view-missing meshes, plan coverage gaps, parent/child overlap, build or upload
failures. No claim is made that screenshots prove absence of all temporal foliage
artefacts. Existing angle-dependent foliage and fullscreen issues remain open.

Machine-readable results: `artifacts/analysis/pp11/final-10/` contains
`opengl-cold-client-summary.json`, `vulkan-warm-summary.json`, native per-second
samples, reproduction analysis script, final regression logs and Vulkan mouse
sequence images. Source snapshots/cache/world data are preserved. The currently
connected test client/server were left running for user testing; the dashboard and
its selected-world runtime were not replaced. Run server/client commands in your own
terminal for an independently managed long session; background child processes from
this tool execution were not relied upon after one detached attempt did not persist.
