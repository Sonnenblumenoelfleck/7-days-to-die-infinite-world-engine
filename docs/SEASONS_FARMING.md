# Seasonal farming, greenhouses and seasonal trees

Part of [PP22](../M8_PP22_SEASONS.md). Everything here is optional and **off** until it is switched on.

| Part | Switch | Where it acts | Checked |
|---|---|---|---|
| Farming and greenhouses | Dashboard, page "Jahreszeiten", "Anbau" | Server | Real dedicated server V3.4.0 b10, without players |
| [Progress of the plant you look at](PLANT_PROGRESS.md) | Options, tab "IWE – Pflanzen", off by default | Client, display only | Numbers on the real server; display **never seen in the game** |
| [Rain, moisture, irrigation](IRRIGATION.md) | Dashboard, page "Regen und Bewässerung", off by default | Server | Real dedicated server, without players |
| Hint about the plant you look at | Ctrl+F7 or the same tab, `IWE/client-farming.ini` | Client, display only | Texts only; **never seen in the game** |
| Autumn colours and bare trees | Ctrl+F6, `IWE/client-seasons.ini`, off by default | Client, display only | Colours, thinning and textures in tests; **never seen in the game** |

Farming acts only while the seasons are on. Off means: every plant goes back to the growth of the game with the progress it has. No plant is ever removed by these rules, not even a frozen one.

## Where plants grow

| Kind | In the open | Grows from / full speed / too hot from |
|---|---|---|
| Crops (corn, potato, cotton, coffee, hop, ...) | Forest, not in winter | 4 / 13 to 32 / 42 °C |
| Mushrooms | Burnt forest, wasteland and forest; in cellars in every biome | 1 / 9 to 26 / 38 °C |
| Cactus, aloe | Desert and forest, not in winter | 7 / 18 to 44 / 54 °C |
| Yucca | Forest, not in winter; no longer in the desert |
| Snowberry | Forest | -10 / -3 to 16 / 28 °C |
| Planted trees | Everywhere, by temperature | 2 / 10 to 36 / 48 °C |
| Wild plants | As in the game | no rule |

- The game has no biome "radioactive region". Places with radiation and unknown biomes count as wasteland.
- Speeds: normal, slowed, stopped, frost. Between the limits the speed changes smoothly.
- Cold stops growth, frost can harm: [cold and frost](#cold-and-frost).
- Sowing in winter is allowed; the plant waits.
- The light rule of the game applies. With the switch "Pflanzenlicht" sun, lamps and a grow light take its place: [plant light](CLIMATE_SYSTEMS.md#growth). Water: [rain and irrigation](IRRIGATION.md).
- Absence counts: growth is calculated afterwards from season, day and night, and the power history of a greenhouse.
- In a closed greenhouse the biome does not matter. The values of each species are in one table: [species](IRRIGATION.md#species).
- Other mods can set the block property `IWE_Plant` (Free, Crop, Mushroom, Tree, Arid, Cold).

## Cold and frost

Growing and surviving are two things. Below the growing range a plant only waits and goes on when it is warm again. Stress begins below its own limit:

| Plant | Harm below | Dead after, just below the limit | At −22 °C |
|---|---|---|---|
| Coffee, aloe | −1 °C | 42 h | 13 h |
| Cotton | −1 °C | 52 h | 16 h |
| Corn, pumpkin | −2 °C | 62 h | 18 h |
| Potato, mushroom, others | −4 °C | 103 h | 30 h |
| Hop, chrysanthemum, super corn | −5 °C | 103 h | 32 h |
| Yucca | −5 °C | 83 h | 26 h |
| Goldenrod | −7 °C | 124 h | 42 h |
| Blueberry | −8 °C | 124 h | 44 h |
| Planted trees | −15 °C | 145 h | 78 h |
| Snowberry | −25 °C | 145 h | no harm |

- Hours of the world, 24 a day. Deeper frost harms up to four times as fast. Above the limit stress goes away: in 48 hours where the plant can grow, in 96 where it is only not harmful.
- Above 5 % stress slows growth, up to a quarter of the speed. At 100 % the plant is dead: the block stays and never grows again until somebody takes it away.
- So one cold night never kills. In an ordinary forest winter coffee, corn and the like die outdoors on the third or fourth day of hard frost; potatoes, hop and berries live and go on in spring.
- Stress is stored with the progress and continues after a restart. Ripe plants are not tracked and do not freeze.
- A heated room keeps its warmth when the sun sets: the temperature of a room moves slowly.
- Progress of older versions: full damage did not kill then, so it is read as 90 %. An older version of the mod cannot read the new file and then takes its `.previous` copy.
- Other limits: block property `IWE_Frost="critical,hours"`, for example `-6,96`. Extreme heat slows, but does not kill. The switch "Frostschaden" turns all of it off; frozen plants then live again.

Settings: only home biomes, winter rest, frost damage, speed 25 to 400 %. Each request carries a revision, like the seasons.

## Greenhouses

A greenhouse is a closed room of any blocks; nothing has to be registered. The server follows the air from the plant.

| Rule | Value |
|---|---|
| Largest room | 6,144 blocks of air, 40 blocks long and wide |
| Small gaps | 2, and one more per 40 hull blocks. They cost heat. More: "open" |
| Doors | An open door is a gap, a closed one is not |
| Hull | Glass loses most heat, earth least. Glass under the sky collects sun |
| Heater, 15 W | Heats to 20 °C with limited power: a large, leaky or cold house needs more |
| Cooler, 20 W | Cools to 26 °C |
| Fan, 5 W | Lets warm air out when it is cooler outside; carries heat further |
| Campfire, forge | Give a little heat while they burn |
| Reach | Full effect up to 10 blocks from the device, none beyond 22; fans add up to 12 |

The three devices are new blocks made in the workbench. They use models of the installed game and its electricity: generator, wires, fuses and switches work as usual.
Radiators, air conditioners and ducts that are part of buildings stay decoration, because a building would otherwise heat itself.
Pipes, boilers, thermostats, air ducts and heating without electricity: [climate systems](CLIMATE_SYSTEMS.md).

Typical results of the tests (two heaters in the snow, one in the forest): 20 °C inside at -10 °C outside, corn ripe after about 2 days. Without power the room follows the weather within hours.
A glass house in the desert gets too hot and needs a cooler.

## Reading why nothing grows

Look at a plant: season, temperature, speed, reason, state of the room and devices. The client asks at most once a second; the server answers with its own numbers.
The dashboard shows per biome what a day brings, all greenhouses with temperature and devices, and the reasons by number of plants.

Measured on the real server, snow country in winter, room of 100 blocks of air, one heater, one generator:

| Step | Inside / outside | Plant |
|---|---|---|
| Heater without power | -6.9 / -8.4 °C | stands still, "no power" |
| Generator on | 20 / -3.9 °C | grows, ripe later |
| Part of a wall missing | 0.8 / 0.8 °C | stands still, "leaking" |
| Wall closed again | 20 / -3.0 °C | grows |
| Server restarted | 20 / -12.4 °C | room, wires, rules and progress are there |

Real crops in the open, forest and snow country, on the real server:

| Step | Result |
|---|---|
| Autumn night down to −3 °C | all four stand; potato and blueberry without harm, corn 9 %, coffee 21 % |
| Third day of winter | potato 10 %, corn 60 %, blueberry 0, coffee dead and still standing |
| Spring | potato and blueberry in their next stage |
| Snow country at −17 °C | corn 32 % after ten hours, dead after four days |
| Server restarted | the same stress as before |

## Work on the server

- A plant is looked at when the game would have looked, at most every 2 minutes. There is no scan of the world and none per frame.
- A room is measured when a plant or device first needs it and after a changed block beside it, at most 500 blocks per tick, at most 256 rooms.
- Mean growth of a span of days is stored per biome and height.

Development computer (6 cores, no game client):

| Test | Result |
|---|---|
| Model: 20,160 plants, 60 greenhouses, 8 days | 2,002,612 looks, 6.5 µs each including the scheduler of the test |
| Tick without work, 60 rooms | 0.33 µs |
| Longest step of a survey | 2.3 ms |
| Copy of the progress of 20,160 plants | 19 ms, 945 KB, then written by a worker |
| Real server: 2,025 plants, one day | 46,505 looks in 155 ms (3.3 to 3.6 µs each), all grown, none lost |

Files beside `seasons.txt`: `farming.txt` (rules) and `farming-plants.bin` (progress), with checksum and a `.previous` copy. If the progress cannot be read, the present stage of each plant counts as grown.

## Seasonal trees (experiment)

Spring is fresh green, autumn yellow to orange, winter bare. It applies to the oaks of the game and planted oaks; firs, pines and dead trees stay.
All distances show the same step:

| Distance | How |
|---|---|
| Loaded chunks | Colour of the tree material, leaves taken out of the tree model in memory |
| Near LOD | The same models; its copies of the materials get the same colour |
| Distant forest | The pictures of these trees are painted again in their existing places in the texture |

No chunk and no LOD mesh is built again. A year has about 60 small steps; the work runs on a worker and reaches the graphics card in steps of about 0.7 ms per frame.
If the distant forest has no pictures, or anything fails, nothing is coloured. Switching off, leaving the world and errors restore the originals. No file of the game is changed or copied.

Open questions only a client can answer: is the colour the same at the hand-over, do bare crowns look right, does the shadow fit, how long do the steps really take.

**Not done:** snow on ground, roofs and plants, and the colour of grass. The materials for them do not exist on a server, so nothing about them could be checked here,
and a layer of snow through changed terrain would touch saved worlds. Snowfall itself comes from the game when it is cold enough.

## Tests

```bash
tools/test-farming.sh                       # all rules, rooms, whole years, absence, storage, switching, texts, tree look, cost
tools/test-seasons.sh
tools/test-lod.sh "414141" natural-v1 impostors
tools/test-native-server.sh --probe farm-biomes,farm-year,farm-house,farm-many,foliage
tools/test-native-server.sh --probe grow-frost --cycles 2
python3 tools/test-dashboard-farming-native.py TEST_ROOT   # beside a running test server: rules over the dashboard bridge
```

The native probes drive clock, scheduled blocks and generators themselves, because the game does none of this without a player (`drivenByProbe`).
In the game: [test plan](INGAME_TEST_PLAN.md#16a-farming-and-greenhouses), sections 16a and 16b.
