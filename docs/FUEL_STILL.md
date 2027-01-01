# Fuel still

A station that turns corn into gas: **100 corn give 2,500 gas in 300 seconds**. Nothing else is needed but a fire.

| | |
|---|---|
| Block | `IWE_fuelStill`, "Fuel Still" / "Benzindestille". Model, material, hit points and repair of the workbench of the game |
| Recipe of the station | Workbench: 30 forged iron, 15 mechanical parts, 12 pipes, 50 cobblestones, 5 duct tape |
| Unlock | Workstation magazines 46, shortly before the chemistry station |
| Items | `foodCropCorn` (stack 125), `ammoGasCan` (stack 10,000: four batches) |
| Fire | Three fuel slots. Everything that burns in a campfire; one wood lasts 50 s, so a batch takes 6 wood |
| Slots | 3 modules, 3 fuel, 6 output, queue of 4 |

The normal workbench is unchanged and does not know the recipe. In worlds without IWE terrain the still works too, but like a forge: its fire burns even without work.

## Rules

- No work without fire. Switched off or out of fuel, a batch pauses and goes on where it was.
- The fire uses fuel only for work that finds a place for its gas. With an empty queue or a full output it stays lit and uses nothing.
- A station in a chunk that was not loaded catches up like a forge, and only as far as its fuel reached.
- Destroyed: fuel, modules and gas fall into a container as in the game. The corn of batches that are not finished comes back too; the game itself would lose it.
- It can be picked up only when it is empty, modules included.
- Several players: the game lets one player at a time use a station. This is the same code as for the forge.

## Time

`craft_time` of the recipe with `craft_area="IWE_fuelStill"` in `Config/recipes.xml` of the core module, in seconds. Server and client need the same file. The counts do not change with skills.

## Modules

The three slots take any item and store it. **They have no effect**: no speed, no yield, no recipe.

For later: `StillModules.Register(item, effect)` in `InfiniteWorld.Core/FuelStill.cs`. The still already asks there for its use of fuel (`StillEffect.Fuel`, 1 = unchanged), and nothing is registered.
Speed and yield are left out on purpose: while the window is open the game calculates work in the client, so they need a change there as well. Capacity means the stack size of the product in `NativeStill.Needed`
and in the game. As soon as the first module exists, `required_tools` in `Config/XUi_InGame/windows.xml` can limit the slots to modules.

## Window

`workstation_iweFuelStill` has the windows of the campfire in the same order, with "Modules" in place of "Tools". It uses only controllers of the game (`XUiC_WorkstationWindowGroup`, `XUiC_WorkstationToolGrid`, `XUiC_RequiredItemStack`).
Compared with the files and classes of V3.4.0 b10. **Never seen in a client.**

## Tests

```
tools/test-fuel-still.sh
tools/test-native-server.sh --probe still --cycles 2
```

On the real server with real blocks and tile entities, the clock of the station set by the test:

| Step | Result |
|---|---|
| Two batches | 5,000 gas for 600 s of fire; 3,000 s without work: no fuel used |
| Without fire, without fuel, switched off | no work |
| 3 wood | paused with 150 s left, finished after new fuel |
| Full output for 20,000 s | no fuel, no work; one freed slot: four batches for 1,200 s of fire |
| Modules filled | same time, same fuel, same gas |
| Bytes for storage and for clients | read back equal |
| Destroyed with 5 batches open | gas, wood, water complete, 500 corn; not twice |
| 47 stills with different work | each one correct; 8 µs for one tick |
| Server restarted while working | queue, gas, fuel, fire and modules equal, then finished |

Not tested: the window, taking and putting with the mouse, two real players.
