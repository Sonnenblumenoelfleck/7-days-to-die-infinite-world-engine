# Playable Preview 9 — development record

Status: in development, not a completed PP9 release. Starting commit: `47e2ef9`.
The initial working tree was clean. The PP8 span-aware vegetation SourceKey changes
are already committed in this baseline; they were not discarded or recreated.
Existing saved worlds and immutable release roots have not been modified.

### Latest distant-coverage investigation (12 November)

The user confirmed that the internal holes disappeared with candidate
`96e8a917bf294c2fce072781`, but reported missing terrain farther away. CPU
mesh/readiness counters alone therefore do not establish visible coverage.
The spatial terrain material had been forced into queue 2501+, after disabling
the native shader's deferred pass. That is a transparent-stage workaround,
not a forward-only opaque shader. Its interaction with distant depth/fog is
under investigation; it is not yet established as the visible failure's cause.

The next candidate instead uses private forward-only variants of the installed
b10 diffuse terrain and additive shaders, with opaque queues 1990+. Only the
deferred pass metadata is removed; retained forward passes and the compiled
GL/Vulkan program blobs are byte-identical to the installed shaders. The builder
checks the exact source bundle SHA-256. No game files are changed. The new
`test-lod-forward-shader.py` audit passes for both shaders. Visible OpenGL
validation of this candidate remains pending. A first packaging attempt failed
the strict manifest/allowlist check because the new bundle was not listed;
the explicit resource allowlist was updated rather than relaxing validation.

After the reported power interruption, the working tree and candidate ZIP were
recovered without resetting files. `/tmp/iwe-pp9-regression-06/results.json`
contains all 21 commands with zero failures. The successful new candidate is
`artifacts/releases/client/20261112T154717Z-a294fbb7/IWE-Client-v0.1.0-b10-linux-e753a77026571b9e21f01eda.zip`;
all eight release checks passed. The launcher preflight verifies both marked
test roots, matching source build, and preserved world identity
`7a8e273f-e4a7-440c-a4ae-6217ad342e16`. Server and OpenGL client were restarted
at approximately 23:07–23:08 local time. Restarting and connecting alone do not
constitute visual acceptance of the distant-terrain correction.

## Findings and changes so far

* Terrain materials: the installed forward VertexLit path used by PP8 does not
  share Standard's smoothness controls. Terrain binding now explicitly clears
  specular color and supported metallic/gloss/reflection controls on both terrain
  and terrain-volume materials. This leaves native building materials alone.
  This corrects an incomplete material configuration; it does **not** yet prove
  that all reported snow brightness is specular rather than exposure or diffuse lighting.
  No new screenshot was attached in the PP9 request, so its pixels have not been inspected.
* Material refinement: the renderer already had per-cell material IDs and submeshes,
  not one biome ID per whole tile. However, its refinement criterion considered
  only height error. Flat cells containing a material boundary could stay coarse.
  The CPU builder now tests cell-internal boundary samples and refines material
  variation independently of projected height error, within the existing resolution cap.
  This is an incremental correction, not the completed requested block-surface mesher:
  sub-cell roads can still be missed at large tile scales, and distant unmodified
  terrain still uses the shared procedural column sampler rather than exhaustive snapshots.
* Map: the old 512-entry cache could not contain the 16,384 native color tiles in
  the texture footprint. One-second expiration and completion-triggered rescans
  amplified repeated work. The cache now holds at most one full footprint;
  rebuilding is keyed by the texture's chunk anchor rather than subpixel mouse pan.
  Unchanged viewport inputs no longer advance logical revision. Repeated native
  refresh calls are coalesced while work is pending and throttled afterward.
  Actual native `ushort[]` exploration/color records are compared to cached copies;
  unchanged records do not regenerate pixels or cause uploads on a same-anchor scan.
  Existing pixels remain visible during same-view updates. Native exploration files
  remain the persistent source; this introduces no independent fog-of-war database.
  DB reads still run under the existing 2 ms/32-tile pump budget. Pan across a chunk
  anchor still rebuilds the viewport placement; optimized overlap scrolling is pending.
  Texture pixels plus source records use approximately 72 MiB at a full footprint,
  excluding managed container overhead and native texture/database memory.
* Airborne rejoin: the existing IWE spawn-clamp prefix required Y inside [0,256).
  A saved flight position outside that vertical range fell back to Vanilla's
  finite-world clamp. The prefix now validates horizontal coordinates separately
  and preserves X/Z while bounding Y to [1,254]. Existing valid in-range positions
  retain their Y. This is a targeted range fix; asynchronous collision-checked
  roof/cave/vehicle recovery and actual multiplayer rejoin remain pending.

## Verification

The initial CPU run passed 24,141 M7 assertions, 1,185 LOD V2 checks and 1,006
settings checks; its chained native coverage step failed because CLIENT_DIR was
not exported in that invocation. The failure was configuration, not a passed
native test. The configured regression run `/tmp/iwe-pp9-regression-01` subsequently
passed all 21 commands. This preceded the material-boundary and airborne changes.

The updated CPU run passed 24,143 M7 assertions, 1,187 LOD V2 checks and 1,006
settings checks. New checks cover unchanged/subtile map movement, flat distant
material-boundary refinement and a one-block road column at negative coordinates
at block resolution. They do not prove distant road continuity or visible quality.

Current build logs: `/tmp/pp9-initial-client-build.log`,
`/tmp/pp9-client-build-02.log`, `/tmp/pp9-m7-material.log`.
Final compiler completion, native tests and later regression results must be
recorded separately rather than inferred from earlier green runs.

## Outstanding PP9 acceptance

Progressive presentation, a durable surface cache and native distance UI have been implemented. Full block-surface
extraction, guaranteed road feature preservation at all distances,
vegetation handoff validation and comprehensive server-limit testing,
collision-safe rejoin recovery, controlled performance comparison, and real OpenGL
validation are not complete. Development ZIPs and an isolated `pp9-live-01` pair now exist; final acceptance is pending.
Do not use the proposed PP9 launcher commands as tested instructions.

PP8's user-confirmed AO/shading correction remains in place. The separately
deferred negative-coordinate native tint has not been investigated or changed.

## Progressive and persistent refinement implementation

`LodRefinementStore` stores derived CPU surface arrays with SHA-256 integrity,
world/generator/pipeline identity, sorted authoritative manifest revision hash,
quality identity, global tile key and resolution. Files are atomically replaced;
reads reject stale identities, invalid resolution/material data, truncated or
checksum-corrupt files and return a cache miss. The disk budget is 256 surface
files (each limited to 512,000 bytes on read), separate from the existing memory
LRU. This is not block persistence. Native revision validation is required before
cache lookup. Manual regeneration bypasses this disk cache for its target set.

Terrain jobs now distinguish fast previews from refined results. Missing tiles
first receive a bounded 16-cell procedural preview without waiting for server
snapshot replies. Refined jobs then resolve authoritative edits/materials and
replace the preview via the existing GPU upload path. Preview data is not inserted
into the refined cache. Refinement jobs continue over active as well as pending
selection, and a pending plan cannot be finalized while it still has preview-only
tiles. Existing visible coverage remains the fallback. Runtime diagnostics report
preview/refined tile counts and actual disk hit/miss/rejection/write-failure counts.
This code still needs actual native streaming/failure validation; it must not be
reported as a visually gapless completed implementation.

CPU cache tests include restart equality of heights/materials/normals, stale
revisions, world identity, corruption/rebuild and disk capacity. The updated suite
passed 24,149 M7 assertions plus 1,187 LOD V2 and 1,006 settings checks, followed by
compiled renderer-coverage and M8 adapter-cache checks. An initial cache test exposed
that InvalidDataException needed its own catch; it was fixed and the test rerun.
The client build initially missed the new class because the client Generation DLL
uses an explicit source list. That existing list now includes the cache class;
this does not add server dependencies to the client.

## Native distance and vegetation follow-up

Installed b10 IL maps Vanilla Low/Medium/High to preferences 5/6/7. Its native XML
marks the setting `applies_after="reload"`. The IWE tab now mirrors the original
Vanilla option's **list index**, leaving mapping, saving, subscriptions and limits
to the original native options dialog. The user must use Vanilla Apply and reload.
The IWE status displays the actual preference and reported server maximum; these
are not a measured count of rendered/subscribed chunks. No larger unsupported
radius is offered and no server lease limit is changed. This UI still needs an
actual native interaction test.

Vegetation selection previously removed old source cells immediately, before
replacement pages/chunks completed. It now retains old source cells until the
selected replacements have data, bounded to twice the selection size (minimum
128 cells). Selected replacement cells are submitted before retained fallbacks;
existing global root deduplication and native ownership still apply. Explicit draw,
triangle and source budgets remain. This bounded fallback reduces premature loss;
it is not yet proof of continuous full forest coverage under every budget.


## Measured first development client and preserved-save upgrade

Build cf51bce052db9675f2e39bdb passed all eight package checks and was prepared
with the real fresh-root script as pp9-live-01. Its matching native OpenGL client
joined the real dedicated server through normal authentication/source handshake.
The user reported **"sieht deutlich besser aus"** for the terrain appearance.
This is a visible daytime improvement report, not a complete sun/moon/biome matrix.

At 14:25:11 local, the first complete **98-tile** preview coverage was measured;
initial zero-target coverage samples are deliberately excluded. At 14:26:48 all
98 had refined CPU data. The validated player was first reported at 14:25:06.
No overlap/build/upload failures were reported at these samples. These counts do
not prove absence of every transient streaming hole in other scenes.

The actual native regeneration button was pressed at 14:28:06. The initial build
reached **1007/1027** targets and remained there while the player travelled. This
is an incomplete manual regeneration test, not a pass. Visible terrain coverage
remained present. Subsequent investigation found unconditional snapshot-response
notifications could invalidate unchanged jobs; the correction still needs a new
native regeneration/repeated-reply test.

The stopped world/save pair was copied intact to the f1727ca322bb4eb89bfce0b4
release source, with new matching role packages. Original roots remain intact.
The native server saved `(10277.210,68.960,5835.576)` at 14:32:49; after server/client
restart, native Load and ToPlayer both reported that same position at 14:37:13.
This is a real outside-WorldBounds ground rejoin; it is not a flight/tower/vehicle
rejoin test. The client separately passed three real native clamp calls including
Y=1000 and Y=-10 with exact unchanged X/Z, and checked all sixteen existing terrain
materials' specular color values. These calls did not move the real player.
The rejoined renderer observed persistent refined disk hits (80 by 14:55:26),
with changing scene/position, so no controlled speedup percentage is claimed.

## Spatial material map work (latest code, native validation pending)

A separate, bounded material map now stores **native texture-array layer IDs**
independently of coarse terrain triangle density. Small tiles use block resolution;
larger maps are capped at 512x512. A 4096-block tile therefore retains 8-block
material sampling rather than a single material per large geometry cell.
Authoritative snapshot surface block definitions supply native layer IDs directly,
including types outside the small procedural ground palette. Unmodified projected
columns use the same generator's actual final ground blocks. Buildings and detailed
edited terrain still use the existing native block/voxel proxy pipeline.

The renderer uses installed Nature/Terrain/Diffuse and its native additive splat
pass, groups four actual texture layers per control texture, generates control
mipmaps, uses trilinear/aniso filtering and preserves the existing reduced-texture-
quality copy correction. No Vanilla textures are bundled into the ZIP. Deferred
passes are explicitly disabled to preserve the forward AO correction; native shader
inspection confirmed the exact DEFERRED pass names. Additive pass queues follow the
base queue explicitly. Tile mesh/control/material replacement is staged together;
owned controls/materials are released on replacement, teleport, disable and unload.
Unsupported native shader availability retains the older textured renderer.

The persistent surface format is now IWE-SURFACE-9-2, with the material map included
in integrity validation. A maximum map plus 128-cell geometry fits the 600,000-byte
read limit. Atomic temporary paths are unique per writer. A pure CPU 262,144-texel
canonical-column benchmark took **2033 ms** on this machine; it excludes authoritative
snapshot delivery, GPU upload and controlled FPS comparison. The expanded tests
passed 24,663 M7 assertions, including a continuous synthetic four-kilometre asphalt
line within a coarse tile and negative-coordinate block-width road samples.
This is not yet a native multi-kilometre road rendering proof.

Snapshot receipt is now separated from edits: equal authoritative-revision data
availability does not repeatedly obsolete dependent jobs. Actual higher revisions
and replacement of a generated projection still notify. Native snapshot requests
also consult pending disk writes and reject locally generated revision-zero data
as an authoritative answer. Server-delivered pristine projections are explicitly
labelled server-static-projection. Canonical generation cannot overwrite already
known authoritative cache state. These are source-priority corrections, not world
regeneration or relaxed packet identity checks.

## Planner-derived test coordinates

Generated with tools/DumpPreview9Plans.cs from the actual saved profile (seed 414141,
features enabled, city density 100); coordinates describe planner data, not proven
native travel/visibility at every location. Y values below are surface +2 unless
otherwise noted.

| Purpose | X | Y | Z |
|---|---:|---:|---:|
| Development spawn / 36-lot SmallTown | 10544 | 68.56 | 5255 |
| Regional asphalt midpoint | 12830 | 66.60 | 5538 |
| Snow landscape | -16000 | 176.07 | -16000 |
| Snow side of one-block boundary | -15948 | 138.91 | -16000 |
| Forest side of boundary | -15947 | 138.38 | -16000 |
| Planned forest ridge pine | -15612 | 119.40 | -15997 |
| Actual preserved rejoin | 10277.210 | 68.960 | 5835.576 |

Regional edge `regional-v1:2:1:E` measures 5641.00 blocks; all 178 sampled route nodes
have actual planned Asphalt surface. The ridge root is treeMountainPine12m at Y=118.
Route-node checks do not establish physical mesh continuity or drivable placement.
Raw planner output: /tmp/pp9-planned-coordinates.tsv.


## Additional lifecycle corrections before spatial-material live test

Manual vegetation regeneration previously cleared cached roots/material wrappers
immediately. It now marks the selected source set dirty while retaining existing
root/proxy data until per-cell replacements arrive. Object retirement uses the
same rebuild tracker semantics as terrain/building targets, and retired object
counts are included explicitly in regeneration diagnostics. This fixes a concrete
premature-disappearance path; the final native completion result is still pending.

The real b10 installed terrain diffuse shader's dependency and pass metadata were
inspected: its additive splat shader is present, and the pass is named DEFERRED.
Control maps bind native texture-layer IDs, not biome enums, and retain mipmaps.
The new shader path remains a candidate until actual OpenGL images are checked.

The second configured regression `/tmp/iwe-pp9-regression-02` and the later
`/tmp/iwe-pp9-regression-03` both passed all 21 commands. They precede the newest
spatial-map/source-notification/manual-root changes. The newer CPU test run is
`/tmp/pp9-spatial-cpu-final.log`; its compiled coverage checks passed as well.


## Critical persisted-region reader audit

During longer travel in f1727ca322bb4eb89bfce0b4, the native server logged GZip
`invalid stored block lengths`, `invalid block type` (a compression error, not a
block-ID diagnosis), and end-of-stream errors while loading saved chunks around
(631,356). The native method's error path can back up and **remove** a chunk.
The test was stopped. Earlier world roots remain preserved; no blanket restore or
regeneration of player data has been attempted. A fresh guarded validation world
will be prepared instead of treating potentially regenerated test chunks as valid
persistence evidence.

Inspected b10 IL and instance fields show one reusable decompressor/reader per
ChunkSnapshotUtil and one reusable input stream per RegionFileAccessMultipleChunks.
The prior LOD disk call ran concurrently against the same native LoadChunk utility.
PP9 now serializes complete native loads against LOD reads using the shared access
object. Its LOD disk path directly reads/deserializes into an isolated temporary
chunk and never calls LoadChunk's backup/remove error handler. Pending in-memory
save-queue byte-copy handling remains separate and unchanged.

The additional Harmony target was explicitly reviewed against the original b10
assemblies and added to both compatibility manifests; the generated runtime
allowlist is updated. Server token 0x060059A3 has IL SHA256
`7c11e82616da49e7c54954ffe49ebd92ded02d1138a5339eca105f1c9609546e`;
client token 0x060059A3 has
`b424e017102f49ed58e8758495e7f5d2ac75c8438691c90b73ec17852598e9bf`.
RuntimeGuard still checks exact native assembly and method hashes; no permissive
fallback was added. Profile checks passed seven tests with the unavailable b9
installation check skipped. Concurrent copied-region validation results are pending.


## Camera-view coverage and OpenGL vegetation follow-up

The user observed terrain holes despite the earlier zero plan-area hole count.
The uniform emission diagnostic removed the holes, but showed the expected plain
green low-poly terrain. This establishes that geometry existed at those locations;
the original plan-area diagnostic was insufficient evidence of actual GPU pixels.
The new splat shader had its Deferred pass disabled while still queued in the
opaque/deferred range. It now uses explicit queues 2501+pass to route through
forward rendering while preserving its depth-writing opaque base and additive
layer order. Unity's 2022.3 rendering-order and deferred-path documentation are
[render order](https://docs.unity3d.com/2022.3/Documentation/Manual/built-in-rendering-order.html)
and [deferred path](https://docs.unity3d.com/2022.3/Documentation/Manual/RenderTech-DeferredShading.html).
Visible acceptance of this correction is still pending below.

Every 250 ms the renderer now evaluates wanted tile bounds against the actual
camera frustum. Missing meshes in view outrank missing offscreen work and refinement
of already covered areas. A view validator reports missing/empty meshes, explicit
invalid material-route states, first missing coordinates and recovery requests.
Unexpected empty meshes without complete replacement ownership are requeued for
upload; known bad material routing is repaired. Rotating the camera changes priority,
not the underlying world state or every unchanged source revision. Native coverage
also requires enabled, active mesh renderers. These are CPU/readiness/render-contract
measurements, not an automatic guarantee that every GPU pixel is correct.

The user also reports the same screen-position-dependent vegetation disappearance
seen in Vanilla OpenGL. Disabling native AA did not remove it; AA was restored to
mode 4. This is separate from the earlier terrain AO issue. IWE now uses conservative
transformed/wind bounds and has isolated vegetation modes: 0 normal instancing,
1 individual non-instanced draws, 2 CPU-bounds bypass, 3 the verified Unity 2022.3
RenderMeshInstanced API with explicit group bounds (511-instance cap), and
4 smaller legacy instancing batches (128). Original native meshes are not modified.
Diagnostics report actual native foliage shader/keyword inventory. None of these
modes is yet a confirmed fix for the reported Vanilla/OpenGL plant disappearance.

The new isolated helper can drop only a derived tile currently in the camera plan
(`pp9-drop-view-tile`) and measure automatic recovery. Its vegetation mode marker
is `pp9-vegetation-mode`. These helpers require marked roots and explicit test env
flags; they are not part of the playable client ZIP.

The guarded copied-region fixture passed: 79 failures from deliberately concurrent
unguarded stream accesses, then 96 guarded mixed native/IWE loads, 6,291,456 voxel
values, three workers, and unchanged fixture file hashes. Only fixture copies were
used for the unsafe reproduction. On the real connection, three repeated snapshot
replies at the same revision produced **zero change notifications**, pass=True at
15:38:53. That validates separation of data availability from actual world edits.

The first resumed OpenGL run rejected the new spatial shader route
(`LOD forward terrain shader unsupported`); it retained fast preview coverage
and therefore is **not** a successful refined-terrain test. The bundle container
used mixed-case keys, whereas runtime asset lookup canonicalizes asset paths.
The follow-up normalizes container keys and resolves the two loaded shaders by
actual shader name, logging presence and `isSupported` separately. This diagnosis
still requires the follow-up native run; no pixel-correctness claim is made.
A deliberate removal of one visible derived L1 mesh was recovered automatically
in 165.5 ms (`PP9_VIEW_RECOVERY_PASS`, 23:09:49). This tests derived-mesh recovery,
not material rendering or complete distant coverage.

Follow-up candidate `3daaf1d9e271fa5d38bfd9b0`:
`artifacts/releases/client/20261112T220948Z-ec93fa45/IWE-Client-v0.1.0-b10-linux-3daaf1d9e271fa5d38bfd9b0.zip`.
All eight packaging checks pass. Actual OpenGL log at 23:16:30 confirms
`assets=2 base=IWE/Terrain/DiffuseForward:True add=IWE/Terrain/DiffuseAddForward:True`.
At 23:17:07, 83 refined/spatial-material tiles and zero preview tiles were
resident; missing-view meshes, empty-view meshes, material-route errors,
build failures, upload failures, CPU coverage holes and parent/child overlaps
were all zero. The real scene capture `pp8-scene-20261112T221653.png` was viewed:
it shows distant terrain silhouettes behind the trees, rather than only the
loading screen. It is a dark, single-view sample, not full visual acceptance;
user comparison at the reported failing view and daylight testing remain pending.

**User-visible acceptance of this specific terrain fix:** the user confirmed
“ja alles terrain ist da” in the running OpenGL follow-up candidate. This confirms
terrain availability at the reported failing view; it does not close the separate
camera-dependent foliage issue or all other PP9 acceptance items.
