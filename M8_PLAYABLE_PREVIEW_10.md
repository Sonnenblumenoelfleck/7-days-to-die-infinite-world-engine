# Playable Preview 10 — development record

Status: implemented release candidate. Validation levels and limitations are recorded below.
Baseline commit: `d772ee5`. Initial Git working tree was clean. PP9 terrain fix
and saved test worlds are preserved. The separate view-angle foliage problem
remains open; no fix for it is claimed in PP10.

## Map scope and changes

IWE patches native `XUiC_MapArea` (the full-screen map), not a separate minimap.
PP9 retained tiles but still queried the exploration database before displaying
cached pixels. A changed texture anchor also immediately uploaded a blank texture.
PP10 paints cached tiles first under the same bounded main-thread time budget,
then validates their native exploration records through a separate queue.
Database reads remain bounded to 32 per pump; cached painting can process up to
256 within the shared 2 ms work budget. Mouse movement does not invalidate source
pixels. Blank staging pixels are no longer uploaded before the first cache batch.
Native exploration/Fog of War remains authoritative and persistent; this is not
an independent generated map or exploration database. Native database reads are
not moved to unverified background threads.
New diagnostics: actual pixel rebuild count, last pump time, first upload latency,
cache-paint coverage latency, validation queue length. Visible OpenGL pan/reopen measurements are recorded below; the complete zoom/waypoint matrix remains unverified. The coverage latency describes source processing,
not proof that every explored GPU pixel was displayed.

## Vanilla vegetation

`tools/build-vegetation-catalog.py` indexes installed b10 `biomes.xml` and
`blocks.xml`. Current vegetation catalog: **107 biome entries / 76 distinct blocks** across
Pine Forest, Snow, Desert, Burnt Forest and Wasteland. Source hashes, selected
entries, actual probability/rotation metadata and excluded helper/trap/container
reasons are in `Compatibility/PP10_VEGETATION_CATALOG.json`.
Selection uses canonical source ordering and native probability weights. It is
not a verbatim replay of all Vanilla subbiome conditions: the highest probability
across subbiome entries is retained, then IWE terrain, road, lot, slope and density
constraints apply. Rotation metadata is indexed; no invented rotation encodings
are introduced. Native multiblock placement currently supports vertical footprints;
unsupported horizontal footprints are rejected rather than throwing or crossing
chunk ownership incorrectly.

The prior tiny fixed palettes remain for legacy profiles. New configured worlds
use the catalog, denser bounded candidate cells, broad density/clearing fields and
local clustering. Rock surfaces can receive suitable rock decorations instead
of rejecting all decorations unconditionally. Burnt Forest is appended as an
explicit biome without renumbering existing biome values. Native biome IDs come
from the game's registry. Native and canopy LOD use the same decoration planner.
Player-modified saved chunks are not decorated again.

## Wilderness content

Roadside POIs retain the existing route/grade/earthwork validation. New configured
worlds add 64 bounded deterministic candidates per 4096-block planning cell for
isolated wilderness POIs, independently of roadside density. Suitable terrain,
biome, prefab dimensions, settlement exclusions and symmetric cross-cell conflict
resolution remain authoritative. Optional access branches terminate at their
actual POI; isolated cabins/ruins need not receive artificial asphalt roads.
Independent persisted controls cover wilderness, roadside density, farm frequency,
access-road frequency and minimum POI spacing. Native POI placement, tags, tiers,
registry, finder and teleporter continue using the existing pipeline.

## Generator configuration

`WorldgenOptions` provides 27 validated integer parameters in terrain, biome,
vegetation, settlement, POI and road categories, plus the existing landscape
profile and five-class settlement-size weights. Only implemented controls are
exposed. Values have explicit bounds/defaults and canonical ordering. The complete
configuration contributes to the coherent and advanced fingerprints and is
persisted in the world profile. New generator implementation files are included
in the implementation fingerprint. Existing worlds are listed read-only as
incompatible with the new implementation rather than silently migrated.
Bootstrap size (1024/2048/4096) is finite initialization data, not an infinite-world
border; profiles and previews use the same selected bootstrap identity.

## Dashboard implementation

The existing Python administrative server and authentication are retained.
New authenticated/CSRF-protected APIs provide world discovery, pending selection,
preview jobs, creation jobs, cancellation and safe selected-world start.
World discovery reads bounded metadata locations, not every chunk/block. Values
not cheaply indexed (disk size, generated region count, last played) are reported
unavailable instead of invented. Selection writes pending configuration only.
Starting refuses an active bridge, a still-running owned process or an occupied
26910 port. There is no automatic server stop or hot world switch.

The C# `IWE.WorldManager.exe` calls the actual shared generator for preview samples,
settlement centers, lot selections, regional roads and rural POIs. It does not
activate gameplay chunks or modify exploration data. Terrain is a 32×32 reduced
sample per preview tile; positions/plan decisions come from actual planners.
The frontend supports exact BigInt pan/jump coordinates, wheel/button zoom, biome,
elevation/shading, road, settlement, POI, wilderness and grid layers. Presets map
to real parameters. Pending edits debounce preview requests. Browser tile reuse,
two concurrent preview jobs, eight queued preview requests, 64 server cache entries
and bounded completed responses control resource use.

Creation invokes one fixed trusted entrypoint into the existing isolated native
preparation scripts, with argument arrays and validated configuration. No arbitrary
commands or user-supplied executable paths are accepted. Creation is asynchronous,
with actual bootstrap progress and queued/generating/finalizing/ready/failed/cancelled
states. A world is listed ready only after both native prepared roots exist and
metadata is atomically committed. Interrupted or cancelled isolated output is
retained for recovery, not recursively removed. Native genesis validation remains
part of preparation. Absolute runtime paths are not included in public world-list
responses. Existing audit logging and authentication remain in use. Default port
is corrected to **8081**; a running dashboard must be checked before starting another.

## Additional measured validation

A real Chrome browser test logged in through the existing form, rendered all 27
range controls, loaded planner tiles, dragged the preview to X=-800/Z=200 and
zoomed from 8 to 4 blocks/pixel. No JavaScript exception was captured. Screenshot:
`/tmp/pp10-dashboard-browser.png`. This is a browser test, not an OpenGL game test.
Initial direct planner tile benchmark: 393.75 ms (1024 samples, two actual roads).

With seed 414141, city density 100 and default new settings, nine nearby-region
queries (whose combined selected footprint spans 25 regional cells) yielded:

| Wilderness density | All unique rural/wilderness POIs | Isolated wilderness |
| --- | ---: | ---: |
| 0 | 15 | 0 |
| 45 | 214 | 199 |
| 100 | 412 | 399 |

Counts need not be strictly additive: symmetric conflict resolution can replace
an existing roadside plan with a higher-priority wilderness plan. All IDs and
coordinates come from the real planner. The original overly conservative
96×96 suitability test was replaced for wilderness candidates by actual selected
prefab dimensions; small cabins no longer require a large flat building pad.
The bounded wilderness candidate count is 64 per region, not the initial 32.
Vegetation 128×128 sample footprints near five biome anchors produced 435–1402
planned roots and 13–28 distinct block types. In the final run, footprint times
were 26–535 ms after the first cold forest query (2,258 ms including shared planning).
These footprints can cross biome boundaries; every placement uses its own actual
biome catalog. This is CPU planning, not a frame-time or native placement claim.

**Real authenticated native creation:** `/tmp/pp10-world-create-http.log` records
creation of a fresh 1024-bootstrap world through the HTTP API in 76.08 seconds.
The existing pipeline performed native genesis processing and prepared both roles.
The job reached Ready only afterward. Selecting it persisted pending restart;
an attempted start while the PP9 server occupied 26910 returned HTTP 409 and left
that server running. A second real job was cancelled and remained Cancelled.
Its incomplete isolated output is preserved. This fixture uses private temporary
authentication/state on port 8082, not the user's dashboard credentials.

First PP10 native release preparation exposed a validator that still had a
four-biome color palette. The updated validator checks the actual fifth Burnt
Forest color against the unchanged authoritative oracle; 14,763 sampled raster
positions then passed. No integrity check was removed. Earlier regression runs
also exposed missing CLI build prerequisites, a HUD using directive, and a legacy
palette regex that captured a new numeric initializer. Those were corrected;
those earlier runs are not reported as fully passing.

## Final validation and limits

Three complete development regression runs passed all 21 commands. The final
pre-special-prefab-filter build passed 28 dashboard tests, JavaScriptCore syntax
checks, 26,064 M7 CPU assertions, 1,701 LOD checks and 1,006 graphics-contract
checks. Eight release package checks passed. Node on this machine lacks its
system libabsl dependency; JavaScriptCore and actual Chrome were used instead.

The final native pair before the last standalone-prefab eligibility correction
(build `9ebc86ceaa4875937b1bd1ab`, world `4a54e34c-473c-4eff-bce3-001c7c2fe8b6`)
joined successfully in OpenGL. Both native registries passed 107 catalog rows,
76 block identities and 17 terrain materials; the client also verified terrain
texture-array indices. A settled sample reported zero missing view meshes, zero
parent/child overlaps, zero building rotation mismatches and zero mesh failures.
These are sampled internal measurements, not proof of every future viewing angle.

The earlier PP10 build `603a29539dc5f46d5c0ac67b` received visible OpenGL gameplay
and full-screen-map inspection. Its native map repeated stationary refresh produced
zero pixel rebuilds and zero uploads. Cached pan first-visible latency was 4.6 ms,
cache-paint processing coverage 1,586.5 ms; return-pan 4.8 / 1,672.5 ms.
The latter metric is queue-processing completion, not a GPU-visible pixel guarantee.
One gameplay frame-time EWMA was 16.78 ms; there was no controlled PP9 comparison,
GPU-memory comparison or complete all-biome lighting benchmark.

After its successful creation test the managed world was actually started through
the API, reached native StartGame done, then saved and stopped with no players.
The temporary browser fixture did not run the production bridge monitoring thread.
Production dashboard uses the normal bridge and existing credentials on 8081.
No user password was reset. No active server was silently stopped by selection.

A final planning inspection caught modular bridge/navigation/empty-lot templates
being considered standalone wilderness buildings. Selection now explicitly rejects
navonly, hideui, rwgonly, bridge modules and lot_ templates. Discovery retains their
metadata; they need their appropriate native special-placement planner. A regression
assertion covers this exclusion. This changes the generator fingerprint again;
previous prototype saves remain preserved with their matching builds.

Open limitations: the known camera-angle vegetation disappearance remains open.
Native multiplayer destruction/container/restart, every map zoom/marker/FOW case,
all biome visuals, Vulkan and a controlled performance comparison have not all
been repeated for this milestone. Metadata classification is not a full replay of
all Vanilla subbiome conditions. Existing worlds are not automatically migrated.
The UI exposes 27 implemented controls, not every suggested hypothetical slider.

## Deterministic sample positions

Seed 414141, default options, city density 100 in the planning benchmark:
spawn town (10544,69,5255); cabin_07 near (131,87,12072);
cabin_13 near (7761,87,10959); connected farm_10 at (-3876,49,-5772).
Biome sample anchors: Forest (-24000,-24000), Wasteland (-23744,-24000),
Burnt Forest (-23232,-24000), Desert (-21440,-24000), Snow (-17856,-24000).
These are planner samples; surrounding footprints can cross biome boundaries.
The latest eligibility filter can alter POI selections/conflicts. Use the dashboard
preview for the exact chosen configuration rather than treating old samples as
immutable destinations. Native spawn was independently confirmed in the test pair.

## Release and startup

Latest corrected source build: `5c52a9cb1357d548a2589680`.
ZIP: `artifacts/releases/client/20261113T010104Z-de3a0b5f/IWE-Client-v0.1.0-b10-linux-5c52a9cb1357d548a2589680.zip`.
All eight package integrity checks passed. The final exclusion regression passed:
26,065 M7 CPU assertions, plus 1,701 LOD and 1,006 graphics-contract checks.
Production unauthenticated `/api/worlds` returned HTTP 401 on port 8081.

The already running OpenGL session uses the preserved preceding 9ebc build;
it was not silently disconnected to replace its world. Do not launch a second
server on port 26910. End that session normally and save/stop its server before
starting the corrected pair. The production dashboard is attached to that running
pair until restarted against the corrected pair; never run two on 8081.

Pin this archive when using launchers, because a future build changes latest.json:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261113T010104Z-de3a0b5f/IWE-Client-v0.1.0-b10-linux-5c52a9cb1357d548a2589680.zip"
bash tools/run-client-release-test.sh server pp10-live-01
# Separate terminals, after the server is ready:
bash tools/run-client-release-test.sh client pp10-live-01 opengl
bash tools/run-client-release-test.sh dashboard pp10-live-01
```

Server port 26910; dashboard http://127.0.0.1:8081. Existing credentials remain
unchanged. Vulkan remains available by replacing opengl with vulkan, but was not
visually tested. Future compatible releases use `bash tools/build-client-release.sh`
and `bash tools/prepare-client-release-test.sh NEW_UNUSED_PREFIX`; a new isolated
pair is required, not copied markers or overwritten saves. For PP10 configuration,
set IWE_WORLDGEN_OPTIONS explicitly or create the world through the dashboard.
The prepared live pair uses seed 414141, cityDensity 100 and other option defaults.

Final benchmark raw evidence: `/tmp/pp10-final-world-benchmark-02.log`.
Final release checks: `/tmp/pp10-release-build-06.log`; exact M7 contracts:
`/tmp/pp10-final-m7-tests-03.log`; dashboard 28 tests and both JS files:
`/tmp/pp10-final-dashboard-tests-02.log`. Initial M7 invocation without the local
installation environment failed to find the game assembly; rerunning with the
verified local configuration passed. No assembly check was bypassed.

The final wilderness benchmark after special-template exclusion produced
15 / 214 / 412 unique rural+wilderness plans at density 0 / 45 / 100;
199 / 399 of the latter were isolated wilderness plans. Timings in that run
were 2.01 / 4.04 / 6.58 seconds for the multi-region sweep, concurrently with
release preparation, and must not be compared as an isolated performance test.
Final world identity: `e67d8788-6d75-4c85-90f0-9bf1a18f3b83`.
Final bootstrap oracle: 14,763 authoritative DTM/biome samples passed.

Final corrected native dedicated-server preparation passed in 50.69 seconds:
startup observed, no missing lifecycle markers, no IWE errors, normal saved
shutdown. This was offline native validation, not a networked player session.
Both original assembly profiles were verified during packaging/preparation.

Final preparation completed successfully: matching server/client roots and public
world profile exist in release source `20261113T010104Z-de3a0b5f/source`.
No previous pp10-live-01 directory was overwritten; each release snapshot has
its own isolated integration roots.

## Subsequent Linux Vulkan compatibility work

See [Vulkan compatibility investigation](M8_PP10_VULKAN_COMPATIBILITY.md).
A dedicated prepared pair and renderer startup diagnostics were added. The
comparison also found and corrected a four-biome diagnostic table that disabled
LOD when entering PP10 Burnt Forest. Existing saves and historical releases are
preserved; the separate camera-angle foliage issue remains outside this fix.

## Dashboard creation profile consistency fix (2026-11-15)

The failed managed job exposed mixed compiled bootstrap/runtime generation
artifacts. See [M8_PP10_WORLD_CREATION_FIX.md](M8_PP10_WORLD_CREATION_FIX.md)
for the preserved evidence, early build consistency guard, native integration
procedure and regression results. Existing world compatibility checks remain strict.
