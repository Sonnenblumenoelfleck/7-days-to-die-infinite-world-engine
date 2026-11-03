# M8C – Hydrologie und native Fluidgrenze

**Nicht aktiviert oder als funktionierend implementiert.** Es gibt noch keine von M8 erzeugten Flüsse, Seen oder schwimmbaren Gewässer. Das M8-Profil führt `hydrology=disabled`; Tal-/Kiesregeln sind kein Ersatz für Hydrologie.

## Konkreter b10-Blocker

Wasser ist in b10 nicht bloß ein Terrainblock. `WaterValue` besitzt `ushort mass`, `Full`/`Empty`, `SetMass(int)` (`0x0600650a`), Maximalmasse 65535. `Chunk.GetWater(int,int,int)` (`0x06005468`), `SetWater(...)` (`0x06005469`), `SetWaterRaw(...)` (`0x0600546a`) und `SetWaterSimUpdate(int,int,int,WaterValue,ref WaterValue)` (`0x0600546b`) sind unterschiedliche Pfade.

`WaterSimulationNative.Init(ChunkCluster)` (`0x06006487`), `InitializeChunk(Chunk)` (`0x06006489`), `CopyInitializedChunksToNative()` (`0x0600648a`) verwalten native Handles. `WaterSimulationApplyChanges` besitzt u.a. Änderungen pro Chunk, `ApplyChanges(Chunk,Dictionary<int,WaterValue>)` (`0x060064e9`) und Netzwerkübertragung über `NetPackageWaterSimChunkUpdate`.

**WaterSimulationNative.IsChunkInWorldBounds(Chunk), Token 0x06006488**, liest bei IL_000e `World.GetWorldExtent`, prüft danach X/Z×16 gegen Min/Max und verwirft Außenchunks. Das ist eine weiterhin vorhandene endliche Annahme, die durch M6-Bewegungs- oder M8-Materialänderungen nicht beseitigt wird. Einfach Wasser zu schreiben oder diese Prüfung global abzuschalten wäre kein sicherer Gewässeradapter.

Rohmetadaten und IL: `artifacts/analysis/m8/water-decoration-metadata.json`, `decor-water-il.txt`. Es wurde kein Wasserpatch installiert.

## Nächster integrierbarer Entwurf

Ein versionierter hierarchischer Einzugsgebietsgraph benötigt globale Knoten- und gemeinsame Randportidentitäten. Niedrig aufgelöste Heightfields bestimmen Gefälle und Senken; lokale feinere Planung verfeinert nur bereits vereinbarte Abflüsse. Strict-downhill-Potential und explizite Basin-/Mündungsentscheidungen verhindern Zyklen und unbegründete Bergaufsegmente. Begrenzte Nachbarschaftsplanung allein beweist noch keine vollständige Flow Accumulation für beliebig große Einzugsgebiete.

Erst danach gemeinsam Terrainbett/Ufer/Wasseroberfläche erzeugen und dieselbe modifizierte Höhe an native Chunks, DTM/LOD und Spawn-/Straßenplanung geben. Quellen/Senken und Fluidhandles müssen über Load/Unload konsistent bleiben; gespeicherte Änderungen haben Vorrang. Erforderliche native Abnahme: Schwimmen, Oberflächen, Leckage an ungeladenen Nachbarn, Simulationsbudget, Netzwerk und voller Neustart. Keine Noise-Wasserstreifen als fertiges Flussnetz.
