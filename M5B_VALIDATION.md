# M5B – Testprotokoll und Survival-Abnahme

Ziel ausschließlich V3.4.0 b10. **M5B ist nicht abgeschlossen**, solange der echte Survivalübergang nicht bestätigt ist.

## Ausgangsbeobachtung

Der Nutzer bestätigt sichtbare native Außenchunks im grafischen Client, jedoch fehlende Vegetation, Randstrahlung und Auto-Return. Im vorhandenen Clientlog `artifacts/integration/iwe-m5-final-client/logs/manual-client-20261103-000221.log` sind Weltbeitritt, Hello und späteres COHERENT_LOD_BOUND erkennbar. Wichtig für den neuen Adapter: GameStartDone meldet dort zunächst null gebundene Terrainprovider; erst später wird TerrainFromRaw initialisiert. Der Clientadapter wartet deshalb auf die echte Bindung und die bestätigte Welt-ID. Der alte Renderingtest beweist keinen Survivalübergang.

## Ausgeführte Ergebnisse

Endgültiger Quell-/Paketbuild **894f04912e0e362adec57d00**. Beide Standardpakete und beide optionalen Terrainpakete wurden gegen die tatsächlichen b10-Rollenassemblies kompiliert. Sourcehash und Paketkennungen wurden anschließend miteinander verglichen.

Aktivierte Testumgebung: `artifacts/integration/iwe-m5b-ready-server` und `iwe-m5b-ready-client`.

- Vier echte Serverprozesse (Bootstrap, erster Außentest, Neustart, Dashboard) und ein echter headless Client: jeweils Exitcode 0, keine IWE-Fehler in der Lifecycleauswertung.
- `logs/expansion-first.log` und `expansion-restart.log`: 160/160 native Bereitschaft, native Save-Anforderung, Grenzwert bei X=2049 ohne Client weiterhin 0. Kein Zustand Playable ohne Client.
- Außenmarkierung (2049,20,1): zuerst created, nach Prozessneustart restored; native Identitäten, Höhen, Biome und Rebuild weiterhin erfolgreich. Regiondatei `r.4.0.7rg` und SQLite-Regionsplan (4,0) vorhanden.
- `logs/playable-validation.json`: Bereitschaft nach Neustart bestätigt; Netzwerkprotokoll und Strahlungs-Gameplay ausdrücklich **nicht** getestet.
- `logs/playable-dashboard-bridge.json`: echte signierte Bridge, richtige Instanz/PID, automatische Ermittlung, Leser-Reconnect und Offlinezustand nach Shutdown erfolgreich. Erster Snapshot während Preparing, Maximum im Verlauf 160; Maximum clientbestätigter Zulassungen 0. Keine simulierte Clientbereitschaft.
- SQLite nach Dashboardlauf: Integrität ok, Laufzähler 4.
- Kontrollumgebung `artifacts/integration/iwe-m5b-disabled-server`: eigener nativer Start mit deaktivierter Erweiterung/Korridormodus, keine PLAYABLE_ARMED-Meldung, unveränderte Bounds ±2048, Exitcode 0. Ergebnis `logs/disabled-playable-validation.json`. Dies ist kein grafischer Vanilla-Survivaltest.

Regressionen bestanden: bisheriger Core 3291 Assertions, zusätzlich 50 M5B-Authority-/Lease-/Codec-Assertions; Integration 33, M3 2547, Generierung 383, coherent-v2 55592, Versions-/Handshake 19, Adminprotokoll 24, Bootstrap 1538. Python: Kompatibilität 5, Dashboard 20, Bootstrap 6, Außenevidenz 7, neuer Live-Logparser 3. JavaScript-Syntax geprüft. Simulierte Tests erzeugen keine Spielnachweise.

Die 50 neuen Kernprüfungen umfassen unbekannte/partielle Bereiche, Native-/Kollisionslücken, verschiedene Clients, falsche Identität, Reconnect, Unload, Fehler, Shutdown/Neustart, abgelaufene und wiederholte Nachrichten, Int64-Grenzen, Parallelität sowie beschädigte Kontrollframes. Die neuen nativen Kontrollpakete wurden auf beiden Rollen entdeckt und geladen, aber noch nicht über eine echte Verbindung ausgetauscht.

Bereits vorbereitet für drei Live-Terminals:

```bash
bash tools/run-iwe-playable.sh server iwe-m5b-ready
bash tools/run-iwe-playable.sh client iwe-m5b-ready
bash tools/run-iwe-playable.sh dashboard iwe-m5b-ready
```

Loopback-Socketprobe in dieser Sandbox: PermissionError/Operation not permitted; `/dev/dri` fehlt. Deshalb keine neue Vulkan-/Netzwerk-/Gesundheits-/Kollisionsabnahme und keine Behauptung einer erfolgreich unterdrückten Strahlung im Survivalbetrieb. Die echten positiven Grenzhooks und Reconnects mit Spielern bleiben außerhalb der Sandbox zu prüfen.

## Reproduzierbare Vorbereitung

Gesamter Offlineablauf, einschließlich aller Regressionen, Paketbau und neuer Welt:

```bash
bash tools/test-iwe-playable.sh NEUER_PREFIX
```

Einzelschritte nach erfolgreichem Paketbau:

```bash
bash tools/run-iwe-playable.sh prepare iwe-m5b-live
bash tools/run-iwe-playable.sh offline iwe-m5b-live
```

Die Vorbereitung verlangt neue markierte Verzeichnisse unter artifacts/integration. Beide Rollen erhalten Standardmod und Terrainmod, gleiche Welt-ID/Seed/Profil sowie `.iwe-expansion` und `.iwe-playable`. Native Regiondateien bleiben in den separaten Userdaten. Kein bestehender Spielstand und keine b9-Installation werden verändert. EAC ist wie in den bisherigen Testskripten deaktiviert.

Der Offline-Probe ist durch `IWE_PLAYABLE_PROBE=1` ausdrücklich gekennzeichnet. Er bereitet ohne Spieler das begrenzte native Rechteck vor. Er darf **keine** Clientbestätigung oder echte Playable-Zulassung erzeugen. Der native Weltgrenzenwert bei X=2049 muss ohne bestätigten Client weiterhin null sein. Ready bedeutet hier native Vorbereitung, nicht Clientkollision. Die bestehende Außenblockmarkierung und ihr Neustartnachweis bleiben separate Prüfungen.

`tools/validate-playable.py` verlangt 160 fertige native Chunks, native Save-Anforderung und erneute Bereitschaft im Neustartprozess sowie verweigerte Freigabe ohne Client. Die Grenz-/Strahlungspatches werden tatsächlich vom ursprünglichen Loader geladen und RuntimeGuard prüft die zusätzlichen drei Ziele. `tools/validate-expansion.py` prüft weiterhin native Außenidentität, Blockmarkierung und SQLite. Die tatsächlichen Testergebnisse werden nach dem Lauf unten eingetragen.

## Live-Start außerhalb der Sandbox

Je ein Terminal:

```bash
bash tools/run-iwe-playable.sh server iwe-m5b-live
bash tools/run-iwe-playable.sh client iwe-m5b-live
bash tools/run-iwe-playable.sh dashboard iwe-m5b-live
```

Verbindung `127.0.0.1:26910`, Vulkan-Client, Dashboard standardmäßig `http://127.0.0.1:8080` mit bestehender Authentifizierung. `IWE_PLAYABLE_PROBE` wird beim Livestart entfernt; echte Spielerpositionen lösen die Vorbereitung aus. Die alternative Nutzung eines anderen vorbereiteten Prefix ist zulässig. Eine alte M5-Umgebung mit geschlossener Moduskennung wird nicht still umgewandelt.

## Schrittweise Abnahme zu Fuß

1. Zur positiven X-Seite gehen, Z nahe 0 halten. Vorbereitung beginnt ab X=1760 in der Nähe des Korridors. Falls für die Anreise Debugflug benutzt wird, **vor** dem eigentlichen Test auf sicherem Terrain landen und God-/Flymode ausschalten.
2. Bei X≈1890 innerhalb Z[-64,64) auf Dashboardzustand Ready und danach Playable warten. Keine weitere Bewegung in die Randzone, solange die Freigabe fehlt. Unfertiges Terrain wird nicht freigegeben.
3. Im normalen Survivalmodus über X=2048 bis etwa X=2080 laufen. Auf dem Terrain stehen, springen und landen; HUD/Gesundheit und Rückstellbewegungen prüfen. Bei bereits aktivem alten Randbuff kann dessen nativer Abbau bis etwa sechs Sekunden dauern; frischer Versuch startet vor der Strahlungszone.
4. Blöcke bei einer dokumentierten Position im Außenbereich abbauen/platzieren, Screenshot und Koordinaten festhalten. Wieder zurück unter X=1900 gehen und erneut hineinlaufen.
5. Disconnect/Reconnect prüfen. Server regulär speichern/herunterfahren, vollständig neu starten, dieselben Blöcke prüfen. Tokens/Zulassungen müssen neu entstehen; native Blockänderungen dürfen nicht erneut generiert werden.
6. Zweiten Spieler prüfen, insbesondere unterschiedliche Ladezustände sowie Disconnect während des Übergangs. Native Chunkdistanz/Performance und verweigerte Bestätigungen erfassen.

Der freigegebene Korridor endet bei X=2112 und Z=±64. Dahinter bleibt die originale Begrenzung aktiv. Fahrzeuge, globale Questgrenzen und eine vollständige Außen-LOD-Erweiterung gehören nicht zum Nachweis dieses Versuchs.

Logs auswerten:

```bash
python3 tools/validate-playable-live.py SERVER_LOG CLIENT_LOG
```

Der Validator prüft Hello, b10-Modbuild, Bereitschaft, korrelierte Clientfreigabe und tatsächlich ausgeführte Grenz-/Strahlungshooks. Er setzt **M5BComplete immer auf false**: Godmode, Gesundheit, Springen, Blockinteraktion und Persistenz benötigen zusätzliche reale Beobachtung, keine Interpretation eines Kontrollpakets.

## Diagnosen

- PLAYABLE_PREPARING: begrenzte native Vorbereitung gestartet.
- PLAYABLE_STATE Ready: alle 160 erforderlichen nativen Chunks fertig, noch keine automatisch angenommene Clientkollision.
- PLAYABLE_STATE Playable: mindestens eine gültige clientbezogene Bestätigung.
- PLAYABLE_CLIENT_CONFIRMED: Client erhielt passende Grant-Antwort rechtzeitig.
- PLAYABLE_BOUNDARY_REPLACED / PLAYABLE_RADIATION_REPLACED: entsprechende Abfrage erstmals tatsächlich ersetzt.
- PLAYABLE_METRIC: gemessene Bereitschaft, freigegebene Chunkumgebungen, Requests und verweigerte Meldungen. Die Overridezähler zählen Abfragen, keine Teleportationen.
- PLAYABLE_CLIENT_LOCAL: lokale Kollisionsbereitschaft und Zulassung. Fehlende native Daten, Token-/Revisionsabweichung oder Verzögerung lassen die originale Grenze aktiv.

Keine physische Positionskorrektur wird durch IWE selbst ausgeführt. FELLTHROUGHWORLD bleibt eine getrennte native Sicherheitsfunktion und ist bei der Abnahme als Fehler der Kollisionssicherheit zu untersuchen.
