# Dedicated-Server-Integration – V3.4.0 b9

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


Stand 2026-11-01. Der originale Linux-Dedicated-Server hat die IWE-Mod geladen, den World Manager initialisiert, eine native Navezgane-Testwelt gestartet und IWE-Daten über echte Prozessneustarts wiederhergestellt. Diese erfolgreichen Läufe erfolgten **offline mit deaktivierten Netzwerktransporten**. Inzwischen wurden außerdem vollständige externe Multiplayerlogs des bisherigen Builds überprüft: positiver Beitritt/Handshake und bis zu 289 Serverchunks sind belegt (MILESTONE_3_VALIDATION.md). Der neue Tracker braucht seinen eigenen Live-Test.

## Nachgewiesene Installation

`~/7dtd-development/server`, Steam-App **294420**, Branch `v3.4.0`, Build `26237934`, Linux-Depot `294422`, Manifest `2522651145831190371`. Spielkonstanten 3/40/9. SHA-256 der Server-Assembly-CSharp:
`36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43`.
Unity-Header und echtes Startlog: `2022.3.62f2`. Laufendes Managed-Profil meldet `4.0.30319.42000` und mscorlib 4.0.0.0; dies bezeichnet nicht die genaue Mono-JIT-Buildnummer. Die mitgelieferte MonoBleedingEdge-Laufzeit führt den Core tatsächlich aus.

149 Managed-DLL-Dateinamen sind mit dem Client gemeinsam, 36 Dateien haben unterschiedliche Hashes. Die ausgewählten Integrationssignaturen stimmen überein; Roh-IL-Hashes allein beweisen wegen Token-/Stringheap-Unterschieden keine semantischen Unterschiede. Details: `Documentation/server-integration-metadata.json`, `client-integration-metadata.json`, `integration-comparison.json`.

## Paket und Lifecycle

`artifacts/mods/server/InfiniteWorldEngine/` enthält `ModInfo.xml`, Core, Server, Persistence, Hosting, Protocol, gemeinsame Bridge, Server-Bridge sowie Mono.Data.Sqlite. Spiel-/Unity-/Harmony-Assemblies werden nicht kopiert. Native SQLite kommt vom Betriebssystem (`libsqlite3.so.0`); die Provider-DLL-Konfiguration ordnet `sqlite3` diesem Linux-Soname zu.

1. Der native Modloader ruft `IModApi.InitMod(Mod)` auf. IWE prüft Paketrolle, ModInfo-Version, reflektierte Spielkonstanten und den exakten Spielassembly-Hash. Unbekannte Profile aktivieren keine IWE-Handler. Der Installer lehnt unbekannte Profile bereits vor dem Kopieren ab.
2. `ModEvents.GameStartDone.RegisterHandler` erhält einen Delegate mit `ref ModEvents.SGameStartDoneData`. Auf dem Spielthread liest IWE `GameManager.Instance.World`, `World.Seed`, `GamePrefs` und `World.GetWorldExtent(out Vector3i,out Vector3i)`.
3. Ausschließlich diese kopierten Identitäts-/Konfigurationswerte gehen in die Hintergrundinitialisierung. `ServerWorldSession` öffnet SQLite und erzeugt den **bestehenden** World Manager. Der Session-Adapter besitzt genau zwei private Fixture-Leases, keine nativen Chunks. Ein monotoner Fixture-Laufzähler belegt die Wiederherstellung.
4. `GameUpdate` liest serverseitig alle zwei Sekunden Chunk-/Spielersnapshots. `WorldShuttingDown` läuft laut untersuchtem IL in `GameManager.SaveAndCleanupWorld()` vor der nativen Weltbereinigung. Die Session wartet auf ihre Start-/DB-Operationen, gibt ihre Leases frei, entlädt/speichert beide eigenen Regionen und schließt SQLite.
5. `GameShutdown` wird in `GameManager.Cleanup()` ausgelöst und dient als idempotenter zweiter Aufräumpfad. Kein synchroner Wait hängt von einer Unity-Fortsetzung ab; Hosting-/DB-Arbeit verwendet Hintergrundtasks und `ConfigureAwait(false)`.

Die Session erlaubt noch keinen allgemeinen Modulzugriff auf zusätzliche Regionsbesitzer. Ab Meilenstein 3 verwaltet und beendet sie zusätzlich einen NativeRegionTracker mit Chunk-/Spielerinteressen (CHUNK_INTEGRATION.md); danach folgen die zwei eigenen Fixtures. Für weitere Module ist ein allgemeines Manager-Drain-Protokoll erforderlich. Bei Savefehlern wird kein erfolgreicher Commit behauptet; das Log enthält `SHUTDOWN_SAVE_FAILED`. Der Provider wird geschlossen, bereits bestätigte SQLite-Commits bleiben erhalten. Änderungen seit dem letzten bestätigten Save können bei hartem Prozessabbruch verloren gehen.

## Lesende Engine-Anbindung

Verifiziert und genutzt: `GameIO.GetUserGameDataDir(): string`, `World.ChunkCache`, `WorldChunkCache.GetSyncRoot(): ReaderWriterLockSlim`, `GetChunkArray(): LinkedList<Chunk>`, `Chunk.X/Z`, `World.Players.list`, `Entity.GetBlockPosition(): Vector3i`.

Während des Chunk-Snapshots hält die Bridge den nativen Read-Lock und kopiert ausschließlich Koordinaten. Sie hält keine Chunkreferenzen nach dem Unlock und greift nie aus Hintergrundtasks auf Unity-Objekte zu. Spieler werden auf dem GameUpdate-Thread gelesen. Native Block-X/Z werden verlustfrei nach Int64 erweitert; ein Chunkursprung ist `chunkX/Z * 16`. `Origin.OriginPos` wird nicht nochmals auf logische Entity-Blockkoordinaten addiert.

`IChunkCallback.OnChunkAdded/OnChunkBeforeRemove/OnChunkBeforeSave` und `AddChunkCallback/RemoveChunkCallback` existieren. Deren Empfängerliste ist im untersuchten IL nicht synchronisiert. IWE registriert deshalb hier keinen Callback, sondern beobachtet Snapshots. `observedAdded/Removed` sind **abgetastete Differenzen**, keine vollständigen nativen Lade-/Entladeereignisse. Ohne Spieler waren die Snapshots leer; funktionierendes Chunkstreaming zu Clients ist damit nicht bewiesen.

## Speicherhoheit

SQLite liegt unter `<UserDataFolder>/IWE/<SHA256(GameWorld/GameName)>/world.sqlite`. Schema/Welt/Seed/Generator werden geprüft. Nur Fixturebytes und IWE-Metadaten werden geschrieben. Native Welt-, Chunk-, Inventar- und Entitydateien bleiben Eigentum des Originalservers. Für andere Welten werden getrennte Schlüssel verwendet. Der Servername allein ist kein stabiler, weltweit eindeutiger Save-Identifier; bei mehreren Installationen denselben UserDataFolder nicht gemeinsam nutzen.

## Versionsaustausch

Die native `NetPackageManager`-Initialisierung findet NetPackage-Unterklassen in geladenen Modassemblies über `ReflectionHelpers.FindTypesImplementingBase`. IWE prüft, dass `IweHelloPackage` tatsächlich in `knownPackageTypes` gefunden wurde, und weist keine numerischen Paket-IDs selbst zu. `base.write` schreibt den nativen UInt16-Paketheader; der eigene Payload-Codec begrenzt Identitätsfelder auf je 128 UTF-8-Bytes.

Der native Paketcallback legt Nachrichten zunächst in eine auf 128 Einträge begrenzte Inbox. Erst GameUpdate (Server) beziehungsweise UnityUpdate (Client) verarbeitet höchstens 16 Nachrichten pro Frame. Es wird kein unbekannter Netzwerkthread als Unity-Hauptthread vorausgesetzt.

Nach `PlayerJoinedGame` sendet der Server Spiel-/Mod-/Protokoll-/Generator-/Weltidentität. Der Client validiert Versionen und antwortet mit der vom Server vorgegebenen Weltidentität. Der Server prüft den authentifizierten `Sender` und eine ausstehende Anfrage; falsche Identitäten oder Timeout führen zu `DisconnectClient`. Abgemeldete Clients sollten künftig zusätzlich über `PlayerDisconnected` aus der Timeoutliste entfernt werden.

Der bisherige Pfad ist inzwischen in vollständigen externen Multiplayerlogs auf beiden positiven Seiten belegt; neue Tracker-/Disconnectänderungen und negative Fälle brauchen weitere Live-Tests. Er ist kein nachgewiesenes Gate vor dem nativen Weltbeitritt: `PlayerJoinedGame` liegt nach dem ursprünglichen Login. Noch keine IWE-Weltdaten werden über ihn synchronisiert. Ein fehlender Pakettyp kann bereits durch das originale Paketmapping zur Trennung führen. Ein wirksamer früher Handshake muss separat im echten Multiplayer getestet werden.

## Echte Tests und Grenzen

Der Standardstart ohne IWE scheiterte an `SocketException: Access denied` (Telnet) sowie `NameResolutionFailure` zum EOS-Backend. Die verifizierten Konfigurationswerte `platform=Local`, `crossplatform=None`, leere `serverplatforms` und deaktivierte LiteNetLib-/SteamNetworking-Transporte erlaubten einen nativen Offline-Weltstart. Auch dort protokolliert der originale `ServerInformationTcpProvider` einen verweigerten Socket. Deshalb ist der erfolgreiche Lifecycle-Test kein fehlerfreier Netzwerkservertest.

Ein ausschließlich in markierten Testumgebungen aktivierter Timer fordert über `UnityEngine.Application.Quit()` den normalen nativen Shutdown an. Das ist derselbe Aufruf wie in der untersuchten `ConsoleCmdShutdown.Execute`-Implementierung. Standardmäßig gibt es keinen Timer. Die Testskripte setzen `IWE_TEST_ROOT` und `IWE_TEST_SHUTDOWN_SECONDS`; Root-Marker und UserData-Pfad müssen zusammenpassen.

Belege: [VALIDATION.md](VALIDATION.md), `Documentation/INTEGRATION_LOG_EXCERPTS.txt`, lokale vollständige Logs unter `artifacts/integration/`. EAC wurde ausdrücklich deaktiviert, nicht auf Kompatibilität getestet.

## Versionsbezogene Vorbereitung

Für die aktuelle b10-Portierung die Schritte in `B10_MIGRATION.md` verwenden. `prepare-b10-server.sh` beschafft ausschließlich eine neue Installation und gibt unbekannte Assemblies nicht automatisch frei. `b10-live-test.sh` bündelt Vorbereitung, Server-, Vulkan-Client- und Dashboardstart. Die neue Installation `server-b10` und die vorbereiteten `b10-coherent-{server,client}`-Testroots verwenden b10; die alte b9-Installation bleibt Referenz.
