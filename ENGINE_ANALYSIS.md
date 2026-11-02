# Technische Bestandsaufnahme – Ziel 7 Days to Die V3.4.0

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


Stand der ersten Bestandsaufnahme: 2026-11-01. Damals erfolgten keine Spiel-/Serverstarts; das Repository war leer. Der folgende Abschnitt ergänzt die inzwischen tatsächlich ausgeführte Phase-2-Integration. Die Analyse belegt Metadaten und ausgewählte IL-Stellen; sie ist keine vollständige Decompilation sämtlicher Aufrufpfade. Noch offene Fragen sind ausdrücklich Integrationssperren.

## Identität und Laufzeit

Installation: `/home/caitlin/.steam/steam/steamapps/common/7 Days To Die`.
Steam-App 251570, Branch `v3.4.0`, Build `26237568`, Depot 251578, Manifest `7251146818912652423`.
`Assembly-CSharp.dll`: Assemblyversion `0.0.0.0` (kein geeigneter Versionsschutz), SHA-256 `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb`.
`Constants.cVersionMajor=3`, `cVersionMinor=40`, `cVersionBuild=9`. Die statische Initialisierung erzeugt `VersionInformation(1,3,40,9)`. Dessen Konstruktor teilt bei Major > 1 Minor durch 10 und verwendet den Rest als Patchkomponente: **V3.4.0 b9**. Das Steam-Manifest bestätigt die Zuordnung.

`7DaysToDie_Data/data.unity3d` enthält den UnityFS-Header `2022.3.62f2`. Vorhanden: `MonoBleedingEdge/x86_64/libmonobdwgc-2.0.so`, `Managed/mscorlib.dll`, `netstandard.dll`, UnityEngine-Module und Spiel-DLLs. Die Facade `netstandard.dll` meldet Assemblyversion 2.1.0.0, `mscorlib.dll` 4.0.0.0. Damit ist ein Managed-Mono-Player belegt; genaue im Spiel laufende Mono-Version, Profil und Threading-Verhalten bleiben durch Startlog/Laufzeittest zu bestätigen. Das System-Mono 6.14.1 ist das Build-/Testwerkzeug, kein Beleg für die Spiel-Laufzeit.

## Phase 2: echte Dedicated-Server- und Clientprozesse

Eine separate Installation wurde unter `~/7dtd-development/server` gefunden: Steam-App 294420, Beta v3.4.0, Build 26237934, Depot 294422. Konstanten 3/40/9 und das echte Startlog bestätigen V3.4.0 b9. Server-Assembly-CSharp SHA256: `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43`. Unity 2022.3.62f2 ist nun auch in beiden tatsächlichen Prozesslogs bestätigt.

149 Managed-DLL-Dateinamen sind gemeinsam, 36 Dateien haben unterschiedliche Hashes. Die ausgewählten Integrationsmethoden haben gleiche Signaturen; das ist keine Aussage über sämtliche APIs oder semantische Gleichheit ihrer Implementierungen. Vergleich und vollständige ausgewählte Inventare: Documentation/server-integration-metadata.json, client-integration-metadata.json und integration-comparison.json.

Die native Modinitialisierung, GameStartDone-, WorldShuttingDown- und GameShutdown-Events wurden ohne IWE-Harmony-Patches genutzt. Der echte Offline-Server hat Navezgane geladen, den bestehenden Manager initialisiert und private IWE-Fixtures über Prozessneustarts wiederhergestellt. Die Client-Mod wurde headless im echten Clientprozess geladen und heruntergefahren. Details und genaue Signaturen in SERVER_INTEGRATION.md und CLIENT_INTEGRATION.md.

Offen bleiben normaler Netzwerkbetrieb, Clientbeitritt, Versionspaket-Transport, positive Chunk-/Spielersnapshots, Vulkan und Rendering. Die Sandbox blockiert Sockets; der Standardserver scheitert bereits ohne IWE am EOS-Backend. Lokale Offline-Läufe sind deshalb keine vollständige Multiplayer-Abnahme.

## Nachgewiesene Komponenten

Die vollständige ausgewählte Metadatenliste mit Methodentokens, Flags, Signaturen und Assemblyreferenzen steht in [assembly-inventory.json](Documentation/assembly-inventory.json). Tokens gelten ausschließlich für diesen Hash. Die eigene ECMA-335-Auswertung lädt oder startet keinen Spielcode; komplexe Signaturen können als unparsed markiert sein.

| Bereich | Verifizierte Komponenten / Signaturen | Aussage und offene Frage |
|---|---|---|
| Mod-Einstieg | `IModApi.InitMod(Mod): void` | Einstieg und Loader in beiden realen Prozessen bestätigt; EAC nicht abgenommen |
| Streaming | `ChunkManager.Init(World)`, `AddChunkObserver(UnityEngine.Vector3,bool,int,int): ChunkManager.ChunkObserver`, `DetermineChunksToLoad(): void`, `SendChunksToClients(): void` | Mehrere Observer vorhanden; Relevanz-, Thread- und Besitzregeln noch im Methodenfluss untersuchen |
| Chunk-Lebenszyklus | `ChunkCluster.AddChunkSync(Chunk,bool): bool`, `UnloadChunk(Chunk): void`, `Save(): void` | Keine Freigabe zum beliebigen Aufruf von Hintergrundthreads |
| Zugriff | `WorldBase.GetChunkFromWorldPos(int,int): IChunk`, `GetBlock(int,int,int): BlockValue` | Native Blockkoordinaten sind 32 Bit |
| Größe | `ChunkProviderGenerateWorldFromRaw.GetWorldExtent(Vector3i&,Vector3i&): bool`, `GetWorldSize(): Vector2i`, `GetHeight(int,int): float` | Endliche Heightmaps, Dateihashes und Texturen; Größenänderung betrifft mehr als eine Grenzprüfung |
| Speicherung | `RegionFileManager.GetChunkSync(long): Chunk`, `AddChunkSync(Chunk,bool): bool`, `WaitSaveDone(): void`; `RegionFile.WriteData(int,int,int,byte,byte[],bool): void` | Originale Persistenz muss alleiniger Eigentümer nativer Änderungen bleiben |
| Koordinaten | `ChunkKey.x/z: int`; `Origin.Reposition(UnityEngine.Vector3): void`, `DoReposition(UnityEngine.Vector3): void`, `ChunkManager.OriginChanged(UnityEngine.Vector3): void` | Floating Origin existiert bereits; keine Belegung für 64-Bit-Blockkoordinaten oder unabhängige Simulationsräume |
| Netzwerk | `NetPackagePlayerLogin.Setup(string,ValueTuple<PlatformUserIdentifierAbs,string>,ValueTuple<PlatformUserIdentifierAbs,string>,string,string,ulong): NetPackagePlayerLogin`, `ProcessPackage(World,GameManager): void` | Felder `version`, `compVersion`; IWE-Handshake fehlt |
| Authentifizierung | `VersionAuthorizer.Authorize(ClientInfo): ValueTuple<EAuthorizerSyncResult,Nullable<GameUtils.KickPlayerData>>` | Spielversionsprüfung vorhanden; exakte Semantik/Abbruchzeitpunkt noch untersuchen |
| RWG | `WorldGenerationEngineFinal.WorldBuilder.GenerateData(): IEnumerator`, `GenerateTask(): void`, `GenerateTerrain(): void`, `WorldSize: int` | Keine verifizierte öffentliche Schnittstelle für unendliche oder isolierte Abschnittsgenerierung |

Verifiziert: `WorldConstants.ChunkBlockXDim/ZDim=16`, `ChunkBlockYDim=256`. IWE verwendet 16 als Chunkkantenlänge; seine logische Regiongröße von 512 Blöcken ist eine **eigene Konvention**, keine behauptete native Regionsdimension.
`ChunkManager.cMaxChunksSupported=100000`, `cMaxChunksAroundPlayers=15` sind Metadatenkonstanten, keine nachgewiesenen Weltgrößengrenzen. `Constants.cNavWorldSizeX/Z=6144` beweist ebenfalls keine universelle Kartengrenze. Inlinierte Konstanten lassen sich nicht zuverlässig durch Ändern eines statischen Feldes ersetzen.

## Harmony und mögliche Eingriffe

`Mods/0_TFP_Harmony/0Harmony.dll` und `TfpHarmony.dll` sind installiert. Assemblyversion/Hash stehen im Begleitnachweis. `0Harmony` meldet Assemblyversion `2.13.0.0`; dies ist keine behauptete NuGet-Paketversion. Der mitgelieferte Wrapper lädt inzwischen in beiden echten Prozessen; IWE nutzt keine Patchfunktion. **Keine Patches implementiert oder freigeschaltet.**

| Kandidat (exakte Signatur oben) | Zweck einer späteren Untersuchung | Risiko |
|---|---|---|
| `ChunkProviderGenerateWorldFromRaw.GetWorldExtent` | Endliche 16K/32K-Testwelt prüfen | Andere Verbraucher und Texturen bleiben endlich; Grenzaufhebung allein unsicher |
| `ChunkManager.DetermineChunksToLoad` | Observer-Relevanz mit IWE-Leases verbinden | Rennen mit Regenerierung, Speicherbesitz, Stabilität und Netzwerk |
| `ChunkCluster.UnloadChunk` | Sichere Persistenzbarriere beobachten | Blockieren/Unterdrücken kann Speicherlecks oder Inkonsistenz verursachen |
| `Origin.DoReposition` | Bestehenden Origin-Lebenszyklus nachvollziehen | Physik, Partikel, Fahrzeuge und Fremdmods müssen konsistent verschoben werden |
| `VersionAuthorizer.Authorize` | IWE-Handshake vor Weltaktivierung einhängen | Authentifizierungsreihenfolge, Fehlermeldung und Timeouts müssen beidseitig geprüft werden |

Diese Tabelle dokumentiert Kandidaten, keine Freigabe und keine behauptete Funktionsfähigkeit. Vor jedem Patch: Server- und Client-Hash, vollständiger Methodenfluss, exakte Überladung, Thread, Nebenwirkungen, Patchkonflikte, Rückbau und Integrationstest dokumentieren.

## Wo Harmony allein nicht genügt

Ein Prefix macht keine nativen Int32-Koordinaten, Chunkdateinamen, Entitypositionen oder Paketformate zu Int64. Globale Karten, Heightmaps, POI-/Questreferenzen, Pfadfindung, Distant Meshes, Blockänderungen, Fahrzeuge und Regionsdateien müssen gemeinsam abgebildet werden. Ein serverweiter Origin-Wechsel für weit getrennte Spieler ist kein nachgewiesenes Konzept. Eine globale 64-Bit-Adresse bleibt vorerst eine logische Adresse außerhalb der Simulation.

## Realistischer Weg

Zuerst getesteten Core und getrennte Metadatenpersistenz aufbauen. Dann Original-Client und Dedicated Server mit unverändertem Terrain in isolierter V3.4.0-Testwelt instrumentieren. Zunächst endliche 16K-, anschließend 32K-Welten samt Rendering, Navigation, Speicher und Netzwerk messen. Erst danach entscheiden, ob ein Provider mit eigenen Weltdateien genügt oder ob eine wesentlich invasivere Adressübersetzung nötig ist. Segmentwechsel mit Ladepause ist eine mögliche Rückfalllösung, aber weder nahtlos noch bereits nachgewiesen. Wiederverwendung von RWG nur nach Verifikation; keine Behauptung abschnittsweiser RWG-Unterstützung.


## Aktualisierung Meilenstein 3 (2026-11-02)

Vollständige externe Multiplayerlogs bestätigen nun einen grafischen Linux-Weltbeitritt, beide positiven Versionprüfungen, 32 Server-Snapshots mit maximal 289 Chunks/1 Spieler sowie reguläres Speichern/Shutdown. Das zugehörige Clientlog meldet OpenGL 4.5; separate ältere Logs zeigen Vulkan-Initialisierung. Belege: Documentation/multiplayer-log-review.json und vulkan-startup-review.json. Dies korrigiert den früheren Status „nur headless“ für den bisherigen Build; der neue Regionslink braucht seinen eigenen Live-Test.

Die erneute gezielte IL-Analyse zeigt unterschiedliche Grenzen: RAW-Extent aus heightMapWidth/Height und heightMapScale, separate Navezgane-Spielerprüfung ±2900, signierte 24-Bit-Chunkachsen im Int64-Key, Int32-Chunkpayload und zusätzlicher Int16-Overwrite-Kopf im Chunkpaket. Entitypositionen bleiben Single-Vector3. SectorBased-Regiondateien haben nachgewiesen 32x32 Chunks; die bisher nur logische 512-Block-Konvention stimmt in diesem Format mit der horizontalen Regionkante überein.

Details, originale Signaturen/Datentypen, untersuchte IL und offene Verbraucher: WORLD_LIMITS_ANALYSIS.md und Documentation/native-world-{server,client}-v340b9.txt. Die Untersuchung deckt die kritischen benannten Pfade ab, nicht jede AI-, Karten-, Quest- oder Renderingreferenz im gesamten Spiel. Keine GetWorldExtent-/Bounds-/Origin-Patches aktiviert. Der native Provider besitzt keine hier verifizierte dynamische Außenwelt-Samplingpipeline.

## Dashboard: native Administration und Beobachtung (V3.4.0 b9)

Ergänzende Cecil-/IL-Prüfung der installierten Serverassembly: `GameManager.adminTools`, `AdminTools.Users`, `AdminUsers.AddUser(string, PlatformUserIdentifierAbs, int)`, `RemoveUser(PlatformUserIdentifierAbs, bool)`, `GetUserPermissionLevel(ClientInfo)`, `GetUsers()`, `GetGroups()`, `AdminTools.Save()` und `GetFullPath()` sind vorhanden. Die Dictionaries sind live, weshalb die Bridge den originalen AdminTools-Lock verwendet. Effektive Rechte sind das Ergebnis von Plattform-, Crossplattform- und Gruppenrechten; das Entfernen eines einzelnen XML-Eintrags beweist keinen Entzug.

`AddUser` speichert nativ; `RemoveUser` speichert abhängig vom bool-Parameter. `AdminTools.Save()` fängt eigene Fehler ab: zusätzliche schreibgeschützte Dateiprüfung ist deshalb notwendig. Der originale Kickweg über `GameUtils.KickPlayerForClientInfo` und `KickPlayerData(ManualKick, …)` ist vorhanden. IWE führt keine frei eingegebenen Konsolenstrings aus. Detaillierte Signaturen und Testgrenzen in DASHBOARD.md.

Die Dashboard-Bridge nutzt UnityUpdate als Hauptthread-Pumpe und vorhandene Beobachtung; die unabhängige Python-API erfasst keine Chunks und berührt keine nativen Weltdateien. Tickrate, native Ladezeiten und lokale Unity-Transform-Koordinaten werden ohne verifizierte Messung als nicht verfügbar geführt. Native Weltgrenzen bleiben unverändert.

## RWG-/Terrain-Ergänzung – Meilenstein 3B/4

Die tatsächliche WorldBuilder-/RAW-/TerrainFromRaw-Pipeline wurde untersucht und mit einer neu erzeugten originalen 6144er-RWG-Welt überprüft. Ein separat aktivierter, versions-/hash-/tokengeprüfter Terrain-Prefix erzeugt native Chunkdaten innerhalb einer markierten Testwelt; eine Mutation übersteht den originalen `.7rg`-Speicherpfad und echten Prozessneustart. Native Dekoration ist dabei eine notwendige Speicherbedingung. Keine Grenzen geändert und keine abschnittsweise RWG-Unterstützung erfunden. Präzise Methoden/Formate, Grenzen und noch offene Nav-/Client-/Physikpfade in RWG_ANALYSIS.md; Abnahme in WORLD_GENERATION_VALIDATION.md.

## 4A: tatsächlicher Client-Distant-Pfad

World.LoadWorld ruft UnityDistantTerrainTest.LoadTerrain auf; diese Klasse initialisiert UnityDistantTerrain mit ITileArea<float[,]>. WorldEnvironment.Update/OnChunkDisplayed verbinden sie mit Clientbewegung und Voxelclipping. Der ältere DistantTerrain-Delegatpfad allein wäre kein hinreichender Integrationsnachweis. Der neue Tileadapter und gemeinsame TerrainFromRaw-/Biomeabfragen verwenden diese verifizierten Schnittstellen; native Teilresetlogik bleibt original. Konkrete Methoden, Datenlayouts und getrennte Strahlungs-/Boundsverbraucher: DISTANT_TERRAIN_ANALYSIS.md. Noch kein vollständiger Ersatz aller RAW-/Wasser-/POI-/Nav-Verbraucher und keine Außenweltfreigabe.

## b10-Untersuchung

Siehe `VERSION_COMPATIBILITY.md` und `Compatibility/API_COMPARISON.json`: tatsächlicher b10-Client, tatsächlicher b9-Server, 899 Methoden verglichen. Die gemeinsamen Signaturen/Tokens sind kein Beleg unveränderter Methodenimplementierungen: 330 IL-Hashes unterscheiden sich. Die konkreten Patchziele besitzen rollenbezogene Freigaben. Der Client lädt die Standardmod und den Coherent-Terrain-/LOD-Adapter im echten headless Unityprozess. Der nachfolgende tatsächliche Serververgleich liegt in `Compatibility/SERVER_B9_B10_COMPARISON.json`: 1786 Methoden, keine untersuchten Signatur-/Tokenänderungen, 256 rohe IL-Abweichungen, aber identische IL sämtlicher 15 erfasster Serverpatchziele. Echte b10-Tests bestätigen NativeRegionLink, Generierung, Teil-Rebuild, native Block-/SQLite-Persistenz und originale direkte Adminrechte. Netzwerk und grafischer Clientbeitritt bleiben offen. Der b9-Server wird ausschließlich als getrennte Regression verwendet.
