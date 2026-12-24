# LOD V2 – implementierter experimenteller Rendererpfad

> Abgelöst durch das [LOD-Rework](M8_LOD_REWORK.md); dieser Bericht beschreibt den früheren Stand.

Aktivierung im markierten M8-Client: `IWE_LOD_V2=1` zusätzlich zum vorhandenen
`IWE_PROCEDURAL_LOD=1`. Die M8-Startwrapper setzen letzteres bereits.
Ohne V2-Flag bleibt die bisherige Konfiguration aktiv.

## Audit und Änderungen

Die bisherige feste 17×17-Auflösung erzeugt bereits im 128-Meter-Tile 8 Meter
Vertexabstand. V2 unterstützt tatsächlich 17×17, 33×33, 65×65 und 129×129.
`LodQualitySettings` und `AdaptiveLodBuilder` liegen im reinen Generation-Modul.
Die Quadtreeplanung reicht nun bis 16.384 Meter mit Stufe 7.

| Profil | Basisraster | Abstand im ersten Tile | Standardradius | Worker | Uploads/Frame | Uploadzeitansatz |
|---|---:|---:|---:|---:|---:|---:|
| Performance | 33×33 | 4 m | 2 km | 1 | 1 | 2 ms |
| Balanced | 65×65 | 2 m | 4 km | 2 | 2 | 3 ms |
| Quality | 129×129 | 1 m | 8 km | 2 | 2 | 4 ms |
| Ultra | 129×129 | 1 m | 16 km | 2 | 2 | 5 ms |

Rasterabstände verdoppeln sich mit jeder Quadtree-Stufe. Eine begrenzte
8×8-Stichprobe der tatsächlichen Mittelpunktabweichung von der interpolierten
Geometrie wird anhand Kamera-FOV, Pixelhöhe und Entfernung auf Bildfehler
projiziert. Zu große Fehler erhöhen die Auflösung bis zum Profilmaximum.
Das ist eine Fehlerabschätzung, keine mathematische Maximalfehlergarantie:
kleine Strukturen zwischen Stichproben können unentdeckt bleiben.

In M8 werden Zellen anhand der tatsächlichen `GroundMaterial`-Oberfläche
klassifiziert, statt sie ausschließlich nach Biom einzufärben. Stein, Kies,
Sand, Schnee, Erde und Ödland erhalten getrennte Materialien. Wiederholende
prozedurale Detailtextur und Weltmaßstab-UVs ergänzen die Farbdaten. Noch keine
originalen b10-Terraintexturen, triplanaren Felsen oder flächengewichteten
Materialaggregate; jede Zelle verwendet ein repräsentatives Oberflächensample.

Die variable Auflösung ist auch in Meshindizes, UVs, Skirts und nativer
Abdeckungsmaske umgesetzt. Große Meshes können 32-Bit-Indizes verwenden.
Gemeinsame Vertices verschiedener Auflösungen stammen aus identischen globalen
Koordinaten. Bestehende Pläne bleiben sichtbar, bis der gesamte Folgeplan
bereit ist. Worker rufen keine Unity-APIs auf. Geänderte Tiles respektieren
weiterhin die vorhandenen Höhensummaries.

Quality-Einstellungen werden beim Rendererstart gelesen und gehören **nicht**
zum Generatorfingerprint. Sichtweite kann über `IWE_LOD_RADIUS` unabhängig
vom Profil eingestellt werden. Reine Fernsicht erzeugt keine nativen Chunks.

## Tatsächliche Prüfungen

CPU-Tests: alle Auflösungen, gemeinsame Kanten unterschiedlicher Auflösung,
Materialklassen, Gelände-/Entfernungsabhängigkeit der Verfeinerung, mehrere
Stufen, genau eine Blattabdeckung an unabhängigen Testpunkten bis 16 km und
unveränderter Generatorfingerprint. Die kompilierte Client-Abdeckungslogik
wurde für alle Auflösungen ohne Unity-Rendering aufgerufen.

CPU-Benchmark eines 128-Meter-Tiles inklusive M8-Materialplanung, jeweils drei
Durchläufe nach Warmup, hier gemessen:

| Raster | Rohdatenarrays | Mittlere CPU-Zeit |
|---|---:|---:|
| 17×17 | 1668 B | 1,588 ms |
| 33×33 | 6404 B | 5,953 ms |
| 65×65 | 25092 B | 23,127 ms |
| 129×129 | 99332 B | 93,777 ms |

Das umfasst weder Unity-Meshaufbau noch GPU-Upload. Werte sind kein
Frametime-/GPU-Benchmark. Reproduktion: `tools/benchmark-lod-v2.sh` im Snapshot.

## Offene Abnahme und Grenzen

Vulkan-/Shaderdarstellung, Fog, tatsächliche Kilometerfernsicht, GPU-Speicher
und Frametimes sind nicht geprüft. Ein einzelner Meshaufbau ist nicht
präemptierbar und kann das Uploadzeitbudget überschreiten. Cache-/Meshanzahlen
sind begrenzt; ein harter VRAM-Bytehaushalt fehlt.

Es fehlen Edge-Stitching, Geomorphing, eigene Hysterese und eine garantierte
Rissfreiheit. Skirts bleiben 16 Meter tief; starke Geländeabweichungen können
mehr benötigen. Die native Maske verwendet weiterhin Kollisionsbereitschaft,
deren Gleichzeitigkeit mit sichtbarer Renderbereitschaft live zu prüfen ist.
Fehlerschätzung wird bei Tilebau durchgeführt, nicht kontinuierlich pro Frame.

Vegetations-LOD, Wasser, Straßen, Brücken, Gebäude und POIs fehlen. Persistente
Summaries speichern weiterhin Höhen, keine aktualisierten Oberflächenmaterialien
oder Bauwerke. LOD V2 ist deshalb **nicht vollständig abgenommen**.

## Ingame-Konfiguration (2026-11-04)

Der Renderer verwendet nun `LodGraphicsSettings` über `LodClientSettings`.
Die normalen Grafikfenster besitzen einen IWE-Tab. Profile, Sichtweite, Geometrie,
Materialien und reale Cache-/Job-/Upload-/Tilebudgets sind einstellbar und lokal
persistent. Alte Umgebungsvariablen gelten nur bei explizitem
`IWE_LOD_DEBUG_OVERRIDES=1`; normale Startskripte sperren die Menüs nicht mehr.

Runtimeänderungen cancellen alte Jobs. Der vorherige Plan bleibt bis zum neuen
vollständigen GPU-Plan erhalten; Materialtypen alter und neuer Meshes werden
getrennt behandelt. Budgetiertes Zusammenfassen ferner Blätter erhält die
Abdeckung. Planungsarbeit läuft asynchron, mit Cancellation und einem Plan-Semaphor.
Material niedrig/mittel/hoch steuert Biomfarben/Oberflächen/Detailtextur.
Siehe `LOD_GRAPHICS_SETTINGS.md`; grafische Runtime-Abnahme steht noch aus.


## Playable Preview 1 – 2026-11-04

Join-Streaming und Runtime-Apply wurden überarbeitet: lokale Summaryinvalidierung, idempotente Speicherung, unmittelbare Präsentation erster fertiger Tiles und geometriestufenabhängige Refinementobergrenzen. Native Maskierung verlangt angezeigte native Meshes. Gemeinsame finale Straßenhöhen und Asphaltmaterialien sind im Vorschauprofil angebunden. Siehe [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).


## Playable Preview 2 – 2026-11-04

Preview 2 vereinheitlicht die ausgewählte Überdeckung, reduziert Skirttiefe, ersetzt tilelokale Normalen durch gemeinsame Höhengradienten und stimmt feinere Randvertices auf gröbere Nachbarn ab. Native finalisierte Meshvertices werden separat geprüft. Die vollständige visuelle Abnahme bleibt offen. Siehe M8_PLAYABLE_PREVIEW_2.md.
