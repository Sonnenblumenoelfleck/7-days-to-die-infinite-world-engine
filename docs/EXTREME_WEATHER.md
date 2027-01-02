# Extreme weather

Nine weather events, dashboard page "Extremwetter". **Off** in every world until they are switched on there. They act only while the [seasons](SEASONS_FARMING.md) are
on, because they build on their climate.

| Event | Effect at 100 % | Biomes | Seasons | Length |
|---|---|---|---|---|
| Cold Snap | -12 °C | all but desert, at once | spring, autumn, winter | 12 to 48 h |
| Heatwave | +10 °C | all but snow, at once | spring, summer | 24 to 72 h |
| Drought | no rain, +2 °C | all but snow, at once | all but winter | 96 to 192 h |
| Heavy Rain | rain 85 %, wind 32 %, -2 °C | one of forest, wasteland, burnt forest | all | 4 to 14 h |
| Blizzard | snow 90 %, wind 45 %, fog 28 %, -8 °C, never above -1 °C | snow or forest | all but summer, only in frost | 4 to 12 h |
| Thunderstorm | rain 93 %, wind 40 %, fog 12 %, -3 °C | one of forest, wasteland, burnt forest | spring, summer | 2 to 6 h |
| Dense Fog | fog 45 % | one, not the desert | all but summer | 3 to 10 h |
| Dust Storm | wind 50 %, fog 30 %, +2 °C | desert | all | 3 to 8 h |
| Toxic Storm | wind 45 %, fog 32 % | wasteland or burnt forest | all | 3 to 6 h |

Each has its own settings: on or off, average distance, shortest and longest length, shortest pause, strength (25 to 150 %), seasons, biomes, temperature, precipitation,
fog (at most 60 %) and wind. An empty field leaves the value to the other weather. All times are time of the game.

## Rules

- **One weather, no second control.** The game has exactly one weather for each biome and sends it to all players. IWE changes the finished values there, on the server,
  after the seasons and before sending (`NativeWeather`). So all players get the same without a package of its own.
- An event belongs to biomes, not to chunks. Its cost does not depend on the size of the world, and no distant mesh is made again.
- **Gradual.** Strength grows and fades over a quarter of the length, at most two hours. The values are a function of time; nothing is added up from tick to tick.
- **Never together in one biome:** cold and heat; drought and any precipitation; a blizzard and anything but cold; dust, toxic storm, fog and thunderstorm among each
  other. Heavy rain with a thunderstorm and cold with a blizzard may meet: temperatures add up, otherwise the larger effect counts.
- **Plan:** after end and pause a random time around the chosen average. In the wrong season a new date is drawn; other weather in the way only delays.
- A blood moon and the storms of the game go first: nothing begins in them, their sky stays, only the temperature of a running event goes on. In return the game begins no
  storm of its own in a biome while an event controls it.
- New settings count from the next event. If an administrator moves the clock by more than twelve hours, plan and remaining time move with it.

## Farming, rooms, players

Temperature, rain and wind go into the existing calculations: growth, frost and drought stress, heating and cooling, body temperature, rain collectors. Plants in unloaded
places catch up on events that are over; the last 100 are kept. During a drought the rain of the game does not fall; the days then count as in [IRRIGATION.md](IRRIGATION.md).

**Damage.** IWE adds no storm damage of its own, none to buildings, and no new radiation. Blizzard, dust storm and toxic storm can begin with *one* storm of the game if that
box is ticked (off by default). Then the warning, length, damage in the open and shelter of the game apply. If the storms of the game are off in the server settings, they
stay off.

**Thunderstorm** uses the storm weather of the game in the forest, where it harms nobody, and its heavy rain elsewhere. IWE does not trigger single flashes.

**Fog** goes through the existing distant view, which limits sight by distance and not by camera depth, so the edge of the picture sees as far as its middle.

## Storage and tests

`IWE/<world>/weather.txt` with checksum and previous state: settings, running events, plan, history and random state. After a restart the weather goes on exactly where it
was. A damaged file is kept; then there is no extreme weather until settings are stored again.

Tests: `tools/test-extreme-weather.sh` (model), probe `extreme` in the real server over a restart, `tools/test-dashboard-browser.py --part world`. Look, sound and frame
rate in the game client are **untested**.
