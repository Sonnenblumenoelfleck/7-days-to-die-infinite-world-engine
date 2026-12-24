# Dashboard

[← Main README](../README.md)

The dashboard uses the Python standard library and plain JavaScript, with no package installation or
frontend build. For operation, see the [dashboard guide](../DASHBOARD.md) (German; it still mentions
the old port 8080).

| File | Responsibility |
|---|---|
| [`server.py`](server.py) | HTTP routes, login and request checks |
| [`core.py`](core.py) | Reads signed game status and submits player actions |
| [`worlds.py`](worlds.py) | World schema, previews, creation, import and selection |
| [`lifecycle.py`](lifecycle.py) | Player slots, save and restart |
| [`managed_runtime.py`](managed_runtime.py) | Finds the matching source for a prepared world |
| `web/` | Browser interface |
| `tests/` | Automated tests |

`InfiniteWorld.Admin.Core` contains the C# side of the signed messages.

## Start

```bash
bash tools/start-dashboard.sh --set-password
bash tools/start-dashboard.sh           # http://127.0.0.1:8081
bash tools/start-dashboard.sh --demo    # simulated data; actions are disabled
```

The port is set in `config/dashboard.json`.

## Communication with the game

The dashboard does not load game code. It exchanges HMAC-signed files with the bridge mod in the
world's `userdata/IWE/Admin` directory. Each player action has an ID, is tied to the current server
instance and expires after 15 seconds. If no result arrives, it is shown as **unconfirmed** and is
not repeated automatically.

## API

| Area | Routes under `/api/` |
|---|---|
| Session | `login`, `logout`, `session` |
| Monitoring | `status`, `players`, `world`, `logs`, `diagnostics` |
| Player actions | `actions`, `actions/<id>` |
| Server | `server/settings`, `server/slots`, `server/restart` |
| Worlds | `worlds`, `worlds/schema`, `worlds/create`, `worlds/import`, `worlds/select`, `worlds/start` |
| Previews and jobs | `world-preview`, `world-jobs`, `world-jobs/<id>`, `world-jobs/cancel` |

Supported player actions are `set_permission` (0 to 1000) and `kick`. Ban, unban and teleport are
disabled. `recover_quarantine` lets given-up
server work run again. `/api/status` includes `health`, see [Stability](../M8_STABILITY.md).

## World creation

Settings are checked against the schema from the real generator. Previews also use that generator.
World creation runs as a background job, one at a time, and produces a matching server and client
runtime. Existing worlds are never updated in place.

## Restart sequence

`Saving → Stopping → WaitingForExit → WaitingForPorts → Starting → Initializing → Ready`

- Before acting, the dashboard checks the signed status, world, process and Telnet port owner.
- Shutdown begins only after the game confirms that the world was saved.
- The process is never force-killed. A timeout ends in `Failed` and keeps the logs.
- Slot changes create a backup of `serverconfig.xml` and take effect after a restart.

## Security

- Loopback access only; do not expose it through a public proxy.
- Password of at least 14 characters.
- CSRF, `Host` and `Origin` checks, with limits on request size and concurrency.
- No request can supply a shell command, process ID or executable path.

## Tests

```bash
bash tools/test-dashboard.sh
```
