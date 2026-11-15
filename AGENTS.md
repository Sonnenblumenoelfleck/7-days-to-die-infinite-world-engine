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
