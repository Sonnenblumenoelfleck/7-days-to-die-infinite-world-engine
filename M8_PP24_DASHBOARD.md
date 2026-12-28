# PP24: dashboard layout, scrolling and pages

State: tested in a real headless Firefox with fixture data. Not tested: real monitors, touch, other browsers, a running game server.

## Jump to the start while scrolling sideways

**Cause.** Every 500 ms the page threw away all tables of the open view and built them again. The new elements started at the left edge; a helper then wrote
the old position back. This broke running gestures, was wrong when the content changed its width, and lost selection and focus. To protect a few fields the
update stopped while they had the focus, which also blocked page changes.

**Fix.** Each page is created once and stays in the document. `web/dom.js` compares the wanted content with the existing one and writes only the differences;
rows are recognised by a key (player, world, region), not by their number. No scroll position is read or written during an update. `scroll.js` is gone.
Only when the user leaves a page its positions are noted, and set once on return, because a hidden element has none.

## Pages

Server: overview, control, players · World: worlds, world generation, equipment system, backups and migrations · Game: gameplay, seasons ·
Technology: streaming and LOD, diagnostics, logs. Seasons are a live switch. The equipment system is a property of the world without a switch.

## Layout

- All sizes follow one base size, which grows with the shorter side of the window: 15 px at 1080, 17 at 1440, 21 at 2160.
- Panels form as many columns as fit, at most four; text lines end at 80 characters. A wide table scrolls in its own box, never the page.
- Up to 1200 px width (portrait monitor, tablet, phone) the navigation is a menu bar and the content one column.

## Other defects that were fixed

- Messages of failed actions were overwritten by the next status update within half a second. Server state and action results now have separate lines.
- "Playerslots speichern" gave no confirmation and hid its error after one second.
- A second click repeated an action. Buttons ignore clicks while their action runs.
- Leaving the world generation lost the draft; an expired session as well.
- "Abbrechen" of a world creation was replaced every second, so a click could miss it.
- Answers of older requests could overwrite newer ones. `prompt` and `confirm` are replaced by one dialog with checks.
- Large lists show 100 rows and more on request (administrators: up to 2048).

## Load

Only what the open page shows is requested: the overview needs one request per second instead of about four. Answers without time series are about 40 % smaller in the test.
Updating the overview takes 2 to 3 ms in the test browser. Hidden tabs ask ten times less often.

## Tests

`python3 tools/test-dashboard-browser.py [--screenshots FOLDER]` starts the real dashboard server with fixture data and Firefox, in three parts at the same time (about a minute).
Build first with `tools/build-dashboard.sh`, `build-world-bootstrap.sh` and `build-world-manager.sh`.

- `use`: sideways position, selection and elements during updates, in steps, after resize, zoom and page change; reading position in the log; new row order; fields, focus, dialogs, browser history; number of requests.
- `assistant`: blocked direction, all steps, injected error with rollback, backups, one-time hint.
- `layout`: 12 pages in 1920×1080, 2560×1440, 3840×2160, 3440×1440, 5120×1440, 1080×1920, 1440×2560, 2160×3840, 768×1024, 390×844, and 1920×1080 at 80, 125, 150 and 200 %: nothing outside the window, no overlap, dialogs and menu reachable.
