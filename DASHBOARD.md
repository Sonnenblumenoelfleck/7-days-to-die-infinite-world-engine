# Infinite World Engine Server Dashboard

> M8A: Die bestehende Logansicht kann nach `M8_ARMED`, `M8_MATERIAL_METRIC` und `M8_NATIVE_PROBE` gefiltert werden. Die Entwicklungsansicht `artifacts/analysis/m8/world-preview.svg` wird aus demselben Materialkern erzeugt und separat geöffnet; sie zeigt keine simulierten nativen Zustände. Ein eigener Dashboard-Kartenendpunkt für M8 ist nicht implementiert.

> Meilenstein 4B: Eigenständige, selbst erzeugte `IWE_World_001` unter b10; nativer Offline-Weltstart, Coherent-Chunks/Rebuild/Persistenz und Dashboardmetadaten geprüft. Grafischer Multiplayer/Spawn/Kollision/LOD noch offen. Siehe [Bootstrap](IWE_WORLD_BOOTSTRAP.md), [Weltformat](IWE_WORLD_FORMAT.md) und [Abnahme](IWE_WORLD_GENERATION_VALIDATION.md).


> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


Zielversion: **7 Days to Die V3.4.0 b9**, Linux Dedicated Server, Unity 2022.3.62f2. Das Dashboard ist ein separater Python-3-Prozess mit Vanilla-JavaScript-Oberfläche. Keine Unity-Fenster, HTTP-Listener im Spiel, Cloud-Dienste, npm-Pakete oder zusätzlichen Harmony-Patches. Python 3.9 oder neuer erforderlich; geprüft mit Python 3.14.4 und Mono.

## Installation und Start unter Ubuntu

Im Repository:

```bash
bash tools/build.sh
bash tools/build-mods.sh
bash tools/test-dashboard.sh
bash tools/start-dashboard.sh --set-password
```

Das Passwort wird verdeckt abgefragt (mindestens 14 Zeichen). Keine Zugangsdaten als Kommandozeilenargumente. Das fertig gebaute Serverpaket liegt in `artifacts/mods/server/InfiniteWorldEngine/`. Den Server regulär stoppen, die bisherige Mod separat sichern/verschieben und das neue Paket über den bestehenden Installer installieren:

```bash
bash tools/install-mod.sh server /home/caitlin/7dtd-development/server
```

Der Installer verweigert das Überschreiben einer bestehenden Mod. Keine produktiven Spielstände für die Abnahme verwenden. Nach dem Serverstart nennt `ADMIN_BRIDGE_READY directory=...` den tatsächlich verwendeten IPC-Pfad unter dem **UserDataFolder** des Servers. Diesen Pfad in `config/dashboard.json` als `BridgeDirectory` eintragen oder beim Start übergeben:

```bash
bash tools/start-dashboard.sh --bridge-directory /ABSOLUTER/UserDataFolder/IWE/Admin
```

Im Browser **http://127.0.0.1:8080** öffnen und mit dem Dashboard-Passwort anmelden. Server und Dashboard müssen zunächst unter demselben Ubuntu-Benutzer laufen. Der Spielclient benötigt kein zusätzliches Dashboard-Paket. Der vorhandene Client-Mod und der IWE-Spielhandshake bleiben bestehen. EAC-Kompatibilität wird nicht vorausgesetzt.

Eine ausdrücklich simulierte, schreibgeschützte Vorschau ist möglich:

```bash
bash tools/start-dashboard.sh --demo
```

Die Vorschau ist dauerhaft als DEMO gekennzeichnet. Sie beweist keine Serverintegration.

## Konfiguration

`config/dashboard.json`, Abschnitt `Dashboard`:

| Feld | Bedeutung |
| --- | --- |
| Enabled | Managementprozess aktivieren |
| BindAddress | Ausschließlich `127.0.0.1` zulässig |
| Port | Standard 8080; 1024–65535 |
| BridgeDirectory | Exakter Pfad aus `ADMIN_BRIDGE_READY`; Beispielpfad anpassen |
| StateDirectory | Privater Passwort-/Audit-Speicher; relativ zum Repository bei Startskript |
| PlayerUpdateIntervalMs | GUI-Spielerabfrage; 250–5000 ms |
| WorldUpdateIntervalMs | GUI-Weltabfrage; 1000–10000 ms |
| MetricsHistorySeconds | Zeitfenster 30–3600 s, standardmäßig 600; zusätzlich 2048 Samples pro Serie |
| DemoMode | Explizite Simulation ohne Schreibaktionen |

Die native Erfassung wird separat in der installierten `Mods/InfiniteWorldEngine/IWE.Admin.json` eingestellt: `enabled`, `playerUpdateIntervalMs` (Standard 500), `worldUpdateIntervalMs` (Standard 2000). Mod-Einstellungen beim gestoppten Server ändern. Die GUI kann nicht schneller frische Werte erhalten als der Mod sie veröffentlicht. Systemmetriken werden alle drei Sekunden gemessen. Native Chunkbeobachtung behält ihren bestehenden eigenen Takt. Keine zusätzlichen Chunk-Scans je Browser.

## Architektur und Threads

- `InfiniteWorld.Admin.Core`: C#-DTOs, signiertes Protokoll, Validierung, begrenzte Queue, XML-Nachprüfung; keine Spieleabhängigkeit.
- `InfiniteWorld.Bridge.Server/GameAdmin.cs`: einmalige Snapshots und native Aktionen ausschließlich auf `ModEvents.UnityUpdate`; öffentliche Admin- und Player-Lifecycle-Schnittstellen der geprüften Installation.
- `InfiniteWorld.Admin.Server/core.py`: unabhängiger Snapshot-Reader alle 250 ms, Authentifizierung, begrenzte Historie, Audit.
- `InfiniteWorld.Admin.Server/server.py`: lokale HTTP-API und statische Dateien aus `web/`; maximal 16 parallele Requests, kein Shell-Zugang.

Der Mod serialisiert und veröffentlicht Snapshots auf einem Hintergrundworker; dieser greift auf keine Unity-Objekte zu. HTTP-Threads lesen den gemeinsamen Snapshot-Cache. Eingehende Aktionen werden signiert in private Dateien geschrieben, auf dem Worker validiert und auf dem Hauptthread in einer Queue mit maximal 32 Einträgen abgearbeitet (maximal zwei pro Update). Neustart-Instanzkennung, kurze Gültigkeit, eindeutige IDs und Replay-Schutz verhindern alte Befehle nach Neustarts. Unbestätigte Aktionen werden nicht automatisch wiederholt. Dateien werden atomar per POSIX rename veröffentlicht; dieses IPC ist ein flüchtiger Transport, keine zusätzliche Weltpersistenz und kein garantiert absturzfestes Command-Journal.

Das Beenden des Dashboards beendet weder den Mod noch den Server. Der Mod öffnet keine zusätzlichen Sockets. Fehlende/ungültige oder mehr als fünf Sekunden alte Heartbeats führen zu **Offline**; die letzten Werte bleiben als veraltet erkennbar. Nach Serverneustart setzt eine neue Instanz die Historie zurück.

## Daten und Grenzen

Die Übersicht zeigt unter „Spielversion“ die Entscheidung des laufenden Servers mit Zustand, Referenz und jedem Bereich. Die
Serververwaltung zeigt zusätzlich die letzte Prüfung vor einem Start. „Im Spiel ungetestet“ bleibt stehen, auch wenn alle
Schnittstellen passen. Siehe [VERSION_COMPATIBILITY.md](VERSION_COMPATIBILITY.md).

Aufbau und Bedienung der Seiten beschreibt [PP24](M8_PP24_DASHBOARD.md). Admin- und Spielerdaten stammen aus der nativen Verwaltung, logische Regionen aus `WorldManager.Inspect()` und dem vorhandenen `NativeRegionTracker`. Regionen sind derzeit **logische Testdaten**, keine neu bereitgestellten Terrainchunks. Native Chunkdeltas sind beobachtete Snapshot-Differenzen, keine lückenlosen Ladeereignisse oder Ladezeitmessungen.

Globale X/Z-, Regions- und Chunkkoordinaten sind exakte Int64-Dezimalstrings. Native Spielerpositionen X/Y/Z werden als Float-Roundtrip-Strings angezeigt; globale X/Z sind aktuell die native Blockposition ohne IWE-Origin-Versatz. Lokale Unity-Positionen bleiben nicht verfügbar. Die Karte bildet BigInt-Differenzen relativ zum Fokus ab; weit entfernte Regionen werden außerhalb des Sichtfensters übersprungen. Spieler können einzeln fokussiert werden. Kartendaten sind auf 4096 native Chunks begrenzt; Kürzung wird angezeigt. Die direkte Admin-Tabelle zeigt maximal 2048 Einträge; die native Rechteprüfung berücksichtigt weiterhin die vollständige Verwaltung. Eine Region umfasst aktuell 512 Blöcke, ein Chunk 16; Größen werden im Snapshot mitgeliefert.

CPU (auf Prozessorkerne normiert), Working Set, Managed Memory und GC-Zähler werden gemessen, nicht geschätzt. Tickrate und echte native Lade-/Entladezeiten sind nicht verfügbar. `captureMs`, `nativeScanMs`, `reconcileMs`, `logicalPrepareMs` und `logicalReleaseMs` stammen aus vorhandenen IWE-Diagnosen. Aktuell, Mittelwert, P95 und Maximum beziehen sich auf das begrenzte Beobachtungsfenster seit Dashboardstart. Logring: 1000 Einträge; IWE-Logquelle im Mod: 256 Einträge. Kein unbegrenztes History-Wachstum.

Der Logviewer zeigt **IWE-Diagnosen**, keine vollständigen Steam-/EOS-Authentifizierungslogs oder beliebige Serverdateien. Diagnoseexport filtert bekannte Geheimnisfelder, Bearer/JWT und Plattform-IDs; keine rohen Auth-Logs, Cookies oder Bridge-Schlüssel. Die Filter ersetzen keine Prüfung vor Veröffentlichung eigener zusätzlicher Logtexte.

## Server herunterfahren

„Server herunterfahren“ auf der Seite der Serververwaltung ist nur aktiv, wenn ein Server einer verwalteten Welt läuft.

1. Nach der Bestätigung prüft das Dashboard Prozess, Welt und Telnet-Port. Fremde Server werden nie angefasst.
2. Es gibt `saveworld` und danach `shutdown` an die Konsole des Spiels. Ohne bestätigtes Speichern läuft der Server weiter.
3. Es wartet bis zu 180 Sekunden auf das Prozessende, dann auf `SHUTDOWN_COMPLETE` im Protokoll und auf freie Ports.
4. Der Zustand lautet `Server wird heruntergefahren ...`, danach `Server gestoppt` oder `Herunterfahren fehlgeschlagen` mit dem Namen des Protokolls.

Welt und Spielstand bleiben erhalten, ein neuer Start ist sofort möglich. Während der Aktion sind Start, Neustart, Weltwechsel und eine zweite
Anforderung gesperrt.

**Zwangsweise beenden** erscheint nur, wenn genau dieser Prozess sich nicht regulär beendet hat. Dafür sind der Weltname und eine zweite
Bestätigung nötig. Änderungen seit dem letzten Speichern können dabei fehlen. Das Dashboard tut das nie von selbst.

Ein Server, der von einem früheren Dashboard übrig ist, wird über sein Datenverzeichnis erkannt und lässt sich ebenso herunterfahren. Laufen
mehrere solche Server, wird keiner angefasst.

Mit dem echten Server geprüft: `python3 tools/test-dashboard-stop-native.py --world NAME`.

## Native Administratorrechte

Verifiziert gegen die tatsächliche `Assembly-CSharp.dll` des Servers V3.4.0 b9, SHA256 `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43` (Cecil-Metadaten und IL):

| Schnittstelle | Verwendung |
| --- | --- |
| `GameManager.Instance.adminTools` | Originale `AdminTools`-Instanz |
| `AdminTools.Users` | Originale `AdminUsers`-Verwaltung |
| `AdminUsers.AddUser(string, PlatformUserIdentifierAbs, int)` | Direkten Eintrag setzen; ruft natives Save auf |
| `AdminUsers.RemoveUser(PlatformUserIdentifierAbs, bool)` | Direkte Einträge entfernen |
| `AdminTools.Save()` / `GetFullPath()` | Native Speicherung / anschließende schreibgeschützte XML-Prüfung |
| `AdminUsers.GetUsers()` / `GetGroups()` | Live-Dictionaries; Zugriff unter `lock(adminTools)` |
| `AdminUsers.GetUserPermissionLevel(ClientInfo)` | Effektive Rechte inklusive Plattform-, Crossplattform- und Gruppenrechten |
| `PlatformUserIdentifierAbs.TryFromCombinedString(...)` | Kanonische Plattform-ID validieren |
| `GameUtils.KickPlayerForClientInfo(ClientInfo, KickPlayerData)` | Native Kick-Anforderung mit `ManualKick` |

Level 0 ist Volladministrator; Level 1000 entfernt direkte Einträge. Die GUI erlaubt Zwischenlevel 0–1000. Für verbundene Spieler werden beide nativen Plattformidentitäten berücksichtigt; stärker berechtigende Gruppen verhindern eine scheinbare Herabstufung. Nach der Mutation wird die effektive Berechtigung erneut abgefragt. Zusätzlich wird die vom nativen Save geschriebene XML schreibgeschützt mit deaktivierter DTD geprüft, da `AdminTools.Save()` Fehler intern abfangen kann. IWE schreibt die XML **nicht selbst**. Ein Fehler nach Mutation kann bereits veränderte Rechte bedeuten; keine automatische Wiederholung oder vermeintlich garantierte Rücknahme.

Offline-Einträge melden ausschließlich `direct_entry_verified`: direkter Eintrag und Datei geprüft, effektive Gruppen-/Crossplattformrechte nicht nachgewiesen. Für verbundene Spieler ist `effective_verified` erst nach zusätzlicher nativer Prüfung vorgesehen. Das Entfernen des letzten bekannten direkten Level-0-Eintrags erfordert eine zusätzliche ausdrückliche Wiederherstellungsbestätigung. Dashboard-Authentifizierung ist ein eigener lokaler Operatorzugang, keine parallele Spiel-Adminliste.

Kick meldet `requested`; erst der beobachtete Disconnect belegt die Wirkung. Ban, Unban und Teleport sind noch nicht integriert und sichtbar gesperrt. Keine frei eingegebenen Konsolen-/Shell-Befehle.

### Wiederherstellung

Bei Spielrechteverlust die **lokale originale Serverkonsole** verwenden: zunächst `help admin`, dann den nativen `admin add`-Befehl für die gewünschte kanonische Plattform-ID mit Level 0. Alternativ Server regulär stoppen, native `serveradmin.xml` sichern und erst dann korrigieren. Niemals während des Betriebs XML extern überschreiben. Dashboard-Passwort separat über `bash tools/start-dashboard.sh --set-password` zurücksetzen und Dashboard neu starten.

## Sicherheitskonzept

Loopback-Bindung und Host-Allowlist schützen gegen unbeabsichtigte Veröffentlichung/DNS-Rebinding. Same-Origin-POST, JSON-Content-Type, CSRF-Token und serverseitige Sessionprüfung schützen Schreibzugriffe. Sitzungscookie: HttpOnly, SameSite=Strict, feste Lebensdauer eine Stunde, maximal 16 Sessions. Passwort: PBKDF2-HMAC-SHA256, 600000 Iterationen, individueller Salt; kein Klartext in Dateien/Logs. Maximal fünf fehlgeschlagene Anmeldungen pro Minute. Keine CORS-Freigabe. CSP ohne externe/Inline-Skripte, Frame-Verbot, no-store und nosniff. HTTP ist lokal unverschlüsselt, das Cookie deshalb ohne Secure-Flag; kein öffentliches Deployment.

IPC-Verzeichnis 0700, Schlüssel/Snapshots/Befehle/Ergebnisse 0600, HMAC-SHA256, Größenlimit 2 MiB, symlinkgeschützte Lesezugriffe im Python-Prozess. Lokale Prozesse mit demselben Unix-Benutzer gelten als vertrauenswürdig: sie können wie der Serverbetreiber Schlüssel und Spielstände lesen. Dashboard-Passwortschutz isoliert diese Prozesse nicht. Auditdateien rotieren bei etwa 1 MiB (aktuelle Datei plus zwei Archive); sie sind Diagnoseprotokolle und nicht manipulationssichere externe Auditarchive.

VPN oder Reverse Proxy sind später möglich, derzeit wird ausschließlich die exakte lokale Host-/Origin-Kombination akzeptiert. Am einfachsten lokal oder über einen SSH/VPN-Tunnel mit identischer Loopback-URL arbeiten. Direkte fremde Proxy-Hostnamen benötigen eine bewusste Erweiterung der Allowlist und TLS-/Cookie-Konfiguration; das ist noch nicht implementiert.

## API

Alle Datenrouten erfordern Anmeldung. Keine Query-Tokens.

| Methode / Pfad | Inhalt |
| --- | --- |
| POST `/api/login` | `{ "password": "..." }`; setzt Sessioncookie, liefert CSRF |
| GET `/api/session` | CSRF und nicht geheime Anzeigeeinstellungen |
| POST `/api/logout` | Session invalidieren |
| GET `/api/status` | Status, Metrikaggregate und begrenzte Zeitreihen, verfügbare Aktionen |
| GET `/api/status?history=0` | Wie oben ohne Zeitreihen |
| GET `/api/equipment`, `/api/equipment/job` | Ausrüstungssysteme, Sicherungen, offene Wartung, laufender Vorgang |
| POST `/api/equipment/{acknowledge,plan,snapshot,verify,restore,migrate,rollback}` | Feste Felder je Aktion; ändernde Aktionen verlangen den Weltnamen und laufen einzeln ([PP23](M8_PP23_EQUIPMENT.md)) |
| GET `/api/players` | Native Spieler und direkte Admin-Einträge |
| GET `/api/world` | Logische Regionen, native Chunkkarte, Kürzungsflag |
| GET `/api/logs` | Begrenzter bereinigter IWE-Logring |
| GET `/api/diagnostics` | Bereinigter Diagnoseexport |
| POST `/api/server/stop` | `{ "confirmed": true }`; Speichern und Herunterfahren, HTTP 202, Fortschritt in `/api/server/settings` |
| POST `/api/server/force-stop` | `{ "confirmed": true, "world": "NAME" }`; nur nach fehlgeschlagenem Herunterfahren |
| POST `/api/actions` | Validierte, bestätigte Aktion; HTTP 202 und Command-ID |
| GET `/api/actions/{id}` | Native Bestätigung, Ablehnung oder unbestätigter Ablauf |

POST erfordert `Origin: http://127.0.0.1:PORT`, JSON und nach Login `X-CSRF-Token`. Aktion: `action` = `set_permission` oder `kick`, `target` = kanonische Plattform-ID, `entityId` = erwartete aktuelle Entity-ID für Online-Spieler, `permissionLevel` = 0–1000 bei Rechteänderung, `confirmed: true`, optional `acknowledgeLastAdmin: true`. Keine Shell- oder Konsolenstrings. Fehlende/alte Verbindung: 409, Auth: 401, CSRF/Origin/Host: 403, Eingaben: 400, Queue/Rate: 429. Netzwerkfehler nach Versand bedeutet unbekanntes Ergebnis, nicht sicher fehlgeschlagene Mutation.

## Automatisierte und echte Tests

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/test-milestone3.sh
bash tools/test-dashboard.sh
```

Dashboardtests: C#-Protokoll/Queue/HMAC/Int64/XML/Dispatchthread sowie Python-API mit In-Memory-HTTP-Transport, Auth, CSRF, Sessionende, ungültigen Aktionen, Disconnect/Restart/Reconnect, Dateirechten, Parallelität, Historylimits und expliziter Simulation. Diese Tests simulieren keine nachgewiesenen echten Multiplayerrechte. JavaScript-Syntaxcheck ersetzt keinen Browsertest.

Reproduzierbarer **echter Offline-Servertest**, nur neue markierte Testverzeichnisse:

```bash
bash tools/build-mods.sh
bash tools/stage-test-runtime.sh /home/caitlin/7dtd-development/server artifacts/integration/dashboard-live-check
bash tools/install-mod.sh server artifacts/integration/dashboard-live-check/runtime
python3 tools/test-dashboard-native.py artifacts/integration/dashboard-live-check first
python3 tools/test-dashboard-native.py artifacts/integration/dashboard-live-check restart
```

Das Skript startet den originalen Unity-Server ohne Netzwerk, prüft signierte echte Snapshots, vergibt/entfernt native direkte Rechte der ausschließlich für den Test verwendeten Offline-ID `Steam_76561198000000000`, verifiziert die native Datei und den regulären Shutdown. Ergebnisse unter `logs/*-bridge.json` und `*-result.json`. Dies beweist keine Authentifizierung oder effektiven Rechte eines verbundenen Spielers.

### Noch erforderliche Live-Abnahme außerhalb der Sandbox

1. Separate Testwelt normal mit aktualisiertem Server-Mod starten; Dashboard am tatsächlich geloggten Bridge-Pfad starten. Im Browser anmelden, zwei Fenster und schmale Ansicht prüfen.
2. Originalclient verbinden. Namen/Entity/Plattform-ID, Ping und Positionen mit Serverdiagnose abgleichen. Regionswechsel und native Chunkdeltas beobachten; Karte verschieben/zoomen und Spielerfokus prüfen.
3. Über Dashboard Level 0 vergeben, `effective_verified` und native Konsole/Rechtewirkung prüfen. Level ändern, dann 1000: native effektive Rechte und tatsächlichen Entzug erneut prüfen. Zweite Crossplattform-ID und Gruppenmitgliedschaft gezielt testen; falscher Entity-ID-/Disconnect-Fall muss abgewiesen werden.
4. Letzten direkten Volladmin ohne Wiederherstellungsbestätigung entfernen: muss abgelehnt werden. Mit gesichertem lokalen Konsolenzugang Wiederherstellung prüfen.
5. Kick bestätigen und echten Disconnect nachweisen. Nicht unterstützte Aktionen bleiben gesperrt.
6. Dashboardprozess beenden: Spiel muss weiterlaufen. Dashboard neu starten/anmelden; aktuelle Daten müssen wieder erscheinen. Server stoppen/neustarten: Offline/Online, neue Instanz und persistierte native Rechte/IWE-SQLite prüfen.
7. Nicht angemeldet Daten/Aktionen ablehnen; falscher CSRF/Origin ablehnen. Diagnoseexport auf Geheimnisse prüfen. Ein Beispiel für Auth-/CSRF-Tests ist in `tests/test_dashboard.py` enthalten.
8. Vanilla-/IWE-Lauf unter identischen Spielern/Bewegungen messen, bevor eine Performanceverbesserung behauptet wird.

**Abnahmestatus:** Implementiert und offline/protokollseitig geprüft. Browser-/HTTP-Socketbetrieb und effektive Online-Rechteänderungen sind in dieser Sandbox nicht nachgewiesen; der Dashboard-Meilenstein ist daher noch nicht vollständig abgeschlossen.

## Generierungsmetriken (Meilenstein 3B/4)

Das Dashboard liest zusätzlich `logicalTerrainMs`, `generationQueueMs`, `generationPersistMs`, `nativeTerrainMs`, `nativeSaveRequestMs` und `nativeChunksProduced` aus echten IWE-Metriklogs. Neue Zeitreihen/Mittel/P95/Maximum nutzen dieselben begrenzten Ringbuffer. Fehlende Quellen liefern keine erfundenen Werte. Planungs-/Queue-/SQLite-Zeiten sind **logische IWE-Zeiten**, kein natives Streaming. Native Befüllungszeiten sind nur der eng begrenzte Adapter-Aufruf; SaveRequest umfasst den aufgerufenen nativen Speicherweg und beweist für sich keine persistierte Änderung.

Bei mindestens zwei zeitlich getrennten `nativeChunksProduced`-Ereignissen zeigt die Tabelle die beobachtete Rate zwischen erstem und letztem Ereignis des Fensters. Das ist eine gemessene Füllereignisrate, **keine nachhaltige end-to-end Chunkbereitstellungsrate**. Tickzeiten, native Queue-/Mesh-/Netzwerklatenzen und Thread-Allokationen bleiben ohne Quelle nicht verfügbar; vorhandene Prozess-RAM-/GC-Zähler bleiben bestehen. Ein echter Vergleich mit Vanilla steht aus.

Das optionale Experiment erzeugt native Chunks, während die weiterhin im Dashboard verwalteten logischen Regionen ihre bisherigen Fixture-Daten behalten. Die Anzeige `logical-fixture` wird deshalb nicht in vermeintlich spielbares IWE-Terrain umbenannt. Live-Abnahme für neue RWG-/Terrainwelten: WORLD_GENERATION_VALIDATION.md und NATIVE_TERRAIN_INTEGRATION.md.

## 4A-Telemetrie

Zusätzliche gemessene Reihen: terrainHeightReads, terrainBiomeReads, terrainDensityWrites, terrainErrors, terrainCacheHits/Misses, terrainActiveJobs, terrainGeneratedChunks, terrainTouchedRegions und clientseitige lodTileRequests/lodCacheTiles/Hits/Misses/Evictions/lodLastBuildMs. Der Server zeigt aktive **Terrainmethodenaufrufe**, neue erfolgreiche native Terrainaufrufe seit Prozessstart und nur teilweise berührte Regionen. Keine Gleichsetzung mit vollständig erzeugten Regionen oder logischen Plänen.

Biome/Material/Landschaft pro Spieler werden auf dem Hauptthread alle zwei Sekunden protokolliert und im gemeinsamen Snapshotreader gecacht; nach Bereichswechsel/Disconnect entfernt oder nach fünf Sekunden verworfen. Keine zusätzlichen Chunk-Scans je Browser.

LOD-Daten werden aktuell nur im **Clientlog** gemessen. Es gibt keinen Rückkanal zum Serverdashboard; die Übersicht nennt dies ausdrücklich, und fehlende LOD-Werte bleiben nicht verfügbar. Dasselbe gilt für vollständige native Queuewartezeiten und Tick-/GPUzeiten. Tests unterscheiden synthetische Tile-Interface-Proben, reale Serverdaten und noch offene grafische Abnahme. Siehe MILESTONE_4A.md.

## Instanzerkennung bei b10-Testumgebungen

Standard: leeres `BridgeDirectory` und `AutoDiscover: true`. Discovery untersucht ausschließlich laufende Dedicated-Prozesse desselben Linux-Benutzers und deren expliziten `-UserDataFolder=`. Private Dateirechte, HMAC, Schema, PID und Heartbeat werden geprüft; mehrere gültige Instanzen erfordern einen expliziten Pfad. Ein konfigurierter Pfad wird nicht automatisch ersetzt. Bestehende Passwort-/Sessiondateien bleiben erhalten. Fehlender Pfad, ungültige Bridge, regulär gestoppter Server und veralteter Heartbeat werden getrennt gemeldet. Siehe B10_MIGRATION.md.

## Eigenständige Welten (4B)

Zusätzliche authentifizierte Snapshotfelder: `worldType`, `worldId`, `terrainSeed`, `generatorAlgorithm`, `generatorProfile`, `worldFormatVersion`, `bootstrapSize`, `bootstrapCreationPercent`, `bootstrapStatus`, `bootstrapCreationMs`. Native `seed` bleibt separat. Die Rasterzeit stammt aus dem tatsächlichen CLI-Aufwand, Abschluss 100 aus der fertigen Bootstrapdefinition; während der eigenständigen CLI-Erstellung ohne native Bridge ist kein Live-Erstellungsfortschritt im Dashboard verfügbar. Konsole und Vorbereitung zeigen Fortschritt. Native Job-/Chunk-/Regionsmetriken bleiben gemessen und werden nicht durch die Zahl der Rasterregionen ersetzt.

Regionen der neuen Welt werden als `coherent-terrain-plan (not native blocks)` gekennzeichnet. Der UI-Ausbau fügt keine Lösch-, Überschreib- oder freien Shellaktionen hinzu. `tools/run-iwe-world.sh dashboard` bindet explizit an die zugehörige Weltbridge; Authentifizierung und Dateisignaturen bleiben unverändert.


## M5: kontrollierter Außenbereich (V3.4.0 b10)

Siehe [MILESTONE_5.md](MILESTONE_5.md), [b10-Grenzpfade](WORLD_BOUNDARY_ANALYSIS_B10.md), [Erweiterungsarchitektur](WORLD_EXPANSION_ARCHITECTURE.md) und [Nachweise/Startbefehle](WORLD_EXPANSION_VALIDATION.md). Die Samplinghülle und Außenchunkprobe sind experimentell; spielbarer Grenzübergang und automatisches natives Streaming sind nicht abgenommen. Kein neuer WorldBounds-/Strahlungs-Patch. Dashboard: `observedOutsideBootstrapChunks` zählt nur die im signierten Snapshot enthaltenen nativen Chunks; bei gekürzter Chunkkarte ist dies eine Untergrenze. Nicht mit erzeugten vollständigen Regionen oder begehbarem Terrain gleichsetzen.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.

M5B-API: `data.playableCorridorState` ist bei fehlenden/veralteten Messungen oder Offlinezustand null; `data.playersOutsideBootstrap` zählt nur verbundene Spieler mit bekannten exakten Koordinaten im halboffenen Bootstrap-Rechteck. Bounded Metrics: playableNativeReady/Required, playableGrantedChunks/Active, playableRequests/Denied, playableBoundaryOverrides/RadiationOverrides und region4ReadyChunks/regionRequiredChunks. Region (4,0) besitzt im geprüften Korridor 25/1024 fertige Chunks, keine vollständige Regionfreigabe. Overridezähler sind Abfragen, keine Positionskorrekturereignisse. Authentifizierung, CSRF, Signaturen und private Dateien bleiben unverändert.


## M6 – allgemeines prozedurales Weltmodell

M6 behandelt den Bootstrap nicht mehr als globale Weltgrenze und verwendet im eigenen Modus keinen M5B-Korridor. Globale Int64-Identitäten, dynamische chunkweise Interessen und native Datenbereitschaft sind getrennt. Native Regeln/RPC/TileEntities und Neustart wurden innen, unmittelbar außen und an entfernten positiven/negativen Teststellen geprüft. Echte Spielerplatzierung, vollständige native LOD-Grafik und globale Enginevirtualisierung bleiben offen.

Details: [Weltmodell](M6_WORLD_VIRTUALIZATION.md), [b10-Audit](M6_NATIVE_WORLD_AUDIT.md), [Blockinteraktionen](M6_BLOCK_INTERACTIONS.md), [Streaming](M6_STREAMING_ARCHITECTURE.md), [Nachweise und Start](M6_VALIDATION.md). Keine vollständig grenzenlose native Welt behauptet.

M6-Telemetrie: m6Desired, m6Ready, m6Pending, m6Requests sowie Bereitschafts-/Warte-/Strahlungsabfragezähler werden aus signierten nativen Logs in begrenzten Historien erfasst. Client-Kollisions-/Wartezähler werden ohne Übertragung nicht als Servermessungen ausgegeben. Bootstrapgröße bleibt eine ausdrücklich technische Metadatenanzeige. Der Welttyp nennt den nativen Prototyp, keine unbegrenzte Physik oder vollständige LOD-Virtualisierung.

## Jahreszeiten (PP22)

Die Seite „Jahreszeiten“ schaltet das optionale Modul im laufenden Betrieb ein und aus und ändert die Zykluslänge. Sie nutzt die signierte
Aktionsschnittstelle mit drei festen Aktionen: `season_configure`, `season_reset`, `season_resync`, Ziel immer `IWE_seasons`. Jede Aktion
trägt die Revision der Anzeige; bei einem veralteten Stand lehnt der Server ab. Ohne laufende Welt ist nichts änderbar. Einzelheiten: [PP22](M8_PP22_SEASONS.md).

Der Bereich „Anbau“ auf derselben Seite schaltet die Anbauregeln (`farm_configure`, Ziel `IWE_farming`, eigene Revision): nur Heimatbiome, Winterruhe,
Frostschaden, Tempo 25 bis 400 %. Er zeigt je Biom Temperatur, Wachstum und Grund, die Gewächshäuser mit Geräten und Strom sowie die Gründe nach Zahl der Pflanzen.
Anzeigen des Spiels (Hinweis an der Pflanze, Laubfarben) stellt jeder Spieler selbst ein: [Anbau](docs/SEASONS_FARMING.md).
