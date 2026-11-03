# Weltgrenzen – V3.4.0 b10

Analyse vom 2026-11-02 anhand der installierten Assemblies. Server-SHA256: `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`; Client: `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`.

Reproduktion: `bash tools/analyze-expansion.sh`. Vollständige IL der ausgewählten Methoden und deren direkte Aufrufer liegen anschließend unter `artifacts/analysis/m5/`. Dies ist eine Untersuchung dieser Pfade, kein Beweis für sämtliche transitiven Engineabhängigkeiten.

| Pfad | Token b10 | Befund |
|---|---|---|
| `ChunkProviderGenerateWorldFromRaw.GetWorldExtent(out Vector3i,out Vector3i): bool` | Server `0x060056fb` | ±Heightmap-Abmessung × Scale / 2; Y 0..255. 4096 ergibt **[-2048,2048)** als Bootstrap-Samplingbereich. Nicht +4096! |
| `World.GetWorldExtent(out Vector3i,out Vector3i): bool` | beide `0x06005c9f` | Delegiert an Chunkprovider; Int32-Vektoren |
| `World.IsPositionInBounds(Vector3): bool` | beide `0x06005cae` | Reguläre Welt: 90 Blöcke Randabzug; Navezgane-Sonderfall ±2900; Playtesting separat; BoundsInt/RoundToInt |
| `World.InBoundsForPlayersPercent(Vector3): float` | beide `0x06005caf` | Je Achse Clamp01 des Abstands zur Grenze minus 50, geteilt durch 80; Minimum der Achsen. Bei +X=1918 beginnt die Abnahme, bei 1998 ist sie null. Weltbreite <1024 hat Sonderfall |
| `EntityPlayerLocal.WorldBoundsUpdate(): void` | beide `0x06002750` | Verwendet diesen Prozentwert für Spieler und Blickrichtung; Controller-Kraft Richtung Karteninneres und Tooltip `ttWorldEnd`. Keine bloße Strahlungsprüfung |
| `WorldBiomeProviderFromImage.GetRadiationAt(int,int): float` | beide `0x06005fe0` | Bytekarte, Skalierung und Weltmitte. Prüft den abgeflachten Arrayindex, nicht beide Achsen getrennt: außerhalb kann eine andere Zeile adressiert werden. Nicht als Außenbereichsfreigabe verwenden |
| `EntityPlayerLocal.OnUpdateLive(): void` | Client `0x06002745` | Etwa alle fünf Sekunden `IBiomeProvider.GetRadiationAt` → Buff-CVar `_biomeradiation`. Buff-/Schadenswirkung bleibt unverändert |
| `World.IsPositionRadiated(Vector3): bool` | beide `0x06005cb1` | Biomeproviderwert >0. Unter anderem Schatzplatzierung; nicht alleiniger Spielerpfad |
| `ChunkProviderGenerateWorld.GenerateSingleChunk(ChunkCluster,long,bool): bool` | Server `0x060056bb` | Cache-/Regiondatei zuerst; native gepackte Koordinaten, Pool, Terrain, Dekoration. Keine direkte Weltgrößenabweisung in dieser Methode |
| `ChunkManager.DetermineChunksToLoad(): void` | Server `0x06005642` | Single-Beobachterposition → Fastfloor/Int32 → Chunkkoordinaten. Observerfenster separat von Metadaten |
| `UnityDistantTerrain.BuildAroundPos(List<Vector3>): void` | beide `0x06005b2c` | Sichtbare Kandidaten werden anhand Config.DataWidth/DataHeight/DataTileSize begrenzt. Ein erweiterter Heightcache allein erweitert die dargestellte Fläche nicht |
| `UnityDistantTerrain.CreateAndConfigureTerrain(int,int)` | beide `0x06005b2e` | Höhe, Splat-/Maskenbereiche, TerrainData und Wasser. Für Außen-LOD müssen auch diese Quellen und Texturpfade abgedeckt werden |
| `WorldEnvironment.CreateLevelBorderBox(World): void` | beide `0x06005e0e` | In diesen Assemblies leere Methode (`ret`); kein nachgewiesener physischer Grenzwall in diesem Pfad |

`InBoundsForPlayersPercent` wird außerdem von `World.CanPlaceBlockAt`, Landclaim-Platzierung, Explosionen und Angriffen aufgerufen. Ein nur clientseitig ausgeblendeter Rand würde normale Blockinteraktionen nicht freigeben. Direkte Caller werden vom Analyseskript ausgegeben. Mapoverlay fragt ebenfalls Strahlung ab. Spawn-/Teleport- und sämtliche Questpfade sind noch nicht vollständig transitiv untersucht.

## Native Adressen und Persistenz

`WorldChunkCache.MakeChunkKey(int,int)` (b10 `0x06005dd4`) packt je 24 signierte Bits, Achsen -8388608..8388607 Chunks. `Chunk` serialisiert seine Int32-Koordinaten. `NetPackageChunk` verwendet beim Overwrite zusätzlich Int16-Koordinaten: für diesen Pfad -32768..32767 Chunks. Positionen in `NetPackageEntityPosAndRot` sind Single. Keine dieser Darstellungen ist eine globale Int64-Adresse.

`RegionFileAccessSectorBased.GetRegionCoords(int,int,out int,out int)` (`0x06005995`) bildet über `Math.Floor((double)chunk/32)` je Achse auf native 32×32-Chunkregionen ab. Der Test bei Chunk (128,0) gehört zur Datei `r.4.0.7rg`, nicht zu einer IWE-SQLite-Blockkopie. Negative Zuordnung muss mit Floor-Semantik und nativen Roundtrips geprüft werden, bevor sie live freigegeben wird. Die erste Außenposition 2049 ist weit von Key-/Int16-Grenzen entfernt.

Die IWE-Sampling-Erweiterung verändert weder endliche Rohdatenarrays noch GetWorldExtent. Bestehende Dateien werden zuerst nativ geladen; nur fehlende Chunks durchlaufen den Generator. SQLite bleibt für logische Pläne/Metadaten zuständig.

## Noch bestehende Barrieren

Native LOD-Konfiguration, Splat-/Maskentiles, Weltkarte, Spawn-/Questverbraucher sowie Gameplaygrenzen sind weiter endlich. Keine dieser Grenzen wird durch die neue Samplinghülle als beseitigt behauptet. Auch unbekannte Chunknachbarn außerhalb dieser Hülle bleiben ungelöst. Es gibt noch keine synchronisierte, persistierte Bereitschaftsfreigabe zwischen Server und Client. Deshalb bleibt die Spielerzulassung geschlossen.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.
