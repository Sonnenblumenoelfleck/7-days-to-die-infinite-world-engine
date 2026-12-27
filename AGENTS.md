# IWE development and benchmark policy

Preserve existing uncommitted work, saves and historical test artifacts.

Performance acceptance uses the normal in-world player with zombies and normal
simulation active. Protect the isolated test player using the game's authorized
God Mode/God buff. Do not substitute a spectator, disable AI, remove enemies, or
silently disable LOD/graphics effects to obtain an acceptance FPS result.

Explicitly labeled component-isolation diagnostics may temporarily omit a LOD
component. These are diagnostic results, not normal-gameplay performance claims.
Record actual camera pose, resolution, renderer, cache state and graphics settings.

Benchmark probes, test Harmony patches, synthetic worker-admission gates and
automatic test drivers belong only in explicitly marked isolated test environments.
They must not be included in distributable client or server packages, even disabled.
Keep development tools available in tools/. Run the production component policy
and package contamination tests for every release. Lightweight HUD diagnostics
and gameplay-first adaptive scheduling may remain in production.

Linux fullscreen work targets Unity's supported FullScreenMode.FullScreenWindow.
Do not add an ExclusiveFullScreen implementation on Linux. Experimental swapchain
and compositor switches are isolated diagnostics, never an accepted rendering fix
without visible 3D gameplay and correct restart/transition validation.

UI automation must wait for the actual initialized main menu before connecting.
A player object and resident native meshes do not prove visible gameplay: verify
that global menu/loading backgrounds are closed and inspect a captured 3D frame.
Reapply and confirm the native God buff after each rejoin; do not assume it persists.

At the end of a task, save and gracefully stop the IWE server and Dashboard
instances started or retained for that task. Do not leave test services running
or keep allocating new ports to work around accumulated instances. Verify process
exit and port release, preserve logs/saves, and report any cleanup failure. Do not
stop unrelated processes. Leave services running only if the user explicitly asks.

Build retention: keep only the latest distributable build after successful validation.
Run `python3 tools/prune-old-builds.py` to preview and
`python3 tools/prune-old-builds.py --apply` to remove obsolete test binaries and
older multiplayer ZIPs. Preserve all saves, world rasters, preferences, logs,
registered/selected world runtimes and their pinned dependencies. Older retired
testroots retain their data but require runtime preparation before reuse.
