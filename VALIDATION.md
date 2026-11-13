# Abnahmeprotokoll – IWE / b10-Portierung

> M8 (b10): versionierter Material-/Klimakern `advanced-materials-v1` für neue, explizit markierte Welten; echter Sand, Schichten und korrelierte Erzcluster. M8B–E sind nicht fertig. Nutzer bestätigt M7-Rejoin, Zombies und prozedurale Fernsicht; neue M8-Grafik-/Gameplayabnahme getrennt. [Architektur](M8_WORLD_GENERATION.md), [Materialien](M8_BIOME_MATERIALS.md), [Abnahme](M8_VALIDATION.md).

> M7 (b10): Nutzer bestätigt M6-Außenwelt und Blockpersistenz. Rejoinclip in `PlayerMoveController.updateRespawn → World.ClampToValidWorldPos` identifiziert und gezielt ersetzt; optionaler prozeduraler Quadtree-Meshrenderer sowie lokale native Höhensummaries implementiert. Echter Rejoin-/Vulkan-Nachweis bleibt offen. Siehe [M7-Abnahme](M7_VALIDATION.md), [Spielerpersistenz](M7_PLAYER_PERSISTENCE.md), [LOD-Architektur](M7_LOD_ARCHITECTURE.md).

> Kritischer M6-Grenzfehler (2026-11-03): echter Client feuert `GameStartDone` vor `createWorld`; die frühe M6-Weltbindung blieb dadurch ungültig. Verzögerte, handshakengesicherte Bindung und begrenzte Laufzeitdiagnostik implementiert. Survival-Reparatur noch nicht live bestätigt. Siehe [Root-Cause und Diagnoseabnahme](M6_BOUNDARY_ROOT_CAUSE.md).

> Meilenstein 4B: Eigenständige, selbst erzeugte `IWE_World_001` unter b10; nativer Offline-Weltstart, Coherent-Chunks/Rebuild/Persistenz und Dashboardmetadaten geprüft. Grafischer Multiplayer/Spawn/Kollision/LOD noch offen. Siehe [Bootstrap](IWE_WORLD_BOOTSTRAP.md), [Weltformat](IWE_WORLD_FORMAT.md) und [Abnahme](IWE_WORLD_GENERATION_VALIDATION.md).


> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.



## Kritischer M6-Fehler – Reparaturstand 2026-11-03

Die echten Logs zeigen Client-`GameStartDone` rund 28 Sekunden vor `createWorld`. Der bisherige M6-Adapter hielt die frühe Weltreferenz fest und blieb dadurch unwirksam. Der neue Build `70fdbacad1a9131a54ae7506` bindet die spätere native Clientwelt erst nach passender Handshakeidentität und Terrainbindung. Alle Regressionen sowie neue Lifecycle-/Diagnoseprüfungen bestehen. Frischer nativer Server-Erststart/Neustart stellt vier Block-/TileEntity-Teststellen wieder her; headless Client bestätigt die Guard-/Harmony-Installation. Reale Survivalbewegung und Spielerplatzierung mit der Reparatur sind noch nicht geprüft. [Root-Cause, Belege und Live-Abnahme](M6_BOUNDARY_ROOT_CAUSE.md).

## Aktuelle b10-Abnahme – 2026-11-02

**Lokal realisierbare Portierung erfolgreich. Echte Multiplayer-/Vulkanabnahme offen.**

| Prüfung | Tatsächliches Ergebnis |
|---|---|
| Neuer Dedicated Server | V3.4.0 b10; Konstanten 3/40/10, Unity 2022.3.62f2, Steam-Build 26310339; tatsächlicher SHA256 `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167` |
| Serververgleich b9 → b10 | 1786 Methoden; keine untersuchten Signatur-/Tokenänderungen oder hinzugefügten/entfernten Methoden; 256 rohe IL-Abweichungen. Alle 15 erfassten Patchziele identisch. `Compatibility/SERVER_B9_B10_COMPARISON.json` |
| Unabhängige Cecil-Prüfung | Versionsfelder/Initializer, 13 grundlegende Engine-Signaturen und Chunkdimensionen bestanden |
| B10-Standard-/Terrainpakete | Beide Rollen erfolgreich kompiliert; gleicher IWE-Quellbuild `8bfd31b479982dced3a8bbc6`; Paket-/Installationsprüfung sowie SHA256-Abgleich der endlichen Lab-Weltdateien erfolgreich |
| Core | 11 Gruppen / 3291 Assertions erfolgreich |
| Hosting/Codec-Integration | 33 Assertions erfolgreich |
| Regionen / NativeRegionLink | 2547 Assertions erfolgreich |
| Generierung / Scheduler / SQLite | 383 Assertions erfolgreich |
| Coherent / Biome / LOD-Daten / Cache | 54459 Assertions erfolgreich, reine Datentests |
| Versions-/Profil-/Handshakekontrakt | 19 Assertions erfolgreich, einschließlich unbekannter Hashes/Builds, Rollenfehler, b9/b10-Mischbetrieb, falscher Generator-/IWE-Build und gehashter Weltidentität; kein Netzwerktransport |
| Adminprotokoll | 24 Assertions erfolgreich, simulierte Transporte |
| Python-Tests | 5 Kompatibilitäts-/Staging-/Parser- und 17 Dashboard-/Auth-/CSRF-/HMAC-Tests erfolgreich. Synthetische Live-Parserlogs sind keine Spielbelege |
| Dashboard-JavaScript | Syntax mit JavaScriptCore geprüft; kein Browser-/GPU-Test |
| Echter b10-Coherent-Erststart | Native Höhen, Biome, Oberflächen und Blockdaten bestätigt; siebenparametriger Teil-Rebuild korrekt; konkrete Blockmarkierung erstellt; originale `.7rg` gespeichert |
| Echter b10-Coherent-Neustart | Blockmarkierung wiederhergestellt; Referenzvoxels bleiben befüllt. SQLite `restoredRun=1 currentRun=2`; read-only Integritätsprüfung `ok` |
| NativeRegionLink im b10-Prozess | 12 beobachtete native Chunks, vier logische Regionen, keine Spieler. Das ist kein Online-Spieler-/Terrainübergangsnachweis |
| Echter b10-Client headless | Beide Mods geladen, Coherent initialisiert, 289 LOD-Tile-Samples ohne Vanilla-Innenzugriff, regulärer Shutdown / Exit 0 |
| Echte b10-Dashboard-Bridge | Signierter frischer Snapshot passt zu tatsächlicher PID und Instanz; automatische Discovery und expliziter Pfad stimmen überein; Reader-Reconnect und Offline nach Shutdown bestätigt |
| Originale b10-Adminverwaltung | Offline-Testidentität: Level 0 vergeben, Letztadminschutz geprüft, Eintrag entfernt (1000); Speicher und originales XML bestätigt. Effektive Gruppen-/Crossplatformrechte eines verbundenen Spielers bleiben ungeprüft |
| height-v1 unter b10 | Native Testblöcke und konkrete Blockmutation über zwei echte Serverläufe wiederhergestellt |
| B10-Standardwelt mit installierten Experimentmods | Ohne Aktivierungsvariablen erfolgreich gestartet und regulär beendet; keine Coherent-/height-v1-Aktivierungsmarker. Keine produktive Welt verwendet |
| Echter b10-Netzwerk-/Vulkanlauf | Nicht durchgeführt: bereits lokale Socket-Erzeugung endet mit PermissionError; `/dev/dri` fehlt. Beitritt, beidseitiger Pakettransport und `COHERENT_LOD_BOUND` am grafischen Client bleiben offen |

Native Belege:

- `artifacts/integration/b10-coherent-server/logs/b10-{first,restart}-coherent.json`
- `artifacts/integration/b10-coherent-server/logs/b10-dashboard-bridge.json`
- `artifacts/integration/b10-coherent-server/logs/b10-offline-validation.json`: alle elf aggregierten Offlineprüfungen erfolgreich; Netzwerk-/Vulkan-/Online-Rechteflags ausdrücklich false.
- `artifacts/integration/b10-coherent-client/logs/client-{result,coherent}.json`
- `artifacts/integration/b10-height-regression/logs/b10-height-{first,restart}-generation.json`
- `artifacts/integration/b10-vanilla-regression/logs/b10-inactive-result.json`
- `artifacts/b10-sandbox-capabilities.json`: tatsächlicher Socket-/GPU-Befund.

Aktuelle Coherent-Testroots: `artifacts/integration/b10-coherent-{server,client}`. Identisches Profil: Seed 414141, `balanced-v2`, 24 Cachetiles, Fingerprint `9c52725c73c1a7782f993a6f7d64f55350975739fb27ee593da1847678575672`. Der neue native Save-Seed ist `1979279395`; er ist vom expliziten IWE-Terrainseed getrennt. Die alte b9-Installation und produktive Saves wurden nicht verändert.

Befehle und echte Liveabnahme: **B10_MIGRATION.md**. Das vollständige Reproduktionsskript `bash tools/test-b10-offline.sh b10-repro-final` wurde anschließend Ende zu Ende erfolgreich ausgeführt (Exit 0), einschließlich sämtlicher Einheitentests, nativer Weltvorbereitung vor Clientkopie, Erststart, Neustart, Clientprobe, Dashboard-/Adminprobe und abschließendem vollständigem Weltdatei-/Paketabgleich. Zusätzliche Belege liegen unter `artifacts/integration/b10-repro-final-{server,client}/logs/`; alle elf aggregierten Offlineprüfungen sind erfolgreich. Für eine Wiederholung einen neuen eindeutigen Präfix verwenden. Vorbereitete Paarinstallation: `bash tools/b10-live-test.sh check`. Den Livebetrieb ohne Testtimer über `server`, `client`, `dashboard` starten. Ein bestandener Offlinebericht ersetzt keinen erfolgreichen Clientbeitritt oder sichtbaren LOD-Übergang.

### Erkannte und behobene Vorbereitungsabweichung

Ein erster vollständiger Reproduktionslauf (`b10-repro-check`) bestand die nativen Tests, scheiterte aber anschließend korrekt am strikten Weltdateivergleich: Die originale Engine hatte nach der geänderten POI-Datei sechs abgeleitete Cachedateien neu erzeugt (`dtm_processed.raw`, Splatbilder und `checksums.txt`), während die Clientkopie noch den Stand vor diesem Schritt enthielt. Der fehlgeschlagene Beleg wurde nicht überschrieben. Die tatsächlichen b10-Schreibpfade wurden per Cecil/IL geprüft (`Compatibility/B10_WORLD_PREPARATION.json`). Die Vorbereitung führt jetzt zuerst einen echten Offline-Weltstart ohne Blockprobe mit regulärem Shutdown aus und kopiert erst danach die fertig verarbeiteten Weltdateien zum Client. **Alle Dateien bleiben im vollständigen SHA256-Vergleich; keine Build-, Sicherheits- oder Handshakeprüfung wurde entfernt.** Der nachfolgende frische Gesamtlauf `b10-repro-final` bestätigt diese Reihenfolge.

## Historische Nachweise

Datum: 2026-11-01. Zielspiel: **7 Days to Die V3.4.0**. Tests laufen eigenständig auf Linux, ohne Spielprozess.

## Ausgeführter Build

`bash tools/build.sh`

- Regulärer Mono-C#-Compiler 6.13.0.0 aus lokalem Proton; unverändert.
- Explizite .NET-Framework-4.7.2-Referenzassemblies aus derselben Installation.
- System-Mono 6.14.1 als Testlaufzeit.
- Core, Server, Persistence und Tests getrennt kompiliert, C# 7.2, Warnungen als Fehler.
- SQLite über installiertes Mono.Data.Sqlite und native libsqlite3, ohne NuGet oder externe Dienste.

Ergebnis: **11 Testgruppen, 3291 Assertions erfolgreich**. Der ausführbare Testprozess liefert bei Fehlern Exitcode 1. Temporäre Datenbanken werden getrennt pro Test angelegt und entfernt.

## Nachgewiesene Eigenschaften

1. Positive/negative Koordinaten, Übergänge bei 16/512, halboffene Nachbargrenzen und tausende deterministische Rekonstruktionen inklusive Int64-Extrema und Regiongröße 48.
2. Lokale Origin-Abbildung oberhalb 2^53, nahe Int64-Grenzen, negative Bruchteile, Subnormalwerte, NaN/Infinity, Reichweiten- und Overflowablehnung.
3. Exakte Spiel-/Mod-/Protokoll-/Generator-/Weltidentität im gemeinsamen Vertrag; unbekannte Identitäten werden abgewiesen. Kein angeschlossener Netzwerk-Handshake.
4. Deterministische Testpayloads mit unabhängig berechnetem Golden-Wert; verschiedene Seeds/Regionen ergeben verschiedene Fixtures. Defensive Kopien verhindern unbeabsichtigte Mutation.
5. Event-Fehlerisolierung, Logging und Abmeldung.
6. 64 gleichzeitige Acquires teilen einen Vorgang. Leases verhindern Entladen, idempotente Freigabe, Dirty-/Aktivstatus und Wiederladen ohne Neugenerierung.
7. Begrenzte parallele Vorbereitung und Regionskapazität; Wiederverwendung freier Kapazität.
8. Generatorfehler erlauben Retry; fehlgeschlagener Save erhält Daten und Regionsslot.
9. Zwei benachbarte Regionen werden in einem eigenen Schreibprozess geladen, geändert und entladen. Ein separater Leseprozess stellt sie mit einem Generator wieder her, der bei jeder Neugenerierung fehlschlagen würde.
10. SQLite-Int64-Schlüssel, Transaktionsrollback, falsche Welt-/Seed-/Schema-/Generator-/Dimensionsdaten, Prüfsummenfehler und fehlende Regionstabelle.
11. Ein Kindprozess wird nach einem bestätigten offenen SQLite-UPDATE ohne Commit getötet. Wiederöffnung prüft die Datenbank und liest die vorherigen committed Bytes.

Der Prozessabbruchtest ist kein Stromausfalltest und kein Absturztest des Spiels. `UpdatePayload` ändert zunächst RAM; erst der erfolgreiche Unload-Save bestätigt Dauerhaftigkeit. Autosave/Flush und Backup-/Restore-Workflows sind noch offen. Beim Absturz vor diesem Save kann die letzte RAM-Änderung verloren gehen.

## Assemblyanalyse

`python3 tools/inspect_game.py '/home/caitlin/.steam/steam/steamapps/common/7 Days To Die'` bestätigt das bekannte V3.4.0-b9-Clientprofil anhand Hash und Konstanten. Ergebnisse liegen in Documentation/.

Zusätzlich wurde `tools/VerifyGameMetadata.cs` mit dem regulären Compiler und installiertem Mono.Cecil 0.11.1 gebaut und gegen dieselbe Assembly ausgeführt. Erfolgreich unabhängig gegengeprüft: Versionkonstanten, Initialisierungs-IL, 13 konkrete Methodensignaturen und Chunkdimensionen. Dabei wurde die verschachtelte Klasse `ChunkManager.ChunkObserver` bestätigt; der eigene Parser bildet verschachtelte Typen mit `/` ab.

## Stand nach Meilenstein 1 (historisch)

SDK/MSBuild-Projektbuild, Unity-/Mono-Spielruntime, Dedicated Server, Modladevorgang, Harmony-Patches, Netzwerktranport, Clientdarstellung, native Chunkpersistenz, Terrain-/Biome-/Straßen-/Flussgenerierung, 16K-/32K-Spielwelt und Leistung unter realer Mehrspielerlast. Der Core-Meilenstein erfüllt die spielfreien Abnahmekriterien; die technische Spielanalyse bleibt vor der Integration zu vervollständigen.


# Phase 2: echte V3.4.0-b9-Integration

Stand 2026-11-01. Die bestehenden Core-/Server-/Persistenzquellen blieben erhalten. Abschließend erneut erfolgreich: **11 Core-Testgruppen / 3291 Assertions** sowie **33 zusätzliche Hosting-/Codec-Assertions**. Getrennte Server-/Client-Bridges kompilieren gegen die tatsächlichen jeweiligen Spielreferenzen; keine Assemblymanipulation, kein IWE-Harmony-Patch. Das SDK/MSBuild fehlt weiterhin.

## Tatsächlich ausgeführte Prozessprüfungen

| Prüfung | Ergebnis und Grenze |
|---|---|
| Linuxserver ohne IWE, Originalplattform | Echter Startversuch; Versionslog und Vendor-Mods geladen. Weltstart scheitert an Telnet-Socket Access denied und EOS NameResolutionFailure |
| Linuxserver ohne IWE, explizit offline | Native Navezgane-Welt erreicht StartGame done, ursprüngliche Generierungs-/Save-Threads gestartet. Informationssocket Access denied; anschließend per SIGINT beendet, kein sauberer Shutdown behauptet |
| Linuxserver mit IWE, offline, erster Lauf | Nativer Modloader lädt ModInfo 0.1.0, Rolle/Hash/Version geprüft, Core und World Manager initialisiert, GameStartDone erkannt, zwei private Fixtures geladen, reguläres WorldShuttingDown/GameShutdown und Commit 1 beobachtet |
| Echter Neustart derselben Offline-Testwelt | SESSION_READY restoredRun=1 currentRun=2; regulärer Shutdown speichert Commit 2; Prozess Exitcode 0 |
| Weiterer echter Neustart | SESSION_READY restoredRun=2 currentRun=3; Commit 3, keine residenten Fixture-Regionen, Prozess Exitcode 0 |
| Erneuter Test des finalen Serverpakets | restoredRun=3 currentRun=4, Commit 4, regulärer Shutdown und Exitcode 0 |
| Linuxclient, erste Headless-Probe | Fehlgeschlagen durch Data-Wurzelsymlink im Staging; Mod-DLL-Pfad löste zur ursprünglichen Installation auf. Staging korrigiert, Fehler nicht als Integrationserfolg gewertet |
| Linuxclient, korrigierte Headless-Probe | Echter Modloader lädt Clientpaket, RuntimeGuard und native Pakettypenentdeckung erfolgreich, Core geladen, GameShutdown erkannt, Exitcode 0 ohne erzwungenen Abbruch |
| Native Chunk-/Spielerbeobachtung | Lesende Snapshot-Funktion im Server ausgeführt; 0 Chunks und 0 Spieler beobachtet. Kein positiver Streaming-/Mehrspielerbeleg |
| Client-Verbindung/Versionspaket über Netz | Nicht durchgeführt: Sockets in Sandbox gesperrt |
| Vulkan/Rendering | Nicht durchgeführt: kein /dev/dri; Probe ausschließlich -nographics |
| EAC/Windows/16K/32K | Nicht abgenommen |

Alle Saves, SQLite-Dateien, HOME-/XDG-Verzeichnisse, Mods und Logs gehören separaten Stagingumgebungen unter artifacts/integration. Navezgane-Weltvorlagen wurden dafür kopiert. Produktive Spielstände und installierte Game-Assemblies wurden nicht verändert.

## Zusätzliche automatisierte Tests

`bash tools/test-integration-unit.sh` prüft die identische Hosting-/Codec-Implementierung außerhalb des Spiels: begrenzte Versionspayloads und beide Nachrichtenrichtungen, konkurrierende Inbox-Aufnahme mit Kapazitätsgrenze und Framebudget, ungültige Länge/UTF-8/Trunkierung, idempotente Start-/Stop-Tasks, zwei eigene Manager-Leases, SQLite-Wiederherstellung des Laufzählers, Shutdown während laufender Initialisierung, Shutdown vor Weltstart, Openfehler und Savefehler samt Providerfreigabe. Das sind keine simulierten Nachweise eines echten Netzwerktransports.

`tools/run-server-test.sh` verlangt konkrete Logmarker, Exitcode 0 und nicht erzwungenen Shutdown für modifizierte Läufe. Die Maschine-Resultate markieren network_tested=false. `tools/run-client-probe.sh` kennzeichnet Rendering/Vulkan/Netzwerk ausdrücklich als nicht getestet. Paketmanifest, Metadaten-/Hashprüfungen und Bash-/Projekt-XML-Syntaxprüfungen wurden ebenfalls ausgeführt.

## Nachweise und verbleibende Abnahme

Kuratiert und im Projekt gespeichert: Documentation/INTEGRATION_LOG_EXCERPTS.txt und integration-run-results.json. Vollständige lokale Logs: artifacts/integration/baseline/logs, modded/logs und client-load/logs. Server-/Client-Metadaten und Dateivergleich liegen ebenfalls unter Documentation/. Die Roh-IL-Hashvergleiche ersetzen keine semantische Decompilation; tatsächliche genutzte Methoden wurden zusätzlich gegen Mono.Cecil und/oder durch Kompilierung und reale Lifecycle-Aufrufe geprüft.

Meilenstein-2-Kriterien 1–6, 8 und 9 sind für den beschriebenen Offline-/Headless-Umfang belegt. Kriterium 7 ist wegen der nativen Socketfehler nur eingeschränkt belegt. Normaler Serverbetrieb, Clientbeitritt, Versionspaket-Transport, nichtleere Chunkbeobachtung und Rendering bleiben offen. **Meilenstein 2 wird deshalb insgesamt noch nicht als vollständig abgeschlossen bezeichnet.**

Auch die finalen Pakete mit begrenzter Handshake-Inbox wurden erneut in beiden realen Prozessen geladen und regulär beendet. Ihre Paketmanifeste stimmen mit den tatsächlich getesteten Installationen überein. Die abschließende unabhängige SQLite-Leseprüfung bestätigt zwei Regionen, Marker IWE_SESSION_V1:4, gültige SHA256-Payloadprüfsummen und PRAGMA integrity_check=ok (Documentation/persisted-game-session-check.json).


# Meilenstein 3 (2026-11-02)

Die inzwischen vorhandenen vollständigen externen Multiplayerlogs wurden ausgewertet. Sie belegen beide positiven Handshake-Seiten, native Chunkbewegungen mit maximal 289 Serverchunks und einen regulären Shutdown des bisherigen Builds. Das zugehörige Grafikbackend war OpenGL; Vulkan ist separat nur als Start nachgewiesen. Frühere Aussagen „noch keine Netzwerkprüfung“ beschreiben den damaligen Sandboxstand und sind damit für diesen historischen positiven Lauf überholt.

Aktuell erfolgreich: 3291 bestehende Core-Assertions, 33 bestehende Hosting-/Codec-Assertions und 2547 zusätzliche Assertions für native Schlüssel-/Snapshot-/Regionsinteressen, Fehler-/Kapazitätsfälle und den isolierten Height-Fixture-Übergang samt SQLite-Reopen. Beide Modpakete kompilieren unverändert gegen die bekannten Spielprofile. Der neue Tracker wurde zusätzlich im echten leeren Offline-Server ausgeführt und sauber gestoppt; nichtleere Live-Verknüpfung ist noch offen.

Detaillierte Abnahme, Provenienz, Grenzen und manuelle Testskripte: MILESTONE_3_VALIDATION.md. Diese Ergebnisse sind kein Nachweis neu generierter nativer Chunks außerhalb Navezganes; Meilenstein 3 bleibt unvollständig. Keine Performanceverbesserung behauptet.

## Server Dashboard – 2026-11-02, V3.4.0 b9

**Status: implementiert, automatisiert/offline geprüft; vollständige Live-Abnahme offen.**

Erhaltene Tests: Core **3291**, Integrationsunit **33**, native Regionsverknüpfung/Meilenstein 3 **2547 Assertions**. Neue Tests: **24 C#-Assertions** für DTO/HMAC, exakte Int64-Strings, Ablauf/Replay/Bestätigung, XML/DTD, Queuebegrenzung und Dispatchthread; **13 Python-Testfälle** für Cache/API, Spieler-/Positionswechsel, Disconnect/Shutdown/Reconnect, native Befehlsübergabe mit simulierten Antworten, Auth/Cookie/CSRF/Origin/Host, parallele Leser, private Dateien, Diagnosefilter, Historylimits und ausdrücklich schreibgeschützte Demo. JavaScriptCore bestätigt Syntax; kein Browser-Renderingtest.

Reale native Serverläufe in isolierten Verzeichnissen `artifacts/integration/dashboard-02/` und `dashboard-03/` zeigen geladene Mod, signierte echte Statusdaten, SQLite-Sitzungswiederherstellung bei Prozessneustart und regulären Shutdown (Exit 0, keine IWE-Laufzeitfehler). Die native `AdminUsers`-Verwaltung vergibt und entfernt direkte Rechte einer **Offline-Test-ID**; Speicherung wird an der originalen XML kontrolliert. Ein neuer unabhängiger Snapshot-Reader liest denselben laufenden Server wieder ein. Der letzte direkte Level-0-Eintrag kann ohne Zusatzbestätigung nicht entfernt werden (dashboard-03). Ergebnisse: `logs/dashboard-native-bridge.json`, `logs/dashboard-restart-bridge.json` und zugehörige Serverlogs/`*-result.json`.

Diese Tests beweisen **keine effektive Online-Rechtevergabe oder -entziehung**, keinen echten Kick und keine Browserbedienbarkeit. `effectiveLevel` ist für die Offline-ID ausdrücklich null; Ergebnisstatus `direct_entry_verified`. Die vorhandenen extern gemeldeten Multiplayer-/Regionswechseltests bleiben Vorgeschichte und werden nicht als Dashboard-Live-Test umgedeutet.

Ein direkter Versuch, einen lokalen HTTP-Socket zu öffnen, endet mit `PermissionError: [Errno 1] Operation not permitted`. Daher HTTP-Routing/Auth/CSRF mit In-Memory-Request-Transport statt echten Sockets geprüft. Browser, effektive Online-Rechte inklusive Gruppen/Crossplattform und weiterlaufende Multiplayer-Simulation bei Dashboardprozessabbruch sind außerhalb der Sandbox nachzuholen. Keine Performanceverbesserung behauptet. Vollständige reproduzierbare Kommandos und Abnahmeschritte: [DASHBOARD.md](DASHBOARD.md).

Der abschließende Paketstand wurde zusätzlich in `artifacts/integration/dashboard-final/` geprüft: `dashboard-native` sowie Neustart `dashboard-restart`, einschließlich nativer ADMIN_ACTION-/ADMIN_ACTION_DENIED-Logmarker, schreibgeschützter XML-Verifikation und zwei sichtbarer logischer Regionen. Beide Paketmanifeste (Server/Client) und Bash-Syntaxprüfungen sind erfolgreich.

Auch das neu gebaute Clientpaket wurde erneut im **originalen Linux-Client headless** geladen und regulär beendet: `artifacts/integration/dashboard-client/logs/client-result.json`, Exit 0, alle Loader-/Shutdownmarker vorhanden. Dies ist ausdrücklich kein Rendering-, Vulkan- oder Verbindungstest des Dashboards.

## Meilenstein 3B/4 – 2026-11-02, V3.4.0 b9

Alle bisherigen 3291 Core-, 33 Integrations-, 2547 M3- und 24 Dashboard-C#-Assertions bestehen weiterhin; 383 neue Planungs-/Scheduling-/SQLite-Assertions und nun 14 Dashboard-Python-Testfälle bestehen. Der vorhandene Multiplayer-Validator besteht erneut mit allen sieben Prüfungen an den bestehenden Betreiberlogs; kein neuer Live-Lauf.

Originale RWG-Welt **South Ximulina Valley** (6144, fester Eingabeseed) im originalen Dedicated Server generiert und erneut gestartet. Native Terrainprobe erzeugt echte Chunks und stellt eine konkrete `.7rg`-Blockänderung nach Prozessneustart wieder her (`terrain-final`, marker=created→restored). Initialer Speicherversuch ohne abgeschlossene Dekoration war erfolglos und ist dokumentiert. Optionales Paket ohne Aktivierungsvariable in separater Navezgane-Welt geprüft: keine Terrainpatchmarker, regulärer Start/Shutdown.

Keine Client-/GPU-/Socketabnahme der neuen Welten. A/B/C bleiben offen. Messwertumfang, ursprünglicher Fehlerbefund, vollständige Reproduktion und Live-Abnahme: **WORLD_GENERATION_VALIDATION.md**.

## Meilenstein 4A – coherent-v2, V3.4.0 b9

Der Betreiber bestätigt inzwischen sichtbares, erkundbares height-v1-Terrain. Diese Mitteilung ist kein eigenständiger neuer v2-Rendering-/Kollisionsnachweis.

Alle bisherigen Tests bleiben erfolgreich: 3291 Core-, 33 Integrations-, 2547 M3-, 383 Generierungs- und 24 Dashboard-C#-Assertions. Dazu **54.459 neue Coherent-Assertions**: deterministische/cultureunabhängige Profile und Int64-Samples, vier Biome/sechs Formklassen, vertikale Grenzen/Gradienten, identische native-/LOD-Höhendaten und Geisterkanten, paralleler begrenzter LRU/Fehlerfälle, native Dichtekonvention sowie kompatible/abweichende Profile im bisherigen Handshakecodec. Dashboard nun **15 Python-Testfälle** inklusive v2-Biome-/Job-/Cachetelemetrie; JavaScript-Syntax geprüft.

Echter Server unter `artifacts/integration/coherent-release`: native Höhen/Biome/Oberflächen stimmen mit der zentralen Quelle; begrenzter siebenparametriger Reset verwendet dieselbe Höhe. Eine Luftmutation bei (497,20,1) übersteht `.7rg` und echten Prozessneustart (created→restored). Regulärer Shutdown, Exit 0, keine IWE-Laufzeitfehler. Die ersten Versuche unter coherent-01 fanden einen zu frühen Probeaufruf vor ChunkCache-Initialisierung; dies wurde durch GameStartDone-Gating behoben. Die Bindung nur am unbenutzten Init-Pfad genügte nicht, weshalb der reale Biomekonstruktor ebenfalls geprüft/gebunden wird.

Echter Headless-Client unter `artifacts/integration/coherent-client-release`: Mod geladen/beendet, 289 native Tile-Interface-Stichproben mit null Vanilla-Innenzugriffen. Diese Probe benutzt eine synthetische Außendatenquelle ohne Terrain-/GPUobjekte; **kein echter Weltbeitritt, kein grafischer LOD-Übergang**. Ohne Aktivierungsvariable unter `coherent-disabled`: normale Navezgane-Initialisierung/Shutdown, keine Coherent-Bind-/Aktivierungsmarker.

Reproduzierbare Schritte und noch notwendige grafische Multiplayerabnahme in **MILESTONE_4A.md**. Grenzen/Strahlung bleiben unverändert; vollständige RAW-/Wasser-/Splat-/POI-/Nav-Entkopplung und native Außenwelt bleiben offen. 4A wird nicht als vollständig abgeschlossen markiert.

Die bisherige height-v1-Variante wurde mit den aktuellen Standard-/Experimentpaketen zusätzlich erneut im Originalserver geprüft: `artifacts/integration/height-v1-regression-4a`, first/restart, created→restored, Exit 0 und alle Offlinechecks erfolgreich. Der vorhandene Multiplayer-Validator besteht weiterhin mit sieben Prüfungen an den bestehenden Betreiberlogs; das ist kein neuer v2-Multiplayerlauf. Die Live-Vorbereitung wurde für beide 4A-Rollen ohne Prozessstart ausgeführt und die platform.cfg jeweils bytegenau mit der Originalinstallation verglichen.

## Historische Teilportierung vor Bereitstellung des b10-Servers (2026-11-02)

**Gesamtstatus: teilweise umgesetzt, b10-Multiplayerfreigabe offen.**

| Prüfung | Ergebnis / Evidenz |
|---|---|
| Installierte Builds / SHA256 | b9 Dedicated, b10 Steam Client; siehe VERSION_COMPATIBILITY.md |
| Standardmods und optionale Terrainmods | Beide Rollen gegen ihre tatsächlichen Assemblies kompiliert; `IWE.Package.json` + SHA256SUMS in allen vier Paketen |
| Core | 11 Gruppen / 3291 Assertions erfolgreich |
| Integrationseinheiten | 33 Assertions erfolgreich |
| Regions-/Chunkbridge | 2547 Assertions erfolgreich |
| Generierung / Scheduler / SQLite | 383 Assertions erfolgreich |
| Coherent Terrain / Biome / LOD-Daten / Cache | 54459 Assertions erfolgreich; reine Datentests |
| Adminprotokoll | 24 Assertions erfolgreich; simulierte Transporte |
| Neue Runtimeprofil-/Handshakeprüfung | 15 Assertions erfolgreich; b9/b10, unbekannte Hashes/Builds, IWE-/Generatorabweichung und gehashte Weltidentität |
| Assembly-/Paket-/Staging-/Live-Parsertests | 5 Python-Tests erfolgreich; darunter 15 Patchziele je tatsächlichem Profil, falsche Paketrolle und verweigerte gemischte Vorbereitung ohne Teilverzeichnis |
| Dashboard HTTP/Auth/CSRF/HMAC/Snapshots | 17 Python-Tests erfolgreich; Discovery-Verifikation, verbindlicher expliziter Pfad, veraltet/gestoppt/fehlend getrennt |
| JavaScript | Syntaxprüfung mit JavaScriptCore erfolgreich; kein Browsertest |
| Echter b10-Client headless | `artifacts/integration/b10-client-port-final/logs/client-{result,coherent}.json`: Exit 0, Standardmod und Terrainmod geladen, Coherent aktiviert, 289 LOD-Interface-Samples, keine IWE-Fehler |
| Echter b9-Server: native Regression | `artifacts/integration/b9-port-final/logs/final-{first,restart}-coherent.json`: Höhen/Biome/native Blöcke/Oberfläche/Teil-Reset erfolgreich; Markierung beim ersten Start erstellt, nach echtem Neustart wiederhergestellt; `.7rg` vorhanden |
| Echter b9-Server: Dashboard und Rechte | `artifacts/integration/b9-port-regression/logs/port-dashboard-bridge.json`: signierte automatische Discovery, originale direkte Adminrechte vergeben/entfernt und persistiert, Letztadminschutz, Leser-Reconnect und Offline nach Shutdown. Offline-Testidentität, kein verbundener Spieler |
| b10 Dedicated / Rechte / Terrainpersistenz | Nicht durchgeführt: b10-Dedicated-Assemblies fehlen |
| b10 Multiplayer / Vulkan / grafisches LOD | Nicht durchgeführt: fehlender b10-Server und Sandbox-Netzwerk-/GPU-Grenzen |

Der finale geprüfte native Quellbuild ist `a8f27e78aacab11ba3ffb783`; die b9-Dashboard-Regressionsprobe entstand zuvor mit `dade53ee7af8ce3a3b61deed` (vor präziseren Handshakefehlermeldungen). Kein b9-Ergebnis wird als b10-Servernachweis verwendet. Das Coherent-Profil der nativen Proben: Seed 414141, Fingerprint `9c52725c73c1a7782f993a6f7d64f55350975739fb27ee593da1847678575672`.

Reproduktion: `tools/build-mods.sh`, `tools/build-terrain-experiment.sh`, `tools/build.sh`, `tools/test-integration-unit.sh`, `tools/test-milestone3.sh`, `tools/test-generation.sh`, `tools/test-coherent.sh`, `tools/test-version-compatibility.sh`, `tools/test-dashboard.sh`. Native Testvorbereitung und ausstehende Liveabnahme stehen in B10_MIGRATION.md. Testlogs sind lokale ignorierte Artefakte; keine synthetischen Logs werden als Spielnachweis ausgegeben.

## Meilenstein 4B – aktuelle eigenständige Welt

Die getrennten Ergebnisse und Nachweisgrenzen stehen vollständig in IWE_WORLD_GENERATION_VALIDATION.md. `IWE_World_001` wurde ohne Vanilla-Weltkopie erzeugt, vom echten b10-Server geladen und mit nativen Coherent-Chunks, Teil-Rebuild, Block-/SQLite-Neustart, echten Planpayloads und signierten Dashboardmetadaten geprüft. Headless-Client und Daten-LOD erfolgreich. Neu: 1538 C#-Assertions und sechs Python-Daten-/Provenienztests. Vorherige automatisierte Suiten bleiben erfolgreich. Grafik, echter Spawn/Beitritt und Kollision dieser neuen Welt bleiben offen.


## M5: kontrollierter Außenbereich (V3.4.0 b10)

Siehe [MILESTONE_5.md](MILESTONE_5.md), [b10-Grenzpfade](WORLD_BOUNDARY_ANALYSIS_B10.md), [Erweiterungsarchitektur](WORLD_EXPANSION_ARCHITECTURE.md) und [Nachweise/Startbefehle](WORLD_EXPANSION_VALIDATION.md). Die Samplinghülle und Außenchunkprobe sind experimentell; spielbarer Grenzübergang und automatisches natives Streaming sind nicht abgenommen. Kein neuer WorldBounds-/Strahlungs-Patch. Dashboard: `observedOutsideBootstrapChunks` zählt nur die im signierten Snapshot enthaltenen nativen Chunks; bei gekürzter Chunkkarte ist dies eine Untergrenze. Nicht mit erzeugten vollständigen Regionen oder begehbarem Terrain gleichsetzen.

Endgültiger M5-Build `beaa361a823e7ae9f1ce9fdf`: vier reale Offline-Serverprozesse und ein headless Client mit Exitcode 0. Außenmarkierung bei X=2049 nach Neustart wiederhergestellt; SQLite Integrität ok/Lauf 4. Signierter Dashboard-Snapshot: 42 native Chunks, davon 20 außerhalb des initialen Rasters. Grafischer Übergang/Strahlungsfreigabe/M5C bleiben offen. Vollständige Evidenzpfade und Testzahlen in WORLD_EXPANSION_VALIDATION.md.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.

Endgültiger M5B-Build `894f04912e0e362adec57d00`: aktivierte Offlineumgebung `iwe-m5b-ready`, native Bereitschaft 160/160 vor/nach Neustart, keine Clientfreigabe ohne ACK, originale Grenze ohne Client weiter aktiv. Vier Serverprozesse und headless Client mit Exitcode 0, SQLite Integrität ok/Lauf 4. Deaktivierte Kontrollumgebung `iwe-m5b-disabled` erfolgreich. Alle Regressionen plus 50 neue Core- und zusätzliche Dashboard-/Parserprüfungen bestanden. Vollständige Evidenz und drei Live-Startbefehle in M5B_VALIDATION.md; M5B-Survivalabnahme bleibt offen.


## M6 – allgemeines prozedurales Weltmodell

M6 behandelt den Bootstrap nicht mehr als globale Weltgrenze und verwendet im eigenen Modus keinen M5B-Korridor. Globale Int64-Identitäten, dynamische chunkweise Interessen und native Datenbereitschaft sind getrennt. Native Regeln/RPC/TileEntities und Neustart wurden innen, unmittelbar außen und an entfernten positiven/negativen Teststellen geprüft. Echte Spielerplatzierung, vollständige native LOD-Grafik und globale Enginevirtualisierung bleiben offen.

Details: [Weltmodell](M6_WORLD_VIRTUALIZATION.md), [b10-Audit](M6_NATIVE_WORLD_AUDIT.md), [Blockinteraktionen](M6_BLOCK_INTERACTIONS.md), [Streaming](M6_STREAMING_ARCHITECTURE.md), [Nachweise und Start](M6_VALIDATION.md). Keine vollständig grenzenlose native Welt behauptet.

## Neue Übernahmeprüfungen auf Thomas-PC (2026-11-03)

Die neue, von allen älteren Nachweisen getrennte Testmatrix steht in
`M8_FULL_VALIDATION.md`. Logs und Inventur liegen unter
`artifacts/local/thomas-takeover-20261103/`. Build und Clientmod wurden gegen die
tatsächlich bestätigten b10-Assemblies ausgeführt. Fehlende Serverinstallationen
werden ausdrücklich übersprungen; keine neue native Server-, Multiplayer- oder
Vulkan-Abnahme. Neue Funktionen und Grenzen: `M8B_VEGETATION.md`, `M7_LOD_V2.md`.

## Neue Release- und Optionsprüfung (2026-11-04)

Zusätzliche Ergebnisse und präzise Build-/Testroots stehen im neuen Abschnitt
von `M8_FULL_VALIDATION.md`. Geprüft wurden ZIP-Allowlist, eingebettete Assembly-
Versionen/Buildstempel, Manipulation/Stale-DLL, Konfigurationspersistenz/Budgets
sowie native b10-Menücontroller im Headless-Modus. Der echte Dedicated Server
bestätigt finale Material-/Biom-/LOD-Daten und Marker über einen Neustart.
Keine neue Vulkan- oder echte Multiplayerabnahme des veröffentlichten ZIP.


## Playable Preview 1 – 2026-11-04

Für Playable Preview 1 siehe [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md) und den neuen Abschnitt in [M8_FULL_VALIDATION.md](M8_FULL_VALIDATION.md). Native Featureprüfungen laufen ausschließlich mit `IWE_FEATURE_PROBE=1`; `tools/validate-playable-preview.py` verlangt vollständige erste und Neustartläufe. Headless-Ergebnisse bleiben von Vulkan-/Multiplayerabnahme getrennt.


## Playable Preview 2 – 2026-11-04

Preview-2-Nachweise: M8_PLAYABLE_PREVIEW_2.md und artifacts/validation/playable-preview-2-20261104/. Die Schadensproben unterscheiden ausdrücklich Native-DamageBlock-API von normalem Mausangriff/Serverautorisierung. Native/API-Erfolg ist keine vollständige Gameplay-Abnahme.


## Playable Preview 3

PP3 evidence must distinguish native shader material encoding and persistent column flags from rendered pixels. Original-POI finder and DamageBlock API/restart fixtures are checked by tools/validate-preview3.py; real mouse gameplay and visible OpenGL/Vulkan still require acceptance. See M8_PLAYABLE_PREVIEW_3.md.

PP3 native milestone passed: 21 regression commands, b10 generation/restart, native original-POI position finder and POI/tree DamageBlock API persistence. Matching headless UI/mesh tests passed. Clean live pair `pp3-live-01` is prepared. No pixel or multiplayer acceptance; loot-bearing POIs and extended registry integration remain open. Evidence: `artifacts/validation/playable-preview-3-20261105T223424Z/SUMMARY.json`.

## Playable Preview 4

The authoritative status and exact evidence are recorded in [M8_PLAYABLE_PREVIEW_4.md](M8_PLAYABLE_PREVIEW_4.md). `tools/test-preview4.sh PREFIX` uses a fresh density-100 development pair and validates native original-prefab API behavior, restart persistence and headless UI/render inputs. It explicitly does not certify mouse attacks, pixels, client finder UI, entry difficulty, sleepers or quests. Earlier failed native runs are retained, not counted as passes.

PP4 final dated evidence: `artifacts/validation/playable-preview-4-20261106-f4d3d199/`. Final build `eecd174626c021365c33abc4`: visible native finder with 36 POIs and native tier 1/2 entry UI verified in an actual OpenGL multiplayer client. See `M8_PLAYABLE_PREVIEW_4.md` for source-build distinctions, successful native persistence tests and remaining color/Vulkan/loot-interaction/sleeper/quest limitations. This is a partial acceptance.

## Playable Preview 5

See `M8_PLAYABLE_PREVIEW_5.md` for exact source builds and evidence distinctions.
The PP5 generator/native run passed 24 mapped original prefab placements (83,284
stable block comparisons), restart/container/destroyed-block checks, four native
arterial sites and tree-child persistence. The M8 suite passed 505,375 assertions;
21 local regression commands and eight release checks passed. A real OpenGL GPU
matrix reproduced the original negative-X cyan / negative-Z yellow and passed all
121 corrected cases; this used synthetic coordinates on a real native mesh.
Actual native finder and Tier-1/Tier-2 UI screenshots are separate multiplayer
evidence. Exhaustive Snow/Pine mesh lifecycle visuals, vehicle driving, Vulkan,
sleepers and quests remain explicitly unaccepted. Earlier failed candidate logs
are preserved rather than counted as passes.

## PP6

Run `bash tools/test-m8.sh` for catalog ordering, selection restrictions,
settlement zoning, rural road eligibility and POI delta wire checks. Native
placement/restart and client UI evidence are separate; see
[M8_PLAYABLE_PREVIEW_6.md](M8_PLAYABLE_PREVIEW_6.md). The negative-coordinate
terrain color shift is explicitly deferred and is not an accepted PP6 fix.


## PP7 finalization candidate

Run the existing M7 suite for whole-building shared-chunk ownership, negative/large global footprints, bounded manual rebuild retirement and Int64 logical map arithmetic. These CPU checks do not establish visible building fidelity. The native test driver `tools/Preview7FinalClientProbe.cs` is installed only into marked disposable roots: it checks actual radiation queries, native map/waypoint controls and repeated settings-button regeneration without writing world blocks. Keep failed/intermediate native logs. Test helpers are not release content.

Current evidence and outstanding full Int64 waypoint transport, full-city coverage and visible transition requirements are recorded in `M8_PLAYABLE_PREVIEW_7.md`. The terrain-only `pp7-final-02` run passed 98/98 manual rebuild tiles but contains no buildings and must not count as a building-LOD test. A separate `IWE_WORLD_FEATURES=1` profile is required for that acceptance.


## PP8

The existing M7 regression now includes inverse native-imposter rotation mapping, parent fallback coverage area and origin-only geometry reuse. `Preview8ClientProbe` is an isolated helper for actual model-yaw samples, source-root comparisons, native quality controls and renderer metrics. Its optional fault injection patches only IWE's texture-copy helper in a marked test root; it is not packaged. Native tree-felling fixtures invoke server DamageBlock and are explicitly not normal player-permission tests. Native source, OpenGL scenes, performance observations and remaining acceptance gaps are separated in M8_PLAYABLE_PREVIEW_8.md.

## Playable Preview 10

See [PP10 implementation and measured validation](M8_PLAYABLE_PREVIEW_10.md).
The shared generator now has 27 fingerprinted options, a catalog derived from
Vanilla biome definitions, and bounded wilderness planning. The existing admin
server provides authenticated world management and a preview using the same C#
planner. Map cache painting is separated from native exploration validation.
Existing saves are not silently migrated to the new generator fingerprint.
