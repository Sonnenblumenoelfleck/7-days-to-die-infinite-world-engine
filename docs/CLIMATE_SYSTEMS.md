# Plant light, heating, air ducts and body temperature

Part of [PP22](../M8_PP22_SEASONS.md), built on [seasonal farming](SEASONS_FARMING.md). Everything is optional and **off** until it is switched on.

Dashboard, page "Jahreszeiten", box "Heizung, Pflanzenlicht und Körpertemperatur". Three switches, all need active seasons:

| Switch | Effect | Off means |
|---|---|---|
| Pflanzenlicht | Sun and lamps decide about growth, with the formula below. Needs seasonal farming too | The light rule of the game |
| Heiz- und Luftnetze | Pipes, boilers, pumps, valves, radiators, ducts, thermostats; fires heat rooms properly | The blocks stand there without effect; only heater, cooler and fan of the greenhouse work |
| Körpertemperatur | Cold, heat, wind, wetness, clothes and rooms act on players | 70 degrees for everybody, as in the game |

Nobody has seen this in the game client yet. What was checked where: [Tests](#tests).

## Growth

`speed = speed of the game × temperature × light × water`

| Factor | Values |
|---|---|
| Temperature | Exactly 1.25 in the best range of the kind: crops 19 to 25 °C, mushrooms 14 to 20, trees 18 to 26, yucca and aloe 27 to 34, snowberry 4 to 10. Smooth down to 0 in the cold and in the heat |
| Light | Sun 1.0, ordinary lamp 0.25, grow lights 0.5, 0.75, 1.0 and 0.75, dark 0. Mushrooms need none |
| Water | 1.0. The place for a later water system is there |

Best temperature with an ordinary lamp: 1.25 × 0.25 × 1.0 = **0.3125, or 31.25 %**. The speed set for farming (25 to 400 %) is applied on top.

**Night is no special case.** Only the light that reaches the plant counts: at night the sun gives 0, a lamp gives the same as by day.

| At the best temperature | Speed, day or night |
|---|---|
| Sun (only from dawn to dusk) | 1.25 |
| Ordinary lamp | 0.3125 |
| Grow light I / II / III / IV | 0.625 / 0.9375 / 1.25 / 0.9375 |
| No light that works | 0 |

- Biome, winter rest and frost rules stay: [cold and frost](SEASONS_FARMING.md#cold-and-frost).
- Sun needs open sky or glass above, and daylight: the whole factor from dawn to dusk of the world, nothing outside of it. In an opaque closed room the sun counts 0.
- A span that reaches over dawn, dusk or a power failure is split at that moment, so no light is counted that was not there.
- The light check of the game is skipped for the moment in which these rules release a plant; growth is not limited twice.
- Time away is calculated afterwards, with the hours in which a lamp had power.

### Lamps

Only these count. Candles, torches, car lights and decoration do not; neither does the movable spotlight, because its direction could not be verified.

| Lamp | To the side | Down | Up | Light | Power |
|---|---|---|---|---|---|
| `ceilingLight01_player` | 5 | 7 | 1 | 25 % | 5 W |
| `ceilingLight07_player` | 6 | 8 | 1 | 25 % | 10 W |
| `industrialLight01_player` | 4 | 4 | 2 | 25 % | 7 W |
| `industrialLight02_player` | 7 | 9 | 1 | 25 % | 5 W |

| Grow light | Lit plants | Light | Power | Unlock |
|---|---|---|---|---|
| I, `IWE_growLight1` | 3 × 3 = 9 | 50 % | 200 W | Electrician 25 |
| II, `IWE_growLight2` | 5 × 5 = 25 | 75 % | 400 W | Electrician 45 |
| III, `IWE_growLight3` | 5 × 5 = 25 | 100 % | 800 W | Electrician 65 |
| IV, `IWE_growLight4` | 7 × 7 = 49 | 75 % | 600 W | Electrician 80 |

**Hanging a grow light:** in the middle above the field, shining straight down, with the plant **1 to 5 blocks below** it. With the lamp in column X/Z it lights the plants in the columns
X−n to X+n and Z−n to Z+n (n = 1, 2, 2, 3), corners included, all with the same factor. Plants outside, above or deeper get nothing. Hung sideways or upside down it is no grow light.

**Electricity:** the power network of the game really takes these watts; with less the lamp is dark. The generator of the game gives 300 W with six engines, enough for one grow light I.
The new **large generator** (Electrician 45) gives 1,500 W with six engines, has a tank of 5,000 and burns the same fuel per watt.

**The old grow light** of Seasons 3.0 (`IWE_growLight`, 25 W, 80 % falling to 40 %) keeps working in worlds where it hangs, with its wires. It can no longer be made; a workbench turns it into a grow light I.
It is not replaced automatically: 8 to 32 times the power would stop every network it hangs in.

- "Down" is the side away from the wall or ceiling the lamp hangs on.
- It must have power and be switched on. Opaque blocks between lamp and plant stop the light; glass does not.
- Several lamps do not add up: the strongest counts. A lamp never adds to the sun.
- Other mods can give a powered light the property `IWE_Light="range,down,up,factor[,full,edge]"`, for example `7,7,0,0.8,4,0.4`, or `IWE_Light="square,side,down,factor"` for a grow light, for example `square,5,5,0.75`.

## Heating circuit

```
boiler ── pump ── valve ── pipe ── pipe in the wall ── radiator      thermostat on a wall of the room
```

1. Set boiler, pump and radiator, and join them with pipes. A pipe connects where its model touches the next block; turn it until it does. Boiler, pump, valve and radiator connect on every side (the boiler at its lower half).
2. Every open end leaks, then the whole circuit is cold: close it with a cap. Pipes may run through a wall without opening the room.
3. Wire boiler and pump to a generator. Valve, radiator, exchanger and thermostat need no wire.
4. Look at any part: the hint names sources, pumps, power, losses, fuel, and the place of a fault.
5. Look at thermostat or valve: **Page Up / Page Down** set the target (5 to 35 °C) or open and close. Within 8 blocks, and not in the land claim of others. The server decides.

| Part | Power | |
|---|---|---|
| Electric boiler | 9,000 W of heat | 30 W of electricity |
| Heat exchanger beside a campfire or chemistry station / generator / forge | 2,500 / 3,000 / 5,000 W | The fuel of that device |
| Pump | carries 12,000 W | 5 W |
| Radiator | gives up to 2,400 W to its room | |
| Pipe / insulated pipe | loses 14 / 3 W per block, less below a roof, more in the cold | |

Limited power is shared by need: in the tests one boiler keeps one room at 20 °C, six rooms with it get 0.3 °C at the same weather, four boilers bring all six to 19.9 °C.
A pipe below half of its strength leaks until it is repaired. A closed valve separates two circuits. Limit: 1,024 parts per network, 256 networks.

## Air ducts and cooling

Heater, cooler and fan of the greenhouse that touch a duct work into it. Ducts carry the air to outlets; an outlet serves the closed room it stands in.

| Part | Power |
|---|---|
| Fan at the duct | moves 5,400 W, needs 5 W. Without it nothing moves |
| Heater / cooler | 3,600 W each, 15 / 20 W |
| Outlet | up to 2,700 W per room. Under the open sky it takes in fresh air |
| Duct | loses 9 W per block |

Greenhouses and houses use the same calculation.

## Fires

A burning campfire, forge, chemistry station or running generator heats its closed room, limited by fuel, size and hull. The embers stay warm for a while. Above the outside temperature, in the same room of the tests: generator 10, campfire 17, forge 26 degrees; the forge in a large hall 5.
Close to a fire it is warmer still, also outdoors, up to 6 blocks and not through walls of closed rooms. The zombie heat map of the game is neither read nor changed.

## Rooms

One calculation for plants, devices and players (`ClimateController.At`): `temperature = outside + heat / loss of the hull`, approached smoothly.
The hull loses by material (glass most, earth least), gaps, open doors and ventilation. Target from the highest thermostat of the room, without one 20 °C for heating and 26 °C for cooling; the thermostat switches with a distance of 1.5 degrees.
An unheated house keeps wind and rain out but gets as cold as outside. Caves and cellars stay milder. Largest room: 6,144 blocks of air.

## Body temperature

The game has effects for cold and heat but keeps every body at 70 degrees. The server now calculates the value every 2 seconds and the client puts it there.

- It follows air, wind, rain, water, wet clothes, fires, rooms and armour: per piece light 2, medium 3, heavy 4, winter clothes 5 degrees against the cold. Effects of the game for cold and heat resistance count too.
- It changes slowly: about 5 minutes to cool down, 2 minutes to warm up. Joining again continues where it stopped. Death starts at 70 again.
- Off in God Mode, in the first day of a world (grace time of the game), and with the temperature option of the game switched off.

| Body | Effect |
|---|---|
| below 50 | Buff "cold" of the game: more hunger |
| 32 and below | Buff "freezing" of the game: much more hunger, slower running and reloading |
| 26 and below, long | **Hypothermia** (new): after about 9 minutes at −25 °C in a storm without clothes slower stamina and walking, from 12 minutes 1 health every 6 seconds. A warm place ends it |
| above 85 / from 100 | Buffs "hot" / "sweltering" of the game |
| from 106, long | **Heatstroke** (new), the same with heat |

A line on the left shows temperature, room or air, and wetness only while something is wrong. Ctrl+F7 hides it together with the plant hint.

## Recipes

All in the workbench. "Electrician" is the crafting skill of the game.

| Block | Material | Unlock |
|---|---|---|
| Pipe (2), corner, T-joint, cap | 1 metal pipe each, T-joint 2 | none |
| Insulated pipe (2), corner, T-joint, cap | the same and 1 cloth, 1 polymers each | none |
| Radiator | 4 iron, 2 metal pipes, 1 radiator | none |
| Air duct (2) / outlet | 1 iron / 1 iron, 1 metal pipe | none |
| Valve | 2 iron, 2 metal pipes, 1 mechanical part | Electrician 25 |
| Thermostat | 2 electric parts, 2 polymers | Electrician 25 |
| Pump | 4 iron, 2 metal pipes, 4 mechanical, 3 electric parts | Electrician 25 |
| Boiler | 10 iron, 4 metal pipes, 8 electric parts, 1 radiator | Electrician 25 |
| Heat exchanger | 6 iron, 4 metal pipes, 1 radiator | Electrician 25 |
| Grow light I | 4 iron, 6 electric parts, 1 headlight; or one old grow light | Electrician 25 |
| Grow light II | 8 iron, 12 electric parts, 2 headlights, 10 polymers | Electrician 45 |
| Grow light III | 15 iron, 25 electric parts, 4 headlights, 20 polymers | Electrician 65 |
| Grow light IV | 25 iron, 40 electric parts, 8 headlights, 40 polymers, 10 mechanical parts | Electrician 80 |
| Large generator | 1 generator, 30 iron, 20 mechanical, 20 electric parts | Electrician 45 |

Models and pictures come from the installed game; nothing of it is copied. Server and client need the same mod version. Before removing the mod, take these blocks down, like all blocks of mods.

## Work on the server

Nothing scans the world. Rooms, networks and light paths are looked at when something needs them and after a changed block beside them: at most 500 blocks of air and one network per tick.

Measured in the model (development computer, 6 cores): 20,160 plants, 60 greenhouses with 60 circuits and 120 lamps, 16 calculated bodies.

| Work | Result |
|---|---|
| One step of 2 seconds game time, all together | 1.1 to 1.3 ms, worst 2.9 to 3.9 ms; spread over that time about 0.03 ms per tick |
| Light of a plant taken from the cache | 68 % in this test with constant changes of blocks |
| A changed block far from everything | 1 µs |
| Following 1,001 pipes | 0.6 ms, once after a change |
| Memory | 9 to 12 MB for the whole test, steady |

The client gets one small message every 2 seconds. No distant mesh is touched. Frame times with real players have not been measured.

Files beside `seasons.txt`: `climate.txt` (switches) and `climate-state.bin` (targets, valves, warmth of rooms, bodies), with checksum and `.previous`. Unreadable: switches off, or 20 °C and open valves; the damaged file is kept.

## Tests

```bash
tools/test-climate.sh
tools/test-farming.sh
tools/test-native-server.sh --probe climate-light,climate-heat,climate-body
tools/test-native-server.sh --probe grow-light,grow-frost --cycles 2
python3 tools/test-dashboard-farming-native.py TEST_ROOT   # beside a running test server
```

On the real dedicated server V3.4.0 b10, with real blocks, generators, wood and electricity, without players (clock and electricity driven by the probe):

| Case | Result |
|---|---|
| Dark closed house at 20 °C, each of the four lamps | 31.25 %; after removing or switching off the lamp, or without power, 0 |
| Old grow light / ceiling between lamp and plant / sun through glass | 100 % / 0 / sun by day, lamp at night |
| Grow lights I to IV, closed house at 01:00 | exactly 9, 25, 25 and 49 plants; network takes 200, 400, 800, 600 W; growth 0.625, 0.9375, 1.25, 0.9375 |
| The same at the generator of the game (300 W) | I works; II, III, IV stay dark |
| Potato below grow light III, 22:00 to 03:30, sun 0 | grows at 1.25 |
| The same night with the generator off | grows 0, "lamp is off or without power" |
| Potato below the lamp | next stage after 3.24 times the schedule of the game (3.2 expected) |
| Snow country, heating circuit | −8 °C without power, 19.6 °C with; thermostat at 12: 12.2 °C |
| Valve shut, pipe missing, pipe turned the wrong way, power off | fault named, room falls to −4 to −8 °C |
| Pipe damaged to 60 %, then repaired | "damaged", then works again |
| Campfire / forge in the room | 11 / 17.5 °C above outside; cold again after it went out |
| Exchanger at a campfire outside | −1 to 20 °C, only the pump needs electricity |
| Heater, fan, duct, outlet | −5 to 20 °C |
| Cooler, duct, outlet in a glass house | 29 to 16.5 °C at 24 °C outside |
| Body, forest in winter at −5 °C, 20 minutes | 28 to 34 outside without clothes, 58 to 60 in medium armour, 70 in the heated house |
| The same in wind and rain | 7 to 10 and hypothermia outside, 30 in a cold house |
| Buffs at a player figure of the game | 40: cold; 20: freezing; long: hypothermia, 5 health lost in 48 seconds; gone after warming up |
| Restart | target, valves, switches, body and wires are there; the circuit heats again |

Only calculated in models: several players at once, sharing between many rooms, large networks, the whole chain of 20,000 plants. Only a client can show: pictures, sounds and placing of the blocks, wiring by hand, hints, Page Up and Page Down, the workbench, the effects on a real player, frame rate. See the [test plan](INGAME_TEST_PLAN.md#16c-plant-light-heating-and-body-temperature), section 16c.
