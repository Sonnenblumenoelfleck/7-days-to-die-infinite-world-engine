# M7 – Prozedurale LOD-Architektur

PP7 adds authoritative static block snapshots, revision manifests, native-shape structure proxies and renderer-ready coverage. The quadtree remains a hybrid surface pipeline; see [PP7 report](M8_PLAYABLE_PREVIEW_7.md) for implementation limits and current validation.


Zielversion b10, Unity 2022.3.62f2. M7 ist eine optionale Erweiterung der markierten, eigenständigen M6-IWE-Welten. Keine neue spielbare Chunkart.

## Datenfluss

`Welt-ID + gesperrtes coherent-v2-Profil + Int64-Tile-ID → Quadtreeplan → begrenzte CPU-Jobs → Höhen-/Biomgitter → Unity-Mesh → kameragebundene DrawMesh-Aufträge`.

`ProceduralTile` hat Int64-X/Z und eine Stufe; Basisgröße 128 Blöcke, Größe `128 << Level`. Alle Gitter besitzen 17×17 Höhenvertices und 16×16 Biomzellen. Die Tileplanung hängt von Spielerposition und Sichtweite ab, nicht vom 4096er-Raster. Ein adaptiver Quadtree deckt den Sichtkreis ohne überlappende Blattflächen ab. Negative Koordinaten verwenden Floor-Division. Multiplikation/Addition nahe Int64-Endwerten bricht bei Überlauf ab, statt Koordinaten zu kürzen.

Sampler und CPU-Tileklasse liegen im bestehenden Generation-Projekt. Sie besitzen keine Unity-, Blockarray-, ChunkProvider-, Entity-, Kollisions- oder Netzwerkabhängigkeit. Der Terrainalgorithmus und dessen Fingerprint werden nicht verändert.

## Budgets und Lebenszeit

- Sichtweite `IWE_LOD_RADIUS`, 256..8192, Standard 2048 Blöcke.
- Höchstens 256 Blätter je Plan; ein unvollständiger Plan wird bei Budgetfehler nicht still akzeptiert.
- Zwei gleichzeitige CPU-Tasks, keine unbegrenzte Workqueue. Die sortierte endliche Planliste priorisiert Nähe. Eine laufende Planumstellung wird fertiggestellt, bevor die nächste geplant wird; dies begrenzt Churn, kann bei schnellem Reisen aber sichtbare Verzögerung verursachen.
- CPU-LRU 128 Tiles; höchstens zwei GPU-Pläne, also 512 Meshobjekte. CPU-Arrays, die aktive GPU-Tiles zur Rekonstruktion behalten, sind zusätzlich durch diese 512 Objekte begrenzt.
- Höchstens zwei Mesh-Erstellungen/Neuaufbauten pro Frame. Der bisherige Plan bleibt erhalten, bis der nächste komplett hochgeladen ist.
- Nur UnityUpdate erzeugt Meshes/Materialien, verändert Kameradaten oder ruft Graphics.DrawMesh auf. Hintergrundjobs verwenden nur den reinen Generator und kleine Summarydateien.
- Frustum-Culling über Unity-Kameraebenen; endlicher Sichtkreis bereits im Plan. Weltende cancelt Worker, entfernt Meshes/Materialien und stellt vorherige Fernsicht/Kamera-Clipweite wieder her. Abgeleitete Summary-Schreibjobs können kurz weiterlaufen; sie ändern keine nativen Blöcke.

Die bestehenden nativen Formate werden nicht auf Int64 erweitert. Die reine Tileplanung kann große Int64-Koordinaten verwenden; die aktuelle Clientdarstellung folgt weiterhin den nachgewiesenen nativen Spielerkoordinaten und `Origin.position`. Keine neue globale Floating-Origin-Verschiebung.

## Materialien und Übergänge

Vier flache, beleuchtete Biome-Materialien auf dem tatsächlich zur Laufzeit gesuchten Unity-Standardshader. Fehlender/unsupported Shader deaktiviert nur M7-LOD mit verständlichem Fehler; es wird keine funktionierende Grafik behauptet. Native Textursplats, Wasser, Gebäudegeometrie und Vegetation werden nicht nachgebildet.

Gemeinsame Randhöhen derselben Stufe kommen aus exakt denselben globalen Samples. Skirts kaschieren unterschiedliche LOD-Randauflösungen. Eine Oberfläche aus geringer aufgelösten Höhen kann kleine Felsen, Höhlen, Überhänge und schmale Gebäude nicht darstellen. Dies ist ein Heightfieldrenderer, kein volumetrischer Fernrenderer. Skirts, Normalenübergänge, Schatten/Fog und maximale lokale Höhendifferenzen benötigen grafische Abnahme; universelle Rissfreiheit ist nicht belegt.

Der Client erfasst alle 250 ms die nativen Chunks mit fertig hochgeladenem Kollisionsmesh. Ein LOD-Quad wird nur ausgeblendet, wenn dessen gesamte Fläche durch solche Chunks gedeckt ist. Beim Unload werden die betroffenen LOD-Indizes erneut hergestellt. Entfernte unveränderte Meshes werden nicht neu aufgebaut. Uploadbudget und Snapshotintervall können einen kurzen Übergangsversatz verursachen; eine garantierte lückenlose Darstellung ist noch nicht bewiesen.

Die native endliche UnityDistantTerrain-Datenquelle bleibt für Kompatibilität bestehen. Sobald der erste eigene Plan bereit ist, wird ausschließlich deren `visibleParentObj` für die gebundene IWE-Clientwelt deaktiviert. Bei Stop/Fehler wird der frühere Aktivzustand wiederhergestellt. Keine Änderung von Config.DataWidth/DataHeight und keine globalen Heightmaparrays. Die noch vorhandenen endlichen Legacy-LOD-Ressourcen werden damit nicht vollständig eingespart.
