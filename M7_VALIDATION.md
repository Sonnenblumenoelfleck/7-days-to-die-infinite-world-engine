# M7 – Abnahme, Stand 2026-11-03

> Neuer Nutzer-Livebefund als Ausgangspunkt für M8: Rejoinposition außerhalb der alten Bounds, prozedurale Fernsicht, normale Außenbewegung/Kollision, Blockpersistenz und Zombieverfolgung funktionieren. Die folgenden Offline-Belege bleiben historisch getrennt; dies ersetzt keine Abnahme neuer M8-Materialien oder unbekannter entfernter Änderungen.

Ziel ausschließlich 7 Days to Die V3.4.0 b10 unter Linux. M7A-Rejoin und M7B-Vulkanrenderer sind **noch nicht im echten Multiplayer abgenommen**.

## Übernommener Livebefund

Der Nutzer bestätigt für den vorherigen M6-Build: Außenterrain sichtbar und begehbar, keine künstliche Randstrahlung, persistente Außenblockänderungen. Das ist ein Nutzer-Livebefund, kein neuer Sandboxtest. Der im vorhandenen Clientlog dokumentierte Rejoinclip `(2077.56,87.86,12.21) → (1958,87.86,12.21)` ist die konkrete M7A-Ursache.

## Reproduktion

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/build.sh
bash tools/test-m7.sh
# Neuer Name zwingend; nicht eine bestehende Welt überschreiben.
IWE_M7_FIXTURE_ROOT="$PWD/artifacts/integration/iwe-boundary-fix-20261103-server" \
  bash tools/run-iwe-m7.sh prepare iwe-m7-20261103
bash tools/run-iwe-m7.sh offline iwe-m7-20261103
```

Der Fixture-Parameter ist optional und akzeptiert nur einen markierten Testroot mit genau einer nativen Spielerdatei. Es wird eine Kopie erstellt; die vorherige Datei/Welt wird nicht verändert. Ohne vorhandenes Fixture bleibt die native Player-Save/Load-Probe offen. Der Rest der nativen M6-Proben läuft weiterhin.

Nach Vorbereitung, jeweils eigenes Terminal außerhalb von Netzwerk-/GPU-Beschränkungen:

```bash
bash tools/run-iwe-m7.sh server iwe-m7-20261103
bash tools/run-iwe-m7.sh client iwe-m7-20261103
bash tools/run-iwe-m7.sh dashboard iwe-m7-20261103
```

Vulkanclient, Port 26910, EAC deaktiviert, passende Standard-/Terrainpakete auf beiden Rollen, `IWE_PLAYER_DIAGNOSTICS=1`, `IWE_PROCEDURAL_LOD=1`, Standardradius 2048. Für 4096/8192 `IWE_LOD_RADIUS` setzen. Der Radius ist eine horizontale Planungsentfernung, kein grafischer Nachweis jeder Sichtlinie.

## Automatische Prüfungen

- M7: 5102 CPU-Assertions für Int64-/negative Planung, exakte nichtüberlappende Quadtreeabdeckung, mehrere Stufen und Radien, gleiche Generatorhöhen und Kanten, Überlaufablehnung, Cancellation, LRU, parallele Cachezugriffe, Summaryformat/-identität/-profil, Neustart, Eviction/Reload, Entfernen einer Summary, Overlay und Checksummenfehler.
- Bestehende Core-, M5B-/M6-, NativeRegionLink-, Generation-, Coherent-, Kompatibilitäts-, Admin-/Dashboard-/Sicherheits-, Bootstrap- und Boundaryprüfungen bleiben erforderlich. Keine Simulation wird als Rejoin/Rendering dargestellt.
- Optionaler nativer Profiltest verwendet echte b10-PlayerDataFile.Save/Load und die tatsächliche Harmony-Clamp. Native Block-/TileEntity-Prozessneustarts bleiben getrennt davon.
- `M7_LOD_MESH_PROBE` erstellt im echten headless Client ein Unity-Mesh mit vier Submeshes und Skirts außerhalb des Bootstraps. Das prüft die Mesh-API, **keinen GPU-Upload, keine DrawMesh-Darstellung und keine Vulkan-Fernsicht**.

## Grafische gemeinsame Abnahme – noch offen

1. Normales Survival ohne Godmode. Beim ersten Weltbeitritt `M6_WORLD_BOUND`, bestätigten Handshake und Clientbereitschaft prüfen.
2. `M7_LOD_RENDERER_READY` und laufende `M7_LOD_METRIC` prüfen. Gelände außerhalb des Bootstraps muss mindestens 2048 Blöcke um den Spieler geplant und tatsächlich sichtbar sein; Screenshots/Frametimes erfassen. Keine Regiondateien für rein entfernte, nie besuchte LODs erforderlich.
3. Zu X=2050, 3000 und 6144 gehen, jeweils Position/Heading notieren, ausloggen, erneut verbinden und vergleichen. Negative X/Z-Seiten und zwei Spieler separat prüfen. Keine Meldung zur Rücksetzung auf X=1958.
4. Auf entfernter Landschaft stehen/springen; Platzierung, Abbau und native/LOD-Übergänge prüfen. Ein sichtbares Fernmesh ist kein spielbarer Chunk.
5. Berg/Bauwerk verändern, entfernen bis natives Unload, Summaryinvalidierung prüfen; zurückkehren und Blockdaten vergleichen. Höhlen, dünne Gebäude, Wasser und noch nicht empfangene Änderungen anderer Spieler sind bekannte Grenzen der Höhen-Summary.
6. Server normal speichern, vollständig beenden, neu starten; Rejoinposition und Blockmarkierungen prüfen. Disconnect während Bereitstellung sowie native Spawn-/Bett-/Todessicherheit separat prüfen.
7. Nicht-IWE-/deaktivierte Kontrollwelt: ursprüngliche Grenzen und LOD unverändert.

Offen bleiben insbesondere Shader-/Beleuchtungsqualität, LOD-Normalen/Skirts, kurzzeitige Übergangslücken, sehr schnelles Reisen, native Respawn-Timeouts, synchronisierte Summaries für unbekannte entfernte Änderungen und echte Hardwaremessungen. M7 ist deshalb nicht als vollständig abgeschlossen oder unbegrenzte native Welt markiert.

## Tatsächlich lokal ausgeführt

Build **`da5cff8ea7fa3780db6c5473`**; frische Roots `artifacts/integration/iwe-m7-20261103-{server,client}`. Beide Standard- und Terrainrollenpakete kompiliert und installiert. `coherent-v2`-Algorithmushash unverändert.

- Alle bestehenden Regressionen erfolgreich: Core 3291, M5B 50, M6 69, Clientbindung 11, Hosting/Codec 33, NativeRegionLink 2547, Generation 383, Coherent 55596, Versionsvertrag 19, Adminprotokoll 24, Bootstrap 1538 Assertions; außerdem vorhandene Python-, Dashboard-/Auth-/CSRF-/HMAC- und kompilierte Boundaryverträge.
- M7-Datentests: **5102 Assertions**. Der zusätzlich ausgeführte kompilierte Renderer-Coveragetest prüft die tatsächlich benutzte Occlusionfunktion mit fehlender, teilweiser und vollständiger nativer Abdeckung, Native-Unload und negativen Koordinaten. Dazu wird ausschließlich ein nicht initialisiertes Testobjekt mit einer simulierten Bereitschaftsmenge benutzt; keine Unityszene, keine Kollision und keine Grafik werden simuliert oder als Erfolg behauptet.
- Originaler Dedicated Server: `bootstrap-first`, `m6-first`, `m6-restart` erfolgreich. Vier echte Block-/TileEntity-Stellen über Prozessneustart wiederhergestellt, SQLite `ok`.
- Native PlayerDataFile-Probe: je Prozess vier Außenpositionen einschließlich Orientierung per Original-Save/Load erhalten; die tatsächliche gepatchte Clamp gibt sie unverändert zurück. Keine echte Loginverbindung.
- Zusätzlicher Prozess `m7-profile-restart`: die vom vorherigen beendeten Prozess erzeugte `.ttp` wurde **innerhalb desselben isolierten Proberoots** als Eingangsfixture kopiert. Der neue Prozess lädt vor seiner ersten Schreiboperation `(-6144.000, 100.250, -3000.500)`. Inputhash und tatsächliche erste Load-Diagnose werden von `tools/validate-m7.py` geprüft. Das bestätigt native Dateipersistenz über getrennte Prozesse, nicht den gesamten Rejoinpfad.
- Echter headless Client: Unity-Meshprobe **417 Vertices / 1920 Indizes / vier Submeshes**, Außenkoordinaten, Skirts vorhanden, Standardshader gefunden, null neu erzeugte native Chunks. Client Exit 0. GPU-/Vulkandarstellung weiterhin **nicht geprüft**.
- CPU-Benchmark am Punkt (6144,-3000), drei serielle Durchläufe nach Warmup, ohne Summaries/Datei-I/O oder Unity: Radius 1024/2048/4096/8192 erzeugt 50/62/82/103 Tiles, Median 15,39/19,80/26,35/32,38 ms. Rohdaten `artifacts/analysis/m7/cpu-benchmark.txt`, Reproduktion `bash tools/benchmark-m7.sh`. Keine FPS-, GPU- oder Hardwarezielaussage und kein Vanilla-Leistungsvergleich.

`tools/validate-m7.py` schreibt `logs/m7-validation.json` mit `realRejoinTested=false`, `gpuRenderingTested=false`, `milestoneComplete=false`. Die Sandbox verweigert erneut bereits den lokalen Socketzugriff (`Operation not permitted`); `/dev/dri` fehlt. Daher keine grafische Multiplayerabnahme in dieser Umgebung.

Die zusätzliche native Dashboard-/Admin-Bridge-Regression bestand mit `IWE_M6_PROBE=1` (`logs/m7-dashboard-regression-bridge.json`): signierte Daten zur tatsächlich gestarteten Instanz, originale Adminvergabe/-entzug an einer Offline-Testidentität, Reader-Reconnect und Offline nach Shutdown. Der erste Zusatzaufruf ohne diese synthetische Interesse-Probe erreichte die vom Test erwarteten zwei aktiven Regionen nicht und lief in einen Timeout; dies wurde als Testkonfiguration korrigiert, nicht durch gelockerte Prüfungen. Keine tatsächlichen verbundenen Spieler oder deren effektive Gruppenrechte werden dadurch bestätigt.
