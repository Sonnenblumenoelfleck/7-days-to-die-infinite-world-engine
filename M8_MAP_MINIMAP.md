# World map and minimap

State: tested without the game (geometry, tiles, settings, drawing order in a simulated picture). The colours of unpaved roads were
also checked in the real dedicated server. The corrected colours and the new loading order have not been seen in the game yet.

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

### Loading

| Slow because | Now |
|---|---|
| At most 32 records were read per frame, and unknown tiles counted too: at least 512 frames for the 16,384 tiles of the window | Batches of 1024 tiles are compared and drawn by a worker. The main thread only copies finished pixels |
| Every change uploaded the whole texture, 16 MB, up to ten times a second | Only changed squares of 256×256 pixels, at most 8 (2 MB) per frame, visible ones first |
| New data was looked at every 5 seconds at most, and a request in between was forgotten | Every half second, and the request is kept |
| On a server, only the 17×17 chunks around the reported centre arrive. Everything else in view stayed empty until the map was dragged there | The client reports several centres one after the other until the view is covered, ten per second |

What the player has explored is decided by the server alone, as before. The worker reads the plain arrays of the exploration record and
touches no object of the engine. Its batches are short, so the visible part always comes next; work for a world that was left is dropped.

The drawn window itself is the cache: 16.1 MB, fixed. For every tile it keeps a check value of the colours and of the explored neighbours.
A tile is drawn again only if this value has changed. The former cache of 24,576 single tiles (about 37 MB) is gone.

| Measured without the game, one step = one frame of 16 ms | |
|---|---|
| Whole window, nothing known | 22 steps, 0.29 s; before, 512 steps at least by its own limit |
| Visible part (336 blocks to each side) | 8 steps |
| Whole window again, nothing changed | 17 steps, no tile drawn |
| One tile, average / 95th percentile | 6–10 µs / 6–7 µs |

After opening, the client log has a line `IWE_MAP_PERFORMANCE` with the times to the first visible tile, to all visible tiles and to the
whole window, tiles per second, share of unchanged tiles, time per tile, main thread time and uploads. The same is in the HUD (`Ctrl+F8`).

### Colours

The colours are those the game computes and stores itself (`Chunk.updateFullMap`): water, blocks, buildings and vegetation alike. There was
one difference. Unpaved roads of the game are `terrGravel`, map colour 158/139/124. Roads of this generator have a surface of `terrDirt`, which
the game gives 20/50/21, a dark green. `MapRoadColors` therefore asks the game for the colour of gravel where a road bed lies: dirt on top,
gravel two blocks below. The blocks of the world and the generator stay as they are; dug up or placed soil keeps its own colour. This runs in
the client and in the server, because the server keeps the record of each player.

Areas explored earlier keep the old colour in the record until the player is near them again.

## Minimap

A round map at the top right, **off by default**. Settings are in the options, also during play:
**Esc → Options → Video → tab “IWE – Minimap”**. A change takes effect at once and is stored in `IWE/client-minimap.ini` in the user data folder.

| Setting | Values |
|---|---|
| On / off | off |
| Size | small, medium, large; follows resolution and interface scale |
| Direction | turns with the player, or north up |
| Zoom | 64, 112 or 192 blocks from centre to edge |
| Distance from the top | 0 to 400 |
| Symbols | quests, traders, places and landmarks, party, waypoints, own vehicles, everything else; each with its own switch, all on |

- The disc is drawn as a triangle fan. Its texture coordinates lie inside the circle, so no square corner can appear.
- It moves below other parts of the HUD instead of covering them.
- “Show waypoints” covers own waypoints, the quick marker and shared waypoints. The world map, the player arrow and all other symbols are not affected.
- Settings files of the first version are taken over; the two new switches start switched on.
- Colours: the game works in linear colours, but the drawing step of the minimap writes to the screen without converting back. Its texture was
  converted on reading only, which made everything much too dark. Now neither happens, and the tint of the world map (0.85) is applied.
- Symbols of the game are read from its own navigation objects. If these have an unexpected form, the symbols are missing and the map still works.
- A landmark (volcano, crater, canyon, mesa, pass, valley, lake) appears once its middle has been explored.
- A damaged settings file gives the defaults and is not overwritten until the next change.

Cost without the game: 0.05 to 0.08 ms per minimap update, 3.1 to 3.4 ms for moving the window of the world map. At most 96 tiles are compared per call.

Not built: a message when a landmark is reached, and a list of discovered landmarks.

Tests: `tools/test-map.sh`, `tools/test-native-view-ui.py`.
