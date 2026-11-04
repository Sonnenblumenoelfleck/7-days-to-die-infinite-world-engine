# M6 – Abhängigkeitsmatrix der nativen b10-Engine

Analysiert: Server SHA256 `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`, Client `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`, Unity 2022.3.62f2. Analyse 2026-11-03 mit Mono.Cecil und vorhandenen b10-Assemblies.

Reproduktion: `bash tools/audit-m6.sh`. Rohinventare mit **exakten vollständigen Signaturen, Tokens, Parametertypen, abhängigen Membern und IL-Offsets**: [Server](Documentation/M6_NATIVE_DEPENDENCIES_SERVER.tsv), [Client](Documentation/M6_NATIVE_DEPENDENCIES_CLIENT.tsv). Ausgewählte IL-Körper liegen unter artifacts/analysis/m6. Die Inventare enthalten 1317 bzw. 1318 Abhängigkeits-/Einstiegszeilen, keine Behauptung ebenso vieler unterschiedlicher Weltgrenzen.

Der Scanner untersucht alle Methodenkörper der Assembly auf die explizit benannten Größen-/Bounds-/Keyanker und Interaktionseinstiege. Er erfasst zusätzlich native Paket- und Chunkserialisierungseinstiege. Dynamische Reflection, sämtliche numerischen Konstanten, native Unity-C++-Implementierungen und alle indirekten Nebenwirkungen werden damit **nicht vollständig bewiesen**. M6A ist ein systematischer Auditfortschritt, keine abgeschlossene Entfernung aller endlichen Engineannahmen.

## Bewertete Matrix

Die kompakten Signaturnamen hier verweisen auf die exakten CLR-Signaturen in den beiden TSVs. „Offen“ bedeutet keine ungeprüfte Ersatzfunktion implementiert.

| Klasse/Methode, Token b10 | Weltgrößenbezug | Koordinaten | Außerhalb Bootstrap | Eingriff / Stand | Client/Server | Teststrategie |
|---|---|---|---|---|---|---|
| World.GetWorldExtent(out Vector3i,out Vector3i), 0x06005c9f | Providerabmessungen | Int32 | Weiter ±Bootstrap/2 | Nicht global vergrößert; Verbraucher einzeln behandeln | beide | Metadaten unverändert, Queryaudit |
| ChunkProviderGenerateWorldFromRaw.GetWorldExtent, 0x060056fb | HeightmapWidth/Height×Scale | Int32 | Endliches Interoprechteck | Bootstrap bleibt; keine globale Gültigkeitsquelle im Core | beide | Eigene Welt initialisieren |
| World.IsPositionInBounds(Vector3), 0x06005cae | Randabzug/Extent | Single → Int32 | Früher false | M6: im bekannten nativen Mapping logisch gültig, unabhängig vom Raster | beide | Native Stellen innen/fern/negativ; Core Int64 |
| World.InBoundsForPlayersPercent(Vector3), 0x06005caf | Ursprünglich 50/80-Randformel | Single | Früher null | M6: tatsächliche Interaktionsbereitschaft statt geografischem Rand | beide, rollenabhängig | Native CanPlace-Regel, fehlende Daten |
| EntityPlayerLocal.WorldBoundsUpdate(), 0x06002750 | Prozentwert/GetWorldExtent | Single | Rückstellkraft/Tooltip | M6-Präfix ersetzt nur in aktivierter IWE-Welt; Datenstopp separat | Client | Echter Survivalübergang noch offen |
| EntityPlayerLocal.canEntityMove(), 0x06002749 | Nativ Kollisionsbereitschaft | Single/Chunk Int32 | Keine Weltgröße in Körper | Zusätzliche lokale Bereitschaft/Grant; ursprüngliche Prüfung bleibt | Client | Fehlende Kollisionsdaten, schnelles Reisen live |
| WorldBiomeProviderFromImage.GetRadiationAt(int,int), 0x06005fe0 | Endliche Strahlungskarte | Int32/Bytearray | Indexalias möglich | Nur bekannte synthetische IWE-Randkarte neutralisiert, keine allgemeinen Buffpatches | beide | Hashguard; echte Gesundheitsabnahme offen |
| World.CanPlaceBlockAt(Vector3i,PersistentPlayerData,bool), 0x06005c8e | Prozentwert, danach Schutzregeln | Int32 | Geografisch abgewiesen | Originalbody; M6-Prozentersatz lässt Schutzregeln laufen | beide | Offline native Regel/RPC; Spielerpaket live |
| World.CanPlaceLandProtectionBlockAt(Vector3i,PersistentPlayerData), 0x06005c8b | Prozentwert, Schutzabstände | Int32 | Geografisch abgewiesen | Originalbody erhalten | beide | Landclaim innen/außen live offen |
| Block.CanPlaceBlockAt(WorldBase,Vector3i,BlockValue,bool), 0x06000674 | Y>253, Blockbelegung | Int32 | Kein direkter Extentanker | Unverändert, native Containerregel aufgerufen | beide | Blocktypen/Unterstützung/mehrteilige Blöcke |
| BlockToolSelection.PlaceBlock(...), 0x06000d47 | Block- und WorldBase-Prüfung | Vector3i/Single | Mögliche abgeleitete Abweisung | Originalinventar/Vorschau erhalten | Client | Vorschau, Inventarverbrauch, echter Spieler |
| ItemActionAttack.Hit(...), Vollsignatur TSV | Prozentwert | Ray/Vector3i/Single | Abbau-/Angriffsfilter | Nutzt generische Bereitschaft, sonst unverändert | beide | Abbau/Schaden/Explosion live |
| GameManager.ChangeBlocks(...), 0x0600914e | Kein direkter Extentanker im untersuchten Körper | BlockValueRef/Vector3i | Native Mutation möglich | Unverändert | Server/Client-Verteilung | Vier native RPC-/TileEntity-Stellen + Neustart |
| NetPackageSetBlock.ProcessPackage(World,GameManager) | Originale Senderzuordnung | Native BlockChangeInfo | Nicht pauschal als Int64 behandelt | Keine neue Paketnummer oder Senderumgehung | beide | Multiplayerplatzierung/zweiter Spieler offen |
| ChunkProviderGenerateWorld.GenerateSingleChunk(...), 0x060056bb | Kein direkter Extentfilter | gepackter Int64-Key, X/Z Int32 | Fehlende Rasterdaten waren Blocker | Native Pipeline behalten, gemeinsame Höhen-/Biome-/Dichtequelle allgemein eingesetzt | Server | Vier tatsächliche native Stellen |
| ChunkProviderGenerateWorld.RequestChunk(int,int), 0x060056b7 | HashSetList unter SyncRoot | Chunk Int32 → 24-Bit-Key | Queue nimmt bekannte Außenkeys an | Verifizierte Deduplizierung; Zusatzsubmissionen mit Queuebudget | Server | Priorisierung, Rückstau, Churn/Langzeit offen |
| RegionFileAccessSectorBased.GetRegionCoords(...), 0x06005995 | Floor(chunk/32), kein Bootstrapclip | Int32/Double | Native Regionsdateien funktionieren bei ±12/±6 | Identitätsmapping beibehalten | Server | Persistenz negativer und ferner Teststellen |
| RegionFileManager.ctor(string,string,int,bool) | Liest GetWorldSize | Native Regionsadressierung | Fernspeicherung experimentell erfolgreich | Nicht alle Größenverwendungen entfernt; Debug-/Age-Texturen endlich | Server | Native Neustarts; große/beschädigte Dateien offen |
| World.AdjustBoundsForPlayers(ref Vector3,float), 0x06005cb0 | GetWorldExtent | Single | Potenzielle Clamp-Korrektur | **Offen**, Caller im Inventar | beide | Spawn/Teleport/Respawn separat verfolgen |
| World.ClampToValidWorldPos(Vector3), 0x06005cb5 | GetWorldExtent | Single | Klemmt weiterhin | **Offen**, nicht durch globalen Extentpatch verdeckt | beide | Kandidaten/Teleport/Respawn |
| World.ClampToValidWorldPosForMap(Vector2), 0x06005cb6 | GetWorldExtent | Single/Map | Endliche Karte | **Offen** | Client/Map | Karte jenseits Bootstrap |
| Entity.CheckPosition()/EntityPlayer.CheckPosition(), 0x06001ebb/26c8 | NaN/Infinity, Serverrettung Y<0 | Single | Keine X/Z-Extentprüfung in diesen Körpern | Unverändert; keine Entfernung von Fallthrough-Schutz | beide/Server | Kollision und Fehlerkorrekturen live |
| EntityVehicle.CheckPosition(), 0x06002910 | GetWorldExtent | Single | Weitere Fahrzeuggrenze | **Offen** | beide | Fahrzeuge kein bisheriger Nachweis |
| AIDirectorHordeComponent.FindOnGroundPos(ref Vector3) | GetWorldExtent | Single | Hordespawn weiterhin endlich | **Offen** | Server | Gegner in entfernten Regionen |
| WaterSimulationNative.IsChunkInWorldBounds(Chunk) | GetWorldExtent | Chunk Int32 | Wasser kann weiterhin als außerhalb gelten | **Offen** | Simulation | Wasserfluss außerhalb Bootstrap |
| UnityDistantTerrain.BuildAroundPos(List<Vector3>), 0x06005b2c | Config.DataWidth/DataHeight | Int32 Tiles/Single | Tiles werden weiterhin abgeschnitten | Globaler Daten-LRU implementiert; natives aktives Renderfenster **offen** | Client | GPU-Fernsicht und Übergang, keine Datenprobe als Grafiknachweis |
| UnityDistantTerrain.CreateAndConfigureTerrain(int,int), 0x06005b2e | Höhen/Splat-/Maskentiles/TerrainData | Tile Int32/Single | Nicht durch Höhen allein gelöst | **Offen**: Texturen, Masken, Wasser/Materialfenster | Client | Vulkan/LOD/Material-/Cachefreigabe |
| VoxelMeshTerrain.ConfigureTerrainMaterial(Material,ChunkProviderGenerateWorldFromRaw) | GetWorldSize/Materialdaten | UV/Single/Raster | Material-/Splatabhängigkeit möglich | **Offen**, native Blockmaterialien allein ersetzen keine Splatpipeline | Client | Ferntexturen, Biome/Vegetation |
| GameServerInfo.SetLocalServerWorldInfo/MapRendering.Api.Map.writeConfig | GetWorldExtent | WorldInfo/Map | Bootstrap wird weiterhin veröffentlicht | Interopmetadaten, nicht Coreautorität; Übertragung/Mapvirtualisierung offen | beide | Join/Metadatentransfer/Map |

## Koordinatenbreiten und Abhängigkeiten

WorldChunkCache.MakeChunkKey packt je 24 signierte Bits. Chunkpayloads verwenden Int32; NetPackageChunk-Overwrite besitzt zusätzliche Int16-Achsen. Entitypositionen bleiben Single, BlockChangeInfo/BlockValueRef native Formate. Keine globale Int64-Netzwerkvirtualisierung implementiert. Der M6-Kontrolladapter begrenzt seine aktuelle direkte Abbildung konservativ auf Int16-Chunks, statt hohe Bits abzuschneiden.

Die nachgewiesene Offlinefunktion bei ungefähr ±6144 X und ±3072 Z belegt weder den gesamten Formatbereich noch Physik/Rendering/Navigation dort. Rohdatenzugriffe auf DTM, Splats, Karten, WorldInfo, Spawn und AI sind teilweise weiterhin endlich. Sie sind konkrete Blocker für eine vollständig grenzenlose native Spielwelt.
