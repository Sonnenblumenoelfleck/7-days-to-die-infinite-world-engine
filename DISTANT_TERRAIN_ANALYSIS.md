# Höhen-, Distant- und Biomepfade – 7DTD V3.4.0 b9

Analyse vom 2026-11-02. Grundlage: tatsächlich installierte Server-/Clientassemblies, Cecil-Metadaten und IL, installierte Biome-/Blockdefinitionen und reale Offline-Prozesse. Reproduktion: `bash tools/analyze-coherent-terrain.sh`; Ergebnisse `artifacts/analysis/coherent-{server,client}-{api,il}.txt`. Die bekannten Assembly-Hashes werden davor erneut geprüft. Keine älteren Versions-APIs übernommen.

## Tatsächlich verwendeter Distant-Eingang

Ein wichtiger Unterschied zur bisherigen Bestandsaufnahme: Das bloße Vorhandensein von `DistantTerrain.Configure(DelegateGetTerrainHeight,...)` beweist nicht, dass dieser ältere Pfad die aktuelle Clientlandschaft zeichnet.

Die untersuchte **`World/<LoadWorld>d__73.MoveNext`-IL** erzeugt `UnityDistantTerrainTest`, weist HeightMap, hmWidth/hmHeight, Terrain-/WaterMaterial und Wasserinformationen zu und ruft `LoadTerrain()` auf. Trotz des Namens ist diese Klasse an den tatsächlichen Weltladepfad angeschlossen. `WorldEnvironment.Update()` ruft ihren `FrameUpdate(EntityPlayerLocal)`-Pfad auf; `OnChunkDisplayed` leitet sichtbare native Chunks an `OnChunkVisible` weiter. Weltentladen ruft Cleanup.

`UnityDistantTerrainTest.LoadTerrain()` baut eine `UnityDistantTerrain.Config` und ruft:

```text
UnityDistantTerrain.Init(GameObject, Config, int, Material, Material,
                        int, byte[], ITileArea<float[,]>,
                        TileArea<Color32[]>, TileArea<Color32[]>, TileArea<Color32[]>)
```

Verifiziert: 11 Parameter, Höhendaten an Position 7 (nullbasiert), Token **0x06005b27**. Der vorhandene Loader verwendet DataTileSize=512, DataSteps=2, MaxHeight=256 und MetersPerHeightPix=2. **ChunkWorldSize gibt DataTileSize zurück**, nicht dessen Produkt mit MetersPerHeightPix. TerrainData-Auflösung: DataTileSize/DataSteps+1 = **257**. TerrainData.size: (512,256,512). Deshalb liefert der IWE-Adapter `[z,x]`-Höhen in Welteinheiten/256 auf einem Zwei-Block-Raster.

`CreateAndConfigureTerrain(int cx,int cz)` setzt die lokale Position auf `(cx*ChunkWorldSize,0,cz*ChunkWorldSize)`, liest `terrainHeights[cx,cz]` und übergibt das Array an `TerrainData.SetHeights`. `BuildAroundPos` wählt sichtbare Tiles, gibt entfernte Instanzen an den nativen Cache zurück und setzt Nachbarn mit `Terrain.SetNeighbors`. `UpdateChunkHeights` liest die Basishöhen und schreibt seine Voxel-Clipping-/Updatewerte in eigene `heights8x8`-/TerrainData-Puffer; es verändert in der untersuchten IL nicht das Basistilearray. IWE kann unveränderte Basistiles daher wiederverwenden.

Die experimentelle Anbindung ersetzt **nur diesen Höhendateneingang**, nicht TerrainData, Unity-GPU-Objekte, Nachbarschaftsbehandlung, Sichtbarkeitsauswahl oder Voxelclipping. Sie greift vor Init, also vor dem Aufbau der Terrainobjekte. Ein nachträgliches Umschalten eines bereits gebauten Vanilla-Terrains wird nicht behauptet. Die ursprüngliche endliche Config bleibt erhalten; Außenwelten werden damit nicht automatisch unterstützt.

## Gemeinsame native Terrainabfragen

| Verifizierter Pfad | Rolle der neuen Variante |
| --- | --- |
| `TerrainFromRaw.Init(HeightMap,IBiomeProvider,int)` | Bindet ausschließlich Provider der neuen Testwelt |
| `TerrainFromRaw.GetTerrainHeightAt(int,int)` | Gemeinsame Float-Höhe |
| `TerrainFromRaw.GetTerrainHeightByteAt(int,int)` | Gerundeter nativer Höhenwert `(byte)(h+0.5)` |
| `TerrainFromRaw.GetDensityAt(int,int,int,BiomeDefinition,float)` | Basisterraindichte aus derselben Höhe |
| `TerrainFromRaw.fillDensityInBlock(Chunk,int,int,int,BlockValue)` | Native Dichten mit der originalen vertikalen Konvention |
| `ChunkProviderGenerateWorldFromRaw.GetHeight(int,int)` | Bekannter direkter RAW-Provider-Höhenzugriff, ebenfalls an die Quelle gebunden |
| `TerrainGeneratorWithBiomeResource.GenerateTerrain(...,Vector3i,Vector3i,bool,bool)` | **Originale Befüllung bleibt aktiv**, einschließlich Layers, Teilflächen und Resetflags |
| `ChunkProviderGenerateWorld.RebuildTerrain(...)` | Ruft die siebenparametrige Terrainmethode auf; dieselben gepatchten Sampler werden erreicht |

Die originale Dichtefunktion nutzt `height+0.5`, den ganzzahligen Grenzindex und zwei fraktionale Grenzdichten; tieferes Terrain ist -128, Luft +127. Die neue Quelle reproduziert diese **verifizierte** Konvention. Eine frei erfundene zusätzliche Mesh-Y-Verschiebung wird nicht eingeführt.

`HeightMap.GetAt` selbst wird **nicht global** gepatcht: dort existieren auch Bild-/Samplekoordinaten und Dateiverarbeitungszugriffe, nicht ausschließlich Weltkoordinaten. Die aufgeführten Weltadapter und der Distant-Tile-Eingang sind die abgedeckten Pfade. Andere direkte RAW-/Wasser-/POI-Verbraucher bleiben Gegenstand weiterer Analyse.

## Biome, Materialien und Dekoration

`WorldBiomeProviderFromImage` besitzt einen tatsächlich verwendeten Konstruktor `(string,string,WorldBiomes,int)`. Ein anfänglicher Hook nur auf dessen `Init` genügte im geprüften Lauf nicht; die Bindung erfolgt deshalb auch nach dem Konstruktor. Nachprüfbare Methoden: beide `GetBiomeAt`-Überladungen, `GetBiomeOrSubAt`, `GetTopmostBlockValue`. Der dritte Parameter der Biome-Überladung ist ein Float-Ausgabewert, der im Original auf **1** gesetzt wird; er wird nicht als vermeintliche Wasserhöhe interpretiert.

In der installierten biomes.xml/blocks.xml geprüft:

| IWE-Klima | Nativer Biomename | Oberste reguläre Layer / Material |
| --- | --- | --- |
| Forest | pine_forest | terrForestGround, dann terrDirt/terrStone |
| Desert | desert | **terrDesertGround**, danach terrSandStone |
| Snow | snow | terrSnow, dann terrDirt/terrStone |
| Burnt | burnt_forest | terrBurntForestGround, dann terrDirt/terrStone |

IDs werden zur Laufzeit über native Definitionen aufgelöst. `terrSand` wäre zwar ein gültiger Block, aber nicht die reguläre oberste Desert-Layer; die v2-Quelle verwendet deshalb terrDesertGround. Die originale Befüllung, Bedrock-Layers, Vegetations-/Subbiomeauswahl, Beleuchtung und Blockmechanik bleiben erhalten. Biome entstehen aus kontinuierlichen Klimafeldern; es gibt keine zufällige Entscheidung je Region. Native Wetter-/Hazarddefinitionen bleiben bestehen. GetHumidityAt/GetTemperatureAt liefern im untersuchten Image-Provider nur 0; IWE verwendet eigene Klimaparameter zur Auswahl, ohne diesen Platzhaltern eine unbelegte physikalische Einheit zuzuschreiben.

`WorldEnvironment.DistantTerrain_GetBlockIdAt` prüft zuerst native POI-Overrides, danach `IBiomeProvider.GetTopmostBlockValue`, dann Biome-Layers. Die Oberflächenabfrage ist abgedeckt. Vollständige Farbkonsistenz aller nativen Splat-/POI-/Wasserpfade ist dadurch **noch nicht bewiesen**; diese Texturen werden nicht pauschal ersetzt.

## Grenzen und Strahlung sind unterschiedliche Systeme

- `WorldBiomeProviderFromImage.GetRadiationAt(int,int)` liest radiationMapSmall mittels worldSizeHalf/radiationMapScale; ungültige Indizes liefern im untersuchten Pfad 0.
- `EntityPlayerLocal.OnUpdateLive` fragt diese Biome-Strahlung ab; `World.IsPositionRadiated` und `XUiC_MapArea.updateMapOverlay` benutzen sie ebenfalls.
- **Separat:** `EntityPlayerLocal.WorldBoundsUpdate()` benutzt `World.InBoundsForPlayersPercent`, prognostiziert Bewegung, erzeugt Rückstellkräfte über `vp_FPController.AddForce` und zeigt `ttWorldEnd` an.
- `World.IsPositionInBounds`, Platzierungs-/Schutz-/Angriffspfade und Questpositionen konsumieren weitere Boundsabfragen. `WorldEnvironment.CreateLevelBorderBox`/SetColliders sind zusätzliche Kollisionsgrenzen.

Ein Override allein von GetRadiationAt würde weder die anderen Grenzen lösen noch Terrain bereitstellen. **Keiner dieser Grenz-/Strahlungspfade wird in 4A freigegeben oder global deaktiviert.** Die Profilvalidierung erlaubt nur vollständige 512er-Regionen innerhalb ±2560 der vorhandenen endlichen Testkarte. Außenkoordinaten bleiben gesperrt, bis Quelle, native Chunks, Clientdaten und Persistenz dort nachgewiesen sind. Biome-Hazards bleiben unangetastet.

## Nicht als gelöst ausgegeben

Originale RAW-/Biome-/Splat-/Radiationdateien sind weiterhin endliche Basisressourcen. Distant-IWE-Höhentiles sind dynamisch und begrenzt, die native Weltinitialisierung benötigt aber weiterhin diese Basisdateien. Navigation, vollständige Wasser-/POI-/Distant-Farbkonsistenz und der komplette Verbrauchergraph aller direkten RAW-Zugriffe sind nicht umfassend ersetzt. Der reale Voxelclient-/LOD-/Physiktest der neuen Variante muss außerhalb der Sandbox erfolgen. Die Betreiberbestätigung zu height-v1 ersetzt ihn nicht.
