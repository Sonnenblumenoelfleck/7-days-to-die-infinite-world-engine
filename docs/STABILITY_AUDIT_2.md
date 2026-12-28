# Second stability audit, December 2026

An independent review of the code after the first [stability phase](../M8_STABILITY.md) and the [version check](../VERSION_COMPATIBILITY.md).
It was done **without the game**: no Unity, no game assemblies, no GPU. What only the game can show is listed under
[What is not proven](#what-is-not-proven) and in the [in-game test plan](INGAME_TEST_PLAN.md).

## Defects found and fixed

| Risk | Defect | Change |
|---|---|---|
| Critical | If a required start check failed, the world could still open in some orders of events: the barrier was registered only after the checks | The barrier is registered first; `SessionGate` lets a start become ready only for the world that began it |
| Critical | A second copy of the mod, or a repeated start call, registered patches, events and workers twice | `StartGuard`: a repeated call is ignored, a second copy refused with both folders |
| High | A game contract that lacked values IWE depends on was read as "no difference" | Missing values, empty lists and checks without evidence count as unclear, and unclear refuses the world |
| High | The table of failed work could fill up; healthy chunks and regions were then refused | Old failures make room; work in progress is never displaced |
| High | One client could fill the shared message queues, and all others lost theirs | `PeerInbox`: a limit per sender, senders are served in turn |
| High | Native block changes could wait for a lock held during file access, a possible deadlock with the engine's save locks | Changes are noted under a small lock of their own that never holds another |
| High | The game was asked for chunks while IWE's world lock was held | It is asked without the lock |
| High | An error while planning a river stayed cached; the area failed until the next restart | The next request plans again |
| High | A known world whose `world.sqlite` had disappeared was opened like a new one, without a word | The world is inspected before it is opened. If it has run before, the start is refused with exit code 78 and the steps for recovery. Nothing is created. Only a written order in the world's folder allows a new database |
| High | Commit `87568b4` lacked the review record of its generator sources. A build from exactly that commit gives its generator a new identity and refuses existing worlds (it does not change them) | Reviewed again, identities equal those of the release; `legacy-generator-contract.py verify` now fails on a stale identity. **Do not build from `87568b4`** |
| Medium | Successful loads hid failing saves in the health state | Loads and saves are counted separately |
| Medium | IWE admitted 16 players although the dashboard offers up to 64 slots; the others could not move | 64 players; above that `IWE_PLAYER_LIMIT` is logged |
| Medium | Every step of every player recalculated the surroundings of all players | Only the player who moved |
| Medium | Eight chunk requests per update in total, for any number of players | Two per player, 8 to 64; the native queue still limits the work |
| Medium | Late callbacks of an ended world could mark the next one as ready | Registration is bound to one world |
| Medium | Unloading a region wrote unchanged data, and failed when writing was impossible | Only changed regions are written |
| Medium | A failed start was followed by a misleading save error | `SESSION_CLOSED committed=false reason=start-incomplete` |
| Medium | One damaged dashboard record prevented the dashboard from starting | Skipped; the file stays for inspection |
| Medium | A full disk while noting progress declared a running world creation as failed | Progress notes may fail, results may not |
| Low | Repeated POI registration rewrote files; every snapshot listed the cache folder | Neither happens any more |
| Low | Dashboard files were renamed without being flushed to disk first | Flushed |

The generator is unchanged: all 32 recorded landscape digests (16 release, 16 natural-v1) are identical.
Network contract and world rules have **new identities**. Server and client must come from the same build.

## Threads and locks

| Thread | Does | Must not |
|---|---|---|
| Game thread | Harmony callbacks, world pulse, message processing, uploads | Wait for files, plans or workers, except with a limit at start and stop |
| Native generator threads | Chunk hooks; plan and check before the first block | Hold an IWE lock while calling the game |
| Native save threads | Region hooks | Take the static block service's main lock |
| Network threads | Read a package, put it into a `PeerInbox` | Touch the world |
| Workers (regions, POI, static blocks, distant view) | Files, SQLite, planning, meshes | Touch Unity objects |

Rules that make a cycle impossible within IWE:

1. `WorkLedger`, `PeerInbox`, `SessionGate`, `FaultLog` and the mark lock of the static block service are **leaves**: nothing else is locked while they are held.
2. `ServerHealth` reads gauges and ledgers after it has released its own lock.
3. The POI registry locks its index first, then the queue; the queue lock is never held while planning or writing.
4. Planners depend on each other in one direction only: places, roads, settlements, water, terrain.
5. The static block service takes its main lock first, then the mark lock or the answer queue.
6. No task is awaited while a lock is held. Shutdown waits have limits.

The POI registry no longer holds its lock while it calls the game: `NativeLane` runs these calls one after another, and `PlaceRegistry` separates what is planned
from what the game has confirmed. The last shared place is gone as well: the static block service
used to read a saved chunk with the input stream and the decompressor of the game, under a lock that the game's own `LoadChunk` had to take too. See below.

## Limits

| Resource | Limit | When reached |
|---|---|---|
| Players in the IWE world | 64 | Refused, logged |
| Wanted chunks | 49 per player | – |
| Chunk requests | 8 to 64 per update, 128 in the native queue | Later update |
| Work tables | 8,192 chunks, 4,096 others | Oldest failure makes room |
| Handshake / control / static messages | 128 / 1,024 / 2,048; per sender 4 / 8 / 32 | Dropped, counted |
| Resident regions | 256, at most about 0.8 MB each | Retried when one is free |
| Active POIs in the registry | 2,048 | Least recently used first |
| Snapshot, tile and plan caches | Fixed sizes | Oldest first |

## Long run

`tools/test-soak.sh` runs the real server and client classes with simulated players: walking, driving, teleporting up to ±524,000, leaving and
rejoining, one client that sends 200 broken messages per tick, failing storage, chunks that always fail, and three server restarts.
"Loaded" means that the test has computed the chunk with the generator. **This is a simulation of IWE's logic, not of a game server.**

Measured on 6 cores with `tools/test-soak.sh 300 20261227 32`:

| Value | Result |
|---|---:|
| Runtime, players, restarts | 300 s, 32, 4 server lives |
| Chunks loaded | 588,809 |
| Teleports / rejoins / block changes | 962 / 365 / 2,109 |
| Messages processed / of these refused as broken | 553,896 / 30,613 |
| Injected storage errors | 257 |
| Checks failed | 0 of 22,001,650 |
| Managed memory after each server life (generator caches filled) | 115 / 117 / 117 / 108 MB |
| Peak memory of the process | 281 MB |
| Peak queue / work table / resident regions | 128 / 1,939 / 51 |
| Quarantined at most (chunks made to fail on purpose) | 154 |
| Longest update of the simulation, including its own checks | 47 ms |
| Open files at start and end | 4 / 4 |

After every world: no open job, no resident region, no lost change, no unobserved task error. File handles return to the start value.

### Cost of one server update

Mean of 200 updates (4 per second in the game), all players moving one block per update, without chunk generation:

| Players | Before | After |
|---:|---:|---:|
| 2 | 0.12 ms | 0.10 ms |
| 8 | 0.87 ms | 0.44 ms |
| 16 | 2.90 ms | 0.99 ms |
| 32 | 11.0 ms (limit raised for the measurement) | 2.25 ms |
| 64 | 40.5 ms (limit raised for the measurement) | 5.58 ms |

Generation is unchanged within the measurement error: 2.1 ms median per natural-v1 chunk before and after, about 2.6 s for the first chunk
of an unknown area. Sixteen players who all arrive in different unknown areas therefore wait noticeably; this is planning time, not a fault.

## Fault injection

| Fault | Result |
|---|---|
| Process killed 8 times in the middle of writing database, revisions, POIs and files | Every confirmed step present, no mixed file |
| Storage errors in every fifth access during phases of the long run | Retried; no loss, no unwanted end |
| Disk full, folder read-only, no permission | Error reported, old file intact, writing works again afterwards |
| Damaged database, POI partition, revision file | Refused by name, file unchanged |
| Damaged cache files | Dropped and rebuilt |
| Chunks that always fail | Quarantined; neighbours load |
| Broken, repeated, late and oversized messages | Refused; only the sender loses its own admission |
| Start fails, stops early, or finishes after the world has ended | Never ready, nothing committed |
| Manipulated or incomplete game contract | World refused, also with a manual approval |

## Earlier test failures

- **Distant view test, sporadic.** Reproduced with 18 busy processes on 6 cores. The test counted frames, and its clock ran ahead of the workers.
  It now waits for progress; all checks are the same and pass under the same load. No engine defect was behind it.
- **`test-soak`, on an overloaded computer.** With other suites at more than twice the number of cores it made 294 instead of about 29,000 chunks in its fixed
  60 seconds and failed (no client admitted, a generator thread not finished within 30 s). Alone, this version and the one before pass twice each with the
  same throughput. Run it by itself; under overload its result means nothing.
- **`test-m8`, rural candidates.** It fails in the unchanged release too, since commit `bc41cf9`: rural buildings need the real road exit of
  their prefab, and the one seed that was tested has no such place without world options. The test now checks the profile that real worlds use and a second seed.
  The generator was not touched.
- `test-m7` (second part) and parts of `test-version-compatibility` need game files and stay open here.

- **`test-natural-worldgen`, once.** One run reported a changed digest of a natural landscape. All digests were repeated with 1 to 18 processes on one to six
  cores. One of these runs differed, with **the same digest**: Mono had added `abort_threads: Failed aborting id ...` to its output while the busy
  process ended, and the tool compared the whole text. It now reads exactly one digest line. The output of the first case was not kept, so this
  is the likely cause, not a proven one. No shared state or order dependence was found in the planners.
- **Commit `ee29556`** lacks the review record of its generator sources, like `87568b4`: a build from exactly that commit refuses existing worlds (it does not
  change them). The next commit repairs it, and `test-compatibility-sources.py` now fails at once in this case.

## Quest places and region reads (PP23/PP24 round)

- Quest places are held by reference in the place registry and cannot be displaced by exploration; the hold is bounded and released with the world.
- **Reading stored chunks (solved with the code of the server b10).** The reader of the game has one input stream and one decompressor, so IWE needed a lock around
  the complete `ChunkSnapshotUtil.LoadChunk`. From the `Chunk.load` inside it more than 60 other locks can be reached by static analysis (blocks, tile entities, chunk
  cache, network queues). No deadlock was observed, but the order could not be proven, and a stalled load waited without a limit.
  IWE now copies the stored bytes into a stream of its own and unpacks them itself (`StaticBlockLodService.ReadStored`). It holds only the monitor of the one region file,
  as the game does for the same read, and calls nothing but the file system in it. `LoadChunk` is no longer patched; the game loads as without IWE.
  Unpacking on another thread needs care. The static buffer `MinScript.tempBytes` is used for chunk version 37 alone. The feature table of composite blocks
  (`TileEntityCompositeData.featureIndexByType`), however, is shared by all chunks and was filled while reading, without a lock. This was missed here at first; one
  of many native runs showed it as a barrel that could not be read. `NativeFeatures` now fills the table before the first chunk, so it is only read afterwards.
  Native test: `--probe features`.
  Native test: `tools/test-native-server.sh --probe storage` compares the bytes with those of the game's reader and reads on three threads while the game loads and saves.

## What is not proven

- Everything that needs the game: patches, native locks, rendering, real network traffic and the exit at a refused start.
- The native cause of the crash at (50000, 150, 0). No IWE conversion is wrong there; the defects that could stop a world after a jump are fixed.
- An error in the client's renderer still turns the distant view off until it is regenerated by hand.
- An exception while the game reads a package runs in the game's code; its reaction is unknown.
- The checksum of a game contract protects against damage, not against someone who forges it.
- Engine crashes, driver crashes, out of memory and power loss remain possible. The supervisor records them; it cannot prevent them.
