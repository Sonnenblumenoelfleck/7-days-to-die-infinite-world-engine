# PP10 Linux Vulkan compatibility

Status: corrected release candidate; windowed Vulkan and OpenGL visibly validated. Native Vulkan fullscreen and full manual-regeneration completion remain unresolved.
Baseline commit `4f5b399`, clean working tree at takeover. Existing saves, original
Steam assemblies and active PP10 server are preserved. No driver change.

## Reproduction and native startup stages

The release launcher previously defaulted to `vulkan`, passed through M8/M7/
infinite/coherent launchers, and ultimately used `-force-vulkan`. Explicit
`opengl` used `-force-glcore`. Neither inherited Steam per-game launch arguments.
The user reports working Steam Vulkan with an explicit RADV ICD, `-skipintro`
and `-skipnewsscreen=true`.

Historical black starts in release `20261113T010104Z-de3a0b5f` reached Vulkan
API 1.1 initialization, selected RADV RX 7900 XTX, initialized Mono/platforms,
and stopped after `Last played version`. There were **zero IWE log entries**.
This was not evidence of an IWE LOD shader failure.

A fresh client was staged using the existing staging script from the unmodified
Steam game. It contains only the original 0_TFP_Harmony mod, no IWE. The isolated
profile reproduced the black window and stopped at the same stage. A framebuffer
capture was inspected and was black. Fresh Unity/XDG preferences did not solve it.
Thus component binary-search inside IWE was unnecessary at this startup stage.

## Display and driver environment

GNOME Wayland desktop, game using XWayland, DISPLAY :0. Unity 2022.3.62f2.
Two RX 7900 XTX devices, PCI 06:00.0 and 2d:00.0; the connected display connectors
belong to 2d:00.0. RADV enumeration default index 0 was 2d:00.0; no automatic GPU
switch was applied. Vulkan loader 1.4.350; RADV Mesa 26.1.5-arch1.1, driver advertises
1.4.354. `vulkaninfo --summary` was captured with and without explicit RADV.

The user's older `/usr/share/vulkan/icd.d/radeon_icd.x86_64.json` is absent here.
Using that exact filename reproduced a separate exit 1: forced Vulkan renderer
unsupported because no valid ICD was loaded. The installed manifest is
`/usr/share/vulkan/icd.d/radeon_icd.json`. Selecting it explicitly did not resolve
the black/fullscreen startup. The launcher preserves explicit driver variables;
it does not modify global Vulkan configuration or guess GPU indices.

## Controlled results

| Configuration | Result |
|---|---|
| Vanilla isolated, Vulkan, existing fullscreen preferences | black, before mods |
| Same, fresh Unity/XDG preferences | black, before mods |
| Same, explicit installed RADV + Steam skip arguments, fullscreen | black at swapchain/early startup |
| Vulkan, windowed 1280x720, skipintro + skipnewsscreen | UI rendered and inspected |
| Vulkan, only windowed, intro enabled | native Unity SIGSEGV and secondary Mono fault |
| Vulkan, windowed + skipintro, no news override | UI initialized, normal exit on test closure |
| Vulkan fullscreen 3840x2160 + skipintro | black, no main menu |

b10 IL inspection confirms `LaunchSceneScript.GoToNextSceneCo` branches directly
to SceneGame with `-skipintro`. Otherwise SceneSplash creates/prepares the native
VideoPlayer for `StreamingAssets/Video/TFP_Intro.webm`. This startup scene precedes
IWE bootstrap. The confirmed correction bypasses the failing intro path and avoids
the failing fullscreen startup. Exact internal Unity/RADV blocking instructions
are not proven: ptrace attach was denied by the host policy. No driver-level
root cause or general Vulkan fullscreen fix is claimed.

## Launcher correction

`tools/client_graphics.py` validates renderer options before starting a process.
Vulkan uses `-force-vulkan -skipintro -screen-fullscreen 0`; no resolution override,
no graphics preference rewrite, no IWE feature disabled. OpenGL still uses
`-force-glcore` without Vulkan-specific flags. Missing renderer defaults to Vulkan.
Invalid renderer values fail rather than falling back silently.

Optional `IWE_VULKAN_PRESENTATION=windowed|native|fullscreen`; default windowed.
`native` omits the screen override, `fullscreen` forces 1. The latter paths remain
diagnostic and are not advertised as fixed. `IWE_VULKAN_DEVICE_INDEX=0..63` is an
explicit optional Unity device selection, not an automatic second-GPU guess.
Missing configured ICD paths fail before launching. OpenGL ignores these Vulkan
options. No unlit/global material workaround, GPU API change or IWE shader change.

The launch JSON records requested renderer, actual renderer when observed in the
Unity log, arguments, a small graphics-environment allowlist, log path, stage markers
and child exit code. Unique log names prevent overwrites. Signals are forwarded
to the owned child. An incomplete UI startup emits a diagnostic after 90 seconds;
the process is not killed automatically. Reports always say visualValidation=false:
UI log readiness and a live process are not pixel evidence.

Unity flags verified against the 2022.3 documentation:
https://docs.unity3d.com/2022.3/Documentation/Manual/PlayerCommandLineArguments.html

## Test evidence

Startup matrix logs and screenshots are preserved under
`artifacts/integration/pp10-vulkan-diag-vanilla/logs/vulkan-audit-*`.
Host summaries: `/tmp/iwe-vulkan-info-20261113.txt`,
`/tmp/iwe-vulkan-radv-info.txt`; native IL investigation `/tmp/pp10-vulkan-*-il.txt`.
No actual Vulkan frame-time/performance advantage is inferred from these tests.

## Release and automated checks

Release: `artifacts/releases/client/20261113T013338Z-9123cca0/IWE-Client-v0.1.0-b10-linux-5c52a9cb1357d548a2589680.zip`.
Prepared pair: `pp10-vulkan-01`, seed 414141, PP10 options cityDensity 100.
Launcher-only changes do not alter generation or the IWE C# source identity;
the build stamp remains `5c52a9cb1357d548a2589680`. No old world was migrated.

Eight new renderer-policy/subprocess tests passed, including invalid input,
missing ICD, explicit device choice, untouched OpenGL flags, and child failure
exit/reporting. Eight release ZIP integrity checks passed. Relevant existing
CPU checks passed: 26,065 M7 assertions, 1,701 LOD and 1,006 graphics contracts,
plus compiled coverage and material-adapter cache checks. These are not GPU tests.
New native preparation passed startup/save/shutdown in 46.58 seconds with zero
IWE errors and 14,763 authoritative bootstrap raster checks.

The test-only direct-connect helper now accepts a validated IWE_TEST_CONNECT_PORT
for isolated alternate-port comparisons (default 26910); it remains outside the
client ZIP. In the end no alternate-port server was launched: the user requested
closing the old server. Its world was saved and normal shutdown confirmed;
the new pair runs on the normal 26910 port. No save directory was overwritten.

The unchanged isolated Vanilla OpenGL path also rendered its native UI and exited
normally when the owned test window was closed. The corrected Vanilla Vulkan
windowed path additionally rendered at 3840x2160; low resolution is not required.
The Vulkan native fullscreen startup remains unsupported on this tested setup.

## First corrected IWE Vulkan world session

The requested/actual renderer was Vulkan. Native UI framebuffer was inspected
(`/tmp/pp10-vulkan-live-menu.png`). Normal Steam authentication and the existing
IWE source-build/world handshake passed; no permission/authorization check was
bypassed. Native spawn was (10544,69,5255), outside finite bootstrap bounds.
Visible scene capture `pp8-scene-20261113T014048.png` contains native asphalt,
buildings, vegetation, sky, HUD and distant terrain. Movement to approximately
(10541,66,5297) was observed during the session. This is actual visible Vulkan
world rendering, not a headless inference.

Twenty-seven sampled frame-time EWMAs ranged 16.88–50.98ms during cold streaming
and movement. These are neither frame-time percentiles nor a controlled FPS
comparison. Settled samples recorded zero missing viewed tiles, zero parent/child
overlaps, zero building yaw mismatches, zero mesh/upload failures and 57 tree
proxies. One upload sample was 13.94ms; there is no claim of spike-free performance.
The first session ran approximately 3.5minutes including startup, then exited0 via
the normal Application.Quit path before the sequential OpenGL comparison.
Cold source refinement is still visibly progressive; this patch does not tune it.

## Additional critical PP10 regression found by OpenGL comparison

The sequential OpenGL session restored the saved position and displayed native
terrain/buildings. Native map/settings controller calls and repeated regeneration
button presses succeeded; manual rebuild progressed383/486. However movement into
Burnt Forest exposed an existing PP10 diagnostic bug: AuditBiome indexed a fixed
four-name array with the appended fifth AdvancedBiome.Burnt value. At02:45:37 the
IndexOutOfRangeException reached the outer M7_LOD_RENDERER_DISABLED guard, stopping
LOD entirely. This is **not** a Vulkan shader/resource defect or a successful
complete regeneration test. The run is recorded as failed for that part.

AuditBiome now delegates to the existing NativeTerrainRendering.BiomeIdFor mapper,
which already covers all five native biomes and their installed-name lookup.
No terrain generation rule or shader is changed by this fix. An additional
compiled test covers the native registered IDs of every AdvancedBiome including
Burnt. A new matching release pair is required because the IWE source build changes;
the generator implementation fingerprint remains unchanged.

The first UI test ran too early during respawn and its map capture overlapped
other spawn UI. It proves invocation, not a clean visible map. The test-only audit
now waits for displayed native chunks, delays 15 seconds, closes other modal windows,
and explicitly verifies the map's native open state before capturing. This test
helper never ships inside the client mod ZIP and writes no world blocks.

## Corrected release candidate after the biome-audit regression

Final archive:
`artifacts/releases/client/20261113T014717Z-efe9ee0a/IWE-Client-v0.1.0-b10-linux-9e26e188f9bbdc834c98457d.zip`.
Source build `9e26e188f9bbdc834c98457d`; generator algorithm and implementation
fingerprints were not changed by the diagnostics-only correction. Both roles
were rebuilt. The intermediate5c52 Vulkan pair remains saved in its own release
snapshot. Its partial/failed UI tests are not counted as final acceptance.

Final CPU evidence: `/tmp/pp10-vulkan-coverage-final.log` (all five registered biome
mappings, compiled native/LOD coverage, adapter cache); launcher8 tests in
`/tmp/pp10-vulkan-launcher-tests-final.log`; release8 checks in
`/tmp/pp10-vulkan-release-build-03.log`. Broader M7 run in
`/tmp/pp10-vulkan-m7-tests.log` predates only the diagnostic mapping correction.

Final OpenGL regression at the verified planner point (10450,5580): native
server teleport (normal command permissions) succeeded using entity 171. Repeated
client audit logs show nativeBiome=9, expectedBiome=9 and both actual/expected
terrBurntForestGround. The corrected audit no longer shuts down LOD in Burnt
Forest. The repeated native regeneration-button test is running at this point.
The initial name-based teleport did not resolve a player and changed no position;
the retry used the entity ID returned by native lp.

## Final visible Vulkan rejoin and map validation

After a normal saved server shutdown and restart, the final client was launched
**without a renderer argument**, reproducing the original invocation pattern.
Launch JSON confirms requested Vulkan / actual Vulkan and the corrected windowed
intro-skipping arguments. The native source-build handshake passed again.

Last OpenGL position and first Vulkan position after server restart both equal
(10256.160,61.606,5620.925); global X/Z did not revert into bootstrap bounds.
World identity remains 46f4c84b-665c-414d-ae5e-1746b295a008. The actual M-key map
was visibly inspected at this location: player marker, explored colors, coordinate
header 10256E/5621N, fog of war and surrounding UI rendered correctly. Screenshot
`/tmp/pp10-vulkan-final-default-map.png`. Earlier direct-controller map screenshots
are not used as evidence of normal map behavior.

Final Vulkan world capture `pp8-scene-20261113T020232.png` shows native forest
ground, plants, trees and sky. A later sample recorded zero missing viewed meshes,
zero parent/child overlaps, zero build/upload failures, 42 refined disk cache hits,
1,729 tree proxies and 1.44 ms last terrain upload. The frame EWMA was 17.33 ms in that
sample. It is not a whole-session average or a GPU-time measurement.

The final OpenGL 6-minute session and these Vulkan samples have no
M7_LOD_RENDERER_DISABLED exception. The known camera-angle foliage defect remains
open; no general foliage fix, full native gameplay matrix, multi-hour stability,
1% low result or Vulkan performance advantage is claimed.

## Commands

Pin the corrected archive so a future latest.json cannot select another pair:

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261113T014717Z-efe9ee0a/IWE-Client-v0.1.0-b10-linux-9e26e188f9bbdc834c98457d.zip"
bash tools/run-client-release-test.sh server pp10-vulkan-01
bash tools/run-client-release-test.sh client pp10-vulkan-01 vulkan
# Identical supported default:
bash tools/run-client-release-test.sh client pp10-vulkan-01
# Sequential comparison, after exiting Vulkan:
bash tools/run-client-release-test.sh client pp10-vulkan-01 opengl
```

The new server and Vulkan client are already running at the end of validation;
do not start duplicate processes on the same profile/port. Server 26910, existing
dashboard 8081 unchanged. The earlier dashboard bridge may still point to the
stopped old pair; no second dashboard instance was started during graphics tests.
All startup scenes use native installed assets; no copyrighted texture duplication,
new render pipeline, driver installation or original assembly modification.

Native black-window tests were forcibly terminated by the **owned test harness**
after their observation period, resulting in -9. This is not evidence of OOM or
a spontaneous GPU crash. A separate window/intro-enabled case crashed255 with
native Unity SIGSEGV/secondary Mono fault. Successful window+skipintro runs exited0
when the test window closed. The original Steam executable/assets were not edited;
its working baseline is user-reported, while isolated controls are agent-observed.

Manual regeneration is being observed separately from startup success. It reached
1008/1425 targets under Vulkan after two native button presses; this is progress,
not a completed-test claim. The settings framebuffer is
`vulkan-ui-Vulkan-settings-020327.png`. UI controls are visible (some existing
localization keys remain untranslated in this package). This patch does not
rewrite those controls or the terrain/vegetation generation pipeline.

## Manual regeneration result and remaining limits

The final Vulkan UI audit **timed out after 240 seconds** at 1029/1425 targets
(retired 0). The test driver logged VULKAN_UI_AUDIT_FAILED; no
M7_LOD_RENDERER_DISABLED occurred and the game continued rendering. The earlier
final OpenGL test was stopped at 695/911 and was not a completed pass either.
Therefore full manual regeneration completion remains an open shared-LOD
validation issue; the button invocation and partial rebuild are confirmed, not
its complete success. There is no proof that this remaining source/refinement
wait is Vulkan-specific. The measured state is preserved in
`artifacts/analysis/vulkan-final-regeneration-state.txt`. It must be investigated
separately before claiming full PP10 graphics acceptance.

Not performed: the entire block damage/container matrix, rapid 10 km teleports,
all shader/texture quality combinations, fullscreen recovery, multi-hour soak,
GPU-time/VRAM/1%low comparison. Windowed native UI/world rendering is confirmed;
this release is a compatibility candidate, not a claim that every Vulkan path
and previous PP10 subsystem has passed full acceptance.

Final Vulkan Burnt-Forest recheck: a normal native teleport using the actual player
name reached 10450/5580. Repeated logs show nativeBiome=9 / expectedBiome=9 and
terrBurntForestGround on both sides. No renderer-disable exception followed.
The final Vulkan session has run roughly 9 minutes including startup and the
regeneration audit by 03:09 local time. This is a short live test, not a soak test.
The actual release assembly was separately loaded by the compiled coverage test:
`/tmp/pp10-vulkan-final-release-assembly-contracts.log` passed all five biome mappings
and renderer coverage. Neither original game assembly was modified.

End state: the old server and intermediate test pair were saved and stopped.
The final9e26 server and default-Vulkan client remain running for continued play.
The last captured scene `/tmp/pp10-vulkan-final-burnt-world.png` is later gameplay
near the test region; its HUD shows Desert after player movement, so it is not
mislabelled as proof of the precise Burnt point. That point is verified by native
biome/material logs under both APIs. No current player position was reset at end.
