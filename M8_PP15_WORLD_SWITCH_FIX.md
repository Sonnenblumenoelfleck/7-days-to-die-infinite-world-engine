# PP15: Dashboard world selection, restart and terminal binding

## Cause and implementation

Baseline: clean commit `3656d86`. The old restart captured only the currently
active world and passed that same object to `_start_world`. It never consulted
`selected.json`. The old implementation also verified slots against A's config
rather than B's, retained A's Bridge state until the next snapshot, and assumed
all pinned launchers exposed native readiness through the same outer log.

The restart now captures source A and the selected destination B separately.
`Worlds.restart_target` resolves the selected ID through discovered compatible
worlds, ignoring saved arbitrary paths. No missing/incompatible destination falls
back to A. `preflight_target` verifies B's pinned launcher, both package manifests,
profiles, source raster oracle, and GameWorld/GameName before stopping A. Readonly
validation runs in its own bounded process group; timeout does not signal A.

A's native save must acknowledge `World saved`; native shutdown, exact PID/start
identity, actual process exit and port release are awaited. B starts in its own
pinned source/working directory with its own root, peer runtime and config. There
is no implicit migration, runtime update or fallback to A after a failed B start.
Readiness requires both native markers, a fresh signed new instance, expected
world ID and world/save name, target runtime ownership, actual startup build ID
and the configured target slot count. Linux processes with an already-cleared
cmdline during exit are terminal, not misidentified live servers.

Pending playerslots apply to the selected next-start world. The active count
continues to come from A's signed native snapshot. An equal slot count does not
hide a pending world change. UI shows active world and next-start world separately.

## Terminal and race protection

Bridge rebinding clears old snapshots, keys, log rings, metrics and pending action
tracking before launching the replacement. Old offline destination snapshots are
not accepted as a new live instance. Delayed old snapshot reads and delayed
autodiscovery cannot overwrite the newly bound root.

Authenticated `/api/server/terminal` resolves `-logfile` from the verified running
PID's command line, restricts it to that runtime's logs, reads a bounded tail and
redacts sensitive authentication records. Responses carry world, instance and
build identity. The browser discards rows that do not match current status and
shows restart errors. Requests are stateless; there is no old open file stream
to retain across a switch. Existing `/api/logs` remains the IWE diagnostic API.
Historical launcher layouts are supported by reading the real native logfile for
readiness rather than relying on launcher stdout.

## Native integration evidence

`artifacts/analysis/pp15/world-switch-03/result.json`: passed A→B→A and same-world
restart with slot change. Both native profiles and builds were actually used:

| | A | B |
|---|---|---|
| World ID | f89e48ab-a987-4aba-badd-c52cdb5cf1b1 | 4ca0ec6e-e8d0-4cf1-983a-daa5e5a6699e |
| World/save | IWE_World_001/IWE_c1e347c2d2cd4b21 | IWE_World_001/IWE_2748a7e20a6e5f47 |
| Software build | daf8511fc1253c898c64db6e | c0df8e488a16a8a9cd7fa5a7 |
| Server/Telnet ports | 26970/26973 | 26960/26963 |
| Profile prefix | c1e347c2d2cd4b21 | 2748a7e20a6e5f47 |

A remained active while B was selected/validated. B started with its separately
configured 12 slots. Returning to A restored its 8 slots; a same-world restart
then confirmed 16 active slots. Terminal and status instance/world/build matched.
Both services and the test Dashboard were saved/stopped normally after the run.

The first preparation fixture expected a server-only proof in a client directory;
no server started in that attempt. Further retained repro runs found (a) the old
launcher log-path mismatch, (b) a test wait wrongly treating expected A exit as a
failure, and (c) the real empty-cmdline process-exit race. These failed runs are
retained and are not called passes. Post-cleanup reports account for any service
that outlived a failed test driver.

The connected-player regression also passed in `world-switch-06/result.json`: A→B→A,
then same-world restart with 16 slots. A real Steam client was connected before the
first switch, with normal simulation/LOD and native God buff confirmed after rejoin.
Visible 3D/HUD was inspected in `world-switch-06/protected-player.png` before granting
the explicit test gate. This is not an FPS benchmark or acceptance of existing
PP14 terrain/road geometry artifacts. Both server cleanup records confirm stopped.
The Dashboard closed normally, the isolated Steam client exited, and the test
helper was parked outside Mods. Final TCP/UDP checks found ports 8081, 8083,
26960–26963 and 26970–26973 free; no native game/server or Mono process remained.
All 12 copied identity/profile files remained byte-identical to their source.
Production contamination checks passed (10 policy tests, 6 client assemblies).

## Automated checks and limits

Dashboard suite currently 60 tests: selection/destination failure, target slots,
occupied destination ports, process-exit race, authentication/CSRF and Bridge
rebind races. JavaScriptCore syntax passes. Selected-world launcher checks 3,
startup isolation 5, native-view UI 2 and radial geometry 7012 checks pass.
No new client/server package or worldgen fingerprint is needed for this host-side
Dashboard fix. Existing release ZIPs and source saves are preserved.

Native chunk view range remains the reviewed 4–12 observer units. No unsupported
larger range is advertised. The user-mentioned square-coverage requirement needs
clarification against the prior horizontal-radius contract; no arbitrary switch
to square distance or distance multiplier was made. Cold/warm loading performance
has not been reaccepted or claimed improved by this server-management fix. These
additional PP15 topics remain open rather than being silently marked complete.

The normal Dashboard must be restarted from the updated source to load the Python
changes. `run-selected-world.sh` still starts the selected world's matching pinned
runtime; it never silently installs new binaries. All task test services were
saved and gracefully stopped, with process/port verification, before task handoff.

Reproduction (requires the retained marked source pair `pp15-switch-05-a/b`,
free test ports and the existing authenticated native test prerequisites):
`python3 tools/test-pp15-world-switch-native.py --detach --run-id UNIQUE`.
Use a new ID; existing roots/evidence are refused. `--with-player` additionally
waits for the isolated player, confirmed God buff and explicit inspected-frame
gate. This helper remains in tools/, outside all distributable packages.
