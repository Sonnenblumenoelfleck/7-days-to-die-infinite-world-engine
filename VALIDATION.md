# Abnahmeprotokoll – erster Core-Meilenstein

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
