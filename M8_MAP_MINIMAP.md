# World map and minimap

State: tested without the game (geometry, tiles, settings, drawing order in a simulated picture). Nothing here has been seen in the game yet.

## World map: causes of the errors

| Seen | Cause | Now |
|---|---|---|
| Flicker while panning | The whole map was cleared and drawn again every 16 blocks | The window moves; only new rows are read |
| Jump by up to 16 blocks | The texture offset changed up to 100 ms before the texture | Both change together |
| New areas appear after many seconds | Tiles were compared in a slow fixed round | Tiles in view come first |
| A tile stays old for good | Its record was copied after drawing, so a change in between was lost | It is copied before drawing |
| Opposite side visible at the edge | At the widest zoom the window was larger than the texture | The view is limited to the texture |
| Stutter at the widest zoom | The cache held exactly one view and lost everything at each step | Larger cache with 32-bit colours |

Colours come only from the exploration record of the player. Unexplored areas stay dark, on the map and on the minimap.
At most four times a second the client tells the server which part of the map it shows.

## Minimap

A round map at the top right, **off by default**. Settings are in the world map window and are stored in `IWE/client-minimap.ini` in the user data folder.

| Setting | Values |
|---|---|
| On / off | off |
| Size | small, medium, large; follows resolution and interface scale |
| Direction | turns with the player, or north up |
| Zoom | 64, 112 or 192 blocks from centre to edge |
| Distance from the top | 0 to 400 |
| Symbols | quests, traders, places and landmarks, party, waypoints |

- The disc is drawn as a triangle fan. Its texture coordinates lie inside the circle, so no square corner can appear.
- It moves below other parts of the HUD instead of covering them.
- Symbols of the game are read from its own navigation objects. If these have an unexpected form, the symbols are missing and the map still works.
- A landmark (volcano, crater, canyon, mesa, pass, valley, lake) appears once its middle has been explored.
- A damaged settings file gives the defaults and is not overwritten until the next change.

Cost without the game: 0.054 ms per minimap update, 3.1 ms for moving the window of the world map. At most 96 tiles are compared per call.

Not built: a message when a landmark is reached, and a list of discovered landmarks.

Tests: `tools/test-map.sh`, `tools/test-native-view-ui.py`.
