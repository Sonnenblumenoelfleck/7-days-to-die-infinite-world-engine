# Client-Integration – V3.4.0 b9

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


Das Clientpaket ist gebaut und wurde im echten Linux-Clientprozess **headless** vom originalen Modloader geladen. Profilprüfung, Core-Laden und Client-Shutdown wurden beobachtet. Zusätzlich wurden inzwischen externe Logs eines echten OpenGL-Multiplayerbeitritts und positiven Versionsaustauschs gelesen. Vulkan ist in separaten früheren Startlogs belegt, noch nicht in demselben positiven Multiplayerlauf. Der neue Build benötigt seine eigene Live-Regression.

## Aufbau

`artifacts/mods/client/InfiniteWorldEngine/`: `ModInfo.xml`, Core, Protocol, gemeinsame Bridge und Client-Bridge. Keine Serververwaltung, keine Datenbank und keine Terrain-/Transformänderungen. Server- und Client-Bridge werden getrennt gegen die jeweilige installierte Assembly gebaut; gleichnamige Pakete dürfen nicht gemischt oder gleichzeitig installiert werden.

Die RuntimeGuard verlangt den Clienthash `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb`, reflektierte Konstanten 3/40/9 sowie Modversion 0.1.0. Der echte Client meldet Unity 2022.3.62f2 und das Managed-Profil 4.0.30319.42000. Die Paketrolle wird ebenfalls geprüft. Unbekannte Versionen werden protokolliert und nicht als unterstützt behandelt.

`GameStartDone`, `WorldShuttingDown`, `GameShutdown` und `GameUpdate` bilden den minimalen Lifecycle. Der Core verarbeitet bisher ausschließlich logische Koordinaten. Die gemeinsame lesende Beobachtung kann nach einem echten Weltbeitritt native Chunk-/Spielerpositionen erfassen; genau dieser Pfad ist clientseitig noch nicht im Spiel ausgeführt worden.

## Versionen und Netzwerk

Der eigene `IweHelloPackage`-Typ wird durch die native Paketentdeckung gefunden. Seine Entdeckung wurde beim tatsächlichen Client-Modstart bestätigt. Eingehende Nachrichten wechseln zunächst über eine begrenzte Inbox zum UnityUpdate-Thread. Die Bridge prüft eine Serverankündigung mit `CompatibilityIdentity.RequireCompatible`, übernimmt ausschließlich die autoritative Weltidentität und antwortet über `ConnectionManager.SendToServer(NetPackage,bool)`. Unpassende Versionen führen zur originalen Disconnect-Funktion. Der Server prüft die Antwort separat.

Der positive Transport-/Join-Test des bisherigen Builds ist durch vorhandene vollständige Logs bestätigt. Negative Version, Wiederverbindung und neue Code-Regression bleiben **offen**. Das lokale Clientlog `handshake=unconfirmed` bezeichnet ausdrücklich keinen erfolgreichen Handshake. Es gibt noch keine Bestätigung der Serverannahme an den Client und kein Gate vor der nativen Weltaktivierung. Die Paket-ID-Zuordnung und das Verhalten bei fehlendem/falschem Clientmod müssen in einer tatsächlichen Sitzung geprüft werden.

## Rendering, Koordinaten und spätere Eingriffe

Verifiziert: `NetPackageChunk.read(PooledBinaryReader)` und `ProcessPackage(World,GameManager)`, native World-/Chunk-Zugriffe mit Int32-Koordinaten, `Origin.Reposition/DoReposition(Vector3)` und `ChunkManager.OriginChanged(Vector3)`. IWE verändert diese Funktionen nicht. Native Chunkdaten werden weiter vom Originalclient empfangen und dargestellt, soweit der Originalclient läuft; ihre Darstellung mit IWE ist noch nicht abgenommen.

Vor einer Floating-Origin-Spielintegration müssen Entity-Netzpositionen, Physik, Fahrzeuge, Chunk-/Distant-Meshes, Partikel, Karte, Navigation und persistente Referenzen gemeinsam untersucht werden. Eine zusätzliche Origin-Korrektur auf bereits logische Entitypositionen wäre falsch. Ein späterer Patch an `Origin.DoReposition` oder einem Chunkpaket wäre ein eigenes, versionsgebundenes Experiment; derzeit ist kein Clientpatch nötig oder implementiert.

## Linux-Testumgebung

Die Sandbox bietet kein `/dev/dri` und verweigert Netzwerk-Sockets. Der diagnostische Lauf nutzte `-batchmode -nographics`, `platform=Local`, `crossplatform=None`, getrennte HOME-/XDG-/UserData-Pfade und deaktiviertes EAC. Das bestätigt keinen normalen Spielclient mit Vulkan.

Der erste Probeversuch scheiterte an einem Stagingfehler: Ein Symlink für das gesamte `7DaysToDie_Data` ließ `Application.dataPath/../Mods` in die ursprüngliche Installation auflösen. Das Skript erzeugt nun das Data-Wurzelverzeichnis selbst und verlinkt dessen Inhalte. Mit dieser Korrektur wurde die Client-Mod geladen. Die ursprüngliche Installation wurde nicht modifiziert.

Für den nächsten Test außerhalb der Sandbox: Kopie/Testumgebung des V3.4.0-b9-Clients mit GPU-/Displayzugriff und deaktiviertem EAC starten, Vulkan prüfen, mit dem separaten Testserver verbinden und beide Handshake-Logs sowie das native Chunkladen kontrollieren. Erst danach Rendering und Multiplayer als bestanden markieren.

Meilenstein 3 ergänzt einen kopierten nativen Snapshot-Rückgabewert und Messwerte in der gemeinsamen Beobachtung; die autoritative Regionsverknüpfung läuft nur auf dem Server. Es gibt keine clientseitige Terrain-, Bounds- oder Originänderung. Reproduzierbare normale und negative Testumgebungen stehen in MILESTONE_3_VALIDATION.md.

## Versionsbezogene Vorbereitung

Für die aktuelle b10-Portierung die Schritte in `B10_MIGRATION.md` verwenden. `prepare-b10-server.sh` beschafft ausschließlich eine neue Installation und gibt unbekannte Assemblies nicht automatisch frei. `b10-live-test.sh` bündelt Vorbereitung, Server-, Vulkan-Client- und Dashboardstart. Die neue Installation `server-b10` und die vorbereiteten `b10-coherent-{server,client}`-Testroots verwenden b10; die alte b9-Installation bleibt Referenz.
