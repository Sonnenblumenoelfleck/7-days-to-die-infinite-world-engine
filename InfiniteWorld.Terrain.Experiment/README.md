# Terrain mod

[← Main README](../README.md)

Despite the directory name, this is the actual terrain mod, `ZZ_InfiniteWorldTerrain`. It connects
the [generation library](../InfiniteWorld.Generation/README.md) to the running game. The same source
is compiled for both roles, using `IWE_TERRAIN_SERVER` and `IWE_TERRAIN_CLIENT`.

## Startup

[`CoherentTerrainMod.cs`](CoherentTerrainMod.cs) is the entry point:

1. Read the world definition and check its locked profile.
2. Verify every game method that will be patched.
3. Apply the Harmony patches.
4. Publish the generator identity for the handshake, only if every patch succeeded.

A client without a prepared runtime reads its world from the package's `ClientWorld/` directory
through `MultiplayerClientContext`.

## From position to playable chunk

```mermaid
sequenceDiagram
  participant S as Server
  participant C as Client
  S->>S: Select chunks around players
  S->>S: Generate and decorate chunks
  S->>C: Offer an access token
  C->>S: Report that nearby collision is ready
  S->>C: Confirm the area
  C->>C: Allow movement
```

[`InfiniteNativeWorldAdapter.cs`](InfiniteNativeWorldAdapter.cs) handles this exchange. It also
replaces the game's border, radiation and spawn-position checks, but only for a verified IWE world.
If an area is not ready, the player waits; the terrain is not treated as out of bounds.

## Main components

### World content

| Component | Responsibility |
|---|---|
| `AdvancedWorldAdapter` | Supplies the planned biomes, materials and features |
| `NativeFeatureDecorator` | Places planned features in **newly generated chunks only** |
| `NativeHydrology` | Places native water and bridge decks, supports and rails |
| `NativeVanillaPoi`, `CityPoiRegistry` | Load and register original POIs |
| `NativePoiSync` | Sends nearby POIs to clients for the native finder |
| `NativeBiomeConsistency` | Keeps the game's biome lookup aligned with the generator |

Decorating only new chunks protects player changes in saved chunks.

### Rendering

| Component | Responsibility |
|---|---|
| `ProceduralDistantRenderer` | Uploads and draws distant terrain |
| `StaticBlockLodService`, `StaticBlockSource`, `StaticBlockProxies` | Build distant versions of placed blocks |
| `StaticObjectLod`, `BuildingLodOwnership` | Draw distant objects and avoid duplicating native ones |
| `HydrologyLodRendering` | Draws distant water |
| `NativeTerrainRendering` | Corrects native terrain material binding |
| `InfiniteMapAdapter` | Shows generated terrain on the in-game map |

### Client settings and diagnostics

| Component | Responsibility |
|---|---|
| `LodGraphicsController` | Adds LOD options, saved in `userdata/IWE/client-lod.ini` |
| `NativeViewOption` | Native view distance, 4 to 12, still capped by the server |
| `LinuxFullscreenCoordinator` | Uses Unity's supported `FullScreenWindow` mode |
| `IweDebugHud` | HUD; settings in `IWE/client-debug-hud.ini` |

| LOD setting | Values |
|---|---|
| Profiles | Performance 2 km, Balanced 4 km, Quality 8 km, Ultra 16 km, Custom |
| Custom radius | 1,024 to 16,384 blocks |
| Geometry and materials | Low, medium, high |
| Objects | 0 to 3 |
| Workers | Automatic, or 1 to 24 |
| Generation speed | Low Impact, Balanced, Fast, Maximum |
| Target frame rate | 30 to 144 |

See [LOD_GRAPHICS_SETTINGS.md](../LOD_GRAPHICS_SETTINGS.md) for all options.

## Rules for changes

- Register each patched game method in `Compatibility/` and check it with
  `RuntimeGuard.RequirePatchTarget`.
- Access the game world and Unity objects on the main thread. Keep planning work on workers.
- Never overwrite saved chunks.
- `*Probe.cs` files are test code. They must not enter distributable packages; run
  `tools/test-production-policy.py` to check.
- Follow [AGENTS.md](../AGENTS.md) for in-game and performance tests.

Background: [LOD rework](../M8_LOD_REWORK.md), [Harmony patches](../HARMONY_PATCHES.md), [streaming](../M6_STREAMING_ARCHITECTURE.md),
[LOD architecture](../M7_LOD_ARCHITECTURE.md) and [LOD v2](../M7_LOD_V2.md).
