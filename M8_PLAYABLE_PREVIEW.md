# Playable World Preview 1 – LOD streaming, Vegetation, Straßen und Blockhütten

Diese Stufe erweitert M8A optional um `roads-huts-native-deco-preview-v1`.
Sie ist eine isolierte Vorschau, keine vollständige M8B–M8E- oder Vulkan-Abnahme.
Historische Welten werden nicht migriert. Neue Implementierungsfingerprints verlangen neue Roots.

## LOD-Ursache und Änderung

Die übernommenen Live-Logs `thomas-m8-live-04-client` und
`thomas-m8-release-test-01-client` zeigen GPU-Meshes bei leerem aktivem Plan.
Jeder neu beobachtete Chunk wurde als Terrainänderung erfasst. Dekorationen
beeinflussten `GetHeight`; daraus entstanden wiederholte globale Summary-
Invalidierungen. Jeder Worker verlor bei jeder globalen Revision seine Gültigkeit,
und der Renderer präsentierte erst einen vollständig fertigen Plan.

Jetzt werden Terrainblöcke ohne Vegetation/Objekte erfasst. Unveränderte
Summaries schreiben keine neue Revision. Änderungen invalidieren nur berührte
Tiles samt gemeinsamen Randvertices und deren laufende Jobs. Erste fertige
Tiles werden sofort präsentiert; bestehende Pläne bleiben bis zur vollständigen
Ablösung erhalten. Ein Cachetreffer ersetzt auch bestehende Tile-Daten korrekt.
Bei Geometrie-/Materialwechsel werden Jobs abgebrochen, Daten verworfen und
GPU-Meshes erneut hochgeladen. Unveränderte UI-Werte erzeugen keine Revision.
Der abgeleitete Cache liegt neu in `userdata/IWE/LodTerrainSummaries-v2`;
alte Summarydateien bleiben erhalten.

Native Abdeckung maskiert LOD erst bei angezeigten Chunks mit Meshlayer und
Kollisionsmesh. Performance/Balanced/Quality-Geometrie verwendet adaptive
16→32 / 32→64 / 64→128 Zellen. Damit unterscheiden sich auch die Obergrenzen.
Der Clip und die Planung bewegen sich weiterhin mit dem Spieler.

## Biome und gemeinsame Weltquelle

Bisherige native Auditlogs zeigen korrekte gespeicherte Biom-IDs, jedoch einen
Atmosphärenkanal mit ID 0. `Chunk.GetBiomeIntensity` fällt bei fehlenden Daten
auf einen Standardwert zurück. Der neue exakt geprüfte b10-Hook verwendet für
gebundene IWE-Chunks ihre tatsächliche gespeicherte Biom-ID. Vanilla-Chunks,
fremde Chunkinstanzen und ungültige IDs bleiben im Originalpfad. Die Atmosphäre
folgt in dieser Stufe dem jeweiligen Säulenbiom ohne Vanilla-Mischung.
Dies ändert keine gespeicherten Blöcke und repariert keine alten inkonsistenten
Terrainänderungen automatisch.

`CoherentWorldSource`, Spielerdiagnose, native Höhen/Dichte/Materialien,
Bootstrap-DTM, ursprünglicher LOD-Höhenadapter und prozedurales LOD lesen
nun den finalen Advanced-Sampler. `IWE_NATIVE_BIOME_AUDIT` protokolliert im
Client Position, tatsächliche/erwartete Biom-ID und Oberfläche sowie Atmosphäre.
Ein verbleibender Live-Mismatch lässt sich dadurch von älteren gespeicherten
Chunks und noch nicht bereiter Atmosphäre unterscheiden.

## Native Vegetation

Der öffentliche b10-Vertrag `IWorldDecorator.DecorateChunkOverlapping` wird
im Vorschauprofil anstelle von `WorldDecoratorBlocksFromBiome` verwendet.
Die endliche Deco-Belegungsmap wird nicht benötigt oder vergrößert.
Nur in diesem Prozess frisch generierte Chunks erhalten Platzierungen, vor
nativer Licht-/Stabilitätsfinalisierung und Veröffentlichung. Normale Reloads
und partielle Terrain-Resets führen die Platzierung nicht erneut aus.

Der vorhandene globale Ankerplaner bestimmt Bäume/Kakteen und Bodenflora
inklusive Biom, Hang, Boden, Feuchtigkeit, Lichtungen und symmetrischer
Nachbarschaftsauswahl. Straßen und Hüttenpads sind reserviert.
Acht mod-eigene Blockdefinitionen erben vorhandene b10-Baummodelle und
Gameplayeigenschaften, verwenden aber `ModelEntity` statt des endlichen
Distant-Deco-Renderpfads. Originale Definitionen bleiben unverändert.
Die geprüften Multiblocks sind vertikal (1×H×1); Wurzeln und alle nativen
Kindblöcke gehören dadurch demselben Chunk. Die sichtbare Baumkrone darf
eine Chunkkante überragen. Breite Mehrblock-Footprints sind nicht freigegeben.
Native `.7rg`-Speicherung ist maßgeblich; gefällte Bäume werden nicht nachgesät.
Nach einem Absturz vor vollständiger Dekoration können noch unvollständige
Chunks bestehen; automatische Reparatur gespeicherter Chunks ist absichtlich
nicht implementiert.

## Erste Infrastruktur

Globale Ost-West-Korridore liegen ungefähr 2048 m auseinander. Je 1024-m-
Abschnitt sucht dynamische Programmierung auf einem 32-m-Raster eine Route,
mit Kosten für Steigung, Seitwärtsbewegung und Höhenlage. Nachbarabschnitte
verwenden identische Endpunkte und Höhen. Höhenhüllen begrenzen die
Längssteigung auf 15 %. Der Cache hält maximal 64 Abschnitte.

Die 10-m-Asphaltfahrbahn erhält Kiesunterbau und weiche Erdübergänge. Seltene
4-m-Feldwege zweigen zu ebenen Pads mit kleinen 7×7-m-Holzhütten ab.
Terrain wird mit Abtrag/Aufschüttung bis zur Fahrbahnhöhe geformt; es gibt
keine separat schwebende Straßenplatte. Das LOD zeigt dieselbe Höhe und
eine eigene Asphalt-Materialklasse. Große Einschnitte/Aufschüttungen in
schwierigem Gelände sind noch möglich; Fahrzeugfahrten sind live abzunehmen.

Die Hütten sind persistente native Blockstrukturen mit Eingang, Boden,
Wänden und Dach. Sie sind keine registrierten Vanilla-Prefabinstanzen:
Loot, Sleeper, Quests, Händler und Gebäude-Fernmodelle fehlen noch.
Nord-Süd-Hauptverbindungen, Brücken und Hydrologie sind nicht Teil der Stufe.

## Reproduzierbare Befehle

Im Repository `/home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine`:

```bash
bash tools/build-client-release.sh
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh playable-live-01
bash tools/run-client-release-test.sh server playable-live-01
# Zweites Terminal: Vulkan, normaler Steam-Client als schreibgeschützte Quelle
bash tools/run-client-release-test.sh client playable-live-01
# Drittes Terminal
bash tools/run-client-release-test.sh dashboard playable-live-01
```

`playable-live-01` muss neu sein. Die Root-Skripte lesen `config/local.env`:
Client `/mnt/SSD_Data/steamapps/common/7 Days To Die`,
Server `/home/thomas/Projects/IWE/server-b10`.
Ein frisches Release baut beide Rollen aus demselben Quellsnapshot.
Die Startskripte wählen anhand des Weltprofils den korrekten Vorschauzustand.
Ein späterer Neubuild erhält einen neuen Snapshot; vorhandene Testroots werden
nicht dorthin kopiert. Zum Weiterverwenden eines alten Releases dessen
`source`-Ordner und vorhandene M8-Wrapper direkt verwenden.

Das Dashboard verwendet die lokale Konfiguration (hier Port 8081), nicht 8080.
Vor dem Start Portbelegung und Zugangsdaten prüfen. Der Release-Startwrapper verwendet dafür die bestehende Dashboardkonfiguration
und Authentifizierung des Hauptrepositorys. Falls noch kein Passwort eingerichtet
ist: `bash tools/start-dashboard.sh --set-password` im Hauptrepository. Keine Zugangsdaten gehören in das Client-ZIP.
Der Multiplayerport wird in der erzeugten `runtime/serverconfig.xml` festgelegt.

Externe Tester verwenden `CLIENT_INSTALLATION.md`, den passenden öffentlichen
Weltprofil-Export und den im ZIP enthaltenen Launcher. Das Profil transportiert
auch die optionale Vorschaukennung. EAC bleibt für diese Harmony-Mod deaktiviert.
Windows-Kompatibilität wird nicht behauptet.

## Live-Abnahme

1. Frische Welt starten; innerhalb und außerhalb ±2048 joinen, ohne Menüwechsel.
2. `M7_LOD_METRIC`: sichtbare `lodLevels`, fortlaufende Uploads und lokale statt
   dauernder globaler Invalidierungen prüfen.
3. Geometrie niedrig/mittel/hoch ändern, Materialqualität separat ändern,
   LOD aus/ein sowie Rejoin und Neustart prüfen.
4. `IWE_NATIVE_BIOME_AUDIT` am Teststandort mit sichtbaren/geprüften Blöcken
   vergleichen. Bereits abgebaute Säulen dürfen erwartungsgemäß abweichen.
5. Bäume/Kakteen/Gras außerhalb alter Bounds ansehen, fällen, reloaden, neu joinen.
6. Asphalt-/Feldwegkreuzung und Hütten besuchen; Fahrzeugsteigung und Übergänge
   prüfen. Die explizite native Probe nennt ihre Chunkstandorte im Log.
7. Blockplatzierung, Rejoin, Zombies und normalen Multiplayer erneut spielen.

Automatische/native Ergebnisse werden separat in `M8_FULL_VALIDATION.md`
fortgeschrieben. Headless-Unity ist keine Vulkan-Abnahme.

## Native Abnahme wiederholen

Eine **weitere frische** Testwelt verwenden; die Proben fällen absichtlich
Testbäume und verändern markierte Testblöcke ausschließlich dort:

```bash
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh playable-check-01
bash tools/test-playable-preview.sh playable-check-01
```

Dieser Ablauf prüft erste Generierung, zwei Neustarts, die vorhandenen M6/M8-
Regressionsproben, neun native Grafikmenü-Controls und deren Persistenz.
Eine separate Testmod aus `tools/FeatureChildPersistenceAudit.cs` liest beim
Neustart alle vertikalen Kindpositionen der vier entfernten Baumanker.
Sie ist nur mit `IWE_FEATURE_CHILD_AUDIT=1` aktiv und gehört nicht zum ZIP.
Die Zusatzmod wartet ausdrücklich auf `GameStartDone` und den Chunkcache.
Das ist ein Test auf gespeicherte Blockreste, keine grafische Kollisionsabnahme.

Die reine Regressionssuite lässt sich unabhängig starten:

```bash
source config/local.env
python3 tools/local-regression.py /tmp/iwe-preview-regression-NEU --client "$CLIENT_DIR"
```

Auch dieses Zielverzeichnis muss neu sein. Historische Nachweise bleiben erhalten.
