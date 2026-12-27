# PP15: Native chunk distance 4–64 and square distant terrain

Status: implemented, with Linux/OpenGL native evidence; remaining validation limits below.
The Dashboard A→B→A fixes are retained. No city/world-generation algorithm was changed.

> **State after the integration into `natural-worldgen-lod-stability`.** The native
> chunk distance is taken over and is now the separate capability `ViewDistance`: if
> the game code differs from the reviewed one, or a patch fails, the game's own limit
> of 12 stays. The section "Square LOD" describes the older renderer. The current
> streamer (`LodSquarePlanner`) already covers a square, so the clipping class
> `SquareTerrainBoundary` was not taken over; the metric of the older planner was.
> The native evidence below belongs to the PP15 build and has not been repeated.

## Native streaming contract

Reviewed installed Unity 2022.3.62f2 / V3.4.0 b10 client and server IL:

- `GameManager.RequestToSpawn` previously sent at most 12.
- `RequestToSpawnPlayer` independently clamped the configured server maximum to 4–12.
- The admitted value is returned through `NetPackagePlayerId`, stored in GameStats and
  used by `GameUtils.GetViewDistance()` to create the client observer.
- `ChunkManager` had 15 global bucket/ring slots, so removing just the spawn clamp
  would be unsafe. Both constructor capacities and ring-table initialization now
  use maximum + 3 = **67**, with fail-closed reviewed IL pattern/count checks.
- The existing signed Int16 spawn fields support 64 without changing wire format.

The old numeric UI changed a preference, not an already spawned observer. **Rejoin
is required after changing native distance.** The originally selected managed world
still has server maximum 12 and build `daf8511fc1253c898c64db6e`; neither was changed.
There is no captured historical failing session proving a separate 4–12 server bug.
The native runs demonstrate real scaling, rather than assuming the UI proves it.

The UI now offers every integer **4 through 64**. The server remains authoritative;
a lower configured server limit is honored. Newly staged server configurations allow
64, while existing configurations and selected-world runtimes are untouched. The
status shows requested preference, actual observer and negotiated GameStats value.
The old client-local `ServerMaxAllowedViewDistance` display was misleading (12
while the actual server granted 20), and was replaced by the negotiated value.

`NativeChunkStreaming` extends the existing native path; it adds no second observer,
per-tile thread or extra network protocol. Native send/upload queues remain intact.
A conservative **90,000 observer-footprint budget** reserves minimum footprints for
remaining configured slots, leaving headroom below b10's fixed 100,000-entry arrays.
Per-client admission may grant less when many clients request extreme ranges.
The IWE 7×7/49-chunk safety lease is a separate collision-readiness mechanism, not
the visual-distance cap; its world mode/fingerprint was preserved.

64 denotes **b10 observer units**, not a guarantee that all halo chunks are finished
visible meshes. At 64 the server's padded square is 131×131 = 17,161 chunks. The
measured finished visual core reached radius 61, with active meshes out to radius
62; outer native rings service lighting/generation dependencies.

## Square LOD

`ProceduralLodPlanner` now uses squared Chebyshev distance to tile bounds. Coverage
is a world XZ square, independent of camera orientation. Terrain and water geometry
use four axis-aligned clipping planes instead of the inscribed 128-gon. Interpolation
preserves heights, normals, UVs, winding and material groups. Building/far-vegetation
coverage already used XZ maximum-distance predicates and was retained.

No radial terrain geometry clipping remains in the production path. Frustum culling,
detail selection, cache reuse, bounded asynchronous jobs and native ownership remain
separate. Persistent terrain caches contain unclipped source data, so source cache
invalidation or a worldgen migration is unnecessary. Camera far clip retains the
existing 2×half-extent policy, which covers square corners; no new fog, shader or
camera workaround was introduced.

Movement still uses the existing **64-block planning hysteresis**. The exact clipped
square is centered at the recorded player planning anchor, not continuously rebuilt
for every sub-block movement. This residual anchor lag is explicit; it is not a
camera-dependent radial limit. Square corners can naturally have Euclidean distance
sqrt(2)×half-extent. Square coverage does not imply equal radial distance for all
screen rays. After a renewed edge-distance report the user subsequently reported
that disappearing terrain was no longer visible; no unproven fog fix was applied.

At anchor (-1307,-1797), bounded leaf counts were:

| Half-extent | Budget 128 | Budget 256 |
|---|---:|---:|
| 2048 | 80 | 80 |
| 4096 | 100 | 100 |
| 8192 | 123 | 123 |
| 16384 | 126 | 135 |

Coarsening retains full coverage, including corners, rather than reducing distance.
CPU source cache / GPU tiles / visible submissions remain distinct and bounded.

## Actual native evidence

All results are in `artifacts/analysis/pp15/native-distance-square-01/`.
Normal player, normal simulation/AI and full LOD were used; native God buff was
reapplied and confirmed after rejoins. No spectator, AI removal or hidden quality
reduction was used. Resolution was 3840×2160 OpenGL; no resolution/window overrides.

| Setting | Build | Server chunks | Received/resident | Active native meshes | Max active mesh ring |
|---|---|---:|---:|---:|---:|
| 4 | 8c99d195de77e9fd8d1fdfaa | 121 | 75 | 29 | 5* |
| 8 | same | 361 | 265 | 149 | 7 |
| 12 | same | 729 | 584 | 404 | 11 |
| 16 | same | 1225 | 1024 | 784 | 14 |
| 20 | same | 1849 | 1600 | 1296 | 18 |
| 64 | c0f63ff7ef58a869416f9b77 | 17161 | 16356 | 15348 | 62 |

*Resident edge meshes can include transition/previous-position chunks. These are
active, nonempty native meshes, not GPU draw-call counts or a full-square guarantee.
The 64 run reached complete native mesh radius 61. Server sent-lease count matched
client resident count. The remaining 805 server queue entries include the native
lighting/dependency rim; they are not reported as completed deliveries.

The 4–20 build established scaling before the user raised the maximum to 64. The
final build adds the larger bound, safe admission and corrected status text; the
64 result is from the final matching server and original Steam client/Mods package.
A client restart without resetting the preference confirmed requested/granted/
observer 20. The final 64 setting was saved; its following normal-start inspection
and cleanup evidence are recorded separately below.

`exact-camera-coverage-v2.json`: all 12 exact yaw/pitch cases passed (eight yaw
angles 0…315°, plus pitch ±30°/±60°). Earlier inaccurate mouse-driven trials and the
first reversed-pitch test were retained as failed diagnostic attempts. No holes
were reported in the exact cases. `walking-southwest.json` records movement across
a native chunk boundary, from (-1307,94,-1797) to (-1315,93,-1806), with coverage
preserved. A first walk stopped at a rock wall and is not called a traversal pass.
`native64-complete.png` is a real inspected 3D/HUD/God frame, not a menu or splash.

A fresh hydrology-enabled 1024 bootstrap was also generated and reached both native
startup markers (`hydro-prepare.log`, then f5bf pair startup). No new native bridge
was found by the particular planning scan; **a new water/bridge visual or vehicle
traversal acceptance is not claimed**. The final 64 pair uses a compatible stopped
copy of the other newly isolated test fixture, preserving its identity and saves.

## Performance limits

`measurements.json` contains actual per-setting CPU, RAM and 2-second frame-window
statistics. Lower-distance samples progressively warmed caches; they are not an
FPS A/B optimization benchmark. Earlier probe versions did not export raw frame
arrays, so window P95/P99 are labeled as such, not fabricated whole-run percentiles.
CPU percentages use one logical core = 100%. Unity update intervals are measured;
GPU/presentation timing was not measured. Probe/capture overhead is included.

The 64 completion sample used about 9.9 GiB client RSS and 5.7 GiB server RSS;
resource-watch completion retained about 29 GiB available RAM. No memory safety
stop was needed. In the later final capture, approximately 22 FPS / P95 121 ms /
P99 126 ms was measured during this very large native scene with the test probe.
**64 is an expensive opt-in, not a stable-60-FPS claim.** Existing graphics quality,
VSync, frame limiter and LOD scheduling were not reduced to improve these numbers.
No general loading-time optimization was attempted.

## Regression and release

- Square geometry: 676 checks; square planning: 47,416 checks, including corners,
  negative coordinates and anchors beyond 2^52.
- Native metadata checks: both reviewed b10 assemblies, spawn wire and capacities.
- Admission tests: server cap, attainable 64, and bounded totals for 1…64 peers.
- Dashboard: 60 tests; JavaScript syntax checks passed.
- Numeric UI packaging/localizations: 4–64 checks passed.
- Production component policy: 10 tests; release ZIP/extraction/manifests/private
  path/tamper/stamping checks: 14 per built release. No test probe is packaged.

Final runtime build: **c0f63ff7ef58a869416f9b77**.
Fresh final prefix: **pp15-native-square-03**. Game port **26910**, Telnet **18091**.
Generator implementation remains **98cf302b7ac6ff8ef91cfdd33db95a9126ad0903e9f889bb3ec05bab6412131a**.

```bash
bash tools/run-client-release-test.sh server pp15-native-square-03
bash tools/run-client-release-test.sh client pp15-native-square-03 opengl
# Existing process-local private AMDVLK path remains available:
bash tools/run-client-release-test.sh client pp15-native-square-03 vulkan
```

The selected-world launcher still uses the selected world's existing matching
runtime. Building this candidate does not deploy it to the selected managed world.
No existing selected save, original Steam assembly or global driver was changed.
Windows, two simultaneous clients, vehicle traversal and a new Vulkan-native64
session were not validated. This report does not declare all of PP15 complete.

## Final startup/package checks

`normal-start.json` and the inspected initial/after-75 screenshots confirm the
ordinary original Steam client remained at the real initialized main menu for
147 seconds with production Mods only, no validated server handshake and zero
connected server players. The saved native preference was still 64 after restart.
The probe's early attempt to access an unopened native video controller failed;
that failed UI-driver attempt is retained, not presented as a successful menu click.
Numeric XML/localization checks pass, while exhaustive manual slider interaction
was not validated through the available UI automation.

The test's graphics preference writes were backed up and, after client exit,
**the original user's Unity PlayerPrefs were restored byte-for-byte**. See
`preferences-restored.json`. This intentionally removes benchmark/test overrides;
it does not change the new supported maximum or force normal starts to 64.

`native-restart-proof.json` confirms the saved final server restarted without
any distance test mod, under the exact PID/root, matching build/world and both
WORLD_MANAGER_INITIALIZED / SESSION_READY. Existing generated blocks and profiles
were retained. The new package contains no test components, private configuration,
server config, saves, GPU driver or original game assemblies.

Multiplayer client artifact:
`artifacts/releases/IWE-Multiplayer-Client-v0.15.0-b10-c0f63ff7ef58a869416f9b77-native64.zip`
with adjacent `.sha256`. It is bound to world
`7d9e3995-cdf6-4797-96af-9874299e323d` / seed 414141 and the final build above;
use the matching isolated server, not an older selected-world runtime. Linux/OpenGL,
one original Steam client and native world join are validated. Windows and a
second independent player remain unvalidated. `multiplayer-acceptance-c0f63ff7.json`
is the detailed evidence source. This is not a declaration that all PP15 cases or
all high-distance performance targets have passed.

All task servers/Dashboards are saved and stopped at handoff; final cleanup and
port evidence are retained in the analysis directory. Development probes remain
in tools/ and parked isolated test directories, outside active production Mods.

Final artifact SHA-256:
`152a593ff3b5d2a6cfdce438ceccc696b7ff212866bf654b730234b7d004efbc`.
Three multiplayer-package contamination/manifest tests passed for the new archive.
Final cleanup saved/stopped PID830001 normally, and host process/socket inspection
found no native client/server/Mono process and no listener on 8081/8083,
26910–26912 or18091. All earlier test-server cleanup reports are retained.
