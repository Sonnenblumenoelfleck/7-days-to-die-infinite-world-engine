# M5 – Validierung und Ubuntu-Test

Ziel V3.4.0 b10, 2026-11-02. **M5 ist nicht abgeschlossen.** Native Einzelchunknachweise, Datentests und grafische Multiplayerabnahme bleiben getrennt.

## Ausgeführter nativer Nachweis

Endgültiger IWE-Build `beaa361a823e7ae9f1ce9fdf`; Roots `artifacts/integration/iwe-m5-final-server` und `iwe-m5-final-client`. Native Bounds weiterhin min (-2048,0,-2048), max (2048,255,2048). Alle vier Serverprozesse (Bootstrap, Außenprobe, Neustart, Dashboard) und der headless Client endeten mit Exitcode 0; Lifecycleauswertung ohne IWE-Fehler.

- `logs/expansion-first.log`: Außenmarkierung **created**, Chunkidentität/Höhen/Biome/Rebuild erfolgreich.
- `logs/expansion-restart.log`: Außenmarkierung **restored** aus nativer `r.4.0.7rg`.
- Client `logs/client-headless.log`: `EXPANSION_LOD_PROBE samples=289 outsideBootstrap=true gpuTested=false`.
- `logs/expansion-validation.json`: SQLite-Integrität `ok`, Weltidentität unverändert, logische Außenregion (4,0) persistiert.
- `logs/expansion-dashboard-bridge.json`: richtige Instanz/PID/Bridge automatisch gefunden, 42 beobachtete native Chunks, davon **20 außerhalb** des Bootstraps, Chunkkarte nicht gekürzt. Dies zählt geladene Chunks, keine vollständigen Regionen. Leser-Reconnect, originale Offline-Admin-API mit Testidentität und Offlinezustand nach Shutdown erfolgreich. Keine Berechtigungsprüfung eines verbundenen echten Spielers.
- SQLite nach Dashboardlauf: Laufzähler 4, Integrität `ok`. Keine zusätzliche IWE-Speicherung nativer Blockänderungen.

Der Generatorhandshake einschließlich Quellbuildkennung benötigt 124 UTF-8-Bytes und hält die vorhandene 128-Byte-Grenze ein; Roundtrip und Ablehnung eines deaktivierten Gegenübers sind Unit-getestet. Der echte Transport zwischen verbundenem Server und Client wurde für diesen neuen Modus noch nicht getestet.

## Reproduzieren

Gesamter reproduzierbarer Offlineablauf: `bash tools/test-iwe-expansion.sh NEUER_PREFIX`. Alternativ die Einzelschritte unten. Das SDK-Projekt setzt nun dieselbe Server-Konstante wie der getestete Mono-Build; ein SDK-Build wurde mangels dotnet-SDK nicht ausgeführt.

Im Repository, ohne Änderungen an installierten Spielen oder bestehenden Testwelten:

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/run-iwe-expansion.sh prepare iwe-m5-neu
bash tools/run-iwe-expansion.sh offline iwe-m5-neu
bash tools/run-iwe-expansion.sh validate iwe-m5-neu
```

`prepare` verlangt neue Roots unter `artifacts/integration/<prefix>-server` und `-client`. Die Welt wird neu erzeugt, nie von Navezgane kopiert. Es installiert beide Rollenpakete, identische Weltidentität und Generatorprofile sowie den expliziten Erweiterungsmarker. Größe 4096, Seed standardmäßig 414141, eigener nativer Spielstand. Experiment und markierte Testdaten müssen gleichzeitig aktiviert sein. Der normale Bootstrap ohne `IWE_WORLD_EXPANSION=1` bleibt unverändert.

Der Offline-Test startet zwei echte Serverprozesse und einen echten headless Client. Der Probe stellt 30 Chunks um die äußere +X-Grenze bereit. Geprüft werden native Chunks 128/129, Höhen, Biome, Identität, Rebuild und native Luftmarkierung bei (2049,20,1) mit festen nichtleeren Referenzblöcken. Der zweite Prozess muss diese Markierung wiederherstellen. Die vorhandene innere coherent-v2-Probe läuft zusätzlich weiter. Die Clientprobe prüft Außen-LOD-Höhendaten, keine GPU-Terrainobjekte.

`logs/expansion-validation.json` fasst echte Laufnachweise zusammen. Der Validator verlangt eine **Außen**markierung `restored`; eine wiederhergestellte innere Probe reicht nicht. Ein regulärer Shutdown, fehlerfreie IWE-Lifecycleauswertung und `r.4.0.7rg` sind erforderlich. SQLite-Integritätsprüfung, unveränderte Weltidentität, mindestens drei abgeschlossene Läufe und ein gespeicherter logischer Plan für Region (4,0) werden ebenfalls geprüft. Die zusätzlichen Validator-Unit-Tests verwenden ausdrücklich synthetische Fixtures und belegen keine native Funktion.

## Automatisierte Tests

```bash
bash tools/build.sh
for test in test-integration-unit test-milestone3 test-generation test-coherent test-version-compatibility test-dashboard test-world-bootstrap; do
  bash "tools/$test.sh" || exit 1
done
python3 tools/test-world-bootstrap.py
python3 tools/test-expansion-evidence.py
```

Erfolgreich ausgeführt: Core 3291 Assertions, Integration 33, M3 2547, Generation 383, coherent 55592 (vorher 54459, zusätzliche 1133), Versions-/Handshake 19, Adminprotokoll 24, Bootstrap 1538; Python-Kompatibilität 5, Dashboard 18 (vorher 17), Bootstrap 6 und Evidenzvalidator 7 Tests. JavaScript-Syntax erfolgreich. Vorübergehend gescheiterter Erstbau: unbenutztes Feld im Clientzweig; behoben. Ein anschließender Kompatibilitätstest lief während noch unvollständiger Paketneubildung und erkannte erwartungsgemäß unterschiedliche Buildkennungen; nach vollständigem Paketbau bestehen unveränderte Prüfungen.

## Grafischer Diagnosebetrieb außerhalb der Sandbox

Drei Terminals:

```bash
bash tools/run-iwe-expansion.sh server iwe-m5-final
bash tools/run-iwe-expansion.sh client iwe-m5-final
bash tools/run-iwe-expansion.sh dashboard iwe-m5-final
```

Client startet mit Vulkan. Server verwendet Testport 26910; Adresse `127.0.0.1:26910`. Dashboard bindet standardmäßig 127.0.0.1:8080 und verwendet die Bridge **dieser** Serverroot. Authentifizierung bleibt erforderlich. Offline-Probe wird für Live-Starts deaktiviert. Ein Prefix eines eigenen `prepare`-Laufs kann ersetzt werden.

**Diese Befehle starten einen Diagnoseversuch, noch keinen freigegebenen M5B-Übergang.** WorldBounds, Randkraft und Strahlung bleiben aktiv. Kein Vorschlag, im normalen Survivalbetrieb bereits über den Rand zu laufen. Noch erforderlich sind ein synchronisiertes Bereitschafts-/Zulassungsprotokoll, vollständige Außen-LOD-Tiles samt Masken/Splats und gezielte Ersatzprüfungen für Gameplaygrenzen. Erst danach Abnahmeszenario: ohne Godmode jenseits X=2048 stehen/springen, Blockinteraktion, Rückweg/Wiederbetreten, Save/Neustart, identische Änderungen, zweiter Spieler und längerer Lauf mit Ressourcenmessung.

In dieser Sandbox: Socket-Erzeugung schlägt mit `PermissionError: Operation not permitted` fehl; `/dev/dri` fehlt. Daher keine neue Netzwerk-, Vulkan-, Kollisions-, Strahlungsfreiheits- oder Mehrspielerabnahme. Frühere vom Nutzer berichtete Live-Erfolge bleiben frühere Ergebnisse.

## Grenzen der Aussage

Getestete Außen-Höhendaten bedeuten keine sichtbare Außen-LOD. Zwei native Außenchunks beweisen keine vollständig erzeugte 512×512-Region. Es gibt keinen neuen automatischen Spielerscheduler, keine belegte Performanceverbesserung, keine unbegrenzte native Welt und keine Freigabe beliebiger Int64-Adressen. Die b9-Installation und Originalassemblies bleiben unverändert.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.
