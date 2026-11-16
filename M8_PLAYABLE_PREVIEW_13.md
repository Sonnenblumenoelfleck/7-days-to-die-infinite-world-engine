# Playable Preview 13 — display preferences and radial terrain boundary

Status: implementation and native validation in progress. This document does not
claim full fullscreen acceptance or a PP12 frame-time regression pass.

Latest native diagnosis (2026-11-16): RADV transition validation identifies an
EndRenderPass-without-active-pass violation and an acquire-progress violation.
A private AMDVLK comparison rendered real4K gameplay, passed the user's Alt-Tab
check and restarted from saved fullscreen preferences without mode/resolution
flags. This is a bounded alternative-backend result, not a general RADV fix or
completed PP13 release. See the final validation/WSI section and its hypothesis
artifact. Existing OpenGL preferences and production saves remain untouched.

Baseline: Git f792774, including the existing PP12 renderer buffer reuse,
hoisted camera properties and gameplay-first generation budgets. The working tree
was clean at handoff. M8_PLAYABLE_PREVIEW_12.md is absent in this checkout; PP11
and both PP10 Vulkan reports were inspected. Existing runtime/save roots remain intact.

## Display findings and changes

The ordinary Vulkan argument builder unconditionally supplied
`-screen-fullscreen 0`, even for native preference mode. Its fallback also chose
windowed when no IWE display sidecar existed. These were real forced overrides,
not evidence that Unity prefers windowed mode. Native now supplies no screen mode
or resolution flags, and absence of a sidecar retains native preference loading.
An explicit windowed/fullscreen/borderless request remains supported. Explicit
fullscreen uses the existing staged FullScreenWindow coordinator; it is borderless,
not Linux exclusive fullscreen. An interrupted transition retains the existing
logged windowed recovery; no preference files are deleted.

The coordinator also discarded native SetResolution requests while bootstrap UI
was unsettled. It now retains the latest request and applies it after UI readiness,
unless an explicit fullscreen intent takes priority. This avoids silently dropping
native persisted mode/resolution during initialization. Runtime transition staging
continues to remove XWayland decorations before recreating the Vulkan swapchain.

The historical PP10 report records a 3840x2160 -> 3840x2123 intermediate decorated
surface, followed by loss of heartbeat/render callbacks and a native Unity crash,
in an isolated original client. It does not establish that every fullscreen issue
has the same cause or that PP13 has fixed all variants.

Launch preference storage remains per-root XDG_CONFIG_HOME/XDG_DATA_HOME;
-UserDataFolder contains IWE settings. No HOME/system driver modifications.
Normal launches do not set resolution, VSync, FPS limit, shadow quality or native
view distance. An existing IWE DisplaySettings sidecar continues to restore its
recorded intent. Corrupt sidecars are retained and logged, not silently deleted.
The previous 'Unable to load player prefs' cause is not yet established.

The test-only PP12 frame probe restores its saved runtime resolution/mode as well
as explicitly overridden VSync/targetFrameRate on completion or command failure.
It is not part of release binaries. Abrupt process termination still requires
preference-isolated test roots; it cannot guarantee managed cleanup.

## Radius findings and implementation

The planner already uses minimum squared horizontal distance to tile rectangles,
with decimal subtraction before conversion, and does not take camera rotation.
However, intersection admits entire large meshes outside the circle. Budget
coarsening can enlarge these meshes further. Frustum/far-plane clipping of that
overshooting geometry then depends on screen position and pitch. This is a proven
implementation discrepancy; matching the user's exact visual distances remains a
native visual test, not inferred from those approximate observations.

New geometry boundary: clip boundary terrain triangles against a regular inscribed
128-gon, preserving material submeshes, interpolated height, UV and normals.
Interior meshes are unchanged. The bound is horizontal XZ, centered on the existing
stable planning origin (player block position sampled when the spatial plan updates).
The existing 64-block per-axis planning threshold means the anchor can lag the
current player by up to sqrt(2)*64 blocks between updates. This tolerance is explicit;
no camera rotation, pitch, FOV or aspect participates in radius eligibility.

The maximum polygon inset is R*(1-cos(pi/128)): about 3.614 blocks at R=12000,
4.935 at 16384. It does not expand the chosen radius. Float interpolation introduces
small numerical tolerance, tested at 0.02 blocks in the CPU oracle.
Boundary meshes update within existing bounded uploads and retain previous meshes
until replacement. During movement the previous anchor's representation can remain
briefly while its replacement is queued. Rotation alone does not rebuild meshes.
No per-pixel shader clipping, new shaders, curvature or radius multiplier was added.
The existing far clip extension is retained to avoid truncating selected geometry;
it does not define the new horizontal radial boundary.

3D sphere distance would cut high mountains earlier; camera-forward depth admits
farther off-axis surfaces and changes with pitch. Horizontal XZ radius deliberately
ignores elevation and camera orientation, matching the requested terrain setting.

HUD runtime status includes horizontal metric, plan origin, polygon sides and
maximum theoretical inset, alongside existing radius, drawn tiles, selection,
cancellation/stale jobs and rebase counters. Full requested diagnostics/overlays
and measured mesh overshoot are not yet complete.

## Automated and native checks so far

- tools/test-client-graphics.py: 10 tests passed; argument/preference/recovery only.
- tools/test-production-policy.py: 10 tests passed.
- tools/test-radial-boundary.sh: 7012 checks passed; actual clipping class extracted
  and compiled with CPU data containers. Checks radius, UV, planar height,
  material groups, winding, positive/negative and >2^52 coordinates, radii
  2000/4000/8000/12000/16384. Approximately 11 ms for this small test set;
  this is not a renderer benchmark or representative tile upload timing.
- Initial M7 CPU tests: graphics budgets 1006 checks and procedural contracts
  26065 assertions passed; wrapper's native coverage stage failed with missing
  default Steam path because local.env was not exported. Not a complete M7 pass.
- Native client/server terrain C# compiled against installed b10 assemblies.
- New release build: 11 ZIP/extraction/manifests/tamper/stale-assembly checks passed;
  production policy passed, benchmark mods excluded from ZIP.
- New matching isolated pair prepared; server/client live testing underway.

Native current display observation: Wayland/XWayland, desktop 6120x2391;
no previously running game client/server at test start. Historical monitor names
and heights differ from current XRandR and are not assumed current.

## Release and launch workflow

Initial candidate ZIP:
`artifacts/releases/client/20261115T235621Z-8092059f/IWE-Client-v0.1.0-b10-linux-99e9a66e45c263a7490ecbaa.zip`
Matching source and isolated roots beneath that directory's `source/artifacts/integration/`.

```
bash tools/run-client-release-test.sh server pp13-vulkan-visibility-01
bash tools/run-client-release-test.sh client pp13-vulkan-visibility-01 vulkan
bash tools/run-client-release-test.sh client pp13-vulkan-visibility-01 vulkan borderless
bash tools/run-client-release-test.sh client pp13-vulkan-visibility-01 opengl
```

Do not run two clients against the same mutable profile simultaneously.
Native/no explicit presentation preserves that profile's preferences.
The validation root contains explicitly installed, marked test helpers; the
release ZIP does not. Do not distribute its augmented runtime as a normal package.

`run-selected-world.sh` still uses the dashboard-selected world's prepared matching
runtime. It does not install this candidate. No explicit safe selected-world update
command was found in the selected-world launchers. Existing-world deployment has
not been performed. Such an update must verify world/generator identity, stop/save
safely, back up save/settings and replace matching client/server together; do not
silently copy these DLLs over a live selected world.

## Remaining acceptance

Visible Vulkan menu/world, fullscreen/windowed switches, resolution persistence,
Alt-Tab, both monitors, abnormal-exit recovery, OpenGL comparison, yaw/pitch/aspect
matrix, real tile overshoot/performance timings and PP12 FPS A/B remain pending.
No Vulkan fullscreen success or FPS improvement is claimed from unit tests.

## Native session findings (continued)

Server reached WORLD_MANAGER_INITIALIZED and SESSION_READY for world
92b4cf20-182c-4171-8f11-e2651ffd9a22, seed414141, with strict identity validation.

Vulkan explicit borderless reached FullScreenWindow 3840x2160 and logged a
transition completion at 137 render callbacks, but then heartbeat stopped.
This is a failed test despite the coordinator's completion log. The coordinator
must not equate a few frames with sustained fullscreen reliability.
SIGTERM did not terminate that hung process. A subsequent windowed trial initially
ran alongside it and is explicitly excluded as a controlled single-process test.
Both unconnected test processes were then forcibly stopped; no player save was active.

A clean single-process Vulkan launch with explicit 1280x720 benchmark flags then
crashed with exit255/SIGSEGV after initial swapchain creation and before IWE mod
initialization. The crash log contains UnityPlayer and RADV WSI swapchain threads.
External gdb attach was denied by ptrace policy. No system security/driver changes
were made. This establishes an earlier native failing stage, not a confirmed driver
root cause or a successful fix.

OpenGL rendered the EULA UI (screen-frame-003004.png visually inspected) with a
continuing heartbeat. A real switch to FullScreenWindow 3840x2160 also retained
heartbeat. The user accepted the EULA. A direct diagnostic graphics-launcher call
had omitted IWE_NATIVE_TERRAIN and the normal world-profile environment, causing
strict HANDSHAKE_REJECTED despite identical package builds99e9a66e45c263a7490ecbaa.
This was a diagnostic invocation error, not a reason to weaken compatibility.
The client was gracefully stopped and relaunched through run-client-release-test.sh
with the complete normal world-profile setup. Connection verification is ongoing.

The first-run 'Unable to load player prefs' appeared immediately after Unity
created the new isolated unknown/unknown preference directory. A prefs file was
subsequently written and later starts did not show that line. This occurrence is
consistent with first-run missing preferences; corruption/permission failures in
other historical tests have not been ruled out. No preferences were reset.

Current root-only launcher changes additionally support
IWE_EXPLICIT_BENCHMARK=1 plus IWE_BENCHMARK_RESOLUTION=WIDTHxHEIGHT, requiring an
explicit benchmark marker. These do not affect ordinary launch defaults. Eleven
launcher policy tests now pass. They are newer than the initial candidate ZIP;
a final release rebuild is still needed before claiming these tools are packaged.
The frame probe also restores overrides on graceful GameShutdown.

Configured M7 rerun completed all printed checks including native biome mapping,
compiled renderer ownership/coverage and adapter cache checks (no visual claim).

After the corrected full launcher restart, the client logged
HANDSHAKE_SERVER_VALIDATED, CLIENT_WORLD_START and StartGame done. The same native
server remained running; no save migration or compatibility bypass was used.
The player received the native god buff through authorized server console, with
normal player and simulation retained. At 00:35:07UTC the OpenGL heartbeat showed
FullScreenWindow 3840x2160, a continuing frame/render count, and the LOD diagnostics
reported viewMissingMeshes=0, viewEmptyMeshes=0, uncoveredPlanTiles=0,
failedBuilds=0, failedUploads=0, no retries. Of 93 coverage tiles, 92 were refined
and one preview at that sample. This is one scene/time sample, not proof of the
full yaw/pitch/radius matrix or measured FPS stability.

The current development launcher now rejects an Advanced-root direct invocation
without coherent-v2 and Advanced-world context before creating a process. Its
new regression test passed (12 launcher tests total). Matching package validation
and the strict multiplayer handshake remain enabled.

The test-only frame probe now also releases its locked camera, synthetic pause and
restores previous LOD settings on completion/command failure/world loss/shutdown.
This prevents a component-off diagnostic from becoming the player's continued
LOD configuration. The updated probe compiles separately against the installed
b10/Unity APIs and is never added to production packages.

## Continued Vulkan release-blocker investigation

PP13 remains **release blocked**. No successful full gameplay/window/fullscreen/
restart acceptance is claimed. New work is isolated development tooling; failed
prototypes have not been promoted into regular rendering patches.

New dedicated diagnostic root:
`artifacts/integration/pp13-vulkan-diagnosis-01-client`.
It contains copied settings and the existing immutable world definition, original
Steam binaries staged without modifying Steam, and explicitly marked test helpers.
The known-working PP13 OpenGL client preferences and saves were not edited.
The same PP13 dedicated server remained running throughout display tests.

Tools: diagnose-vulkan-fullscreen.py launches each client under parent GDB or
without a debugger, enforces a single client, uses a restored preference snapshot
for comparisons, records actual arguments/heartbeats/screenshots/native stacks and
has stale-heartbeat and hard-deadline termination. GDB exit status is distinguished
from successful inferior exit; watchdog kills never count as success. Four safety
regressions verify root restrictions, concurrent-client refusal, bounded test input
and feature-profile selection. Unknown profiles fail closed.

The early GDB run stopped at a low-address Mono JIT implicit-null-check SIGSEGV;
it is excluded. Subsequent runs pass SIGSEGV to Mono and collect watchdog SIGINT
stacks/fatal native reports. No ptrace/security policy was changed.

Controlled findings (see machine-readable matrix and raw case directories):

- Vanilla/Harmony plus a diagnostic heartbeat, no IWE: Vulkan 1280x720 Windowed
  and 3840x2160 Windowed both visibly rendered the menu, maintained heartbeat and
  quit normally after 60 seconds. Thus 4K pixel dimensions alone do not explain it.
- Same preferences and installed binaries: native FullScreenWindow 3840x2160
  repeatedly stalled at initial swapchain creation before mod initialization.
  Watchdog captured UnityGfxDeviceWorker in drmSyncobjTimelineWait via libdrm/RADV,
  main thread waiting inside Unity, and RADV WSI swapchain helper threads waiting.
  Kernel journal query for the interval found no matching GPU reset/fault/timeout.
- Direct graphics-thread and per-process mailbox diagnostics did not fix that
  native full startup. Neither is enabled in ordinary launchers.
- A bounded GDB Vulkan call trace (512 calls, structures checked against installed
  Vulkan C headers) changed timing enough for one native full startup to complete.
  This is not a deployable fix or performance result. Calls show successful
  acquire/submit/present and startup swapchain replacement; stripped engine/driver
  internals still prevent attribution of a specific source line.
- The installed Unity binary recognizes -force-vulkan-onscreen-swapchain. With
  that single diagnostic flag, native 4K full startup reached the menu; the
  immediately subsequent default-path control hung again. This is a promising
  startup distinction, not a proven complete fix. The native runtime transition
  with that flag still produced 2160 -> 2123 -> 2160 swapchain extents and hung.
- An external EWMH request did not establish fullscreen state and is rejected as
  an alternative; a responsively running normal window is not called fullscreen.
- The initial IWE combination case is excluded: the diagnostic driver had
  incorrectly hardcoded features=1 for the immutable features-disabled test world.
  Strict profile rejection correctly prevented adapter installation. The driver
  now derives feature mode from the marker, like the full launcher. No fingerprint
  protection or saved world configuration was changed.
- Delaying the native ResolutionChanged event until actual stable display state
  allowed one fullscreen segment, but return to Windowed still crashed.
- Temporarily detaching/restoring the native occlusion component plus delayed
  callback survived a display roundtrip in the Ready-to-spawn UI. It is not a
  gameplay acceptance result; termination also needed the watchdog in that run.
- Autojoin was corrected to use Vanilla's actual returning-player btnSpawn when
  btnSpawnFirstTime is hidden. The original tool could stop at Ready to spawn.
- Debugger-free tests with actual spawn subsequently crashed at fullscreen,
  including one after native mesh readiness plus 15 seconds of warmup. Therefore
  the transient occlusion/callback prototype is insufficient and remains test-only.

b10 IL findings: GameOptionsManager.SetResolution immediately invokes
ResolutionChanged after the platform SetResolution call. IWE's existing lower
platform interception can defer the physical switch without deferring this event.
Subscribers include OcclusionManager, XUi, GameManager and CursorControllerAbs.
OcclusionManager.OnResolutionChanged unconditionally calls CreateDepthRT, which
reads the current Screen aspect and releases/recreates its RenderTexture.
OnDisable removes its depth-copy command buffer and restores renderer visibility;
OnEnable reattaches it. OnPostRender requests async GPU readback and OnRequest
clears isOcclusionChecking. These are verified lifecycle facts and useful isolation
points, but do not by themselves prove the sole cause of all observed native hangs.

Current system DRM observation exposes display-connected card1 at PCI2d:00.0 with
three connected outputs. The historical second GPU is not assumed the selected
render device merely from its matching model name.

Unity2022.3 documents ExclusiveFullScreen as Windows-only, falling back to
FullScreenWindow elsewhere: [Unity FullScreenMode](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/FullScreenMode.html).
This does **not** prove FullScreenWindow is unsupported on this Linux system;
it demonstrably renders in some diagnostic runs. The unresolved problem is its
startup/transition reliability in this Unity/RADV/XWayland combination.
Mesa's per-process present-mode diagnostic is documented at
[Mesa environment variables](https://docs.mesa3d.org/envvars.html#mesa-vk-wsi-present-mode).
No global compositor, driver, GPU scheduling or security configuration was changed.

Remaining: stable debugger-free gameplay fullscreen, both runtime directions,
Alt-Tab, multiple cycles, native preference restart and frame-time regression
measurements. There is no newly approved Vulkan release artifact from these
experiments. Existing isolated candidate99e9a66e45c263a7490ecbaa remains experimental.


## Correction: visible gameplay acceptance and latest supported-mode tests

The earlier presence of a player object, resident chunk meshes and a live HUD was
insufficient evidence of visible 3D gameplay. Some earlier automatic joins left
the global animated menu background covering the world. Those runs must not be
used as fullscreen gameplay acceptance, including the onscreen-swapchain case.
The test driver now waits for the actual initialized main menu before connecting,
uses the returning-player spawn button, and requires both menu/loading backgrounds
to be closed. It reapplies and confirms the native God buff after every rejoin.
Normal player simulation and LOD remain enabled.

The debugger-free `iwe-standard-windowed-ui-ready-control-02` control rendered a
captured real 3D world and exited normally (104.396 seconds, native exit 0).
`iwe-standard-supported-fullscreen-roundtrip-01` subsequently crashed on the
standard supported FullScreenWindow transition after real world readiness and
15 seconds of warmup (approximately 69 seconds, native exit 255). This remains a
release blocker independent of the automation defect.

The following additional isolated, real-world comparisons also failed:

- `iwe-standard-lifecycle-gameplay-roundtrip-01`: temporary readback/occlusion
  drain and delayed resolution notification, native exit 255.
- `iwe-standard-no-graphics-jobs-roundtrip-01`: private graphics-jobs override,
  native exit 255. Original Steam boot configuration was not modified.
- `iwe-standard-direct-rendering-roundtrip-01`: the installed runtime confirmed
  Direct rendering threading mode; the supported fullscreen transition still
  ended in native SIGSEGV (exit -11, approximately 80.6 seconds).

These experiments do not establish a complete root cause and are not production
fixes. No experimental swapchain, compositor, graphics-jobs or direct-rendering
flags were promoted into normal launch defaults. Work targets Linux Unity's
supported FullScreenWindow only; no ExclusiveFullScreen implementation is added.
The diagnostic probe now records the display layout through the installed
Screen.GetDisplayLayout API. The next comparison additionally observes actual X11
root-window geometry without changing compositor settings.

Development-tool safety tests: 4 passed. Production component policy tests:
10 passed. Neither result proves visible fullscreen reliability. PP13 remains
incomplete; OpenGL's known-working configuration and existing saves are preserved.


### Actual X11 geometry comparison

`iwe-standard-window-geometry-roundtrip-01` (debugger-free, normal Vulkan,
real-world readiness, God buff confirmed) exited 255 after 69.676 seconds.
Read-only X11 observations recorded the window at root (1200,37), 1280x720,
then root (1200,0), 3840x2160 with `_NET_WM_STATE_FULLSCREEN` present.
This matches the HDMI-1 primary monitor's actual XWayland rectangle
3840x2160+1200+0; the other two monitors are portrait DP-2 and DP-3.
Consequently wrong-monitor selection or failure to reach actual fullscreen does
not explain this run. Native crash reporting records SIGSEGV with RADV
`libvulkan_radeon.so` frames called from UnityPlayer. This locates the observed
fault but does not prove whether the driver or an invalid engine resource use
caused it. The coordinator's early TRANSITION_COMPLETE log is not acceptance:
the process crashed immediately afterwards. No stable/fullscreen claim is made.


`vanilla-standard-runtime-fullscreen-geometry-01`, without IWE Core/Terrain,
completed the supported menu fullscreen/windowed roundtrip and exited normally
(92.247 seconds, exit 0). Native GameOptionsManager drove the normal platform
API, with no coordinator or experimental Vulkan flags. X11 fullscreen geometry
was 3840x2160+1200+0 with zero frame extents. This is a menu comparison, not a
matched-world performance or gameplay acceptance. It demonstrates that the
supported mode is not universally unavailable. A separate isolation now tests
the direct supported Screen API in the actual IWE world, with resolution callbacks
only after stable geometry; all LOD and normal simulation remain active.


`iwe-supported-native-api-gameplay-roundtrip-01` bypassed the coordinator for the
mode request and called the installed supported Screen.SetResolution API directly.
It retained IWE terrain, native chunks and normal simulation. Before transition,
menu/loading backgrounds were closed, 129 native meshes were present and the God
buff was confirmed; a separate pre-transition frame was captured. The window
reached genuine 3840x2160 fullscreen on the correct monitor, with zero X11 frame
extents, then crashed (native exit 255, 70.512 seconds). Therefore the coordinator's
Motif decoration manipulation is not a sufficient explanation either. This
isolation remains test-only; a universally unsupported fullscreen mode is not an
established conclusion. Stable visible fullscreen gameplay remains unvalidated.


## Systematic native failure matrix, 2026-11-16 continued

The comparison uses the same marked disposable diagnostic client, copied baseline
preferences, Unity2022.3.62f2, RADV26.1.5-1, Radeon7900XTX ICD and XWayland session.
No presentation, submit-thread, graphics-jobs or compositor overrides are enabled.
Runtime-change cases start at1280x720 and request3840x2160 FullScreenWindow; direct
cases request3840x2160 FullScreenWindow at startup. These are intentionally
separate categories. Vanilla menu tests cannot be called identical-world tests:
Vanilla cannot join the IWE-authoritative infinite-world server without its mod.
IWE and IWE-no-LOD cases use the identical server, seed, saved test player and scene.
No original world saves or the working OpenGL profile are changed.

`iwe-no-lod` uses existing debug overrides IWE_LOD_DEBUG_OVERRIDES=1 and
IWE_PROCEDURAL_LOD=0 before mod initialization; it does not instantiate the custom
procedural terrain/object renderer. Native chunks, worldgen, multiplayer, normal
simulation and the existing Vanilla distant renderer remain. This is component
isolation, never a production workaround or performance acceptance configuration.

| Case | Start / operation | Actual result |
| --- | --- | --- |
| matrix-no-lod-transition-native-stack-01 | IWE without custom LOD, Windowed to FullScreenWindow in real world | Native SIGSEGV with same RADV/Unity stack; 70.436s; original catcher did not stop before Mono |
| matrix-no-lod-direct-native-stack-01 | IWE without custom LOD, direct FullScreenWindow | Reached real world, 3840x2160, native meshes129/God buff; subsequently failed at82.332s; user reports Alt-Tab, so focus-loss-confounded, not stable acceptance |
| matrix-full-direct-native-fault-02 | Complete IWE, direct FullScreenWindow | Startup heartbeat stopped before menu; watchdog interrupted at30s and captured thread backtraces; DRM timeline wait in Unity graphics worker |
| matrix-full-transition-native-fault-02 | Complete IWE, Windowed to FullScreenWindow in real world | Original native fault captured at72.232s, before Mono; not a successful exit despite debugger exit0 |

Native fault evidence: `matrix-full-transition-native-fault-02/native-debugger.log`
records Vulkan Submission thread82 at libvulkan_radeon.so PC0x7fff19ddee3e,
ELF-relative offset0x1dee3e. Register r13=0; instruction
`add 0x60(%r13),%r12` dereferences address0x60. Callers are RADV offsets0x1e35f2,
0x1e157f followed by UnityPlayer calls. Registers, instructions, loaded mappings
and157 thread backtraces are preserved. This is distinct from deliberate Mono JIT
null-check SIGSEGVs, which the corrected debugger driver passes through.

The direct-start hang's UnityGfxDeviceWorker waits in libdrm
`drmSyncobjTimelineWait` through RADV while the main thread waits in Unity.
No claim that all direct starts fail: the focus-confounded no-LOD direct case
reached gameplay. Failure occurrence depends on lifecycle/timing; a short-lived
window is not fullscreen acceptance.

The installed RADV build ID is3aed80729620106e9a3f9af523f0c73a37399eb0.
The exact debuginfo GET endpoint returned404; a preceding HEAD returned400.
No debugging package or driver was installed and no global configuration changed.
Source function names and ownership of the null object remain unproven; do not
attribute the fault solely to the driver from the faulting library name.

The user reported gameplay continuing until Alt-Tab during the direct no-LOD
comparison. Its interpretation artifact explicitly records this confound.
The test probe now subscribes to Unity Application.focusChanged, supported by the
installed CoreModule, to log focus events immediately rather than only at1Hz.
The normal windowed path is retained. No experimental workaround is promoted.
Development-only diagnostic safety tests:6 passed. PP13 remains a release blocker.


### Renderpass API attribution and updated matrix status

The direct Vanilla control `matrix-vanilla-direct-native-fault-02` also hung at
InitializeOrResetSwapChain before menu/mod heartbeat. Its105.544-second bounded
run was interrupted at the hard deadline and native thread backtraces were saved.
The graphics worker again waits in DRM timeline synchronization. By contrast,
the previously completed Vanilla menu runtime roundtrip exited0 after92.247s.
This separates direct initialization failure from a later renderpass failure.

The development-only API-address map recorded, for the exact installed RADV:
module base0x7fff19800000; vkCmdEndRenderPass0x7fff199e1540 (ELF0x1e1540);
vkCmdEndRenderPass2KHR0x7fff199e35b0 (ELF0x1e35b0).
Disassembly at these offsets matches the native crash's caller return addresses
0x1e157f and0x1e35f2. The captured failure therefore occurs under Unity's
vkCmdEndRenderPass -> vkCmdEndRenderPass2KHR chain, in an internal helper at
0x1dedf0+0x4e dereferencing a NULL pointer. The API attribution does not require
inventing a source function name for the stripped helper. A specific invalid
Vulkan call sequence versus driver internal state corruption remains unproven.
Do not skip EndRenderPass or install a native interceptor as an alleged fix.

The address-map case `matrix-no-lod-transition-api-map-02` itself is incomplete:
its supervisor terminated with143 before writing a result. Focus false was also
observed. It is not another successful or failed mode-transition result. Its
startup API address evidence remains usable; an exact-case orphan recovery
interrupted GDB, saved all-thread stacks and ended only that diagnostic inferior.
The private staging boot.config was backed up and its original symlink restored
only after byte equality with the original was checked; Steam config was never
written. Future SIGTERM/SIGINT now requests controlled supervisor shutdown instead
of leaving an unbounded diagnostic child. Recovery refuses a live supervisor or
an unrelated process. No active game server was stopped.

Artifacts: artifacts/analysis/pp13/native-fault-summary.json and
artifacts/analysis/pp13/vulkan-diagnosis-matrix.json, plus immutable per-case logs.
Latest regression checks: diagnostic safety6/6; launcher graphics12/12;
production separation policy10/10. No production rendering workaround or new
exclusive mode was added. Normal Vulkan Windowed and known OpenGL settings remain.

Remaining release blocker: dependable direct FullScreenWindow initialization,
mode changes in real gameplay, Alt-Tab/resume, multiple cycles and restart
persistence are not validated. The short no-LOD fullscreen gameplay interval
before the user-reported Alt-Tab is explicitly not release acceptance. PP13 is
not complete and no newly fixed fullscreen release package is claimed.


## Validation Layers, alternative implementation and WSI diagnosis

### Private dependencies and GPU verification

No system package or driver was installed. The cached
amdvlk-2024.Q4.2-1-x86_64.pkg.tar.zst was extracted only into
artifacts/analysis/pp13/native-dependencies/amdvlk. Its private ICD uses an absolute
path to that copied library. RADV26.1.5-arch1.1 remains installed and remains the
normal selection. AMDVLK reports API1.3.301 and driver2024.Q4.2(LLPC).

The SteamVR-supplied Khronos Validation library was copied into a private sibling
folder. Its exported vkEnumerateInstanceLayerProperties reports API1.3.285,
implementation1. The initial generated manifest used an integer implementation
version and was rejected by the loader; backend-inventory-01 is not successful
validation evidence. The corrected string-valued manifest loads correctly in
backend-inventory-02. Actual game logs confirm insertion of both instance and
device validation layers. Validation settings and logs are per-case files; no
normal launcher receives these variables. No GPU-assisted shader rewriting was
enabled. Vulkaninfo's modern video-extension warnings from the older layer are
not attributed to the game.

Both RADV and AMDVLK enumerate the same GPU0: vendor1002/device744c, RX7900XTX,
deviceUUID00000000-2d00-0000-0000-000000000000. Host PCI inventory locates it at
2d:00.0. There is no evidence that these comparisons accidentally use a second GPU.
This only establishes the devices exposed during this session, not every historic
hardware configuration.

### Failure A: native renderpass crash

`validation-core-radv-transition-01` reproduced the real-world FullScreenWindow
transition failure at72.613 seconds with the private validation layer active.
Before the original RADV fault, validation recorded:

- VUID-vkAcquireNextImageKHR-surface-07783: an infinite-timeout acquire is attempted
  without guaranteed forward progress. The reported chain has3 images and
  minImageCount3, with an image already acquired.
- VUID-vkCmdEndRenderPass-renderpass: vkCmdEndRenderPass is issued when its command
  buffer has no active renderpass.

The native fault is again captured before Mono handling, at RADV ELF offset
0x1dee3e, r13=0. Dynamic API mapping attributes its callers to vkCmdEndRenderPass
and vkCmdEndRenderPass2KHR. This is positive evidence of an invalid client API
state, not merely a valid Vulkan call crashing inside a driver. It does not yet
establish the first source-level lifetime error or prove that the preceding
acquire error causes the EndRenderPass error. No command is skipped or intercepted
as a supposed fix.

The requirements are documented in the official
[vkAcquireNextImageKHR reference](https://docs.vulkan.org/refpages/latest/refpages/source/vkAcquireNextImageKHR.html)
and [vkCmdEndRenderPass reference](https://docs.vulkan.org/refpages/latest/refpages/source/vkCmdEndRenderPass.html).
Layer settings follow the matching
[Khronos1.3.285 settings source](https://raw.githubusercontent.com/KhronosGroup/Vulkan-ValidationLayers/v1.3.285/layers/vk_layer_settings.txt).

### Failure B: direct-start wait

Direct startup is kept separate from mode switching. The validation-enabled
Vanilla direct-start control reached the menu and exited normally in62.541s;
this is not a reliable fix because instrumentation changes timing and earlier
unmodified controls hung. The SDL-Wayland startup probes instead hang before
menu readiness and report the acquire-progress VUID. One such report has4 images,
minImageCount3, then attempts additional infinite-timeout acquires after2 and3
images are already acquired. The graphics worker's DRM timeline wait and main
thread backtraces are retained. No permanently stuck client is left running.

`native-wayland-surface-proof-02` confirms actual successful
vkCreateWaylandSurfaceKHR, result0; this is not merely renaming XDG_SESSION_TYPE.
DISPLAY was removed only from that child process, SDL_VIDEODRIVER=wayland set,
and the compiled SDL backend was used. Its75.537s bounded run required watchdog
interruption. The initial native Wayland monitor selection differs from XWayland
and first chooses a portrait output, limiting identical-condition interpretation.
This is backend isolation, not certification of native Wayland release support.
The active desktop remains GNOME Wayland. A separate pure X11 login session is
not available without disturbing the user's session and was not simulated.

The official [SDL video-driver selection](https://wiki.libsdl.org/SDL2/SDL_HINT_VIDEODRIVER)
describes this per-process diagnostic selection. Unity's related
[UUM-95780 resize issue](https://issuetracker.unity.com/issues/3266/silent-crash-when-the-player-window-is-resized)
records an AMD/Wayland/Linux Vulkan resize regression in2022.3, with2022.3 marked
Won't Fix. Its similarity is context only; identity with this game's fault is not
proven. No UnityPlayer binary was replaced.

### Alternative implementation and rejected hypothesis

| Test | Result and scope |
| --- | --- |
| amdvlk-validation-transition-01 | Actual3840x2160 world, Windowed->FullScreenWindow->Windowed, normal exit157.569s; neither target VUID reported |
| amdvlk-direct-uninstrumented-01 | Invalid world test: server offline; menu-only exit142.080s. Name means no GDB/GPU validation, not absence of the heartbeat probe |
| amdvlk-direct-no-validation-retry-02 | Same server restored; direct FullScreenWindow actual4K world, no GDB/validation, normal exit144.136s; user confirmed gameplay and Alt-Tab/return |
| amdvlk-saved-preferences-restart-03 | No screen mode/resolution CLI flags; saved3840x2160 FullScreenWindow restored, actual world rendered, return to1280x720 Windowed succeeded; normal exit144.035s |
| radv-min-images-2-validation-transition-01 | Rejected: private per-process min-image-count option causes UnityPlayer native fault before menu at2.516s; acquire-progress errors remain |

The minimum-image option was an evidence-driven hypothesis based on the acquire
warning and a real installed Mesa option, not a production workaround. It was
removed from normal test settings and never entered normal launcher defaults.
AMDVLK is a positive bounded compatibility comparison; it does not establish a
long-duration guarantee or repair the installed RADV path. Native preference
restart was tested through the diagnostic launcher, not a blanket acceptance of
every normal launcher's sidecar restoration path.

All comparisons retain the same immutable features-disabled world profile,
seed414141. Custom terrain LOD is active in complete-IWE runs; one successful
sample has97 refined tiles, no measured missing view meshes and no parent/child
overlap. Because this world profile disables generated settlements and static
object features, these runs do not certify building/horizon-vegetation workloads.
No generator flags were changed to create content or bypass compatibility.
No FPS/driver performance superiority is inferred from these lifecycle tests.

### Connection interruption and recovery

The latest Could not retrieve server information was a real connection refusal:
TCP/UDP26910 had no listener. The prior native server log records clean shutdown,
SESSION_SAVED and world cleanup at03:51:26 local server time. The initiating cause
of that earlier shutdown was not established; it is not called a Vulkan crash.
The exact same isolated world was restarted through the complete release launcher.
WORLD_MANAGER_INITIALIZED and SESSION_READY restoredRun2/currentRun3, with
nativeChunksUntouched=true, were verified; TCP and UDP26910 reopened. The next
AMDVLK client joined successfully. No world was recreated or save replaced.

The diagnostic driver now refuses an autojoin launch before mutating the client
root when its configured isolated server port is unavailable. It derives the
port from that server's configuration, records a connection failure separately
from graphics success, and handles authority loss through controlled shutdown.
The server is left available for the user. No production multiplayer protocol
was changed.

### Remaining limits and artifacts

Exact installed RADV source-level debuginfo remains unavailable from the previously
queried Build-ID endpoint. The native/API-attributed stacks, register dumps and
validation object types are preserved; symbols from a different binary are not
substituted. Pure X11 desktop comparison, secondary-monitor validation, extended
stress tests and a correct normal RADV fullscreen path remain outstanding.

Detailed hypothesis/results export:
artifacts/analysis/pp13/vulkan-validation-hypotheses.json.
Raw logs/screenshots remain under the isolated client's logs/CASE directories.
The manually confirmed Alt-Tab observation has a separate provenance file in the
successful no-validation AMDVLK case. These dependencies and diagnostic mods are
not added to any regular client/server package. No new fixed release ZIP is
claimed. PP13 remains open despite the working bounded AMDVLK alternative.


### Additional synchronization-validation pass

`validation-sync-radv-transition-02` explicitly enables synchronization validation
in the loaded1.3.285 Khronos layer. It reproduces the original RADV transition
fault in83.089s after genuine world readiness. Both target VUIDs remain present.
It additionally emits READ_AFTER_WRITE, WRITE_AFTER_READ and WRITE_AFTER_WRITE
hazards, including buffer-transfer/vertex-input ordering and present-image layout
transitions. These are validation observations, not yet source-attributed failures.

Three further CopyImage VUIDs describe a512x512 same-image, same-subresource copy:
VUID-vkCmdCopyImage-pRegions-00124 (overlapping regions),
VUID-vkCmdCopyImage-srcImage-09460 (incompatible layouts for same subresource), and
VUID-vkCmdCopyImage-srcImageLayout-00128 (tracked source-layout mismatch).
The emitting operation's native/managed caller has not been established. It is
not called an IWE texture-copy bug solely because IWE also uses texture copying.
No terrain material or the existing low-texture-quality copy fix was changed.

The1.8MB synchronization log is a development-only diagnostic artifact and is not
used for FPS comparison. Repeated emitted messages are counted in the hypothesis
export; counts are not fabricated unique defect counts. This pass neither repairs
nor conclusively explains every hazard. The strongest direct crash evidence
remains EndRenderPass outside an active renderpass before the same RADV NULL fault.

Final checks for this diagnostic iteration:10 diagnostic safety tests,12 graphics
launcher tests and10 production-separation tests (32 total). No regular release
package or selected-world runtime was replaced. The known OpenGL client remains
untouched. PP13 stays open on the default RADV path, despite the positive private
AMDVLK fullscreen, focus-return and native saved-preference restart comparisons.


## AMDVLK default integration — 2026-11-16

Status: the default-backend implementation and fresh public-client gameplay tests
are implemented. PP13 is **not declared fully complete**: the bounded tests below
are not an hours-long reliability proof, all-monitor acceptance, or a full PP12
frame-time regression campaign. The underlying Unity/RADV native faults remain
unrepaired; AMDVLK is an explicitly selected alternative runtime, not a claimed
Mesa or Unity source fix.

### Runtime policy, provenance and installation

Normal Vulkan launches now select AMDVLK 2024.Q4.2 (API 1.3.301), exclusively in
the child process. `tools/vulkan_backend.py` is shared by the public client,
fixed-release test launcher and dashboard-selected client launcher. Both
VK_DRIVER_FILES and the older VK_ICD_FILENAMES point to the SAME private ICD;
inherited additional-driver paths are removed from this child environment.
OpenGL does not invoke the Vulkan selector. An explicit development invocation
`IWE_VULKAN_BACKEND=radv bash tools/run-selected-world.sh client vulkan` retains
RADV diagnosis without writing this choice into preferences.

The analysis-directory runtime is not a normal-launch dependency. The versioned
private location is `runtime/IWE.Vulkan/amdvlk-2024.Q4.2-linux-x86_64` within the
client, or the repository's `artifacts/runtime-backends` store for host launchers.
The ICD library reference is relative: `./amdvlk64.so`. ELF64/x86_64, the pinned
library checksum, manifest/API, license, loader initialization, driver identity
and GPU availability are verified before starting Unity. A timeout, damaged file,
wrong driver or missing dependency fails visibly; there is no RADV fallback.
A separate loader probe reports real VkPhysicalDevice driver properties; the
launcher additionally observes the mapped AMDVLK library and Unity's actual
Vulkan API/device log. This is stronger evidence than environment variables alone.

The ZIP ships the pinned specification, MIT notice and private installer, **not a
distro-specific driver binary**. No server Mods contain GPU drivers. The installer
extracts only the library and license from this exact user-supplied package:

- `amdvlk-2024.Q4.2-1-x86_64.pkg.tar.zst`
- archive SHA256 `373b7a7100d87b00d1557dc136d4024f020a8ba51aba55ffdaf1d1cb61018c80`
- library SHA256 `c721dc45c218d3e7f38163698adeff4b2456c4ce3e7b1743fd3a7bdce31e51e6`

It checks dependencies with ldd and atomically publishes the private directory.
The existing pinned pacman download cache is accepted as an input, without using
pacman or changing packages. A new machine must supply the matching archive;
there is no claim of an independently verified automatic download mirror.
An existing damaged runtime requires explicit repair with a retained backup and
no active affected client. Original Steam installs and global driver directories
are refused as installation destinations. No system ICD, driver, Steam setting,
world fingerprint, server profile or selected-world pointer is changed.

Upstream provenance: [AMDVLK release](https://github.com/GPUOpen-Drivers/AMDVLK/releases/tag/v-2024.Q4.2)
and [MIT license](https://github.com/GPUOpen-Drivers/AMDVLK/blob/dev/LICENSE.txt).
The notice permits redistribution with its conditions. This release chooses a
private user-supplied installation because of platform-specific native dependencies;
it does not claim a legal audit of every statically linked dependency.

### Graphics preference authority

Ordinary starts use Unity's existing private XDG PlayerPrefs, with the existing
UserDataFolder. No ordinary width, height, fullscreen, VSync or FPS-limit flags
are added. The IWE display sidecar and old pending-transition marker are retained
but do not override Unity's saved startup mode. Old forced 720p/windowed fallback
and window-size clamping were removed. Redundant same-size/same-mode transition
requests are acknowledged without recreating the surface. A transition timeout
is logged instead of silently resetting the user's resolution. Existing profiles
and PlayerPrefs are preserved. Concurrent clients sharing a mutable root are
refused. Explicit benchmark overrides remain test-only and restore runtime VSync
and targetFrameRate before normal quit; no probe is shipped.

### Fresh installation and native gameplay evidence

First integrated ZIP build: `25fb44d4c3910234e9f8b8db`, source snapshot
`artifacts/releases/client/20261116T035254Z-0f4c117a/source`.
A new full-feature pair `pp13-amdvlk-01` was bootstrapped (43.46 seconds), with
seed 414141 and world ID `aecdc825-32e1-4b59-94a7-d1599e871f7e`.
This is a new world; old saves and the selected world were not replaced.

A genuinely fresh public-client preparation was tested at
`artifacts/integration/pp13-vulkan-diagnosis-release-01-client`.
Before adding explicitly isolated test helpers, its audit found only Harmony,
InfiniteWorldEngine and ZZ_InfiniteWorldTerrain. The public launcher installed
AMDVLK under that client's own runtime, not under the analysis directory. For
preference-conflict testing, its sidecar deliberately said 1280x720 windowed while
Unity prefs said 3840x2160 FullScreenWindow. Actual startup used the saved 4K
FullScreenWindow, without screen arguments. The actual AMDVLK driver ID was 2,
AMD_OPEN_SOURCE, driverInfo `2024.Q4.2 (LLPC)`, GPU RX 7900 XTX. Unity logs and
/proc library mappings confirmed the client used the installed private runtime.

Native case `public-release-default-amdvlk-stress-02` reached the real world,
ran 370.172 seconds and exited normally. Native player physics and AI remained
active; the player received the native God buff. The player moved from
(-1433,82,-1785) to (-1308,94,-1803), with terrain, buildings and roughly 2508 tree
proxies represented. Recorded view-missing and parent/child-overlap counters were
zero. This is a bounded six-minute session, not a long-duration guarantee.
Screenshots/logs remain in the named case directory. The first attempt (-01)
failed in the diagnostic controller before client launch and was corrected.

OpenGL control -03 reached the world and exited normally but had insufficient
post-readiness time for a useful performance sample. Case -04 demonstrated why
VSync/focus must be controlled before comparing APIs. Neither is presented as a
valid performance comparison. OpenGL's existing known-good installation was not
modified.

### Controlled 4K frame comparison

Both final short measurements used the same full-feature world/server, normal
simulation, player (-1308,94,-1803), camera forward approximately
(0.8032075,0,0.5956993), 3840x2160 FullScreenWindow, no unfocused sample intervals,
and explicit isolated benchmark-only VSync=0/targetFrameRate=-1. Camera rotation
was held constant; simulation was not frozen. Previous VSync=1 was restored.

| Case | Focused samples | Average FPS | P95 ms | P99 ms | 1% low FPS | Max ms |
|---|---:|---:|---:|---:|---:|---:|
| public-opengl-4k-uncapped-05 | 5236 | 101.686 | 11.045 | 29.230 | 20.520 | 209.138 |
| public-amdvlk-4k-uncapped-06 | 4636 | 92.190 | 12.005 | 30.917 | 19.787 | 266.880 |

These are UnityUpdate cadence measurements, **not physical presentation timing**.
AMDVLK averaged approximately 9.34% fewer FPS in this single roughly 51-second
sample; this integration makes no Vulkan-is-faster claim. GPU timestamps and
true presented-frame percentiles were not measured. Background-focus one-second
intervals made the earlier stress sample unsuitable for performance comparison;
its low raw average is not attributed to the driver. More repeated cold/warm,
city/travel and sustained measurements are still needed.

### Automated coverage and release separation

12 backend tests, 12 graphics-launch tests, 3 selected-world tests, 10 native-test
safety tests and 10 production-separation tests passed (47 total). The package
suite now has 14 checks, including forbidden test assemblies/mods, changed backend
specification despite repaired checksums, missing license and undeclared native
libraries. Test-only autojoin, frame sampling, camera controls and VSync override
are confined to benchmark-marked test roots and excluded from production ZIPs.
The selected-world client route validates its original compatible source pair
and runs that source's prepare-live step before the shared host launcher; it
never installs new mod DLLs implicitly. See CLIENT_INSTALLATION.md for the explicit
compatible-copy/update workflow. Server and selected-world identity remain unchanged.


### Final package, mode cycling and remaining acceptance

Final ZIP:
`artifacts/releases/client/20261116T044342Z-69ce8ae2/IWE-Client-v0.1.0-b10-linux-25fb44d4c3910234e9f8b8db.zip`.
The production assembly build remains 25fb44d4c3910234e9f8b8db; the second snapshot
adds the final launcher safeguards, installer guard and package tests. The clean
fresh-package preparation at `artifacts/integration/pp13-amdvlk-fresh-package-02-client`
completed using this ZIP's public launcher and installed AMDVLK privately.
`final-fresh-package-audit.json` confirms exactly the three normal Mods, no benchmark
marker, and the private ICD. This preparation-only check is not called a native
world-rendering test.

`fixed-launcher-amdvlk-mode-cycle-01` ran the actual fixed-release launcher with
its first integrated ZIP pinned, no resolution/backend overrides. It reached the
real native world, then completed five alternating requests between 2560x1440
Windowed and 3840x2160 FullScreenWindow, with continuing rendered-frame counters.
It quit normally after 216.391 seconds. Its final saved state was 2560x1440 Windowed.
The next normal start (`fixed-launcher-amdvlk-saved-window-restart-02`) correctly
restored that state. However its autojoin controller did not reach a world; the
run was manually ended after 170.088 seconds and **is not a successful rejoin or
fullscreen-return acceptance test**. It was not a GPU crash or watchdog timeout.
No failure in this automation is silently converted into a release success.
Earlier public-client cases independently demonstrated repeated world joins with
AMDVLK and saved 4K FullScreenWindow. Earlier user-confirmed Alt-Tab evidence
remains valid for the older private-backend build; the new cycle's focus-state
logs are not presented as proof that physical Alt-Tab was exercised.

Additional checks: 4 installer-safety tests; 383 generation assertions; 55,596
coherent terrain/biome/LOD/cache/identity assertions; 7,012 radial-boundary geometry
checks; 33 session/handshake-codec assertions; 3 build-identity checks. The separate
version-compatibility Python suite passed 2 tests and skipped 5 prerequisites;
skips are not counted as executed tests. `git diff --check` was clean.

The stopped new test pair was copied, with strict compiled generator identity
checks, into the final snapshot using `clone-compatible-release-test.py`.
Original roots remain untouched backups. New roots retain the same UUID, source
markers, saves and PlayerPrefs; benchmark Mods and IWE/Diagnostics are excluded.
The copied client's benchmark-enable marker was renamed to a retained-origin
record, so it is not enabled for benchmarking. Server runtime has no AMDVLK files.
The selected-world preflight also passed against the unchanged old selected
build fb0880ac453bb94ecc8a15ee. No selected-world DLL update was performed.

Ordinary selected-world commands (use the saved matching runtime, not an automatic
mod update):

```bash
bash tools/run-selected-world.sh server
bash tools/run-selected-world.sh client vulkan
bash tools/run-selected-world.sh client opengl
bash tools/run-selected-world.sh dashboard
```

The host private backend store has been prepared, so Vulkan on this machine needs
no extra driver environment variables. On a fresh machine use the pinned private
installer documented in CLIENT_INSTALLATION.md. Missing AMDVLK fails explicitly.

Final isolated candidate commands (latest.json points at the ZIP above):

```bash
bash tools/run-client-release-test.sh server pp13-amdvlk-01
bash tools/run-client-release-test.sh client pp13-amdvlk-01 vulkan
bash tools/run-client-release-test.sh client pp13-amdvlk-01 opengl
```

This candidate intentionally uses **game port 26920** and telnet 26923 to avoid
conflicting with the preserved older server on 26910. Connect to 127.0.0.1:26920.
Do not run both renderer clients concurrently against the same client profile.
The dashboard-selected production world still uses its own original configuration.

Remaining: sustained multi-monitor/Alt-Tab and vehicle-travel stress of the final
package, a fully repeatable paired-client autojoin/restart matrix, repeated API
performance samples, and the remaining general PP13 visual acceptance. The
six-minute session and repeated successful native mode changes support the new
backend policy but do not justify declaring the entire milestone complete.


Final candidate restart follow-up: the new clean server reached
WORLD_MANAGER_INITIALIZED and SESSION_READY (restoredRun=2, currentRun=3).
The final public launcher again selected the client-local AMDVLK, observed its
mapped library and restored 3840x2160 FullScreenWindow. The automation again
remained at the menu before sending its direct-connect button action; this is
not counted as a world rejoin. The controlled client was quit through its normal
test-only quit request, not allowed to hang indefinitely. Further autojoin UI
state diagnosis remains separate from the demonstrated backend selection and
preference persistence. No new native Vulkan fault was observed in these runs.

Actual dynamic dependencies of the pinned library on this machine resolved to
libz.so.1, libzstd.so.1, libm.so.6, libc.so.6 and the x86_64 ELF loader. The Vulkan
loader is separately required by the probe and Unity. A successful preparation
is not a claim that this old distro package runs on every Linux distribution.
