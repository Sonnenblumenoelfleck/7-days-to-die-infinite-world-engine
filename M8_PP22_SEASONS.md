# PP22: optional seasons and ecosystem

State: the effect on temperature, rain and fog is confirmed in the weather classes of a running dedicated server (V3.4.0 b10). What a player sees and feels has **not** been checked with a client.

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
| Rain and snowfall | Factor on the weather of the game. The game turns rain into snow at 32 °F itself. Never starts rain by itself; storms keep their strength |
| Snow cover | **Not available.** The game offers no value for it that is safe to use |
| Animals | Fewer wild animals by season, biome, kind and hour (25 to 100 %). Never more, never enemies |
| Fog | Percentage added to the weather of each biome |
| Autumn colours, bare trees | Experiment of the client, off by default, same step at every distance, never seen in the game: [seasonal trees](docs/SEASONS_FARMING.md#seasonal-trees-experiment) |
| Farming, greenhouses | Own switch, off by default: [seasonal farming](docs/SEASONS_FARMING.md). `GrowingConditions.At` stays for other uses |
| Plant light, heating circuits, air ducts, body temperature | Three switches, off by default: [climate systems](docs/CLIMATE_SYSTEMS.md) |

The weather of the game belongs to the server: `WeatherManager.BiomeWeather.FrameUpdate` calculates temperature, precipitation and fog for each biome, and `NetPackageWeather`
sends them to all clients. IWE adds the season to the final values right after this calculation (`NativeWeather`). So server rules, freezing, clothing and picture use the
same numbers, and a client needs nothing for it. The console command `weather` that forces a temperature has priority. When the module is off, the values are those of the game at the next calculation; nothing remains.
Earlier builds set values in the client. That could not work in multiplayer: the next message of the server replaced them, and two of the assumed names do not exist.

The game keeps its summer weather all year. The season swings around a yearly mean below that: 12.5 °C lower in the forest, 8 in the desert, 5 in burnt forest and wasteland, 3 in the snow
(`SeasonClimate.Annual`). So summer feels like the game without seasons, and the forest freezes in winter.

Measured on the server before that step was added, seed 414141, first day of spring: forest 63.7 to 43.5 °F, burnt forest 66.3 to 53.7, desert 86.3 to 73.5, snow 14.8 to 4.8, wasteland 68.5 to 55.9.
Log line `IWE_SEASONS_WEATHER_ARMED`.

Cost: 3.4 ns per tick when off, 83 ns per temperature. Tests: `tools/test-seasons.sh` (251,911 checks, among them 100 on/off cycles with several simulated clients),
`InfiniteWorld.Admin.Server/tests`. On the real server: `tools/test-native-server.sh --probe seasons`, see [native tests](docs/NATIVE_SERVER_TESTS.md).
