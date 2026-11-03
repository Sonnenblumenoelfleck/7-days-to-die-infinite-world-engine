# Weltgrenzenanalyse – 7DTD V3.4.0 b9

Stand 2026-11-02. Beide bekannten Assembly-CSharp-Hashes wurden erneut geprüft. Die Analyse basiert auf konkreten Mono.Cecil-Metadaten und IL, nicht auf älteren Modding-Beispielen. Reproduzierbar mit `bash tools/analyze-native-world.sh`; ausgewählte Befunde stehen in `Documentation/native-world-server-v340b9.txt` und `native-world-client-v340b9.txt`. Das ist eine gezielte Analyse kritischer Pfade, keine vollständige Untersuchung aller Gameplay-Verbraucher.

## Unterschiedliche Grenzen

| Schicht | Verifizierter Pfad / Datentyp | Grenze und Konsequenz |
|---|---|---|
| Weltadresse | `World.GetWorldExtent(out Vector3i,out Vector3i)` delegiert an `ChunkCache.ChunkProvider.GetWorldExtent` | Int32-Vektoren; keine eigene Int64-Domäne |
| RAW-Welt | `ChunkProviderGenerateWorldFromRaw.GetWorldExtent` (Servertoken 0x060056fb) | X/Z = ±(heightMapWidth/Height * heightMapScale / 2), Y 0..255. Vorhandene Mapdaten bestimmen das endliche Rechteck |
| Spieler-/Gameplaygrenze | `World.IsPositionInBounds(Vector3)` (0x06005cae) | Für GameWorld Navezgane explizit ±2900; für andere reguläre Welten Randabzug von 90, Playtesting gesondert. BoundsInt und RoundToInt werden verwendet. Das ist eine andere Prüfung als ±3072 |
| Chunkfenster | `ChunkManager.DetermineChunksToLoad()` (0x06005642) | Beobachterpositionen sind Vector3/Single; Fastfloor -> Int32 -> World.toChunkXZ. Aktives Beobachterfenster ist kein Weltgrößenbeweis |
| Chunk-ID | `WorldChunkCache.MakeChunkKey(int,int)`, `extractX/Z(long)` | Je Achse **24 Bit**, gepackt in Int64; Dekodierung signiert. Eindeutig nur -8388608..8388607 Chunks pro Achse. Der Long ist keine beliebige globale Int64-X/Z-Adresse |
| Chunkdaten | `Chunk.m_X/m_Y/m_Z`, `Chunk.read(reader,uint,bool)`, `write(writer,bool)` | Die drei Koordinaten werden im Chunkpayload als Int32 gelesen/geschrieben |
| Paket-Overwrite | `NetPackageChunk.read/write` | Nur bei bOverwriteExisting zusätzliche X/Y/Z als **Int16**, trotz Int32-Feldern. Das begrenzt diesen Pfad auf -32768..32767 Chunkkoordinaten, nicht alle Chunkpayloads pauschal auf Int16 |
| Entity-/Spielerpaket | `NetPackageEntityPosAndRot.read/write` | Position und Rotation über ReadSingle/Write(Single), Vector3 bzw. Quaternion; keine Double-/Int64-Weltposition |
| Karte | `NetPackageMapPosition` | entityId Int32, mapMiddlePosition Vector2i über StreamUtils. Weitere Karten-/Nav-Verbraucher sind vor einer Erweiterung separat zu verfolgen |
| Regiondatei | `RegionFileSectorBased.ChunksPerRegionPerDimension=32`, `ChunksPerRegion=1024`, `SECTOR_SIZE=4096` | Dieses native Dateiformat verwendet 32x32 Chunks. Die IWE-Standardregion 512 Blöcke entspricht dessen horizontaler Kantenlänge, bleibt aber ein unabhängiger logischer Besitzbereich |
| Rendering/Physik | `Origin.position/OriginPos`, `ChunkGameObject`, Transform-/Meshpfade | Unity-Single-Koordinaten; keine durch Metadaten belegte universelle sichere Kilometergrenze. An realen Objekten messen |

Eine 32K-Karte würde mit ungefähr ±1024 Chunks noch in den genannten Paket-/Keyachsen liegen. Diese Zahlen beweisen jedoch weder RWG-/RAW-/Texture-/POI-/Speicherunterstützung noch funktionsfähiges Rendering. Die Int16-Stelle ist ein langfristiger Adressierungsblocker, nicht bereits der Nachweis eines 32K-Verbots.

## Laden, Generieren, Speichern und Übertragen

`ChunkProviderGenerateWorld.GenerateChunksThread(ThreadInfo)` holt über `World.GetNextChunkToProvide()` einen Schlüssel, behandelt Int64.MaxValue als ungültigen Sentinel und ruft `GenerateSingleChunk(ChunkCluster,long,bool)` auf. Dieser Pfad prüft vorhandene Cacheeinträge, verwendet `RegionFileManager`, dekodiert die gepackten X/Z, holt einen Chunk aus dem Pool und setzt dessen Int32-Koordinaten. Er führt anschließend die originale Terrain-/Dekorationspipeline aus. Es ist kein Beleg, dass beliebige Außenkoordinaten sinnvolle Terrainwerte erhalten.

Der RAW-Provider hängt an endlichen Heightmaps, Biomen, Splats und POI-Daten. `GetHeight(int,int)` delegiert an `HeightMap.GetAt(int,int)` und fängt Fehler mit Log plus 0-Rückgabe ab. `HeightMap` enthält Int32 w/h/scaleShift und UInt16-Daten; interpolierte Pfade verwenden unter anderem Indexmasken. Daraus folgt keine korrekte prozedurale Fortsetzung außerhalb der Dateien. Ein wiederholtes, geklemmtes oder fehlerhaftes Sampling wäre kein neues konsistentes Terrain.

`WorldChunkCache` verwaltet Chunkobjekte mit ReaderWriterLockSlim. `ChunkCluster.UnloadChunk(Chunk)` und der Provider-/RegionFileManager-Pfad besitzen den nativen Speicher-/Freigabelifecycle. IWE ruft diese Funktionen in diesem Meilenstein nicht auf. Chunkdaten gehen über `NetPackageChunk` und den ursprünglichen ProcessPackage-Pfad an den Client; eigene Int64-Metadaten ersetzen diesen Payload nicht.

## Warum noch kein Grenzpatch aktiviert wird

Ein vergrößertes GetWorldExtent beseitigt weder die Navezgane-Sonderprüfung noch fehlende Mapdaten, Biome, Gewässer, POIs, Distant Meshes oder Kartenränder. Ein Prefix auf IsPositionInBounds könnte eine Gameplayprüfung verändern, aber keine fehlenden Chunks bereitstellen. Die beobachtete Debug-/Flyposition Z=3082 beweist nur eine Spielerposition außerhalb des gemeldeten Rechtecks; sie beweist kein neues Terrain und keine Grenze-freie Simulation. Ebenso beweist eine Flymode-Spielerhöhe über 255 keine Erweiterung der nativen Voxel-Höhe.

Der sicherste nächste native Versuch ist zunächst eine **endliche, vollständig erzeugte separate Testwelt** mit überprüften Terrain-/Biome-/Splat-/POI-Dateien und unveränderter Originalsimulation. Ein größerer zentral ausgerichteter RAW-Datensatz verschiebt die Pixel-/Weltzuordnung; bestehendes Terrain darf nicht unbemerkt verschoben werden. Für dynamisches Anfügen einzelner Regionen braucht es einen nachgewiesenen Provider-/Samplingadapter samt vollständiger Clientdatei-/Netzabstimmung. Diese Pipeline ist noch nicht implementiert.

## Isolierter Übergangsprototyp

`BoundaryHeightFixture` erzeugt zwei unabhängige IWE-Height-Fixtures für Regionen (5,0) und (6,0). Die gemeinsame Geisterkante liegt bei X=3072. Ein global gesampeltes, ganzzahlig interpoliertes Feld sorgt für identische Randwerte; beide Payloads werden separat in SQLite gespeichert und erneut gelesen. Es gibt keine Änderung an Navezgane, keine nativen Blöcke, keine Meshes oder Kollisionen und keine behauptete nahtlose Spielfunktion. Die bestehende Navezgane-Höhe wird nicht als Randbedingung eingelesen; Kontinuität zum Originalterrain ist daher ausdrücklich nicht belegt.

Native Implementierungsblocker: endliche Daten-/Koordinatenzuordnung des RAW-Providers, alle weiteren GetWorldExtent-Verbraucher, native Biome/Dekoration, Clientmap-/Distant-Meshdaten und reale Physik-/Netz-/Persistenztests. Ein umfassender Grenzübergang bleibt offen.


Weitere verifizierte Alternative für einen späteren kontrollierten Spike: `ChunkProviderGenerateFlat.GetWorldExtent(out Vector3i,out Vector3i)` liest die aktuellen ChunkMinPos/ChunkMaxPos und multipliziert mit 16. Das ist kein generischer Abschnitts-RWG-Adapter und kein Nachweis einer multiplayerfähigen Außenwelt; Providererzeugung, Editor-/Spielmodus, Persistenz und Clientverhalten dieses Pfades sind vor Nutzung noch zu prüfen. Im vorhandenen Multiplayer-Save wurden originale r.X.Z.7rg-Dateien unter Region gefunden; sie wurden nur aufgelistet, nicht verändert.

In den untersuchten räumlichen Pfaden wurde keine globale Double-Position gefunden. Double kommt unter anderem für Diagnose-/Zeiten vor; diese Felder erweitern nicht den räumlichen Wertebereich. Ebenso sind Regiondatei-Sektoroffsets (z.B. Int16 in GetLocationInfo) keine X/Z-Weltkoordinaten.

## Ergänzung Meilenstein 3B/4

Die nun tatsächlich erzeugte originale 6144er-RWG-Welt ist ebenfalls endlich (±3072), ihre Größe wurde anhand der installierten Dedicated-Konfiguration gewählt. Der neue **optionale** Prefix auf `ChunkProviderGenerateWorld.generateTerrain(World,Chunk,GameRandom)` erzeugt innerhalb einer separaten Testkopie Terrain für X=0..1023/Z=0..511. Er ändert weder GetWorldExtent noch IsPositionInBounds. Der relevante erste native Bereichsübergang liegt bei X=512 zwischen zwei IWE-Bereichen; ein echter Spielerübertritt ist noch offen.

Navezgane-Randbedingungen bei X=3072 bleiben ungelöst. Der Prototyp ändert keine RAW-Karte oder Distant-/Nav-Daten, und die siebenparametrige Resetpipeline bleibt original. Dies sind konkrete Integrationsgrenzen, keine gelöste unendliche Welt. Der native Speicherpfad verlangt Dekorationsabschluss (`RegionFileManager.MakePersistent` überspringt NeedsDecoration); dieser Befund wurde durch einen fehlgeschlagenen und anschließend korrigierten Neustarttest überprüft. Details in RWG_ANALYSIS.md und WORLD_GENERATION_VALIDATION.md.

## 4A: keine unkontrollierte äußere Freigabe

GetRadiationAt und WorldBoundsUpdate sind getrennte Mechanismen: die Image-Strahlung wird u.a. in EntityPlayerLocal.OnUpdateLive, World.IsPositionRadiated und der Kartenüberlagerung gelesen. WorldBoundsUpdate ruft dagegen InBoundsForPlayersPercent auf und erzeugt Rückstellkraft/ttWorldEnd. Zusätzlich konsumieren Platzierung, Schutz, Angriffe und Quests Bounds. Eine Strahlungsnull allein wäre kein sicherer Erweiterungspunkt.

coherent-v2 verändert diese Methoden **nicht**. Nur komplette 512er-Regionen innerhalb ±2560 der vorhandenen Testkarte werden zur nativen v2-Anbindung zugelassen. Der pure Sampler arbeitet auch mit Int64-Fernkoordinaten; deren native Darstellung, Netzadressierung und Außenwelt-Zulassung sind damit ausdrücklich nicht nachgewiesen. Details: DISTANT_TERRAIN_ANALYSIS.md.


## M5: kontrollierter Außenbereich (V3.4.0 b10)

Siehe [MILESTONE_5.md](MILESTONE_5.md), [b10-Grenzpfade](WORLD_BOUNDARY_ANALYSIS_B10.md), [Erweiterungsarchitektur](WORLD_EXPANSION_ARCHITECTURE.md) und [Nachweise/Startbefehle](WORLD_EXPANSION_VALIDATION.md). Die Samplinghülle und Außenchunkprobe sind experimentell; spielbarer Grenzübergang und automatisches natives Streaming sind nicht abgenommen. Kein neuer WorldBounds-/Strahlungs-Patch. Dashboard: `observedOutsideBootstrapChunks` zählt nur die im signierten Snapshot enthaltenen nativen Chunks; bei gekürzter Chunkkarte ist dies eine Untergrenze. Nicht mit erzeugten vollständigen Regionen oder begehbarem Terrain gleichsetzen.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.


## M6 – allgemeines prozedurales Weltmodell

M6 behandelt den Bootstrap nicht mehr als globale Weltgrenze und verwendet im eigenen Modus keinen M5B-Korridor. Globale Int64-Identitäten, dynamische chunkweise Interessen und native Datenbereitschaft sind getrennt. Native Regeln/RPC/TileEntities und Neustart wurden innen, unmittelbar außen und an entfernten positiven/negativen Teststellen geprüft. Echte Spielerplatzierung, vollständige native LOD-Grafik und globale Enginevirtualisierung bleiben offen.

Details: [Weltmodell](M6_WORLD_VIRTUALIZATION.md), [b10-Audit](M6_NATIVE_WORLD_AUDIT.md), [Blockinteraktionen](M6_BLOCK_INTERACTIONS.md), [Streaming](M6_STREAMING_ARCHITECTURE.md), [Nachweise und Start](M6_VALIDATION.md). Keine vollständig grenzenlose native Welt behauptet.
