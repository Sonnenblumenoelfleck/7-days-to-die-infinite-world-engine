# PP21: regional character, roads and landmarks

Option `regionCharacter=1` of **new** `natural-v1` worlds; the dashboard sets it by default for them. Without the option the profile text and every generated
block are the same as before (32 stored digests, `tools/legacy-generator-contract.py verify`).

- **Towns** get a character from their surroundings: general, farming, suburb, industrial, mountain, desert, riverside or outpost. It changes size, zones and choice of buildings.
- **Roads** have three classes: highway (13 blocks wide), country road (9) and dirt track (7). The distant view shows the same width and surface.
- **Wild regions**: about 16 % of the 3×3-cell areas have no towns, never at the start.
- **Landmarks**: rural buildings prefer places near volcanoes, craters, canyons, mesas, passes, valleys and lakes, connected by tracks.
- The dashboard preview shows character, road class and landmarks. The minimap shows explored landmarks.

A plan takes 195 ms instead of 189 ms. Tests: `tools/test-regions.sh`.

Not built: new building types (all buildings are those of the game), bridges beyond the existing road rules, and messages on discovery.
