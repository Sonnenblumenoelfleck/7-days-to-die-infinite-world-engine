# Stability: faults, recovery and limits

Status: tested without the game (`tools/test-stability.sh`). Harmony callbacks, the native generator thread, rendering
and real network peers still need the [in-game test](docs/INGAME_TEST_PLAN.md).

The rule behind everything here: a server that stops safely is better than one that keeps running and damages its save.

A second review with a thread model, limits, a long run and further fixes: [Second stability audit](docs/STABILITY_AUDIT_2.md).

## Error classes

| Class | Examples | Reaction |
|---|---|---|
| Recoverable | disk busy, disk full, timeout, no free region slot | Repeated with a growing delay; state unchanged |
| Isolated | damaged cache or partition, failed plan for one chunk, bad message | Only this chunk, region, file or client is affected |
| Critical | damaged IWE database, broken world authority, wrong game build | IWE writes stop, nobody new is admitted, clear log line, restart needed |
| Fatal | out of memory, stack overflow, access violation, invalid program | Never caught by IWE |

`FaultPolicy` decides the class. Boundaries use it as an exception filter, so fatal errors always pass through.

## Boundaries

| Place | On an error |
|---|---|
| Chunk generation, water, vegetation | Everything is planned and checked **before the first block is written**; storage errors are tried 3 times, others go to the engine and the chunk's record |
| Chunk requests | Per chunk: 4 attempts from 2 s, quarantine, 3 rounds, then given up until an administrator releases it |
| Logical regions | Per region; the others are processed, failed saves stay in memory |
| Client service and IWE messages | Per client; 8 faults in 60 s end that connection and its validation |
| POI registry | Per 1 km region, with delay and quarantine |
| Static block service | Per request; a change stays marked until its revision is on disk; after 40 failed frames only this service rests |
| World update | 40 failed frames in a row are critical on the server |
| Shutdown | Every part is stopped even if one fails; waiting is limited; success is logged only after a successful save |

IWE never deletes or regenerates authoritative chunks because of an error. Giving up a chunk means only that IWE stops asking for it.

## Files

| Data | Can be rebuilt? | When damaged |
|---|---|---|
| Native regions, players | no | Not touched by IWE |
| `world.sqlite` | no | Integrity check at start, writes stop, file kept. Missing in a world that has run: start refused, exit code 78 |
| POI partitions `*.pois` and ID counter | no (saves refer to the IDs) | World authority does not start; the log names the file |
| Static revisions `*.rev1` | no | SHA-256 trailer; that partition is refused, others work. Files without the trailer stay readable |
| Snapshots, LOD tiles, road plans | yes | Counted, dropped and computed again |
| Client edit list | from the server | Set aside as `*.damaged` |

Files are written to a temporary name, flushed to disk and then renamed. **To repair a damaged partition:** stop the server,
copy the world, restore the named file from a backup. Do not delete it to get rid of the message.

## Health and logs

- `IWE_FAULT` has severity, component, world, profile, build, session, chunk or region, job, attempt, type, recovery and time.
  Repetitions within 30 s are counted (`suppressed=`), and a summary follows at shutdown.
- `IWE_HEALTH` is written every 15 s and on every change. States: `Healthy`, `RecoveryPending`, `Degraded`, `Critical`.
  A running process is not healthy by itself: that needs a ready world, a server update within 10 s and no open failure.
- The dashboard shows the state, queue lengths and the last server exit. **Quarantäne freigeben** allows given-up work again;
  it does not clear a critical state.
- `IWE_SAFE_STATE` marks the end of IWE writes. With `IWE_SHUTDOWN_ON_CRITICAL=1` the server also quits after 10 s (default: off).

## Supervisor

`tools/run-managed-world.py server` and the dashboard start the server through `tools/server_supervisor.py`. It records
exit code, signal, markers and log tail in `logs/supervisor-last-exit.json`, and unexpected ends in `logs/crash-*.json`.

Automatic restarts are **off**. `IWE_SUPERVISOR_RESTARTS=1..5` enables them for `run-managed-world.py`. Even then there is none after a
requested stop, a consistency error, an unready start, a missing log, or more crashes than allowed within 30 minutes.

## Long teleports

The crash after a teleport to (50000, 150, 0) could not be reproduced here and no log of it exists in this repository, so **its
native cause is not proven**. The coordinates themselves are not the reason: chunk, region, native key and
single-precision position are exact there. Four IWE defects could turn such a jump into an outage and are fixed: one failed
chunk stopped the world for good, one failing client stopped it for everybody, one failed region link did the same,
and an error in the middle of generation could leave a half-written chunk.

### The limit near ±524,000

Native chunk packets carry the chunk position as **16-bit** values when they overwrite an existing chunk
([analysis](WORLD_LIMITS_ANALYSIS.md)). That allows chunks -32,768 to 32,767, or blocks -524,288 to 524,287. The native chunk key would allow
more (24 bits). This is a limit of the game's packet format, not of an IWE conversion. IWE does not remove it: beyond it, IWE
requests no chunks, admits no movement and logs `IWE_NATIVE_RANGE`. It never wraps an index.

## Defects found

| Risk | Defect | Status |
|---|---|---|
| Critical | One client or chunk error in the adapter update stopped the world permanently | Fixed |
| Critical | A single failed chunk generation stopped the world permanently | Fixed |
| Critical | Planning errors after the first block; marker removed before decoration was done | Fixed; engine reaction unverified |
| Critical | One failed region link or a full region table latched an outage | Fixed |
| High | One POI error dropped all waiting regions; damaged index found only later | Fixed |
| High | Handshake and message errors, or a missing sender, reached the server update | Fixed |
| High | Static block changes: mark removed before the save, errors inside native block changes, unbounded answers | Fixed |
| Medium | Revision counted in memory before the disk; no checksum | Fixed |
| Medium | Damaged snapshot failed forever instead of being rebuilt | Fixed |
| Medium | SQLite errors not classified; writes continued after damage; journal switched before the integrity check | Fixed |
| Medium | Lock files not written atomically; failed shutdown blocked the next world; unlimited waits | Fixed |
| Medium | Dashboard: damaged selection and failed preview jobs stayed stuck; crashes were not recorded | Fixed |
| Low | Finished chunks of places left behind stayed in the table until it was full | Fixed |
| Medium | Client: one renderer exception turns the distant view off for the session | Open, needs a GPU to verify a change |
| Low | Failed LOD tiles are retried without an end, at most every 30 s | Accepted |

## What still needs a controlled shutdown

Damaged `world.sqlite` or POI identities, saves that keep failing, a native generator thread that no longer finishes anything
(reported after 3 minutes), a server update that no longer runs, and a game build other than the verified one.

**Outside the control of managed code:** crashes in the engine, Mono or drivers, stack overflow, out of memory, a deadlock in native
code, power loss and hardware faults. Here only the supervisor's record, atomic files and backups help.

## Tests

```bash
tools/test-stability.sh                       # all sections and the supervisor, under a minute
tools/test-stability.sh "teleport regions"    # selected sections
```

Sections: `faults ledger teleport regions files database network lod disklimit runtime kill`. The long run is `tools/test-soak.sh`. `MONO_CECIL_DLL` and `SQLITE_PROVIDER_DLL` name these
libraries if they are not installed system-wide.
