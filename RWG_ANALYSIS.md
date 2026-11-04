# RWG-Analyse – V3.4.0 b9

Untersucht am 2026-11-02: originale Server-/Clientassemblies, Mono.Cecil-Metadaten, ausgewählte IL-Pfade, installierte XML-Konfiguration und tatsächlich neu erzeugte Weltdateien. Server-SHA256 `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43`, Client-SHA256 `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb`. Unity 2022.3.62f2. Reproduktion: `bash tools/analyze-rwg.sh`, Ausgaben unter `artifacts/analysis/rwg-{server,client}-{api,il}.txt`. Das ist eine technische Bestandsaufnahme der relevanten Pipeline; keine Behauptung, sämtliche Gameplay-/Nav-Verbraucher vollständig auditiert zu haben.

## Unterstützte Größen

Die installierte **serverconfig.xml** nennt für Dedicated-RWG ausdrücklich **6144, 8192, 10240**, Vielfache von 2048 zwischen 6144 und 10240. Deshalb verwendet der Test **6144**, nicht eine angenommene 1024-/2048-Größe. Die installierte `Data/Config/XUi_Menu/windows.xml` enthält außerdem größere Auswahlmengen bis hinunter zu 2048 in Generator-/Browseransichten sowie eine separate Editoransicht. Diese Auswahlmöglichkeiten sind kein Nachweis derselben offiziellen Dedicated-Server-Unterstützung. `rwgmixer.xml` enthält Größenintervalle `0,5000`, `5000,7000`, `7000,10000`, `10000,99000`; auch das ist kein Funktionsnachweis beliebiger Größen.

## Verifizierte Pipeline

| Komponente | Tatsächliche Methoden/Felder | Einordnung |
| --- | --- | --- |
| Einstieg | `WorldGenerationEngineFinal.WorldBuilder(string,int,Platform.UserDataStorageType)`, `Init()`, `GenerateFromServer()` (0x0600bb1c), `GenerateFromUI()`, `GenerateData()`, `GenerateTask()` (0x0600bb20) | Coroutine-/Task-Pipeline einer vollständigen Welt |
| Globale Daten | `WorldBuilder.WorldSize`, `Seed` (Int32), `WorldSeedName` (String), `WorldBuilder.Data.HeightMap` und `waterDest` (`NativeArray<Single>`), `StreetTileMap`, `biomeMap`, `terrainTypeMap` | Speicher und Indizes hängen von globaler Größe ab |
| Terrain | `GenerateTerrain`, `GenerateBaseStamps`, `GenerateTerrainFromTiles(TerrainType,int)`, `generateTerrainFeature(string,GenerationSelections,bool)`, `GenerateTerrainLast` | Stamps/Tiles und weltweite Masken |
| Biome | `GenerateBiomeTiles`, `CalcBiomeTileBiomeData`, `DrawBiomeRadStampsToMaps`; `WorldBuilderConstants` enthält Biomefarben | Biome-Tiles und globale Nachbarschaftsplanung |
| Wasser | `ClearWaterUnderTerrain`, `FinalizeWater`, `SerializeWater(Stream)` | Wasserfeld über die gesamte Welt; SerializeWater legt `WorldSize²` Color32-Werte an und schreibt Wasserhöhe in den B-Kanal |
| Städte/POIs | `TownPlanner.Plan(DynamicProperties,int)`, `DistrictPlanner.PlanTownship`, `GenerateDistricts`, `TownPlanner.SpawnPrefabs`, `WildernessPlanner.Plan`, `PrefabManager.LoadPrefabs`/`ShufflePrefabData` | Globale POI-Verteilung, Straßennetz und gegenseitige Belegungsbedingungen |
| Straßen | `HighwayPlanner.Plan`, `WildernessPathPlanner.Plan`, `DrawRoads`, `SmoothRoadTerrain`, `POISmoother.SmoothStreetTiles` | Straßen verändern globale Höhen und Masken; kein isolierter beliebiger Bereich belegt |
| Ausgabe | `SerializeData()`, `serializeRWGTTW(Stream)`, `SaveData(...)` | Endliche Karten-/POI-/Metadaten und Vorschau; kein Runtime-Region-Append-Vertrag |
| Zufall | `WorldGenerationEngineFinal.Rand.instance`, `Rand.gameRandom` (`GameRandom`), `WorldBuilder.Seed`, `WorldSeedName`; `Utils.RandomFromSeedOnPos(int,int,int)` im nativen Chunkpfad | Zustandsbehaftete RWG-Zufallsfolge und positionsbezogener Chunkzufall sind unterschiedliche Ebenen |

`GenerateTask` ruft in der untersuchten IL u.a. Terrain, Prefab-Laden/Shuffle, Pathing-Grid, TownPlanner, spätes Terrain, POI-Smoothing, Wilderness, HighwayPlanner, SpawnPrefabs, WildernessPaths, DrawRoads, SmoothRoadTerrain und FinalizeWater auf. Bereits die Größenfelder und globalen Straßen-/POI-Masken verhindern die Annahme, man könne diese Methode einfach unabhängig je 512er-Region aufrufen. Für beliebige Regionsreihenfolge oder parallele isolierte RWG-Aufrufe ist keine deterministische Gleichheit nachgewiesen. Keine solche Unterstützung wird implementiert oder behauptet.

## Laufzeit-Chunkpipeline

`ChunkProviderGenerateWorldFromRaw : ChunkProviderGenerateWorld`. Der RAW-Provider initialisiert endliche Heightmap-, Biome-, Splat- und POI-Daten. `ChunkProviderGenerateWorld.generateTerrain(World,Chunk,GameRandom)` (0x060056b9) delegiert an das verifizierte native **`ITerrainGenerator.GenerateTerrain(World,Chunk,GameRandom,Vector3i,Vector3i,bool,bool)`**. Das native Interface ist real; es ist von den namensähnlichen IWE-Planungsinterfaces zu unterscheiden.

Die nun ebenfalls untersuchte Init-Coroutine des RAW-Providers weist `m_TerrainGenerator` konkret eine neue `TerrainFromRaw`-Instanz zu; die Basisinitialisierung enthält außerdem `TerrainFromDTM`. Damit ist der konkrete native Adapterpfad identifiziert, aber noch kein sicherer Austauschzeitpunkt im laufenden Worker.

Weitere native Interface-Methoden: `Init(World,IBiomeProvider,int)`, dreiparametriges `GenerateTerrain`, `GetTerrainHeightByteAt(int,int)`, `GetDensityAt(int,int,int,BiomeDefinition,float)`, `GetTerrainNormalAt(int,int,BiomeDefinition,float)`, `GetTerrainHeightAt(int,int)`. Der öffentliche Provider-Feldwert `m_TerrainGenerator` macht einen Wrapper denkbar. Ein Austausch am laufenden Worker ist jedoch kein bewiesener sicherer Registrierungsmechanismus; dafür müsste die Initialisierungs-/Threadstartreihenfolge gezielt abgefangen werden.

`GenerateSingleChunk(ChunkCluster,long,bool)` (0x060056bb) prüft aktive/gespeicherte Caches, allokiert native Chunks über `MemoryPools.PoolChunks.AllocSync`, setzt Int32 X/Z und positionsbezogenen Zufall, ruft Terrain auf und setzt Dekorations-/Lichtzustände. Vorhandene Chunks werden geladen, statt ihren Terrainaufbau erneut zu überschreiben. `GenerateChunksThread` holt Anforderungen über `World.GetNextChunkToProvide` → `ChunkManager.GetNextChunkToProvide`. Auch `RequestChunk(int,int)` und `GetRequestedChunks` sind vorhanden; die Offline-Probe verwendet diese kontrolliert für Testchunks.

Originale Dichtebefüllung benutzt `Chunk.SetBlockRaw` und `SetDensity`. `TerrainGeneratorWithBiomeResource.fillDensityInBlock` wählt bei Terrainformen `MarchingCubes.DensityTerrain`, sonst `DensityAir`; im statischen Initialisierer sind diese -128 bzw. +127. `SetBiomeId`, `SetHeight` und `SetTerrainHeight` existieren ebenfalls. Das ermöglicht einen begrenzten nativen Befüllungsadapter, ohne Spielblöcke oder Dichteformate zu erfinden.

## Tatsächlich erzeugte Dateiformate

Die originale 6144er-RWG-Testwelt heißt **South Ximulina Valley**, Eingabeseed **IWE-RWG-v340b9-20261102**. `map_info.xml` enthält `GameVersion=V.3.40.9`, `HeightMapSize=6144,6144`, `Scale=1`, `RandomGeneratedWorld=true`, numerischen RWG-Seed **-885453814**. Der originale laufende `World.Seed` beträgt dagegen **576698775**. Beide Werte sind beobachtet und dürfen nicht gleichgesetzt werden. Eine byteidentische Neugenerierung in einer zweiten völlig frischen Installation wurde noch nicht geprüft; der Neustart lädt dieselben Weltdateien.

| Datei | Verifizierte Form / Beobachtung |
| --- | --- |
| `dtm.raw`, `dtm_processed.raw` | Je 75.497.472 Bytes = 6144² × 2; UInt16-Daten. `HeightMapUtils.LoadHeightMapRAW` liest über `MemoryMarshal.Cast<UInt16,Byte>`; auf der geprüften x86-64-Plattform Little Endian. Keine erfundene BMP-/Float-Raw-Datei |
| HeightMap-Laufzeit | `IBackedArray<UInt16>`; `HeightMap` mit w/h/scaleShift/maxHeight; `CalcOffset` = `(x >> scaleShift) + (z >> scaleShift)*w` für die bereits zugeführten Samplekoordinaten. Zentrierung/Skalierung und Interpolation dürfen nicht bei Dateierweiterung vergessen werden |
| `biomes.png` | Gemessen 768×768, 8-Bit RGBA; BiomeSizeDiv=8 ist im Builder vorhanden |
| `splat3.png`, `splat4.png` | Gemessen 6144×6144, 8-Bit RGBA; verarbeitete Versionen gleicher Größe, `_half` 3072×3072. Das Wasser-Serialize-Verfahren nutzt einen Color32-B-Kanal; eine vollständige aller Splatkanäle umfassende Materialspezifikation wurde nicht rückentwickelt |
| `radiation.png` | Gemessen 192×192 RGBA; keine beliebig skalierbare unbegrenzte Weltmaske |
| `prefabs.xml` | Native XML-`prefabs`-Liste mit `decoration`-Einträgen, Modellnamen, Positionen und Rotation; konsistent zur erzeugten Welt |
| `spawnpoints.xml`, `map_info.xml` | Native XML-Spawn-/Weltmetadaten |
| `main.ttw` | Native binäre Weltmetadaten, im Lauf 263 Bytes; Builder besitzt `serializeRWGTTW`. Kein eigener TTW-Writer implementiert und keine vollständige Spezifikation behauptet |
| `checksums.txt` | Native CRC-/Verarbeitungsmetadaten; Provider besitzt `calcWorldFileCrcs`, `verifyFileHashes`, `processFiles` |

## Client, Persistenz und verbleibende Grenzen

`NetPackageChunk`/`Chunk.read`/`write` verarbeiten originale native Block-/Dichte-Chunks. Clientseitiges Meshing, Collideraufbau und Darstellung bleiben unverändert. Der Client benötigt weiterhin endliche Weltdateien, Biome/Splats, Karte und Distant Terrain; ein geänderter Serverchunk ändert diese Daten nicht automatisch. `Origin`, Entity-/Positionspakete und die vorhandenen Int32/Single-Verbraucher bleiben relevant. `World.GetWorldExtent`, RAW-Provider-Ausdehnung, `World.IsPositionInBounds`, Karte/Nav/Distant Mesh und Float-Physik sind getrennte Abhängigkeiten (siehe WORLD_LIMITS_ANALYSIS.md).

Wichtiger realer Befund: `RegionFileManager.MakePersistent(ChunkCluster,bool)` **überspringt `NeedsDecoration`-Chunks**. `ChunkProviderGenerateWorld.SaveAll()` ruft MakePersistent und WaitSaveDone auf; ein erfolgreicher Aufruf allein beweist also keine Sicherung jedes neu erzeugten Chunks. Der erste Zwei-Chunk-Versuch scheiterte genau daran. Die korrigierte Offline-Probe fordert native Nachbarn an, wartet auf den nativen Dekorationsabschluss und zeigt erst nach echtem Prozessneustart die wiederhergestellte Änderung in originalen `.7rg`-Dateien.

Keine unendliche RWG-Ausführung, keine Kartenvergrößerung und keine Änderung der produktiven Assemblies. Der isolierte native Prototyp ist in NATIVE_TERRAIN_INTEGRATION.md dokumentiert; die Nachweisstufen A/B/C bleiben bis zu den echten Spieltests offen.

## Weitere konkrete Karten-/Distant-Verbraucher

In derselben Serverassembly verifiziert: `DistantTerrain.Configure(DelegateGetTerrainHeight,WorldCreationData,float)`, `UpdateTerrain(Vector3)`, `UpdateCurrentPosOnMapAsync(int,int)` sowie getrennte `ThreadExtraWork`-/`MainExtraWork`-Methoden. Distant Terrain besitzt also eigene Höhenabfragen und Thread-/Hauptthreadarbeit; es ist nicht durch einen geänderten Chunk automatisch vollständig ersetzt. `DynamicMeshThread.GetNextChunkToLoad()`, `RequestChunk(long)`, `AddChunkGameObject(Chunk)` und `AddRegionLoadRequest(DyMeshRegionLoadRequest)` sind weitere konkrete Verbraucher/Anforderungswege. `MapChunkDatabaseByRegion.GetMapColors(long)`, `Add(int,int,UInt16[])`, `SetClientMapMiddlePosition(Vector2i)`, `GetMapChunkPackagesToSend()` sowie `Load`/`Save` bestätigen einen separaten Karten-/Netz-/Dateizustand mit Int32/Int64-Chunkadressen und UInt16-Farbdaten. Der vollständige AI-Navigations-/Collider-Verbrauchergraph und ein unterstützter Runtime-Nav-Rebuild-Einspeisepunkt sind noch nicht verifiziert; deshalb wird dort nichts gepatcht.
