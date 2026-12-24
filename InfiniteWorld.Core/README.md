# Core, regions, storage and protocol

[← Main README](../README.md)

These libraries hold IWE's own world model. They have no dependency on Unity or the game, so they can
be tested on their own.

| Project | Responsibility | Start reading at |
|---|---|---|
| `InfiniteWorld.Core` | Coordinates, contracts, events, world identity | [`Coordinates.cs`](Coordinates.cs), [`Contracts.cs`](Contracts.cs) |
| `InfiniteWorld.Server` | Loads, shares and releases regions | `WorldManager` |
| `InfiniteWorld.Persistence` | Stores IWE metadata in SQLite | [`SqliteWorldPersistence.cs`](../InfiniteWorld.Persistence/SqliteWorldPersistence.cs) |
| `InfiniteWorld.Hosting` | Ties one session to one running game world | [`ServerWorldSession.cs`](../InfiniteWorld.Hosting/ServerWorldSession.cs) |
| `InfiniteWorld.Protocol` | Encodes handshakes and native coordinates | `HandshakeCodec`, `NativeCoordinateCodec` |

## Coordinates

| Type | Unit | Size |
|---|---|---|
| `WorldPosition` | Block | 64-bit |
| `ChunkCoordinate` | Chunk | 16 blocks |
| `RegionCoordinate` | IWE region | 512 blocks |

Conversions use **floor division**, so block −1 belongs to chunk −1, not chunk 0. Plain C# integer
division rounds toward zero and would be wrong for negative coordinates.

The game stores chunk coordinates as signed 16-bit values. `NativeCoordinateWindow` in
[`IweInfiniteWorld.cs`](IweInfiniteWorld.cs) decides whether an IWE chunk can be represented there.
Its current mapping is one to one, which allows blocks −524,288 to 524,287.

## Chunk availability

| State | Meaning |
|---|---|
| `WaitingForData` | The position is valid but its chunk is not ready |
| `NativeReady` | The server chunk is ready |
| `ClientReady` | The client has also confirmed collision |
| `RequiresNativeMapping` | The position is outside the native chunk range |

Missing data therefore means "wait", not "end of the world". Each connected player creates interest
in nearby chunks (radius 3), limited to 1,024 desired chunks and 16 clients.

## Region lifecycle

1. A caller requests a region from `WorldManager` and receives a lease.
2. Simultaneous requests for one region share a single load or generation.
3. The number of resident regions is bounded.
4. Releasing the last lease makes the region eligible for unloading.

`NativeRegionTracker` holds one lease for each region in use by native chunks or players. It only
observes: it never requests, generates or unloads native chunks.

## Persistence

The SQLite database contains **IWE metadata only**. Blocks, players and other game data stay in the
normal save files.

- Uses WAL, full synchronization and an integrity check when opened.
- Stores schema version, world ID, seed, region and chunk size, and generator version.
- Refuses to open if any of these differ. There is no automatic migration.

## Compatibility identity

`CompatibilityIdentity` contains the game, mod, protocol and generator versions plus the world ID.
All of them must match. The exchange is described in the [bridge guide](../InfiniteWorld.Bridge/README.md).

## Tests

`bash tools/build.sh` builds these libraries and runs the core tests.
`tools/test-integration-unit.sh` and `tools/test-milestone3.sh` cover protocol and region tracking.

Files ending in `.Generated.cs` are produced by scripts and should not be edited by hand.
