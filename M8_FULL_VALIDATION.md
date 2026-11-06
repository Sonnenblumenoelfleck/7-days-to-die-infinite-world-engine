# Projektübernahme Thomas – neue Validierung 2026-11-03

Aktueller Folgestand: siehe **Release und Ingame-Grafikeinstellungen 2026-11-04**
am Ende. Die anfängliche Server-Abwesenheit ist inzwischen überholt.

**Teilmeilenstein, keine vollständige M8A–M8E-/Vulkan-Abnahme.**
Startcommit: `cf34a10` auf `main`. Die anfänglichen 239 Git-Abweichungen waren
ausschließlich Dateimodusänderungen ohne Inhaltsdiff. Sie wurden nicht
zurückgesetzt. Originalspiel, bestehende Saves und historische Artefakte wurden
nicht beschrieben oder regeneriert.

## Identifizierter Aufbau

Inventarisiert: 19 C#-Projektdateien, Solution, zusätzliche mcs-Suiten für
M7/M8/Versionen, 50 vorhandene Root-Dokumentationen und historische Artefakte.
Die angefragten M4-/Bootstrap-/M6-/M7-/M8-Dokumente sind vorhanden; vorhandene
M8_VEGETATION/HYDROLOGY/ROAD_NETWORK/SETTLEMENTS beschreiben ausdrücklich offene
Arbeit und keine vollständig aktivierten Systeme.

| Bereich | Vorhandene Implementierung |
|---|---|
| Int64-Koordinaten und Weltmodell | Core/Coordinates, IweInfiniteWorld, ClientWorldBinding |
| Regionen/Leases und Hintergrundarbeit | Server/WorldManager, Hosting/NativeRegionTracker, Generation/RegionGenerationScheduler |
| SQLite | Persistence/SqliteWorldPersistence |
| Protokoll und Multiplayerbrücke | Protocol, Bridge, Bridge.Server, Bridge.Client, RuntimeGuard |
| Native Terrainausgabe/Grenzadapter | Terrain.Experiment/CoherentTerrainMod, InfiniteNativeWorldAdapter |
| Weltbootstrap | Bootstrap und Generation/IweWorldBootstrapper |
| Terrain/Klima/Materialien | CoherentTerrain, AdvancedWorld |
| Fernsicht | ProceduralLod, LodTileCache, LodSurfaceStore, ProceduralDistantRenderer |
| Dashboard | Admin.Core, Admin.Server, Admin.Tests |

Der übernommene `artifacts/`-Baum umfasst ungefähr 21 GB mit Paketen, Analyse-IL,
Logs, Save-/SQLite-Dateien und Integrationsroots. **1832 serialisierte IntxLNK-
Verknüpfungen** verhindern unter anderem die Nutzung alter Managed-/Data-Pfade.
Keine historischen Testwelten wurden als neue Läufe verwendet. Frühere Live-
Ergebnisse zu Bewegung, Platzierung, Rejoin und Zombies bleiben übernommene
Nachweise, keine in dieser Session wiederholten Tests.

## Lokale Umgebung und tatsächlicher Ausgangszustand

Der Client unter `/mnt/SSD_Data/steamapps/common/7 Days To Die` entspricht exakt
dem geprüften `v340b10-client`-Profil. Beide gefundenen Steam-Bibliotheken
enthalten kein Appmanifest 294420; eine vollständige passende Serverinstallation
wurde nicht gefunden. Eine historische SteamCMD-Kopie existiert, wurde aber
nicht gestartet. Der vorbereitete Installer verwendet ausschließlich neue Ziele.

Der erste isolierte Build scheiterte an fehlender System.Data-Referenz im
Compiler-Setup. Mit den vorhandenen 4.7.2-Referenzassemblies bestanden Core und
die meisten Suiten. Die Versionssuite scheiterte zunächst an alten Standardpfaden
und nicht gebauten Serverpaketen; Dashboard-JS am defekten lokalen Node.
Diese tatsächlichen Anfangsfehler bleiben in den Baselinelogs erhalten.

## Neu implementiert/korrigiert

- Framework-Referenzerkennung, umgebungsbasierte Installationstests, explizite
  Server-Skips, JavaScriptCore-Fallback und sicherer Snapshot-Runner.
- Read-only Umgebungs-/Artefaktinventur und Installer für einen separaten,
  anschließend exakt geprüften Dedicated Server. **Kein Server installiert.**
- M8-Säulencache berücksichtigt jetzt die Generatorinstanz. Der kompilierte
  Adaptertest prüft Wiederverwendung, Quellenwechsel und deinstallierte Quelle.
- Native M8-Diagnose prüft alle 256 finalen Chunkoberflächen/Biom-IDs, vergleicht
  native Blöcke/Höhen mit unabhängig erzeugten LOD-Daten und erfasst zusätzlich
  Atmosphärenbiomdaten. **Nur kompiliert, nicht nativ ausgeführt.**
- Globaler deterministischer Vegetations-Ankerplaner mit getrennten Ebenen,
  Zellnachbarschaft, Mindestabständen und Biom-/Boden-/Hang-/Patchregeln.
  **Keine native Platzierung oder Änderung an gespeicherten Chunks.**
- Optionaler LOD-V2-Renderer: variable Raster, Bildfehlerabschätzung, echte
  Oberflächenklassen, Detailtextur, Profile, Uploadzeitansatz und 16-km-Planung.
  **Keine grafische Abnahme.**

Der Cachefehler ist real nachgewiesen. Er erklärt noch nicht abschließend die
beobachtete großflächige Kombination Pine Forest/Schnee. Keine UI-Farbkorrektur,
kein automatisches Umschreiben alter Chunks und keine behauptete M8A-Liveheilung.

Die bisherige profilgebundene Implementierungschecksumme ändert sich durch die
Adapterkorrektur. Alte M8-Profillocks nicht manuell anpassen: neue Tests benötigen
frische Roots. Eine freigegebene Bestandsweltmigration wurde nicht entwickelt.

## Neu ausgeführte Tests

Quellsnapshot: `/tmp/iwe-thomas-validation-20261103/source`.
Build-ID: **`7e39733788b66a879cbc9247`**.
Die 19 Befehle des damaligen Snapshot-Runners bestanden; anschließend bestanden
die zusätzliche Bootstrap-Pythonsuite und der kompilierte Boundary-Lifecycletest.
Der aktuelle Runner enthält diese zusätzlichen Prüfungen ebenfalls.

| Prüfung | Tatsächlicher Ausgang |
|---|---|
| Core inkl. SQLite-Prozessneustart/Kill/Rollback | 3291 Assertions bestanden |
| M5B/M6/deferred client binding | 50 / 69 / 11 Assertions bestanden; simuliert |
| Integration/Protokoll | 33 Assertions bestanden; kein Transporttest |
| M3 Regionen/Leases | 2547 Assertions bestanden; isolierte Fixtures |
| Generation/Scheduler/SQLite | 383 Assertions bestanden |
| Coherent Terrain/Klima/LOD/Cache | 55596 Assertions bestanden |
| Versionscodec und Installations-/IL-Prüfungen | 19 C#-Assertions; 7 Pythonfälle, davon **2 Serverinstallationen übersprungen** |
| Clientmods und Terrainclientmod | Gegen echte b10-Assemblies gebaut und paketiert |
| Dashboard | C#-Suite, 21 Pythonfälle und JS-Syntax bestanden |
| Bootstrap | 1538 C#-Assertions und 6 Pythonfälle bestanden |
| M8A + Vegetationsanker | 468210 Assertions; davon 395753 Planungschecks; **keine native Deko** |
| Installierte Vegetationsdefinitionen | 18 Paletteneinträge in Blocks und passenden Biomen bestätigt |
| M7/LOD V2 | 6286 Assertions insgesamt, davon 1184 V2-Checks; CPU-Daten |
| Kompilierter Renderer | Legacy/V2-Abdeckungsmaske inkl. Unload/negativer Koordinaten bestanden |
| Kompilierter M8-Adaptercache | Quellenwechsel-/Wiederverwendungstest bestanden |
| Kompilierter b10-Client-Lifecycle | 13 IL-Vertragschecks bestanden |
| Boundary-/Log-/Expansion-/Livevalidatorparser | Synthetische Tests bestanden; keine neuen Livebelege |
| Shellsyntax, Pythonkompilierung, git diff --check | Bestanden |

LOD-Benchmark für 17/33/65/129 Vertices je Kante: ungefähr
1,588 / 5,953 / 23,127 / 93,777 ms CPU je 128-Meter-Tile inklusive Materialien.
Details und Grenzen in `M7_LOD_V2.md`.

## Nicht durchgeführt / offen

| Bereich | Fehlender Nachweis oder Implementierung |
|---|---|
| M8A-Livefehler | Betroffene Spielerposition, finale Server-/Clientbiomdaten und persistierte Chunkherkunft gemeinsam prüfen |
| Native Integration | Neuer Dedicated-Server-Prozess, Chunkreload, `.7rg`-/Baum-/Fluidpersistenz |
| Vegetation | Native DecoMap, Footprints, einmaliger Commit, Fällpersistenz, Multiplayer |
| M8C | Drainagegraph, Terrainformung, Wasserzustände, Schwimmen und Simulation |
| M8D/M8E | Straßen/Brücken, Siedlungen, originale Gameplay-POIs und Händler |
| Grafik | Vulkan, Fog, Kilometerfernsicht, sichtbare Kanten und Materialqualität |
| LOD-Features | Vegetation, Wasser, Straßen, Gebäude sowie persistente Material-/Bauwerkssummaries |
| Performance | GPU-/VRAM-Messung, echte Frametimes, harter Bytehaushalt, Mehrspielerlangzeitlast |
| Kritische Regressionen live | Außenbewegung, Blockplatzierung, Rejoin, Zombies, echter Handshake und Vanilla-Kontrollwelt |

Die Agentenumgebung besitzt kein zugängliches `/dev/dri`. Headless-Daten,
Reflexion auf kompilierte Mods und erfolgreiche Kompilierung sind keine
Vulkan-Abnahme. Es wurde kein neuer nativer Spielprozess gestartet.

## Weiter bestehende Koordinatenlimits

Globale IWE-Identitäten bleiben Int64. Das aktuelle direkte native Mapping
verwendet weiterhin signed-16-bit-Chunkachsen, also Blockkoordinaten
`[-524288, 524288)` je Achse; sichere vollständige Nachbarschaften benötigen
zusätzlichen Randabstand. Ein verschiebbares Mapping ist im Core beschrieben,
aber kein vollständig nativer weltweiter Floating-Origin-/Save-Umbau. Dies ist
eine Engine-/Mappinggrenze, keine neu eingeführte Bootstrap-WorldBorder.
Native Float-Präzision und endliche Wasser-/Dekorationssysteme bleiben relevant.

## Nachweise und Reproduktion

Neue dauerhafte Logs, Inventur, lokale IL und Benchmark:
`artifacts/local/thomas-takeover-20261103/`.
Frühe gescheiterte Läufe sind getrennt von der abschließenden Regression erfasst.
Start-, Build-, Test- und Dashboardbefehle stehen vollständig mit lokalen Pfaden
in `DEVELOPMENT_SETUP_THOMAS.md`.

## Release und Ingame-Grafikeinstellungen 2026-11-04

Dieser Abschnitt ergänzt die historische Übernahmeprüfung. Der Dedicated Server
unter `/home/thomas/Projects/IWE/server-b10` ist jetzt exakt als b10 geprüft.
Die vom Nutzer bestätigte bessere Vulkan-Darstellung des bisherigen LOD V2 wird
als positiver Livebefund übernommen, nicht als Test der neuen Menüintegration.

### Implementiert

- Dauerhafter `bash tools/build-client-release.sh`: frische Quellkopie, vorhandene
  Compilerpipeline, Allowlist, Version-/Source-Build-Attribute aller DLLs/EXE,
  rekursive Modmanifeste, Dateihashes, ZIP samt externer SHA256 und Latest-Zeiger.
- Linux-Launcher mit öffentlichem Weltprofil und selbst erzeugten Bootstrapdaten;
  keine Steam-Mods-/Assembly-/Save-Installation. Reuse prüft Build und Moddateien.
- `prepare-client-release-test.sh NEW_PREFIX` baut den passenden Server aus dem
  Release-Snapshot und initialisiert neue isolierte Server-/Clientroots.
- Nativer IWE-Tab in beiden b10-Grafikfenstern, neun echte Optionen, DE/EN,
  eigener Anwenden-Button, atomare lokale Persistenz und explizite Debugpriorität.
- Laufzeitrevisionen, Jobabbruch, GPU-Ersatzplanbereitschaft, Materialumschaltung,
  Cache-/Upload-/Job-/Tilebudgets, asynchrone budgetierte Quadtreeplanung.

Grafikwerte ändern weder den Terrainalgorithmus-Hash noch den M8-Algorithmushash
(`376db485e72bbf0f7abb49d1dbec5d7f3a5f0501788f242c72d4a9ffd0e9d966`).
Der Software-Source-Build bleibt davon unabhängig eine strenge Handshakebedingung.

### Veröffentlichtes Testpaket

Source-Build **`2316442271ad742632178b49`**, IWE **0.1.0**, DLLs **0.1.0.0**,
Protokoll **1**, Ziel **V3.4.0 b10 Linux**.

```text
artifacts/releases/client/20261103T235306Z-b80c951b/
  IWE-Client-v0.1.0-b10-linux-2316442271ad742632178b49.zip
  IWE-Client-v0.1.0-b10-linux-2316442271ad742632178b49.zip.sha256
  release-231644-repro-public-world.json
```

ZIP-SHA256:
`c1deb32169656821650d148f6b0e8cbf335020b7474729bdaf6359c5d2745101`.
Der Latest-Zeiger verweist auf dieses erfolgreich geprüfte Paket. Das öffentliche
Weltprofil liegt separat; es enthält keine Serverdateien/Saves und keine Tokens.
Alle 80 aktuellen C#-Quelldateien außerhalb des generierten Build-ID-Files wurden
mit dem finalen Release-Snapshot verglichen; keine Abweichung.

### Automatisiert geprüft

- 20 Befehle der vollständigen verfügbaren Offline-Regression bestanden:
  Core/SQLite, Integration, M3, Generation, Coherent, Version/IL, Dashboard,
  Bootstrap, M8, M7, Lifecycle, Parser und installierte Dekorationsdefinitionen.
  Der zusätzliche b9-Serverinstallationstest bleibt ausdrücklich übersprungen;
  die b10-Client- und b10-Serverinstallationstests bestehen.
- M7 inklusive LOD V2: 7292 Assertions; davon 1006 Konfigurations-/Budgetchecks.
- Acht Releasechecks inklusive Auspacken, Manifesten, privatem Pfad, fremder Datei,
  beschädigter DLL und einer Stale-DLL mit absichtlich reparierten Dateihashes.
- Tatsächliche Client-DLLs aus dem finalen ZIP und separat gebaute Server-DLLs
  erzeugen/prüfen denselben Handshake mit dem realen Testweltprofil. **Codec-Test,
  kein echter Netzwerkaustausch.** Ergebnis `accepted-handshake.json`.
- Shellsyntax, Pythonkompilierung, Sourcevergleich, ZIP-Sidecar und Diffprüfung.

### Nativ offline geprüft

- Originaler b10-Dedicated Server: erfolgreiche Bootstrap-/Start-/Save-/Shutdown-
  Läufe in neuen Roots, zuletzt mit dem finalen Release-Source-Build.
- Erster Materiallauf und vollständiger Prozessneustart: je fünf Standorte mit
  256 finalen Säulen. Native Biom-IDs, finale Oberflächen und unabhängig gebaute
  1-Meter-LOD-Daten stimmen überein. Alle vier Biome sowie Erz-/Blockmarkierungen
  bestehen; die Marker werden beim Neustart wiederhergestellt. Die bestehenden
  nativen M6-RPC-/Containerproben bleiben erfolgreich.
- **Neuer Menütest im tatsächlichen b10-Client**, mit DLLs aus dem finalen ZIP:
  Grafikfenster und IWE-Tab geöffnet, fünfwertige Profile-/Sichtweitenauswahl,
  native `TryPageUp/Down`-Eingabecallbacks, Benutzerdefiniert nach Einzeländerung,
  Geometrie/Material hoch, 2048 Meter, Apply, Dateiinhalt und Wiederholung nach
  Prozessneustart. Erfolgsmarker:
  `IWE_LOD_UI_PROBE controls=9 open=true applied=true persisted=true graphicsTested=false`.

Native Menülogs liegen archiviert unter
`artifacts/validation/release-settings-20261104/ui-verified/`.
Dieser Test läuft mit Null-Grafikgerät und ist **keine sichtbare Vulkanabnahme**.
Der erste Sandboxversuch scheiterte vor Modinitialisierung an Audio-IPC; der
freigegebene isolierte Wiederholungsversuch außerhalb der Sandbox funktioniert.
Frühe Menüproben griffen vor `XUi.IsReady` zu beziehungsweise benutzten die
unvollständigen Indexänderungsfunktionen; diese Fehlversuche bleiben archiviert.
Die korrigierte Probe verwendet fertige Fenster und die echten Eingabecallbacks.

### Nicht abgeschlossen

Der gemeldete großflächige Forest/Schnee-Livefehler wurde an den nativen
Probestellen nicht reproduziert und ist nicht als behoben ausgewiesen. Für die
gezielte Prüfung fehlen noch der konkrete Standort und die Herkunft der Anzeige.
Es wurde kein kosmetischer Biompatch eingeführt.

Keine native Aktivierung des Vegetationsplaners, keine sparse persistente
Deko-Integration, keine Flüsse/Seen, keine Fluidsimulation außerhalb der Bounds,
keine Straßen/Brücken, Städte, Händler oder Gameplay-POIs. M8B–M8E bleiben offen.

Keine neue echte Multiplayer-, Rejoin-/Zombie-Liveprüfung des ZIP, keine sichtbare
Prüfung des neuen Grafik-Tabs im Vulkanclient, keine GPU-/VRAM-/Frametimemessung,
keine Vulkan-Runtime-Qualitätswechselabnahme und keine neue Vanilla-Kontrollwelt.
Die vorhandenen Weltgrenzen-/Handshake-/Persistenzpfade wurden nicht ersetzt;
die Core- und nativen Persistenzregressionen bestehen. Native Int16-Mappinggrenzen
und die in `M7_LOD_V2.md` beschriebenen Übergangs-/Summarygrenzen bleiben erhalten.

### Konkrete Live-Reproduktion des passenden Paars

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine/artifacts/releases/client/20261103T235306Z-b80c951b/source
export CLIENT_DIR='/mnt/SSD_Data/steamapps/common/7 Days To Die'
export SERVER_DIR='/home/thomas/Projects/IWE/server-b10'
# Auf dem eigentlichen Host prüfen; eine leere Sandboxabfrage beweist keine freien Ports:
ss -ltnup
# Getrennte Terminals, Portbelegung vorher prüfen:
bash tools/run-iwe-m8.sh server release-231644-repro
bash tools/run-iwe-m8.sh client release-231644-repro
# Im selben Snapshot einmal eigenes Dashboardpasswort setzen, danach starten:
bash tools/start-dashboard.sh --set-password
bash tools/run-iwe-m8.sh dashboard release-231644-repro
```

Die Serverkonfiguration verwendet 26910; die tatsächlich kopierte Dashboard-
Konfiguration 8081. 8080 wird nicht verwendet und nicht als frei angenommen.
Keine automatische Verbindung oder Spieler-Liveabnahme durch die obigen
Headless-Tests. Im Grafikmenü während der Sitzung LOD aus/ein, Profile,
1–16-km-Sichtweiten, Materialien und Budgets prüfen; native Chunks und Position
müssen unverändert bleiben. Außerdem Rejoin/Platzierung/Fällpersistenz erst
nach Implementierung der betreffenden Systeme gesondert abnehmen.


## Playable Preview 1 – neue Nachweise vom 2026-11-04

Abschließender Source-Build: `3534662170027ab2a033ed67`.
Nachweisübersicht: `artifacts/validation/playable-preview-20261104/SUMMARY.json`.
Vorhandene frühere Live-/Testnachweise werden hier nicht als neue Abnahme gezählt.

### Implementiert

- Lokale, idempotente Terrain-Summaries statt globaler Streaminginvalidierung;
  sofortige Präsentation erster fertiger LOD-Tiles; echter Daten-/Meshneubau
  bei Geometrieänderung und getrennte Geometrieobergrenzen.
- Gemeinsame finale Höhen und M8-Material-/Biomdaten für Weltmodell,
  native Generierung, Regionpläne, Bootstrap und LOD.
- Gespeicherte native Säulenbiome bestimmen den IWE-Atmosphärenkanal.
- Optionaler nativer Vegetationsdekorator, acht Modellblockdefinitionen mit
  originalen b10-Assets, vertikale native Mehrblockkinder und Reservierungen.
- Optionale native Asphaltkorridore, Feldwegabzweige und einfache Holzhütten.
- Release-Allowlist inklusive neuer Blockdefinitionen; Profilweitergabe an
  den unabhängigen Client-Installer; neue Start-/Abnahmeskripte.
- Buildidentität ignoriert generierte Python-Caches. Reale Quelländerungen
  bleiben Bestandteil des Source-Builds; neuer separater Regressionstest.

### Automatisiert bestanden

20 Teilaufrufe der vorhandenen isolierten Regressionssuite, keine Fehler.
Darunter Core 3291 Assertions, M7 7302 Assertions einschließlich 1006
Grafikkonfigurationsprüfungen und M8 468391 Assertions. Hinzu kommen drei
gezielte Source-Identity-Prüfungen; künftige `local-regression.py`-Läufe
integrieren sie als zusätzlichen 21. Teilaufruf.

Acht ZIP-/Hash-/Allowlist-/Manipulations-/Assemblyherkunftsprüfungen bestehen.
Das ausgepackte öffentliche Release hat mit seinem Weltprofil einen neuen
Client unter `/tmp/iwe-playable-public-client-01` erfolgreich vorbereitet.
Die originale Steam-Installation diente dabei nur als Quelle.

### Nativ offline bestanden

Echter Dedicated b10, abschließende neue Root:
`artifacts/releases/client/20261104T011448Z-c0de819b/source/artifacts/integration/playable-preview-final-01-server`.

- `preview-first`: sechs entfernte Standorte, 1536 finale native Säulen
  gegen unabhängig aufgebaute LOD-Arrays; native Vegetationswurzeln und
  Kindreferenzen; Entfernen per nativen Block-RPCs; Asphalt und Hüttenboden/-dach.
- `regressions-first`: M6 an vier Standorten, M8 an fünf Standorten und
  sechs Vorschau-Standorte; gefällte Wurzeln bleiben nach Neustart entfernt.
- `regressions-verified`: vier M6-Blockmarker und Container-TileEntities
  wiederhergestellt; fünf M8-Standorte mit 1280 finalen native/LOD-
  Säulenvergleichen, Schichten und partiellem Reset; sechs Vorschau-Standorte
  erneut erfolgreich. Unabhängige Testmod bestätigt bei vier gefällten
  Bäumen **alle** nativen Wurzel-/Kindpositionen als Luft nach Reload.
- Neue Atmosphärenaudits zeigen native/Atmosphären-IDs Schnee 1/1,
  Ödland 8/8, Wald 3/3, Wüste 5/5; Oberflächenblöcke stimmen mit dem
  jeweiligen Sampler und den LOD-Materialarrays überein.
- Alle genannten erfolgreichen Serverläufe beenden ihre Sessions sauber.
  Der letzte geprüfte Lauf hat keine IWE-Fehler.

Echter b10-Client, Nullgrafikmodus: `ui-first` und `ui-restart` öffnen den
nativen IWE-Grafiktab, betätigen native Auswahl-/Apply-Callbacks und prüfen
neun Controls samt gespeicherter Konfiguration über einen Prozessneustart.
Der bekannte Introvideo-Fehler im Nullgrafikmodus ist keine Vulkanprüfung.

Die neue Zusatztestmod hatte zunächst einen Lifecyclefehler vor fertigem
Chunkcache. `regressions-restart` ist deshalb **fehlgeschlagen** und bleibt
als solcher erhalten. Der korrigierte Helfer wartet auf `GameStartDone`;
`regressions-verified` besteht. Ein früher Vorschau-Bootstrap scheiterte an
`treeDeadPineLeaf` ohne Modell; die Palette verwendet jetzt echten
`treeBurntMaple02`, und eine neue Assetprüfung deckt diesen Fall ab.
Historische und fehlgeschlagene Roots/Logs wurden nicht gelöscht.

### Nicht neu abgenommen / verbleibend

Keine neue Vulkan-Spielwelt- oder echte Multiplayer-Abnahme. Insbesondere
Join-LOD, sichtbarer Low/Medium/High-Unterschied, Meshübergänge, sichtbare
Baummodelle, echte Fäll-/Lootinteraktion, Fahrzeugfahrten, Zombies und Rejoin
müssen live geprüft werden. Native Blockdaten/Proben ersetzen diese Abnahme
nicht. Auch eine neue native Vanilla-Kontrollwelt ist hier nicht belegt.
Hydrologie, Brücken, registrierte originale POIs mit Loot/Sleeper/Quests,
Händler, Siedlungen, Fernvegetation und Gebäude-LOD bleiben offen.

Start- und Abnahmebefehle: [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).
Der Validator `tools/validate-playable-preview.py` verlangt erste und
Neustartnachweise samt sauberem Shutdown, vier wiederhergestellte native
M6-Container und die unabhängige Kindblockprüfung.


## Playable Preview 2 – 2026-11-04

Preview 2 wird gesondert in M8_PLAYABLE_PREVIEW_2.md dokumentiert: 21 Regressionsteilaufrufe; native DamageBlock-HP-, Reparatur-, Zerstörungs- und Neustarttests an vier Standorten; vier Baumtypen über DamageBlock; echte Unity-Nahtvertices; HUD-Konfigurations-/Hotkey-/JSON-Proben und bestätigter OpenGL-Prozess. Kein erfolgreicher Multiplayer-Handshake oder normaler Mausangriff belegt: Die persönliche EULA-Bestätigung ist in der frischen Clientroot noch offen.


## Playable Preview 3

PP3 adds original prefab terrain-summary and pad-priority regressions, native original-prefab registration/finder checks, render-input diagnostics and an explicit original-POI DamageBlock/restart probe. Failed native rounds are preserved; see M8_PLAYABLE_PREVIEW_3.md for actual final results.

PP3 native milestone passed: 21 regression commands, b10 generation/restart, native original-POI position finder and POI/tree DamageBlock API persistence. Matching headless UI/mesh tests passed. Clean live pair `pp3-live-01` is prepared. No pixel or multiplayer acceptance; loot-bearing POIs and extended registry integration remain open. Evidence: `artifacts/validation/playable-preview-3-20261105T223424Z/SUMMARY.json`.

## PP4 acceptance categories

See [M8_PLAYABLE_PREVIEW_4.md](M8_PLAYABLE_PREVIEW_4.md). Distinguish pure planner/wire/index tests, actual native asset audits, native server block/storage API tests, synthetic client shader-input tests, visible renderer checks and true multiplayer. New scripts never infer visible acceptance from `World.GetPOIAtPosition` or a server-only finder result.

PP4 final dated evidence: `artifacts/validation/playable-preview-4-20261106-f4d3d199/`. Final build `eecd174626c021365c33abc4`: visible native finder with 36 POIs and native tier 1/2 entry UI verified in an actual OpenGL multiplayer client. See `M8_PLAYABLE_PREVIEW_4.md` for source-build distinctions, successful native persistence tests and remaining color/Vulkan/loot-interaction/sleeper/quest limitations. This is a partial acceptance.
