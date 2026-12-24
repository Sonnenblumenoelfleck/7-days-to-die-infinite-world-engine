# Bridge mod

[← Main README](../README.md)

The bridge is the `InfiniteWorldEngine` mod. It verifies the game, connects IWE to the game's
lifecycle and checks that server and client belong together.

| Location | Responsibility |
|---|---|
| `InfiniteWorld.Bridge` | Shared version guard, observer and network packages |
| [`ServerMod.cs`](../InfiniteWorld.Bridge.Server/ServerMod.cs) | World session, handshake enforcement and admin channel |
| [`GameAdmin.cs`](../InfiniteWorld.Bridge.Server/GameAdmin.cs) | Runs dashboard permission and kick requests on the game's main thread |
| [`ClientMod.cs`](../InfiniteWorld.Bridge.Client/ClientMod.cs) | Client side of the handshake |

## Version guard

`RuntimeGuard` protects saves from an unreviewed game version. It has two checks:

1. **At startup**, the game version, role, assembly hash and Unity version must match a profile in
   `Compatibility/`.
2. **Before a patch**, the target method's token, signature and IL hash must match the reviewed list.

If startup verification fails, IWE disables itself and logs the reason.

## Handshake

```mermaid
sequenceDiagram
  participant S as Server
  participant C as Client
  C->>S: Join game
  S->>C: Server identity
  C->>C: Compare versions and generator
  C->>S: Client identity
  S->>S: Compare all fields
  Note over S: Accept, or disconnect
```

The game, mod, protocol and generator versions and the world ID must all match. The server
disconnects a client that differs or does not answer within 30 seconds, so an unmodded client cannot stay.

Useful log messages:

| Message | Meaning |
|---|---|
| `HANDSHAKE_ACCEPTED` | The server accepted the client |
| `HANDSHAKE_SERVER_VALIDATED` | The client accepted the server |
| `HANDSHAKE_REJECTED` | A field differs; the exception names it |
| `HANDSHAKE_TIMEOUT` | No valid answer; usually a missing or disabled client mod |

## Network packages

| Package | Contents |
|---|---|
| `IweHelloPackage` | Compatibility identity |
| `IwePlayablePackage` | Access to generated areas |
| `IwePoiPackage` | POI information for the client |
| `IweStaticBlocksPackage` | Block data for distant buildings |

The game discovers these types itself; IWE does not assign package IDs. Handshake messages are
placed in a bounded queue and handled from the update loop.

## Server lifecycle

| Game event | IWE action |
|---|---|
| Game start done | Open the IWE session and SQLite database |
| Game update | Handle handshakes; sample chunks and players every 2 seconds |
| Player joined | Send the server identity and start the timeout |
| World shutting down | Save, stop the session and clear validated clients |

## Tests

`tools/test-integration-unit.sh` and `tools/test-version-compatibility.sh` cover this area. See also
[server integration](../SERVER_INTEGRATION.md), [client integration](../CLIENT_INTEGRATION.md) and
[version compatibility](../VERSION_COMPATIBILITY.md).
