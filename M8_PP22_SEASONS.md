# PP22: optional seasons and ecosystem

State: state, storage, control, messages and climate are tested without the game. The effect on weather and animals has **not** been seen in the game.

The module is **off** in every world until it is switched on in the dashboard. IWE does not need it.

## Control

Dashboard, page "Jahreszeiten": on/off, cycle length (14, 28, 56, 112 or 4 to 1000 days), current season and progress, reset, match with world time.
Changes apply while the server runs. The world must be running, because the server is the only authority.

| Action | Result |
|---|---|
| Off | Normal climate for everyone, no periodic work, progress stops. No block or save is changed |
| On again | Goes on where it stopped |
| Other cycle length | Keeps the point in the year; the date does not jump |
| Match with world time | The season can jump. Only on request, after a second click |
| Reset | First day of spring |

Two administrators cannot overwrite each other: a request carries the revision it was based on, and an old one is refused.

## Storage

`seasons.txt` beside `world.sqlite`, one per saved game: version, checksum, atomic replacement and a `.previous` copy.
A damaged file is kept as `.damaged`; the copy is used if it is valid. Otherwise the module stops with a reason in the dashboard, the climate is normal and the world runs on.
It is written on every change, every 2000 ticks of world time and at the end of the world. World generation and `world.sqlite` do not know the seasons.

## Clients

A client gets the state after the handshake, on every change and once a minute while active. Older messages are ignored. A server does not process this message at all,
so a client cannot change anything. The package is part of the network contract: client and server need builds with the same contract.

## Effects

| Effect | State |
|---|---|
| Temperature | By biome, height and hour. Desert days stay above 0 °C, snow country stays cold, burnt forest and wasteland change little |
| Rain and snowfall | Factor on the weather of the game and change between rain and snow by temperature. Never starts rain by itself |
| Snow cover | Picture only, through the override of the game |
| Animals | Fewer wild animals by season, biome, kind and hour (25 to 100 %). Never more, never enemies |
| Fog, autumn colours, bare trees | **Calculated but not shown.** Colouring only the distant view would create a visible ring |
| Farming | `GrowingConditions.At` gives season, temperature, frost and growth for a later system; neutral when off. Nothing uses it yet |

Weather is set on the client for the place of the local player. The recorded game data contains no signature of the weather class. The client therefore looks for the
overrides `forceTemperature`, `forceRain`, `forceSnowfall` and `forceSnow` and uses each one only if name, type and idle value match. These names are an
assumption until the game confirms them. Log line `IWE_SEASONS_WEATHER` and the client diagnostics say `connected` or `unavailable` for each.
An override that somebody else uses, for example the `weather` console command, is left alone. Whether the server uses the same temperature for its own rules is open.

To review the names on the main PC: `bash tools/export-weather-members.sh`.

Cost: 3.4 ns per tick when off, 83 ns per temperature. Tests: `tools/test-seasons.sh` (251,911 checks, among them 100 on/off cycles with several simulated clients),
`InfiniteWorld.Admin.Server/tests`.
