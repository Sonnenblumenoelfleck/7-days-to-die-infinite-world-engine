# Playable Preview 15 — Dashboard and Multiplayer

Status: core PP15 functions implemented; Linux/OpenGL one-client acceptance passed. PP14's
unaccepted gameplay checks remain open; no new worldgen algorithm was added.

## Baseline and scope

Started at clean commit `bc41cf9` (PP14 bridge/LOD improvements). All historical
worlds and prepared packages are preserved. Normal Dashboard on 8081 and its
selected world are not changed by the acceptance tests. Tests use a fresh copy
`pp15-dashboard-multiplayer-01`, exact original profile/world identity and
independent saves. Server test ports are 26970 / Telnet 26973; test Dashboard 8083.

## Horizontal scrolling

`app.js` replaced all content at each 500 ms poll; newly created `.panel`
containers consequently started at scrollLeft=0. `worlds.js` similarly rebuilt
the world list every five seconds. Synchronous scroll capture/restore now spans
necessary replacements, with separate states per tab. No delayed writer fights
subsequent user scroll. The server-management form mounts once and only its text
status changes, retaining active input. Worldgen controls already mount once.

Actual headless Firefox/Marionette test: a 650 px window, horizontal position
250 before and after multiple polls, restored across a tab switch; recreated
world-list panel retained 333; pending slot input retained 24 through polling.
`tools/test-dashboard-scroll-browser.py` uses its own Firefox profile and HTTP
fixture, not the normal Dashboard. Chromium is unavailable and is not claimed.

## Authenticated lifecycle

New `/api/server/settings`, `/api/server/slots`, `/api/server/restart` routes use
existing authentication, same-origin and CSRF checks. Only a confirmed, fixed
restart operation is accepted; no PIDs, commands or paths come from the request.

`lifecycle.py` binds the signed fresh native Bridge to a discovered compatible
runtime, exact world ID, same-user dedicated process, userdata path and PID start
time. The Telnet listener must belong to that PID. Commands are fixed localhost
`saveworld` and `shutdown` with the existing profile password. Native b10 IL
confirms "World saved" is printed after SaveWorld; shutdown waits for this text.
There is no force-kill fallback. The worker waits for actual process exit/ports,
then starts the captured world's pinned matching launcher, regardless of pending
world selection. UI states cover saving, stopping, exit/port wait, starting,
initializing, ready and failed. Duplicate controls and world selection during
restart are rejected. Player actions are blocked during the lifecycle operation.
Readiness requires fresh signed world_ready, a new instance, matching world,
WORLD_MANAGER_INITIALIZED, SESSION_READY and confirmed native slot count.
Timeouts preserve logs and report failure; they do not forcibly kill a server.

## Playerslots

Native parameter is `ServerMaxPlayerCount`. Active count comes from signed
`GamePrefs` telemetry, pending count from this runtime's XML. Atomic XML changes
have a unique byte-for-byte backup and preserve other property values. A runtime
settings sidecar records the intent; it is not a generator option or fingerprint.
The IWE administrative range is 1–64, not a claim of a hard engine maximum or
64-player performance acceptance. Native b10 IL also shows crossplay is disabled
by the engine above 8 players; the UI discloses this PC-mod-client constraint.
A runtime clone preserves config/sidecar; building a ZIP never edits that runtime.

## Mods-only client

Previously CoherentTerrainMod returned without launcher environment and required
an isolated test root. The new optional `ClientWorld` directory contains only
public canonical identity/coherent/advanced/infinite descriptors and the verified
radiation contract. `MultiplayerClientContext` validates these against the actual
compiled generator, then creates immutable, per-world cache metadata under game
user data. No synthetic test marker is used. Normal native ModManager loads the
mod, no launcher/extra install/game assembly replacement is needed. It does not
connect, accept EULA, spawn, teleport or enable God mode.

The client is explicitly server/world-bound. Existing software/build/protocol/
world-generator handshakes remain mandatory. This is not universal dynamic
negotiation of arbitrary historical worlds. Installing the matching server's
client package is required. Graphics settings and renderer selection stay with
the normal game. No GPU driver ships; Steam Vulkan does not automatically use
the private AMDVLK backend (the existing IWE launchers still do). Linux OpenGL is
the initial actual Steam-client acceptance renderer. Windows is unvalidated,
including the platform-specific shader bundles; installation-layout guidance is
not a Windows compatibility claim.

The three reviewed client bootstrap/lock-location edits are reconstructed only
for the historical generator-source hash by `pp15-generator-contract.py`, failing
closed on source drift. Actual build identity still hashes actual sources. Tests
prove reconstructed PP14 bytes are identical, a generation instruction change
changes the generation hash, and an unreviewed bootstrap edit is refused.
Thus generator `98cf302b7ac6ff8ef91cfdd33db95a9126ad0903e9f889bb3ec05bab6412131a`
and terrain `cee478cea4002778f7b191a78c5adad62fa00c448f81ddbcf99813666c580318`
remain intact, while PP15 software build is `daf8511fc1253c898c64db6e`.
No historical runtime is silently updated; both roles are prepared together.

## Packaging and commands

`bash tools/build-multiplayer-client.sh --server-root PATH_TO_MATCHING_SERVER`
builds production components and a versioned ZIP without overwriting artifacts.
For already built matching components, use `--package-only` first. Explicit file
allowlists, production assembly policy, source package manifests, role/build
checks, private-path rejection and ZIP checksums run during packaging. Server
config, saves, vanilla assemblies, drivers, test helpers and launchers are absent.
All ZIP timestamps/order are fixed; identical inputs produce identical contents.
SHA-256 sidecars accompany each archive.

Candidate (not yet a native-accepted release):
`artifacts/releases/IWE-Multiplayer-Client-v0.15.0-b10-daf8511fc1253c898c64db6e-20261117T040221Z.zip`.
Instructions: `docs/MULTIPLAYER_CLIENT_INSTALLATION.md` and archive INSTALLATION.md.

Normal selected-world commands remain unchanged:

```
bash tools/run-selected-world.sh server
bash tools/run-selected-world.sh dashboard
bash tools/run-selected-world.sh client vulkan
bash tools/run-selected-world.sh client opengl
```

These start the selected world's existing matching runtime, not the newest code.
The normal Dashboard source must be restarted deliberately to expose PP15 UI/API;
no running production Dashboard was replaced during tests.

## Acceptance evidence so far

- Production build/core/terrain packages compiled; four package policies passed.
- Dashboard Python tests: 49 passed (including auth/CSRF and lifecycle safeguards).
- JavaScriptCore syntax: app.js, worlds.js, scroll.js valid.
- Firefox real scroll/input test passed as described above.
- Production/generation contract checks: 4 passed.
- Multiplayer ZIP allowlist/tamper/contamination checks: 3 passed.
- Startup isolation: 5 passed; safe clone tests: 2 passed.
- Generation/planning/scheduler/SQLite regression: 383 assertions passed.
- New isolated native server `bootstrap-first`: exit 0, 55.05 s, no missing
  required markers, no IWE errors, no forced interruption. Offline startup proof
  only, not a network test.
- Actual `steam -applaunch 251570` startup uses original Steam executable, EAC off,
  native user-data Mods directory, isolated save/profile folder, no IWE launch
  environment, no size/fullscreen flags. OpenGL main menu visibly inspected at
  3840×2160 after 75 seconds without connecting. A separate test-only driver is
  installed exclusively in that marked test profile; it is absent from the ZIP.
- Real authenticated restart/slot test is running; network/world acceptance is
  not yet claimed. Artifacts: `artifacts/analysis/pp15/native-lifecycle-03/`.

## Remaining acceptance

Await actual save/shutdown/restart/16-slot proof; then explicit native UI connect
from Steam, strict handshake, visible 3D with closed menu/loading backgrounds and
native God buff, LOD/water/bridge/persistence and rejoin tests. A second independent
licensed client/account and Windows are not available. No simultaneous-two-client
or Windows success is claimed. Existing PP14 vehicle/visual acceptance gaps are
not closed by PP15 unit tests.

### Native lifecycle result

`native-lifecycle-04/result.json`: passed. Signed initial active slots 8, pending
16; fixed native save confirmed; old dedicated process exited normally; new
matching runtime reached both readiness markers and signed `world_ready`, active
slots 16 / pending 16, restartRequired=false. Saving-to-Ready took approximately
48.23 seconds (1794889250.055 → 1794889298.281). No foreign process or normal
Dashboard selection was touched. A restart journal survives Dashboard restarts;
interrupted workflows are reported as failed, never silently resumed as ready.

The first HTTP attempt reached a valid live server and persisted slots but
correctly refused its empty Telnet password under the initial stricter policy.
The finalized policy accepts that existing local console only after authenticated
Dashboard/CSRF, fresh signed Bridge, same-user PID/start-time and listener inode
verification. A configured Telnet password is used when present; no password or
listener configuration is changed. Disabled Telnet is still refused, with no
signal fallback. Unit tests cover failure preservation and interrupted journal.
Native command bytes and password never enter a public API request or ZIP.

### Steam first-world load limitation found during acceptance

The actual Steam client completed `HANDSHAKE_SERVER_VALIDATED`, server logged
`HANDSHAKE_ACCEPTED`. First createWorld then blocked the main thread for roughly
260.65 seconds, processing 53,508 coherent height reads; `lodTileRequests=0`
remained zero, so this is not proof that the legacy LOD tile getter caused it.
A native all-thread backtrace was retained; main frame was unsymbolized Mono JIT.
A later attempt to symbolize its IP found that the process had already exited.
The 900-second isolated test budget had mostly been spent waiting for the cold
server file oracle; when createWorld returned, the test driver requested quit.
No visible gameplay or God buff was confirmed in that first session. The normal
Mods startup and handshake are proven, but this run alone cannot release the ZIP.
A separate session (`pp15-steam-original-02.log`, `logs/pp15-session-02`) uses the
already ready server and its own bounded startup/gameplay budget. No LOD, AI,
worldgen or graphics component was removed to shorten loading.

### Final one-client Steam acceptance

Session 02 reached the actual 3840×2160 world with native chunks and active
terrain/vegetation LOD. Captured 3D frames were inspected, not inferred from logs:
`artifacts/analysis/pp15/steam-world-02.png` and
`artifacts/analysis/pp15/steam-rejoin-world-02.png`. Menu/loading backgrounds were
closed, native meshes present (151 first view / 129 after rejoin), normal player
and normal enemy simulation preserved. God buff was applied after each join
and its presence confirmed by the client (it was false after rejoin until applied).
Two successful client/server strict handshakes occurred. Native player X/Z were
-214/-294 before and after rejoin; Y settled from approximately 87.4 to 87.3.
This proves one-player persistence/rejoin, not a two-client or block-edit test.

The initial cold createWorld height-sampling delay remains documented, not fixed
by disabling any component. The second Steam session reused caches and reached
visible gameplay; terrain refinement progressed while screenshots were taken.
Existing PP14 refinement retries/revision churn remain observable. No sustained
FPS/60-FPS acceptance, fresh water/bridge driving acceptance or Windows support
is inferred from these frames.

Native evidence: `artifacts/analysis/pp15/multiplayer-acceptance.json`. Accepted
Linux/OpenGL, server-bound one-client artifact:
`artifacts/releases/IWE-Multiplayer-Client-v0.15.0-b10-daf8511fc1253c898c64db6e-20261117T044052Z.zip`
with adjacent `.zip.sha256`. The earlier 040221Z ZIP remains an explicitly
unaccepted candidate; use the 044052Z artifact. The internal ModInfo/protocol
version remains 0.1.0, while PP15's artifact milestone is 0.15.0; the exact software
build and generator/world identities are still enforced.

Rebuild the validated package explicitly (after producing matching packages):

```
bash tools/build-multiplayer-client.sh --package-only \
  --server-root artifacts/integration/pp15-dashboard-multiplayer-01-server \
  --acceptance-proof artifacts/analysis/pp15/multiplayer-acceptance.json
```

The package is for the matching PP15 server/world, not automatically for the
currently selected historical world. Start the current Dashboard explicitly with
`bash tools/start-dashboard.sh`, securely register/select the discovered
`pp15-dashboard-multiplayer-01-server` if desired, and use
`bash tools/run-selected-world.sh server` for that explicitly selected world.
No selection or existing runtime was silently updated. Joining friends install
the two Mod folders and use their ordinary Steam multiplayer menu; no IWE
launcher or driver installation is needed for this OpenGL-validated path.

### Session cleanup and production safety

At the user's request all three remaining verified IWE servers (old PP14 managed
57c233..., pp14-native-bridge-runtime-05 and the new PP15 test) were saved with
`saveworld` and shut down with native `shutdown`, with actual PID/start-time
exit verification and no force-kill fallback. Report:
`artifacts/analysis/pp15/session-cleanup-01.json`, passed. All game/Mono processes
used by the tests are gone; TCP/UDP server/Telnet ranges 26940–26943, 26960–26963,
26970–26973 and Dashboard ports 8081/8083 were checked free. Dashboard test HTTP
server closed normally. No browser/Steam daemon or unrelated application was stopped.

AGENTS.md now requires task-end service cleanup. The startup policy also parks
test Mods under native `userdata/Mods`, in addition to `runtime/Mods`, with
separate reversible indices. The isolated Steam driver has been parked; the
installed client Mod folders pass the production policy (6 assemblies). No test
driver remains in either active Mod path. Server settings can also be prepared
for an offline, explicitly selected compatible world; active slots remain unknown
until native telemetry arrives. An online identity mismatch never falls back to
editing a different selected world.

## Follow-up: selected-world restart correction (2026-11-18)

The former "captured current world regardless of pending selection" behavior was
incorrect for the next-start world selector. See `M8_PP15_WORLD_SWITCH_FIX.md` for
the fix, target preflight, process/terminal race handling, native A→B→A evidence,
playerslot destination semantics, and remaining PP15 view-distance/LOD/load-time
acceptance limits. This supersedes the earlier restart-target description.

Native Folgetest `artifacts/analysis/pp15/world-switch-06/result.json`: bestanden,
inklusive verbundenem God-geschütztem Normalspieler, A→B→A, separaten Builds/Ports,
Terminalidentität und anschließend 16 aktiven Slots. Beide Server und Dashboard
kontrolliert beendet, Client beendet, Testhelper außerhalb Mods geparkt. Ports frei.
60 Dashboardtests und 10 Produktionsrichtlinientests bestanden; 6 Clientassemblies
ohne Testkontamination. Details: `M8_PP15_WORLD_SWITCH_FIX.md`.

## Native 4–64 / square LOD continuation

The requested maximum is now 64, including native spawn negotiation, 67 manager
ring slots and conservative shared observer-budget admission. New server profiles
allow 64; existing server configs/world runtimes are preserved. Native64 on the
final matching build c0f63ff7ef58a869416f9b77 delivered 16,356 resident chunks and
15,348 active meshes, with 17,161 server chunks and a complete visual core radius
61 (max62; native halo retained). This is expensive: roughly 22 FPS in the 4K
probe scene, not stable-60 acceptance. Terrain/water clipping now uses four square
planes and the quadtree uses Chebyshev bounds. Exact 12-way yaw/pitch coverage tests
passed; planning hysteresis remains 64 blocks and is documented. No worldgen or
city algorithm was changed.

Normal original-Steam startup without test helpers remained in the main menu for
147 seconds, with no connection. Preference64 persisted across restart; afterward
the original user's pre-test PlayerPrefs were restored byte-for-byte. Production
server restart passed both native readiness markers. Full evidence, limits and
new matching launch commands: `M8_PP15_NATIVE_DISTANCE_SQUARE_LOD.md`.

New Mods-only client artifact:
`artifacts/releases/IWE-Multiplayer-Client-v0.15.0-b10-c0f63ff7ef58a869416f9b77-native64.zip`.
Linux/OpenGL single-client validated; Windows, two clients, new Vulkan64, vehicle
and new water/bridge visual acceptance remain open. PP15 is not universally closed.
