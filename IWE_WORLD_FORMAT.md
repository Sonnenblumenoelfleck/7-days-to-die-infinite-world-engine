# IWE-Weltformat 1 – V3.4.0 b10

Eine IWE-Welt ist zunächst ein eigenständig erzeugter endlicher Weltordner für den originalen `ChunkDataDriven`-Provider (Enumwert 4). Es gibt keinen erfundenen nativen Provider-Enumwert „IWE“. Die Mod bindet `coherent-v2` an die vorhandenen Höhen-/Dichte-/Biomabfragen und den Client-LOD-Pfad.

## Unveränderliche IWE-Identität

`.iwe-world` verwendet das kanonische UTF-8-Textformat `IWE-WORLD-1` mit genau neun Feldern:

- `id`: neu erzeugte UUID; dauerhafte IWE-Weltidentität.
- `name`: sicherer Weltordnername, hier `IWE_World_001`.
- `seed`: Seed der autoritativen Coherent-Datenquelle.
- `size`: Kantenlänge des endlichen Bootstraprasters.
- `algorithm`: `coherent-v2`.
- `profile`: SHA256 des kanonischen `.iwe-coherent-profile`.
- `createdUtc`: UTC-Erstellungszeitpunkt.
- `implementation`: SHA256 des kompilierten Samplerquelltexts `CoherentTerrain.cs`.
- `status`: `raster-ready`; besagt weder „native Chunks vorgeneriert“ noch „Multiplayer abgenommen“.

Identität und Profil liegen im Weltordner und im markierten Testroot. Beide Kopien müssen exakt übereinstimmen. Der Profilfingerprint umfasst Seed, Bounds, Landschaftsprofil und Cachebudget. Sampleränderungen werden zusätzlich über `implementation` erkannt. Änderungen erfordern zunächst eine neue Welt, keine automatische Migration.

Die UUID wird im IWE-Handshake verwendet und in SQLite gegen die vollständige kanonische Definition geprüft. Eine andere Welt mit demselben Seed wird nicht unbemerkt als dieselbe IWE-Welt behandelt. Der native Serializer erzeugt außerdem einen eigenen nativen GUID-/Savezustand; dessen Lifecycle bleibt beim Originalspiel.

## Native Eingabedateien

Die folgenden Pfade/Methoden wurden direkt an der vorhandenen b10-Serverassembly geprüft (SHA256 siehe VERSION_COMPATIBILITY.md).

| Datei | Produzent und geprüfter Leser | Format / Invariante |
|---|---|---|
| `main.ttw` | `WorldState.SetFrom(World, EnumChunkProviderId)`, `ResetDynamicData()`, `Save(Stream)`; `World.LoadWorld(...)/MoveNext` | Originalserializer, kein selbst erfundenes Binärformat. Header der Probe `ttw\0`, natives Saveformat 23, b10-Versionsdaten. Keine Kopie eines Welt-/Saveheaders. |
| `map_info.xml` | IWE; `GameUtils.WorldInfo.LoadWorldInfo(AbstractedLocation)` | `MapInfo`, Name, Modes, `HeightMapSize=W,H`, Scale 1, FixedWaterLevel false, RandomGeneratedWorld false. Namen und Eigenschaften gegen `WorldInfo.Save` verifiziert. |
| `dtm.raw` | IWE; `HeightMapUtils.LoadHeightMapRAW` / Raw-Chunkprovider | Headerlos, `W*H*2` Bytes, Little Endian UInt16, `truncate(height * 257)`. X steigt innerhalb einer Zeile, Z von Süden nach Norden. `TerrainFromRaw.checkCoordinates` addiert die halbe Weltgröße. |
| `biomes.png` | IWE; `WorldBiomeProviderFromImage.Init/GetBiomeAt` | RGBA8, volle Bootstrapgröße. PNG-Zeilen top-down, Unity-Grids bottom-up. Wald `004000`, Wüste `FFE477`, Schnee `FFFFFF`, verbrannt `BA00FF`; gegen b10-biomes.xml geprüft. |
| `splat1.png`–`splat4.png` | IWE; `ChunkProviderGenerateWorldFromRaw.Init/processFiles` | Selbst geschriebene RGBA8-PNGs, zunächst leer. Keine Straßen-/POI-Masken. Native Biommaterialien und Oberflächen stammen aus Coherent/native b10-Definitionen. |
| `water_info.xml` | IWE; `WorldDecoratorPOIFromImage.InitData` | `<WaterSources/>`; absichtlich keine Seen/Flüsse/Quellen in dieser ersten Welt, kein künstlicher globaler Meeresspiegel. |
| `prefabs.xml` | IWE; `WorldDecoratorPOIFromImage.InitData` | `<prefabs/>`; keine Städte, Händler oder POI-Liste einer anderen Welt. Entsprechende Quest-/Händlerfunktionen sind nicht zugesichert. |
| `spawnpoints.xml` | IWE; `SpawnPointManager.Load` | `spawnpoints/spawnpoint` mit ganzzahligen XYZ und Rotation. Position aus demselben Sampler; Wald, hinreichend hoch, geringer lokaler Höhenunterschied, Abstand zum Rand. |
| `radiation.png` | IWE; nativer Biome-/Strahlungspfad | Eigenes 128²-RGBA-Raster: roter Außenrand, schwarze sichere Innenfläche. Keine globale Abschaltung von Gefahren oder WorldBounds. |

`IWE-SOURCE-SHA256` bindet alle selbst erzeugten Eingaben einschließlich Identität und Profil. Die native `main.ttw` entsteht danach im echten Mod-Init durch den verifizierten Originalserializer. `distribution.txt` enthält tatsächlich gezählte Biome/Landschaftsformen, `bootstrap-stats.txt` die gemessene Rastererstellungszeit. Es werden keine absoluten Installationspfade in den Weltordner geschrieben.

`version.txt`, alte `splat*_processed`-Bilder, Navigations-/Kartencaches und ursprüngliche Regionen werden nicht importiert. Nicht jede denkbare optionale Vanilla-Datei wurde einzeln entfernt/getestet; die dargestellte selbst erzeugte Minimalmenge wurde tatsächlich vom Dedicated Server geladen. Die Inputliste ist ein empirisch funktionierender Vertrag, kein Anspruch auf die theoretisch kleinste Dateimenge.

## Native abgeleitete Dateien

`ChunkProviderGenerateWorldFromRaw.processFiles` erzeugt `dtm_processed.raw`, verarbeitete und halbierte Splatbilder sowie `checksums.txt`. Diese gehören dem Originalspiel. Die Vorbereitung startet dafür den echten Server kontrolliert offline und kopiert erst danach die **eigenen** fertig verarbeiteten Weltdateien zum Client. Die Prüfsummenliste der unveränderlichen IWE-Eingaben bleibt separat erhalten.

Originaler Clienttransfer: `GameUtils.GetWorldFilesToTransmitToClient` bevorzugt vorhandene `_processed`-Dateien gegenüber ihren Quellen und überträgt `checksums.txt` nicht. Die Reproskripte verlassen sich nicht auf einen bislang ungeprüften automatischen Download: Der Client erhält die passenden eigenen Weltassets vorab. Die tatsächliche Netzwerk-/Grafikabnahme bleibt trotzdem erforderlich.

## Zwei Seedverträge

7DTD initialisiert den nativen Seed beim ersten Save aus `GameName.GetHashCode()`; Clients verwenden entsprechend `GameNameClient`. Ein einfach in `main.ttw` eingetragener Seed wird dabei überschrieben. IWE verändert diesen nativen Vertrag nicht.

Der native Savename wird deshalb aus dem Profil abgeleitet: `IWE_` plus die ersten 16 Hexzeichen des Profilfingerprints. Native Vegetations-/Simulationszufallsquellen sind damit deterministisch an dasselbe Profil gebunden. Die eigentlichen Höhen, Dichten, Biome und Materialien verwenden unmittelbar den konfigurierten IWE-Seed. Dashboard und Logs unterscheiden `seed` (native Simulation) von `terrainSeed` (IWE). Der numerische Native-Hash ist build-/Monoabhängig und kein portables Weltformat.

## Persistenz und Grenzen

- Native `.7rg` und übrige native Save-Dateien sind alleinige Quelle für Blockänderungen.
- SQLite speichert World-ID/Profil/Seed/Format und logische Coherent-Regionpläne, keine konkurrierenden Blockdelta-Daten. Neue Welten verwenden keine Lebenszyklus-Testregionen als Terrainplan.
- `iwe_bootstrap.definition` schützt die vollständige Identität; der transaktionale `committed_run` wird erst nach geordnetem Plansave erhöht. Regionpayloads bleiben Terrainpläne und werden nicht als Laufzähler überschrieben.
- `IweWorldBootstrapper.Create` baut in einem eigenen temporären Verzeichnis und benennt dieses erst nach erfolgreicher Erstellung um. Vorhandene Zielwelten werden nie überschrieben. Prüfsummen erkennen unvollständige Dateien nach einem Absturz; Native-Save und SQLite besitzen getrennte Verantwortungen.
- Gegenwärtig 4096×4096, native Bounds ±2048 und Y 0…255. Kleinere 1024/2048-Raster sind vom Schreiber und den originalen Flat-Helperzweigen berücksichtigt, aber nur 4096 ist hier im echten nativen Weltstart abgenommen.
- Endliche DTM-/Biom-/Splatarrays, Bounds-/Randabfragen, Int32-Blockpositionen, gepackte native Chunkkeys, Netzwerkpositionen, Karte und Unity-Floats bleiben Voraussetzungen. Eine spätere Erweiterung muss diese Verbraucher ersetzen oder übersetzen. Int64-IWE-Koordinaten allein beseitigen diese Grenzen nicht.
