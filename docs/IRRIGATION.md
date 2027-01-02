# Rain, moisture and irrigation

Part of [seasonal farming](SEASONS_FARMING.md). **Off** in every world until it is switched on in the dashboard, page "Regen und Bewässerung". It acts only while
the seasons and seasonal farming are on. Off means that every plant counts as watered, as before.

## Water factor

`growth = temperature factor (up to 1.25) × light factor × water factor`. The water factor is `max(rain, irrigation)` and never above 1.

| Days of the game since the last sufficient rain | Factor in the open |
|---|---|
| less than 3 | 1.00 |
| from 3 | 0.75 |
| from 4 | 0.50 |
| from 5 | 0.25, never less |

- **Rain** is the real weather of the game on the server, by biome, with begin, end, amount and strongest rate. Visible rain begins at 30 % precipitation;
  light rain brings about 4, heavy rain about 10 mm per hour of the game. It counts from a set amount (3 mm unless changed). Snow does not count.
- Only time of the game counts. A stopped server dries nothing out. If an administrator sets the clock forward, the new time counts.
- When the rule is switched on, also after a pause, every field counts as just watered.
- **Roofs**, glass too, and overhangs keep the rain away. Pipes and sprinklers are no roof.
- Below a roof the **moisture of the ground** counts: 12 litres for each block are full, which lasts about six days at 20 °C and a water need of 1. Heat and the
  need of the species speed that up, cold slows it down. Below half the factor falls to 0.
- **Drought stress** is separate and has its own switch. In the open it never kills. Below a roof a plant dies after about three more days in completely dry ground.
  Stress delays recovery from frost and heat and passes within about two days of water.

## Species

One table, `InfiniteWorld.Core/PlantProfile.cs`, also shown in the dashboard. In the open crops grow only in the forest, the desert has only **cactus and aloe vera**
(no longer yucca), the snow nothing, burnt forest and wasteland only mushrooms. In a closed greenhouse the biome does not matter. Wild plants are not touched and
nothing is removed: yucca that already stands in the desert stays and goes on in a greenhouse.

Other mods can give their plant values of its own with the block property `IWE_Crop`, for example
`biomes=Forest+Wasteland;range=5,14,34,44,0.1;best=20,27;frost=-2,72;water=1.5;light=1;speed=1;greenhouse=1`.

The game has no cactus seed. `IWE_plantedCactus1` is new: 3 yucca fruit and 10 fibres, unlocked with the yucca seed. The harvest is yucca fruit and fibres.

## Parts

| Block | Value | Unlocked by |
|---|---|---|
| Water pipe, corner, joint, cap | join where their openings touch; an open end leaks | nothing |
| Water valve | Page Up opens, Page Down closes | electrician 25 |
| Water pump | 120 l per hour of the game, 10 W from the electricity of the game | electrician 25 |
| Small and large water tank | 200 l and 2000 l | nothing, electrician 45 |
| Rain collector | 9 m², 60 l, needs open sky | nothing |
| Water intake | 60 l per hour, must touch water, needs a pump | electrician 25 |
| Sprinkler | 5 × 5 blocks, 1 to 5 blocks below it, at most 50 l per hour | nothing |

A sprinkler needs a closed network of pipes, water, and a pump with electricity. If the pumps are too weak, all get the same share. Joined tanks stand equally high.
A tank that is half destroyed holds half, a removed one loses its water. Water and heating never mix: the same way of joining (`PipeWalk`), but separate networks.
The pump carries neighbouring pipes; a sprinkler carries nothing.

**Limit of the intake:** no block of water is taken from the lake or river. The water simulation of the game and the waters of IWE influence each other, so taking
blocks could drain a river or double water. Limited is the amount for each intake and pump.

## Technique

- Only the server calculates (`InfiniteWorld.Core/Irrigation.cs`). Blocks are looked at after a change or a question, at most one network per tick; flow is calculated
  every ten seconds. Networks that were not loaded catch up, and their plants wait for that.
- Stored in `IWE/<world>/farming-water.bin` with checksum and previous state. The rules are part of `farming.txt` (form 2, form 1 is read), plant progress has form 3
  (1 and 2 are read). Older builds cannot read the new files: [world compatibility](WORLD_COMPATIBILITY.md).
- The [progress display](PLANT_PROGRESS.md), off by default, names temperature, light and water factor, total growth, last rain or irrigation, and the state.

Tests: `tools/test-irrigation.sh` (model without the game), probe `water` in the real server over a restart. Models, colours and display were **never seen in the game**.
