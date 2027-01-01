# Progress of a planted plant

Look at a plant you have planted and read how far it is. **Off by default.** Options, tab "IWE – Pflanzen", "Wachstumsfortschritt anzeigen".

```
Kartoffel
Wachstumsfortschritt: 61 %
Wachstumsfaktor: 1,25× (Künstliches Licht)
```

```
Kartoffel
Wachstumsfortschritt: 61 %
Wachstumsfaktor: 0,00× (Zu kalt)
Pflanzenstatus: Froststress – Pflanze lebt
```

- Only while the crosshair is on the plant, up to 6 m away. No list, no marks in the world.
- The setting belongs to this player (`plantProgress` in `IWE/client-farming.ini`). It changes no rule and nothing for others.
- The long diagnosis (Ctrl+F7) has its own switch in the same tab. With both on, the short lines stand above it.
- Needs a dedicated server with IWE. Also works with seasons or farming off; then the factor is 1,00× or 0,00× by the light rule of the game.

## What the number means

| | |
|---|---|
| 0 % | just planted |
| in between | time of all finished stages plus the part of the present one, divided by the time of the whole way at speed 1.00 |
| 100 % | ripe, and nothing else; rounded down before, so 99 % is the highest |

- The ways are read from the blocks of the game: 18 plants in V3.4, usually two equal stages, trees four. Plants of other mods are found the same way.
- The server calculates it for the moment of the question: from the stored progress up to now, with temperature, light, lamps and electricity as they really were. Not estimated from the clock. Cold, darkness and power failures stop it; it never goes back.
- It is stored with the progress of the plant and continues after a restart.
- Asking changes nothing in the plant.

Reasons: kein Licht (night), künstliches Licht, nicht genügend Licht, Lampe ohne Strom oder aus, zu kalt, zu heiß, Winterruhe, ungeeignetes Biom, Gewächshaus undicht or zu groß, kein Strom, no heating or cooling, Froststress, Hitzestress, erfroren.

## Limits

- The game does not store who planted something. "Planted" means: a plant that grows from a seed of players. Wild plants show nothing. Ripe snowberries are the same block wild and planted and always show 100 %.
- Without farming rules the moment of the next stage comes from the schedule of the game. Too dark at that moment, the game repeats the whole stage; the number then goes back to the start of the stage.
- Plants from before the rules were switched on count by the schedule of the game until their first look, at most one stage.
- A power failure or a door matters to within seconds, temperature in quarters of an hour of the game.
- Up to 20,000 plants cost nothing extra: one question a second and player, only for the plant looked at, about 7 µs for the server.

## Tests

```
bash tools/test-farming.sh progress
python3 tools/test-native-view-ui.py
tools/test-native-server.sh --probe grow-progress --cycles 2
```

Results of the real server are in the [server tests](NATIVE_SERVER_TESTS.md). The display itself and the tab have **never been seen in a real client**: [test plan](INGAME_TEST_PLAN.md#16f-progress-of-a-plant).
