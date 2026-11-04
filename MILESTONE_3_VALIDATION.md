# Meilenstein 3 – Validierung und reale Prüfungen

Ziel: ausschließlich **7 Days to Die V3.4.0 b9**, Ubuntu. Stand 2026-11-02. **Meilenstein 3 ist nicht vollständig abgeschlossen.** Es gibt keinen real getesteten Übergang in neu erzeugtes natives Terrain außerhalb der bisherigen Welt.

## Übernommene Multiplayerbelege

Die vollständigen Logs wurden gelesen, nicht nur der im Auftrag zitierte Ausschnitt:

- Server: `artifacts/integration/multiplayer-test/logs/multiplayer-server-2.log`, SHA256 `403eaf2f488b593755f6d00665e2a94a3f32f12f0ccd5f65fb5a6b7eadec0db7`.
- Zugehöriger Client: `~/.local/share/7DaysToDie/logs/output_log_client__2026-11-02__00-07-38.txt`, SHA256 `5ad0c721b752bf1749ffdb569e51c32003f4d96b153e86435dd096cb53e5c1dd`.

Server: 32 Snapshots, maximal 289 Chunks/1 Spieler, je 2562 beobachtete Zu-/Abgänge, HANDSHAKE_ACCEPTED, WorldEnd und sauberer Commit. Client: 22 Snapshots, maximal 267 Chunks/1 Spieler, HANDSHAKE_SERVER_VALIDATED und regulärer Shutdown. Damit ist der positive Versionsaustausch auf beiden Seiten beobachtet; eine absichtlich falsche Version und Wiederverbindung sind weiterhin nicht abgenommen. Es wurden keine IWE-ERR/FAILED/REJECTED-Zeilen gefunden. Discord-/Backendmeldungen und Headless-Shaderwarnungen sind davon getrennte Befunde.

**Grafikpräzisierung:** Dieser konkrete Multiplayerclient meldet OpenGL 4.5.0, nicht Vulkan. Ein separates früheres Clientlog unter artifacts/integration/multiplayer-client/logs/multiplayer-client-2.log meldet Vulkan auf einer GTX 1080 Ti; es belegt keinen zugehörigen positiven Multiplayer-Handshake. Vulkan-Multiplayer bleibt ein eigener Test. Ergebnisse und datensparsame IWE-Auszüge: Documentation/multiplayer-log-review.json und vulkan-startup-review.json. Authentifizierungs-/Discordtokens werden nicht in die exportierten Auszüge übernommen.

Die Logs stammen vom bisherigen Paket. Sie beweisen noch keine reale Mehrspielerregression des jetzt erweiterten Trackers.

## Automatisierte Prüfungen

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/test-milestone3.sh
bash tools/build-mods.sh
bash tools/analyze-native-world.sh
```

- Bestehende Coretests: **11 Gruppen, 3291 Assertions**, unverändert erhalten.
- Bestehende Hosting-/Codec-/Inbox-Tests: **33 Assertions**, unverändert erhalten.
- Neue isolierte Tests: **2547 Assertions**. Native 24-Bit- und Int16-Ränder, 2000 Schlüsselrekonstruktionen, unveränderliche Snapshots, negative Regionszuordnung, zwei benachbarte Interessenbereiche, zwei Spieler in einer Region, Chunk-/Spielerevents, Spielerübergang, Disconnect, fremdes Lease, begrenzter Rückstau, Kapazitäts-/Savefehler samt Retry und Shutdown.
- Zwei 513x513-Höhen-Fixtures besitzen 513 identische Randwerte bei X=3072; Determinismus, sehr große Ganzzahlkoordinaten und SQLite-Wiederöffnung beider Payloads wurden geprüft. Dies sind Höhen-Fixtures, keine nativen Terrainchunks.
- Die beiden kanonischen Modpakete kompilieren gegen die echten getrennten Spielreferenzen. Kein Harmony-Patch und keine Originalassemblymanipulation.

Der neue Serverbuild wurde außerdem in einer **frischen Offline-Navezgane-Stagingwelt** gestartet: Native Samples und NATIVE_REGION_LINK mit 0 Chunks/0 Spielern wurden ausgeführt, der Worker wurde über NATIVE_REGION_LINK_STOPPED beendet und die Session regulär gespeichert. Exitcode 0, keine IWE-Fehlermarker. Log: artifacts/integration/m3-native/logs/first.log. Das ist ein Lifecycle-/Nullbestandstest, kein belasteter Multiplayer-/Streamingtest.

Documentation/m3-empty-world-metrics.json enthält gemessene Scan-/Capture-/Reconcilewerte dieses leeren Laufs. Sie sind inklusive Kaltstart/JIT, nicht repräsentativ für 289 Chunks und kein Vanilla-Vergleich. Logische Vorbereitungs-/Releasezeiten sind keine nativen Terrainladezeiten. Es wird keine Performanceverbesserung behauptet.

## Reproduzierbarer Test außerhalb der Sandbox

Zuerst die obigen Builds ausführen. Dann **frische** markierte Umgebungen vorbereiten; keine vorhandenen Multiplayer-Saves überlagern:

```bash
bash tools/prepare-m3-test.sh server artifacts/integration/m3-live-server
bash tools/prepare-m3-test.sh client artifacts/integration/m3-live-client
```

In getrennten Terminals außerhalb der Sandbox:

```bash
bash tools/run-m3-multiplayer.sh server artifacts/integration/m3-live-server
bash tools/run-m3-multiplayer.sh client artifacts/integration/m3-live-client vulkan
```

Die reale HOME bleibt für Steam erhalten, UserData und XDG-/Unity-Präferenzen liegen separat. Neue Client-Stagingumgebungen kopieren ebenso wie der Server die Navezgane-/Empty-/Playtesting-Weltvorlagen, damit deren Vorbereitung nicht auf Original-Weltdateien schreibt. Es gibt keinen automatischen Shutdown. Der Vulkanlauf darf bei Grafikproblemen nicht stillschweigend als OpenGL-Erfolg gewertet werden; für einen eigenen Vergleich explizit `opengl` wählen und getrennte Logs behalten. Die Originalclient-UI für die Verbindung zu 127.0.0.1:26910 benutzen. EAC ist in den Testkonfigurationen abgeschaltet.

1. Auf beiden Seiten Profil und Handshake prüfen. Im Serverlog müssen mit dem neuen Build nichtleere NATIVE_REGION_LINK-Zeilen erscheinen.
2. Innerhalb der Originalwelt ohne Teleport/Neuladen eine IWE-Regionskante überqueren, z.B. X=1023 -> 1025 bei ungefähr Z=1500. Eine geeignete Route vor Ort wählen; gegebenenfalls bereits freigeschalteten Debug-/Flymodus verwenden. Erwartet werden REGION_PLAYER_LEAVE/ENTER für dieselbe Entity und verschiedene Regionen. Chunks dürfen ihre IWE-Region weiterhin halten, nachdem der Spieler sie verlassen hat.
3. Zurückbewegen, dann über die Original-UI disconnecten. Native Chunk-/Spielerinteressen müssen anschließend verschwinden; fixe Lifecycle-Fixtures sind getrennte Besitzer.
4. Mit demselben normalen Client erneut verbinden. Diese Wiederverbindung ist ein eigener, bisher offener Test.
5. Einen erkennbaren Block an einer notierten, gültigen Bodenposition in der **Testwelt** platzieren/ändern. Server über den originalen `shutdown`-Befehl sauber beenden (z.B. lokales Telnet 18091), denselben Stagingserver neu starten und die konkrete Änderung im Client prüfen. Ein IWE-Laufzähler allein ersetzt diesen nativen Blockpersistenzbeleg nicht.
6. Client/Server regulär beenden, Logs prüfen und archivieren. Keine produktive Welt öffnen.

Auswertung:

```bash
python3 tools/validate-m3-multiplayer.py SERVER_LOG CLIENT_LOG --require-transition
python3 tools/summarize-native-metrics.py SERVER_LOG
```

Der Validator prüft Telemetrie und sauberen Save, behauptet aber ausdrücklich weder physische Grenzüberschreitung noch Blockpersistenz. Screenshots/Koordinaten, Beobachtungen von Rendering/Kollisionen und der kontrollierte Wiederstart gehören separat ins Protokoll.

## Absichtlich falscher Versionspayload

Ein getrenntes **nur zum Testen kompiliertes** Clientfixture kann nach normaler Servervalidierung eine Antwort mit Modversion 0.0.0-test senden. Der normale Clientbuild enthält diese aktive Funktion nicht. Das Fixture verweigert den Start ohne markierten Testroot und passenden UserData-Pfad:

```bash
bash tools/prepare-m3-negative-client.sh artifacts/integration/m3-negative-client
bash tools/run-m3-multiplayer.sh client artifacts/integration/m3-negative-client vulkan
```

Mit demselben Testserver verbinden. Erwartet: NEGATIVE_HANDSHAKE_TEST_REPLY im Client, HANDSHAKE_REJECTED im Server und nativer Disconnect. Dies prüft einen absichtlich falschen **Wire-Payload**, nicht einen umbenannten ModInfo-Eintrag. Einen anderen ModInfo-Versionsstring lehnt bereits der lokale RuntimeGuard ab; das ist eine andere Fehlerklasse.

```bash
python3 tools/validate-m3-multiplayer.py SERVER_LOG NEGATIVE_CLIENT_LOG --expect-rejection
```

Das negative Fixture ist gebaut/vorbereitet, ein echter negativer Verbindungsversuch ist hier nicht durchgeführt. Nach dem Test wieder den normalen Client verwenden. Das kanonische Clientpaket wird durch das Vorbereitungsskript nicht verändert.

## Zweiter Übergang: über die ursprüngliche native Weltgrenze

Noch **nicht implementiert oder getestet**. Der isolierte Height-Fixture-Test bei X=3072 ersetzt keinen realen Übergang in neues Terrain. Es gibt keinen Außenwelt-Provider, keine neuen nativen Chunkmeshes, keine geprüfte Biome-/POI-/Kartenfortsetzung und keine neue Physik-/Netzadressierung. WORLD_LIMITS_ANALYSIS.md dokumentiert die betroffenen Methoden und Alternativen. Keine Boundary-Patches aktivieren, bevor diese Voraussetzungen erfüllt sind.

## Definition of Done

Architektur-/Datentypanalyse und isolierte Link-/Kontinuitätskomponenten sind vorhanden. Historischer Multiplayerbetrieb ist belegt; die neue Regionsverknüpfung benötigt noch den oben beschriebenen positiven Live-Test. Neue native Weltgrenzen, deren Terrain-/Physik-/Renderübergang und Persistenz sind offen. Deshalb bleibt Meilenstein 3 unvollständig.

Maschinenlesbare neue Laufbelege: Documentation/milestone3-run-evidence.json; kuratierte neue IWE-Logs: Documentation/MILESTONE_3_LOG_EXCERPTS.txt. Das neue normale Clientpaket wurde zusätzlich erneut im echten Headless-Client geladen und regulär beendet (artifacts/integration/m3-client/logs). Positive Multiplayer- und Grafikregression dieses neuen Pakets bleiben davon getrennt offen.
