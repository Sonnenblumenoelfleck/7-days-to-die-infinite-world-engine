# Playable Preview 3 — native rendering and first original POI

Status: native automated milestone passed; full PP3 acceptance remains open.
This is not a graphical or multiplayer acceptance certificate. Historical PP2
artifacts remain unchanged.

## Proven b10 rendering path

The reviewed client assembly is SHA256
`749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`;
the dedicated assembly is
`00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`.

`Chunk.IsTopSoil(x,z)` reads the persistent `m_bTopSoilBroken` bitset.
`MeshGeneratorMC2.build` copies this flag into `Transvoxel.BuildVertex.bTopSoil`.
`VoxelMeshTerrain.GetColorForTexId` immediately selects `cColSplatMap` for
TopSoil vertices, before examining the block's texture. The IWE bootstrap has
finite splat textures. Its native material writer previously replaced blocks
with `SetBlockRaw` without breaking TopSoil. Native `GameManager.ChangeBlocks`
and prefab copying do call `SetTopSoilBroken`. This explains a concrete path
where hitting a correctly identified asphalt block changes its rendering input.
The vertex colors here encode material selection; they are not simply RGB tint.

The authoritative advanced terrain writer now sets the persistent column bit
when writing its final surface, before decoration/lighting/first mesh. Native
asphalt uses its original texture and native shader encoding. No global shader,
lighting, biome atmosphere, original assembly or LOD palette is changed.
Existing saved chunks are not repainted or regenerated. A fresh test world is
required; this does not silently migrate PP2 saves.

The live screenshot mentioned in the request was not attached. The specific
OpenGL appearance, and remaining texture classes which themselves fall back to
splat/procedural shader selection, still require graphical verification. Do not
interpret the native encoding test as a screenshot/pixel comparison.

## First original prefab

New feature identity: `roads-vanilla-pois-native-deco-preview-v3`.
The existing deterministic 14×14 reserved pad, height shaping and dirt spur are
shared by native terrain and procedural LOD. PP3 replaces its block-built hut
with the installed original `remnant_oldwest_03` (8×7×8, YOffset -1, tier 0,
original `oldwest` tags). It is a small ruined original structure, not a finished
cabin. Rotation 0 is the initial supported orientation. No game prefab assets
are shipped in the client ZIP.

`NativeVanillaPoi` registers a `PrefabInstance` in the world's actual
`DynamicPrefabDecorator` before fresh-chunk decoration. The original native
`CopyIntoChunk` pipeline handles blocks, paint/density data, tile entities and
entity stubs. Registration is checked with native `GetPrefabAtPosition`, not a
custom imitation of that finder. General registration does not prove trader
quest selection, map UI or remote-client POI metadata replication.

Sparse records under the isolated root's `userdata/IWE/poi-registry-v1` preserve
the global identity `pp3:<Int64 cell>:<Int64 row>`, original prefab, native ID,
origin and rotation. Native IDs are separately allocated and checked against
existing instances on restore; they are not truncated global hashes. Metadata
is restored independently of copying blocks. Reloading persisted chunks never
re-runs the fresh-chunk decorator. Native block persistence remains authoritative.
The initial registry restores discovered records; a paged bounded native index
and long-range origin translation remain future work. Native projection limits
are checked explicitly, not silently overflowed.

This initial prefab has no quest tags. Quest-enabled houses, sleepers, trader
integration, quest resets, additional prefab selection, alternate rotations and
an increased-density test profile remain open. Original tags are not fabricated
or stripped. The original prefab has no explicit serialized tile-entity records; this alone
does not establish whether placeholder replacement creates loot containers.
Loot integration uses the native tile-entity path; actual container
counts must be checked in native evidence before claiming populated loot.

## Debugging

Existing hotkeys remain Ctrl+F8 (HUD), Ctrl+F10 (detail), Ctrl+F11 (overlay),
Ctrl+F9 (JSON snapshot). The target display includes native block/material,
expected surface/biome, native biome ID, TopSoil/splat selection, modified and
regeneration flags, displayed state and mesh layer count. Unavailable shader
tint, mesh revision and last rebuild time are explicitly Not instrumented.
Damage observations include native block type and render inputs before/after
`OnBlockDamaged`. These observations do not claim remote server decisions.
POI planning labels identify the actual original asset and reservation. Remote
registry/finder/loot/sleeper state is not invented by the HUD.

Snapshots remain in the isolated client's `userdata/IWE/Diagnostics`.

## Reproduction

From the repository:

```sh
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh pp3-mytest-01
bash tools/show-preview3-plans.sh pp3-mytest-01
bash tools/run-client-release-test.sh check pp3-mytest-01
bash tools/run-client-release-test.sh server pp3-mytest-01
```

Separate terminals:

```sh
bash tools/run-client-release-test.sh client pp3-mytest-01 opengl
bash tools/run-client-release-test.sh dashboard pp3-mytest-01
```

Or, after closing the OpenGL client:

```sh
bash tools/run-client-release-test.sh client pp3-mytest-01 vulkan
```

Use a new prefix for each preparation. The launcher uses the latest release
snapshot; rebuilding changes that snapshot, so prepare a matching new pair.
Original Steam files and old worlds are not overwritten. Dashboard settings
remain in the local configuration (8081 here; 8080 is not assumed free).

## Automated integration command

`bash tools/test-preview3.sh FRESH_PREPARED_PREFIX` runs explicit destructive
API fixtures only in that new disposable pair, including original-POI block
destruction, restart verification, all native tree children and headless UI.
It refuses existing evidence. `tools/validate-preview3.py SERVER_ROOT CLIENT_ROOT`
requires these native markers and never labels them as normal mouse interaction
or graphical acceptance.

The second failing native run established a separate pad-height defect: equal
weights let the dirt branch win over the flat pad in five footprint cells.
The native prefab restored those cells to its fixed floor height, while the
sampler remained lower. Within the flat reservation the pad now explicitly
wins. All 64 footprint cells have a height regression in addition to the
material summary checks. Both failed runs remain preserved.

## Acceptance still requiring actual player observation

Inspect asphalt before the first hit, after damage, reload, rejoin and restart;
compare OpenGL and Vulkan. Check forest/snow/desert/wasteland independently.
Walk into the original remnant; inspect collision and actual loot containers;
damage a building block, save/reload/restart and verify the edit remains.
Verify the real native POI UI/finder and client metadata delivery in multiplayer.
Unit/native API tests do not replace these player interactions.


## Actual final validation, 2026-11-05

Evidence: `artifacts/validation/playable-preview-3-20261105T223424Z/SUMMARY.json`.

- Final source build: `5dae4442be38ffb2b9ab62d7`, both roles compiled and paired.
- 21 regression commands passed. Core: 3291 assertions; M7: 7458;
  M8 material/geography: 468460; decoration planner: 395753 checks.
- Release ZIP: all 8 packaging/extraction/manifest/private-path/tamper checks passed.
- Real b10 dedicated server: bootstrap, native first generation and full restart
  completed with clean shutdown, no IWE errors, no forced termination.
- 1536 final native columns compared with independently built LOD data per run;
  all 5 additional biome/material sites passed finalized block/metadata checks.
- Actual native shader encoding reproduces bootstrap-splat selection when TopSoil
  is true and original asphalt encoding when false. This does not test pixels.
- Original prefab registration, original tags, native position finder and native
  block structure passed. A real original block at `(12801,82,-12195)` was
  destroyed via DamageBlock, saved and remained air after server restart.
- Five material API fixtures at four sites passed damage/repair/destruction and
  restart persistence. Four biome trees and their native child blocks stayed
  removed after restart. These are API tests, not normal player mouse attacks.
- Matching headless client: 9 graphics-menu controls, apply/persistence,
  HUD toggle/snapshot and 129 actual Unity mesh seam vertices passed.
- Original client/server assembly SHA256 values remained unchanged.
- The first two native rounds failed on genuine prefab/material and pad-height
  inconsistencies. They and the read-only terrain audit remain preserved.

Native inspection established **zero actual loot blocks/tile entities** in this
particular remnant. A loot-bearing original prefab is still required to accept
loot integration. Higher configurable density, additional building types,
rotations, bounded/paged native registry, remote-client POI metadata delivery,
native finder UI, sleepers, quests and trader selection remain open.

No visible OpenGL/Vulkan world-render acceptance or new real multiplayer gameplay
acceptance was performed. The isolated renderer launchers and matching packages
were checked; that is not a network handshake or visual color comparison.

## Ready release and test positions

ZIP:
`artifacts/releases/client/20261105T222529Z-85e5a88e/IWE-Client-v0.1.0-b10-linux-5dae4442be38ffb2b9ab62d7-docs-f80b0649.zip`

SHA256: `e1d9e68e107059f4b98ac272556f4b97ff3108ab02e93f154017505ddaf6c7d9`.

Seed 414141, from the actual planner and native tests:

| Feature | Global X / Y / Z |
|---|---|
| Asphalt / dirt junction | 12800 / 70 / -12096 |
| Original POI bounding-box origin | 12796 / 81 / -12196 |
| POI footprint center | 12800 / 81 / -12192 |
| Native tree outside former bounds | 4140 / 115 / 4098 |

In the inspected 561 road segments, 11 were accepted, 550 rejected by terrain
constraints and 2 POIs planned. Density has not been increased in this milestone.

`pp3-native-03` is the validated disposable fixture world and contains intentional
API destruction. `pp3-live-01` is prepared separately for clean visual inspection.
Start from the repository, in separate terminals:

```sh
bash tools/run-client-release-test.sh server pp3-live-01
bash tools/run-client-release-test.sh client pp3-live-01 opengl
bash tools/run-client-release-test.sh dashboard pp3-live-01
```

Vulkan alternative after closing OpenGL:

```sh
bash tools/run-client-release-test.sh client pp3-live-01 vulkan
```

The local test configuration uses server port **26910**, visibility **0**, EAC
**false**; dashboard bind **127.0.0.1:8081**. Dashboard authentication remains in
local configuration and is not included in the client ZIP. To reproduce destructive
native tests, prepare a *different new* prefix and run `test-preview3.sh` on it.
