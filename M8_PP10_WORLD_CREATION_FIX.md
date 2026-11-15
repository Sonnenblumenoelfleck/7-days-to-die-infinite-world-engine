# PP10 dashboard world creation consistency

The failed job `918e86fffaae406bacc928bbb7b0a47b` is preserved unchanged.
Its seed is 1117344332 and bootstrap size 1024. Its base profile is
2248ad6dd5762cfa5471d8c508fd09ecbd1e0a359a3be783fbfbc70a65601771.

The bootstrap wrote advanced implementation 65a880d3d72803002a4866eb7d0081de347b7bd8370fe6da1a8830b9d751209a,
but the staged runtime used a different compiled generation implementation
5c1b9bab8b4bf3a066578c42c0b50de6481a2499e84e9a5f06d783daaeae8615.
BuildIdentity constants are embedded in compiled Generation code; replacing only
Core is insufficient. Dashboard validation, raster construction and runtime must
come from one consistent build. The adapter correctly rejected the mixed artifacts.

`check-world-build.sh` now runs before dashboard validation and again before
staging/bootstrap. It checks Core identities, embedded generation IDs in both
terrain roles, and all package source-build identities. Mixed artifacts fail early
with an actionable rebuild message. Native canonical-profile and save locks remain
unchanged. Existing worlds are never rewritten or migrated.

Rebuild order: build-mods.sh, build-terrain-experiment.sh,
build-world-bootstrap.sh, build-world-manager.sh (with config/local.env loaded).
Dashboard failures now include the native exception from bootstrap-first.log,
including WORLD_START_FAILED, rather than only a generic failure. Output is bounded.

`python3 tools/test-managed-world-integration.py` creates a fresh unique managed
pair through the exact dashboard entrypoint. It requires WORLD_MANAGER_INITIALIZED
and SESSION_READY, then changes only that disposable world's marker and verifies
native rejection without SESSION_READY; the marker is restored in finally.

Validation in progress; final results appended below. No visible client test is
required for this server initialization defect. No live dashboard process is
silently restarted.

## Completed results

- Rebuilt both core packages, both terrain packages, bootstrap and manager together;
  source build fb0880ac453bb94ecc8a15ee, advanced implementation 65a880d3….
- Actual preserved stale terrain DLL is rejected by the new early guard; consistent
  rebuilt artifacts pass. No compatibility checks disabled.
- Dashboard: 29 Python tests pass, managed/native admin tests pass, both dashboard
  JavaScript syntax checks pass (`/tmp/managed-dashboard-regression-final-02.log`).
- M8: 507,824 assertions pass, plus existing PP4/PP5/PP6/anchor and four native-log
  validation tests (`/tmp/managed-m8-regression.log`).
- Native integration outside sandbox: PASS. New isolated pair
  `artifacts/integration/managed-a9e5b285959a497d82c4aee319905e93-{server,client}`.
  Seed 1117344332, bootstrap 1024, base c1265cb1b603d736857be5b6681ceff68734df6cc72e4a940270299b03495724.
  This regression uses cityDensity 95, wildernessDensity 100 and other defaults;
  it deliberately has a different parameter fingerprint from the original failed
  custom draft. World ID 59879092-38e6-4ce2-9dc9-eab77da6777c.
  WORLD_MANAGER_INITIALIZED and SESSION_READY at 26.7 seconds; normal saved shutdown
  at 37.0 seconds. No networked player session or visible rendering claimed.
- Native incompatible-profile test: original guard throws the expected mismatch,
  SESSION_READY absent, shutdown completes. Disposable marker restored. Failure test
  took 186 seconds because the existing native harness retains its failure timeout.
  Full evidence `/tmp/managed-world-integration-native.log` and the pair's
  `logs/bootstrap-first.log`, `logs/incompatible-profile.log`.
- First native run inside sandbox also passed lifecycle checks but had a Vanilla
  SocketException; the outside-sandbox repeat above is the final native evidence.
- Actual native `EXC` log format is included in dashboard error extraction and its
  regression test. Errors remain bounded to 3000 characters.
- Dashboard restarted alone with the same environment and bridge directory after
  confirming no active generation jobs. Game server not stopped or reconfigured.
  Restart log `/tmp/managed-dashboard-restarted.log`.

Reproduction: `python3 tools/test-managed-world-integration.py` (requires native
process/socket permissions). It always allocates new UUID roots, never overwrites
existing worlds. Original failed world and all historical artifacts remain intact.
