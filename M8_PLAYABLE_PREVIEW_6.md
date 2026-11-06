# M8 – Playable Preview 6

## Scope and recovery

Continues committed PP5 baseline `275dc1a`. Initial working tree was clean;
there were no crashed-session edits to recover. Existing architecture, saves,
original game assemblies and historical artifacts were preserved. Original b10
client and server assembly SHA256 profiles were reverified by the build tools.
OpenGL is the primary live-test renderer. Vulkan remains available.

**The negative-coordinate yellow/blue terrain color shift is still a known issue.**
The user reports it remains visible around X/Z <= -10000. Rendering investigation
and correction are explicitly deferred. PP6 does not change terrain rendering
or shader code specifically for that issue.

## Dynamic POI list and native teleporter

The b10 native `XUiC_PoiList.OnOpen` rebuilds only on its first opening or when
its cached list is empty. It reads `DynamicPrefabDecorator.GetWorldPrefabs`.
`XUiC_PoiTeleportMenu` consumes that list, including its cached tier range.
Gameplay position lookup uses the decorator's spatial index; a successful
`World.GetPOIAtPosition` therefore did not prove an already-opened menu was fresh.
PP5 could also clear its dirty flag while the menu was closed.

PP6 patches the reviewed client `OnOpen` to rebuild the bounded active list,
reset its min/max tier and update the menu tier control. Updates while visible
also refresh the list. Closed-menu updates stay dirty until a usable UI exists.
Both new patch targets (`OnOpen`, `EntryPressed`) have exact b10 token/IL hashes
in the client RuntimeGuard manifest. Original game assemblies are never changed.

Server path: deterministic lot/rural plan -> `CityPoiRegistry` -> persistent
`PoiSpatialIndex` -> immutable nearby metadata snapshot -> `NativePoiSync.Send`.
Client path: authenticated server package -> bounded `IwePoiPackage` inbox ->
Unity update pump -> native decorator registration/removal -> list invalidation.

Metadata schema 2 carries stable ID, per-peer revision, server registry version,
upserts and removals. Content signatures detect same-ID corrections. Per peer,
only a 4096 m nearby window of at most 256 entries is synchronized: at most 32
changes per second, including at most 16 removals. Authentication/source-build
checks remain mandatory. Old revisions are ignored. Client entries are capped
at 512; the eviction queue is compacted to prevent stale-ID memory growth.
The inbox is capped at 128 and drains four packets per Unity update; dropped
packets and pending counts are exposed. No global infinite-world scan occurs.

Server active native instances retain the PP5 1024-entry bound. Templates are
cached separately (24), native terrain summaries decode lazily (64). Region
requests are throttled for five seconds rather than permanently suppressed,
so returning to evicted regions can restore their metadata. The partitioned
persistent registry keeps stable native IDs across restarts.

Native name/list search and tier controls remain. Browsing is scoped to nearby
registered destinations; a global paginated historical search, explicit region
and category UI filters, and acknowledged retry after inbox overflow are not
implemented. Queue drops must be treated as a diagnostic failure during tests.
Actual removal of a persistent planner record is not exposed as an editor API;
window removals and corrected replicated metadata are supported.

The native selection handler normally teleports to the prefab bounding-box
origin, which can be below ground. For replicated IWE entries PP6 adapts that
position to the metadata-derived frontage, outside the footprint and above the
shared final terrain height, then calls the original `EntityPlayer.Teleport` /
native respawn and networking path. Existing menu/console permissions remain
upstream; PP6 adds no client-to-server authority command or bypass.

Wire positions and the global registry use Int64. The existing native identity
projection still has the explicit `NativeCoordinateWindow` limitation; positions
outside that projection are rejected, never truncated. Unrestricted native
Int64 teleporting/origin rebasing is **not** completed by PP6. Native float
precision and safe arrival in player-modified entrances also remain limitations.
No new world boundary is introduced.

## Automatic Vanilla catalog

`tools/discover-vanilla-catalog.py` inventories every installed prefab XML in
canonical relative-path order. It records dimensions, offset, north orientation,
original tags/quest tags, tier, biome/township/zoning properties, complete source
properties and XML/TTS content hashes. Filesystem enumeration order cannot affect
selection. The separate marked-root `Preview6CatalogProbe` uses actual b10
`Prefab.Load` and native `RotateY` for each of four variants; it records the
mapped terrain surface profile, dimensions, offset, tier and sleeper volumes.
No native chunks are generated for this catalog audit.

Current installed coverage:

| Classification | Count |
| --- | ---: |
| All prefab XML files | 2381 |
| Files under POIs | 1575 |
| Supported for normal constrained selection | 170 |
| Supported with restrictions | 357 |
| Requires special placement | 37 |
| Not yet validated / native terrain audit unsupported | 216 |
| Excluded, including non-POI assets | 1601 |

There are **527 eligible names / 2108 audited rotation variants**. Native audit
loaded 719 names successfully before the stricter standalone classification.
“Supported” here means mapped loading and terrain-summary eligibility, **not**
complete gameplay validation of every asset. Native fidelity/gameplay sampling
is reported separately below.

Excluded classes include prefab parts, tiny sub-POI footprints, development /
navigation-only assets, landscape fillers, rubble/crop-field utilities,
non-standalone sources and missing blueprints. Traders, oversized landmarks,
very tall structures and deep/elevated placement requirements are explicitly
withheld. Unsupported terrain blocks fail the native audit; they are not
silently substituted. Rules are centralized in the discovery script.

Eligible categories: 109 residential, 97 commercial, 60 downtown, 88 industrial,
57 farm, 87 wilderness, 14 cabin and 15 civic. Categories are IWE classifications
inferred from original metadata/name patterns; original Vanilla tags are kept
unchanged. Heuristics can still misclassify unusual assets and need refinement.

[PP6_CATALOG_COVERAGE.json](PP6_CATALOG_COVERAGE.json) contains the reproducible
summary and exclusion reasons. Full per-file source metadata/reasons are in
`artifacts/catalog/pp6-coverage.json`; discovery input is
`artifacts/catalog/pp6-discovery.json`. The generated catalog is checked in as
`VanillaPrefabCatalog.Generated.cs`; it requires no runtime full-folder scan.

Regeneration (choose a new marked disposable catalog root first):

```bash
python3 tools/discover-vanilla-catalog.py /path/to/b10 artifacts/catalog/pp6-discovery.json
# Install/run tools/install-preview6-catalog-probe.sh on that prepared root.
# Copy the discovery .names file to ROOT/pp6-catalog.names before running the probe.
python3 tools/generate-preview6-catalog.py artifacts/catalog/pp6-discovery.json ROOT/userdata/IWE/Diagnostics/pp6-native-catalog.tsv
```

## Settlement hierarchy and zoning

The existing bounded 4096 m regional planner now has Hamlet, Village, SmallTown,
MediumTown and LargeCity. Default weights are `20,30,25,20,5`; density, village
frequency, wilderness POI density, urban occupancy and road connectivity remain
persisted settings. Legacy four-weight input is parsed with a zero large-city
weight; existing saves are not silently migrated to the PP6 fingerprint.

Class controls street spacing, extent, lot size, occupancy gradient, maximum
building height and township suitability. Maximum urban heights are 25/32/48/
76/110 blocks. Actual rotated footprints, vertical placement range, biome and
Vanilla township restrictions are checked before weighted selection. Very large
or unsupported special structures remain unavailable even in large cities.
Hamlets/villages have reduced street grids; PP5 connected regional arterials and
shared city terrain planes remain in use.

Small settlements favor coherent mixed-use neighborhoods. Shops, housing and
small services can share streets. Larger settlements use a downtown core,
commercial corridors, medium/low-density housing, civic uses and industrial /
rural edges. Zone hashes operate on neighborhoods rather than isolated lots;
road axes, center distance, size and deterministic variation influence them.
This remains a weighted model, not a detailed parcel-demand/economic simulation.

Canonical rendezvous selection uses world seed, lot identity/location, zoning,
size, metadata and biome. A strong within-city repeat penalty improves variety.
Lots are evaluated in fixed order, so cached/rebuilt plans agree. Oversized
buildings cannot be selected merely because their zone weight is high.

## Rural buildings and dirt access

`RuralPlanning.cs` evaluates at most 16 deterministic roadside candidates per
4096 m region, against canonically owned east/north graph edges. Optional north
edges must actually be enabled by the road graph. Configured wilderness density
thins candidates. Several bounded offsets seek buildable terrain outside city
blending and existing road reservations. Rural farm/barn/cabin preferences use
appropriate native building pools; industrial/commercial preferences are weighted.

Accepted plans reserve the footprint, orient frontage toward access, grade a
six-block dirt branch and blend the pad into natural terrain. Grade is limited
to 10%, route earthwork to 12 m, with pad height-variation and elevation checks.
A branch may end at its building; connected regional asphalt keeps priority at
its junction. Vegetation uses the same reservation sampler. Prefab foundations,
native terrain, LOD and road heights use the common final heightfield.

Stable priority thinning checks nearby footprints and access routes. Conflict
queries include an outer regional halo so a query boundary does not choose a
different winner. Caches are bounded: 128 city plans, 64 raw rural plans, 128
rural spatial tiles, 64 regional road plans. No native chunks are generated for
planning or HUD diagnostics. Unsupported bridges/tunnels are not fabricated.
Route planning tests do not by themselves establish physical driving quality.

The current seed-414141 sample found 36 accepted rural sites in its bounded
search, including all five preferences. Density remains sparse and terrain can
reject entire regions. Dirt access is currently straight and graded; switchbacks,
hydrology and richer agricultural parcel composition remain future work.

## Original gameplay integration and diagnostics

The PP5 mapped original-prefab transform/copy pipeline is preserved. PP6 changes
selection and offsets, not rotation bit encodings or placeholder replacement.
Original tags, tiers, loot, native tile entities and sleeper data remain sourced
from loaded native templates. Quest/trader candidate publication is still
withheld pending reset/lifecycle validation. Full sleeper activation and Trader
quests are not claimed.

HUD hotkeys remain Ctrl+F8/F9/F10/F11. Planner diagnostics now report catalog
coverage, settlement class, occupied lots/category counts, nearest lot zone /
selected category, rural building and access junction, grade/earthwork, and
actual sync/client/menu versions, pending packets and last apply time. Legacy
PP3 hut/trail diagnostics were removed from the active HUD. Rural overlay lines
show planned access. Snapshots use schema 3 under `userdata/IWE/Diagnostics`,
with catalog/worldgen and synchronization observations. Generated/persisted or
physically drivable status is labeled unavailable unless independently audited.

## Generator compatibility and release

Feature version is `cities-native-pois-preview-v6`, settlement version
`settlements-zoned-v3`, catalog mode `native-full-catalog-v4`, rural planner
`rural-access-v1`. Canonical profile includes settings and catalog fingerprint;
source generation identity includes the new planner/selector files. PP5 profiles
are not silently reinterpreted. Prepared worlds use new release snapshots.

Current candidate ZIP:
`artifacts/releases/client/20261106T045944Z-dfea337f/IWE-Client-v0.1.0-b10-linux-290dc76ce3a5801ffc2ee0f1.zip`.
Both roles use source build `290dc76ce3a5801ffc2ee0f1`. Client packaging passed all
eight extraction, manifest, tamper, stale-assembly and private-path checks.

Final native/live results, commands and calculated coordinates follow below.

## Validation results

| Level | Actual result |
| --- | --- |
| Static/build | Both reviewed b10 assembly profiles verified; client/server compile; Python and shell syntax checks passed. Rendering implementation files unchanged by PP6. |
| Unit/regression | 21/21 commands passed in `/tmp/iwe-pp6-regression-02/results.json`; M8 reported 507,164 assertions, including 2,872 PP6 checks. |
| Native catalog | 719 original names loaded/audited in four native rotations before conservative eligibility filtering; 527 names remain eligible. |
| Native dedicated server | 12 placements: eight urban variants covering rotations 0–3 and four rural farm/barn/cabin/warehouse placements. 64,538 stable block comparisons, zero mismatches; 3,664 child relationships and 512 saved tile-entity types checked. |
| Native persistence | All 12 destroyed-block and modified-container fixtures survived restart; four damage fixtures and four felled vegetation roots restored correctly. |
| Native terrain/roads | Six feature sites / 1,536 native-vs-LOD columns; four regional asphalt sites / 100 columns; five rural access routes / 85 stations / 425 native height/material/clearance checks passed. No vehicle-driving acceptance claimed. |
| Headless client | Final build exited normally; native metadata tiers 1–5, finder lookup, mesh seam, LOD controls and HUD snapshot/persistence checks passed. This alone is not visible UI evidence. |
| Visible OpenGL / multiplayer | Native Direct Connect, source handshake, actual player, native list and permitted native menu teleport tested; server confirmed the resulting player coordinates. Details below. |
| Visible Vulkan | Not run for PP6; launcher support retained. |

Final native evidence is under the release snapshot:
`source/artifacts/integration/pp6-native-02-{server,client}/logs`.
`pp4-first`, `pp4-restart`, `pp4-ui`, and `pp6-rural-roads` are unique run labels.
The existing probe names/log prefixes remain for continuity; their PP6 fixtures
now sample the expanded catalog. Native fixture server port was moved to 26930
before restart to avoid the multiplayer server's 26910 information socket.
An earlier overlapping startup logged an information-socket bind conflict;
the subsequent multiplayer restart used the released port.

Native validator:

```bash
python3 tools/validate-preview6.py \
  artifacts/releases/client/20261106T045944Z-dfea337f/source/artifacts/integration/pp6-native-02-server \
  artifacts/releases/client/20261106T045944Z-dfea337f/source/artifacts/integration/pp6-native-02-client
```

It passed with final source build `290dc76ce3a5801ffc2ee0f1`. Initial sandboxed
headless startup was interrupted; the final unsandboxed client retry passed.
Native logs also contain expected null-renderer shader warnings, which are not
visual acceptance. No failed run is counted as a pass.

### Actual OpenGL menu observations

The marked `Preview6LiveClientProbe` observes the real native list, verifies
native row counts/uniqueness, and invokes its existing selection handler only
on an explicit local test request. It is a test-only driver, not shipped in the
client ZIP. This is programmatic native UI selection, not a mouse-input test.
The local test account was granted native server admin permission first.

* First area: 37 public POIs, menu/client revision 37, zero dropped packets.
* Selecting `cabin_03` used the native menu handler and respawn path. Server
  subsequently reported player position `(7497,65.1,2629)` at its frontage.
* Travel to the calculated large city discovered new POIs; the open menu
  refreshed through revision 190 to 116 entries. A visible OpenGL screenshot
  showed the native **Teleport to POIs** panel, pager/search/tier controls and
  newly discovered apartments, downtown strips, shops and farms.
* Server restart and real client rejoin restored `(10387,85,-1864)`. The nearby
  native list rebuilt to 100 current city entries without duplicates. Counts
  differ from 116 because only currently active/relevant neighboring metadata
  is rehydrated, not every historically discovered POI globally.
* The menu was then deliberately kept closed at revision 100 while travelling
  to `(-9018,69,-5512)`. `cabin_10` arrived through normal network sync. Reopening
  rebuilt the cached native list to revision 237 / 37 entries, including the
  newly discovered negative-coordinate cabin and town; pending/dropped = 0.
* Selecting `cabin_10` used destination `(-9018,70,-5541)`, above the frontage
  rather than its underground bounding-box Y=62. Server confirmed settled
  position `(-9018,68.1,-5541)`.
* Returning to the original town refreshed the open menu to revision 311 / 37
  entries, with no duplicate native rows or synchronization errors.
* Native Tier 1 entry UI was observed/logged for the coal factory and cabin;
  Tier 2 was observed/logged for `house_old_bungalow_03` after returning to town.
  Catalog/headless metadata covered tiers 1–5; full Sleeper/Trader quest behavior
  and comprehensive normal mouse/door/container gameplay are not certified.

Real process logs are unique `manual-client-*` / `manual-server-*` files under
`pp6-live-01-{client,server}/logs`. Screenshots and latest menu state are under
the client's `userdata/IWE/Diagnostics`. Early same-frame captures can precede
visible panel rendering; only the later displayed panel was used for visual
acceptance. X11 external capture attempts failed and were not used as evidence;
their temporary helper processes were stopped. Native Unity captures were
inspected directly. Initial live capture filenames were reused by the rejoin
helper; future helper captures now include a session timestamp.

### Remaining limits

The color issue is deferred. Unrestricted native Int64 projection/rebasing,
global historical paginated POI browsing, explicit category/region UI filters,
acknowledged packet-overflow recovery, exhaustive gameplay validation of all
527 assets, full quest/trader/sleeper lifecycle testing and vehicle driving of
all planned routes remain open. Finite active caches are deliberate; very many
simultaneous distant players can pressure the active POI working set. Straight
rural access roads may need more refined earthwork and frontage tuning. Density
and metadata heuristics still need extended gameplay review.

## Reproducible locations (seed 414141)

These come from the real PP6 planner, not hand-placed settlements. Reproduce with:

```bash
bash tools/show-preview6-plans.sh pp6-live-01
```

The recorded final output is
`artifacts/diagnostics/pp6-plans-771eb3711b97469eb6676e3b8a82978e/plans.json`.
City Y values below are planned ground elevations; lot points can be inside a
building. Use the frontage/junction for an approach, or the native POI menu
adapter once the destination has been discovered.

| Location | X, Y, Z | Planner identity / original prefab |
| --- | --- | --- |
| Starting small town / safe development spawn | 10544, 69, 5255 | `settlement-v1:2:1`, 36 occupied lots |
| Village center | 15316, 83.67, 5890 | `settlement-v1:3:1`, 16 occupied lots |
| Large city center | 10387, 83.96, -1864 | `settlement-v1:2:-1`, 100 occupied lots |
| Hamlet center | 13625, 92.81, -2072 | `settlement-v1:3:-1`, four occupied lots |
| Medium town center | -1784, 86.33, 1561 | `settlement-v1:-1:0`, 59 occupied lots |
| Residential neighborhood | 9947, 92, -2480 | low-density residential, `house_modern_35` |
| Mixed-use lot | 10344, 79, 5055 | `remnant_waste_02`, original commercial classification |
| Commercial lot | 10744, 59, 5455 | `store_hardware_02` |
| Industrial lot | 15268, 88, 5746 | `remnant_business_01` |
| Civic lot | 9947, 92, -1776 | `church_sm_01` |
| Downtown lot | 10475, 85, -1952 | `downtown_strip_11` |
| Isolated farm | -3876, 49, -5772 | `rural-v1:-2:-2:10`, `farm_10` |
| Farm access junction | -3876, 46.39, -5900 | regional asphalt -> dirt branch |
| Farm dirt-road endpoint | -3876, 48, -5808 | frontage of `farm_10` |
| Rural cabin | -9018, 69, -5512 | `rural-v1:-3:-2:2`, `cabin_10` |
| Cabin dirt-road junction | -9018, 71.50, -5672 | `regional-v1:-3:-2:E` |
| Cabin frontage / tested menu destination | -9018, 70, -5541 | native adapter; server settled at Y=68.1 |
| Isolated barn | -6999, 67, -13657 | `rural-v1:-2:-4:1`, `barn_03` |
| Rural industrial building | -8956, 72, -14112 | `remnant_burnt_06`; native fidelity additionally tested `warehouse_08` |
| Roadside commercial POI | 8064, 101, -9315 | `commercial_strip_02` |
| Distant discovery/menu test | 10387, 86, -1864 | approach to large-city roads; actual tested transfer used Y=90 |
| Tier 2 boundary fixture | 10484, 68, 5355 | `house_old_bungalow_03`, live difficulty=2 |

The cabin and farm branches were included in the five-route native road audit.
Coordinates describe generated plans, not quest markers or manually invented POIs.

## Start the prepared final pair

Run from the main repository. No setup or rebuilding is needed for the existing
final `pp6-live-01` pair. The test client/server have been saved and shut down;
the player was returned to the original town. Native destructive persistence
fixtures are confined to the separate `pp6-native-02` world.

Pin the tested ZIP in **each terminal** if `latest.json` later changes:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261106T045944Z-dfea337f/IWE-Client-v0.1.0-b10-linux-290dc76ce3a5801ffc2ee0f1.zip"
bash tools/run-client-release-test.sh check pp6-live-01
```

Server (port 26910):

```bash
bash tools/run-client-release-test.sh server pp6-live-01
```

OpenGL client, in another terminal:

```bash
bash tools/run-client-release-test.sh client pp6-live-01 opengl
```

Dashboard, in another terminal:

```bash
bash tools/run-client-release-test.sh dashboard pp6-live-01
```

Dashboard URL: <http://127.0.0.1:8081>. Port 8080 is not used. The dashboard launch
was tested; HTTP validation is recorded in the final evidence summary. Native
Direct Connect uses `127.0.0.1:26910`. Normal launch commands do not enable the
automatic test drivers. Native permission checks still govern the POI teleporter.

Vulkan syntax is retained, but PP6 visible Vulkan behavior was not tested:

```bash
bash tools/run-client-release-test.sh client pp6-live-01 vulkan
```

To make a future matching release and a **new** test world:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_UNUSED_PREFIX
```

Preparation uses the current successful `latest.json`, rebuilds both roles from
that immutable source snapshot and refuses existing roots. Never rerun it over
an existing save or forge validation markers. Building another release does not
move this tested pair; use the ZIP pin above to launch it. The public matching
world profile is beside the ZIP as `pp6-live-01-public-world.json`.

The ZIP's `RELEASE.json` network/UI flags are conservative build-time defaults;
post-build live evidence is recorded here and in
`artifacts/validation/pp6-20261106/summary.json`. The tested ZIP was not rewritten
after validation. Regression logs, native summary, package build log and planner
output were preserved in that validation directory. Historical PP5 saves and
release artifacts remain intact.


### Additional reproducibility details

Catalog fingerprint: `3ee9900748029e84e3485c49361052cb63f2ee785148a8da93ba93e9ac3178b3`.
Saved final advanced-profile SHA256:
`abab4b7e7d846769204066eb3077a1ad4b0e4e9e8343dc20b4844b4cbaa9fb9b`.
The dashboard returned HTTP 200; both final live processes exited with code 0.
Standard and ZIP-pinned final pair checks passed after test helpers were archived.

For a future fresh native fixture pair, prepare a new prefix and run
`bash tools/test-preview6.sh NEW_UNUSED_NATIVE_PREFIX`. Run it while the live
server is stopped, or give its isolated server configuration a separate port.
The additional physical dirt-route audit is reproducible using
`tools/install-preview6-rural-road-probe.sh ROOT`, then:

```bash
IWE_NATIVE_TERRAIN=coherent-v2 IWE_ADVANCED_WORLD=1 IWE_INFINITE_WORLD=1 IWE_WORLD_FEATURES=1 IWE_PP6_RURAL_ROAD_PROBE=1 IWE_TEST_RUN_SECONDS=120 bash tools/run-server-test.sh ROOT NEW_UNIQUE_LABEL offline
```

Use a marked PP6 server root and a new evidence label. The fixture deliberately
loads native chunks around five bounded routes; normal planning/HUD queries do
not. A successful output must include `PP6_NATIVE_RURAL_ROADS_COMPLETE` and no
`PP6_NATIVE_RURAL_ROADS_FAILED`. The native menu observation helper additionally
supports isolated open/close/request markers; it is not part of a normal client
launch. Its source is `tools/Preview6LiveClientProbe.cs`.
