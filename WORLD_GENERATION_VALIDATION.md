# Weltgenerierung: Abnahme – V3.4.0 b9

Datum: 2026-11-02. Alle neuen Spielversuche verwenden markierte, getrennte Verzeichnisse unter `artifacts/integration`. Keine installierten Originalassemblies oder produktiven Spielstände verändert. Socket/GPU-Zugriff bleibt in der Sandbox eingeschränkt. Ein nativer `ServerInformationTcpProvider.StartServer`-Socketversuch meldet weiterhin Access denied; Headless-Shaderwarnungen sind keine Renderingnachweise.

## Nachweisstufen

| Stufe | Tatsächlich nachgewiesen | Noch offen | Abschluss |
| --- | --- | --- | --- |
| A – originale RWG-Integration | Offiziell unterstützte 6144er-Welt original erzeugt, originale Assets geprüft, Core/Manager gestartet, regulär gespeichert, echter Prozessneustart, signierte Dashboarddaten | Clientbeitritt, Grafik/Terrain, Spieler-/Regionszuordnung im neuen RWG-Lauf, Multiplayeränderung | **Nein** |
| B – natives Terrain | Originale Chunkobjekte aus Provider, native Block-/Dichte-/Biome-/Höhendaten, native Anforderungen inkl. Nachbarn/Dekoration, originale `.7rg`, konkrete Mutation nach Prozessneustart wiederhergestellt | Clientübertragung/Rendering, Collider, tatsächliches Spielen, Ent-/Laden mit Spielern, gemeinsame Änderung | **Nein** |
| C – nahtloser Übergang | Deterministische Randproben, zwei benachbarte native Zielchunks über X=512 angefordert und geprüft; persistierte Mutation | Spieler läuft ohne Weltneuladen über Bereichsgrenze, Darstellung/Kollision, Mehrspieler und Neustartabnahme | **Nein** |

Die älteren sieben Multiplayerprüfungen wurden erneut an den vorhandenen Betreiberlogs ausgeführt und bestanden. Das ist eine Regression des Validators, **kein neuer RWG-/Terrain-Multiplayertest**.

## Automatisierte Tests

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/test-milestone3.sh
bash tools/test-generation.sh
bash tools/test-dashboard.sh
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
```

Ergebnisse:

- Core: **3291** Assertions, unverändert.
- Integrationsunit: **33**, unverändert.
- Meilenstein 3 / Regionsverknüpfung: **2547**, unverändert.
- Neue Generierungsplanung: **383** Assertions. Drei Ebenen gemeinsamer negativer Regionskante, Seed-/Reihenfolge-/Int64-Reproduzierbarkeit, Korridorkontinuität, überlaufsichere Distanz/Bewegungspriorität, SQLite-Reopen, Queuebudget, Prioritätsreihenfolge, zusammengefasste Doppelanfragen mit separaten Leases, Entladen, Drain sowie Fehlerweitergabe/Retry ohne Job- oder Leaseleck.
- Dashboard: bestehende **24** C#-Assertions; nun **14** Python-Testfälle inklusive zusätzlicher Messwertübernahme. Syntaxcheck der JavaScript-Oberfläche via JavaScriptCore.
- Standardserver/-client und optionales Experiment kompilieren gegen die geprüften jeweiligen Assemblies. Kein SDK/MSBuild vorhanden; dieser Buildpfad ist nicht ausgeführt.

## Originale RWG-Welt

Verzeichnis `artifacts/integration/rwg-01`:

- Eingabeseed `IWE-RWG-v340b9-20261102`, offizielle Dedicated-Größe 6144.
- Originaler Generator erzeugte **South Ximulina Valley**, `map_info.xml` nennt Version V.3.40.9 und RWG-Seed -885453814.
- Originaler `World.Seed` 576698775; dieser ist nicht derselbe Seedwert wie der RWG-Dateikopf.
- `rwg-first`: Exit 0, ungefähr 100,58 Sekunden Gesamtlauf inklusive Generierung und Testshutdown. `rwg-restart`: Exit 0, ungefähr 58,05 Sekunden Gesamtlauf. Keine daraus abgeleitete reine Generierungsdauer oder Performanceverbesserung.
- DTM je 6144² UInt16, native Biome-/Splat-/Prefab-/Spawn-/TTW-Dateien vorhanden; Dateihashes der Welt sind zwischen den untersuchten Loads gleich. Keine zweite frische Neugenerierung als Byte-Determinismusvergleich behauptet.
- Prüfprotokolle unter `logs/rwg-first-generation.json` und `logs/rwg-restart-generation.json`; Spielstart/Shutdown unter `*-result.json` und `.log`.

Reproduktion:

```bash
bash tools/prepare-generation-test.sh rwg artifacts/integration/MEINE_RWG_TESTWELT
bash tools/run-generation-test.sh artifacts/integration/MEINE_RWG_TESTWELT offline first
bash tools/run-generation-test.sh artifacts/integration/MEINE_RWG_TESTWELT offline restart
```

Live außerhalb der Sandbox:

```bash
bash tools/run-generation-test.sh artifacts/integration/MEINE_RWG_TESTWELT live
bash tools/prepare-m3-test.sh client artifacts/integration/MEIN_RWG_CLIENT
bash tools/run-m3-multiplayer.sh client artifacts/integration/MEIN_RWG_CLIENT vulkan
```

Dashboard mit `tools/start-dashboard.sh --bridge-directory ABSOLUTER_TEST_ROOT/userdata/IWE/Admin` starten (Passwort/Config wie DASHBOARD.md). Client über originale Oberfläche mit `127.0.0.1:26910` verbinden. Terrain sehen/berühren, zwei Spieler bewegen, Blockänderung dokumentieren, Server regulär stoppen und beide Clients nach Neustart denselben Zustand prüfen. Logs, Beobachtungen und Positionen aufzeichnen.

## Experimenteller nativer Adapter

Der erste Lauf `terrain-01` war **kein Persistenzerfolg**: zwei allein angeforderte Chunks blieben `NeedsDecoration`, wurden trotz SaveAll nicht gespeichert und nach Neustart neu generiert. Das ist dokumentierter Fehlerbefund, kein verschwiegener Erfolg.

Korrigierte Läufe `terrain-02` und abschließendes `terrain-final` fordern Nachbarn an und warten Dekoration ab. `terrain-final/logs/native-first.log`: `marker=created`; `native-restart.log`: **`marker=restored`**, jeweils echte Voxel-/Terrainhöhenprüfung, native Regiondateien, regulärer Shutdown, Exit 0. Mutation: Weltposition (497,40,1), von terrStone zu Luft. Beide geprüften Zielchunks gehören zu verschiedenen IWE-Regionen.

Erster finaler Füllungsburst: acht beobachtete experimentelle Befüllungen, gemessene `nativeTerrainMs` etwa **7,080–21,301 ms** je Aufruf. Das sind isolierte Befüllungszeiten auf dem nativen Worker, keine end-to-end Chunkzeiten, Tickzeiten, Netzwerk-/Renderlatenzen oder belastbare Skalierungsbenchmarks. Unterstützende Nachbarchunks können teilweise Vanilla-Terrain enthalten. Ein Snapshot mit zwölf angeforderten Chunks ist kein Nachweis zwölf vollständig getesteter spielbarer IWE-Chunks.

Signierte echte Mod-Snapshots werden vom Dashboardbackend verifiziert; `nativeSaveRequestMs` wird aus realer Logtelemetrie übernommen. Das beweist den Datenpfad, keinen Browser-/Sockettest. Bei nachträglicher Validatorausführung wird der **zuletzt veröffentlichte** signierte Snapshot des Testroots gelesen, nicht ein historischer Snapshot pro Logdatei. Die Offlineprüfung prüft den Parser an den signierten Logeinträgen, unabhängig vom mittlerweile abgelaufenen Live-Ringbuffer-Zeitfenster. Alte Messungen werden dadurch nicht als aktuelle GUI-Werte ausgegeben.

`terrain-disabled` lädt das optionale Paket ohne Aktivierungsvariable in Navezgane: normaler IWE-Weltstart/Shutdown, keine Terrain-ARMED-/READY-/Füllmarker. Normale Pakete enthalten das Experiment ohnehin nicht.

Weitere Bedingungen, vollständige Startkommandos und reale Abnahme von Rendering, Kollision, X=512-Übergang und Persistenz siehe **NATIVE_TERRAIN_INTEGRATION.md**. X=3072 bleibt ungeprüft und ungepatcht; kein Anschluss an die originale Navezgane-Randhöhe wird behauptet.

## Offene technische Aufgaben

Vollständiger nativer Height/Density/Normal-Wrapper inklusive Initialisierung, Rebuild-/Resetpfad, konsistente Biome/Wasser/Vegetation, Clientdateien/Karte/Distant Terrain, Navigation, Entladen mit mehreren Spielern sowie spätere Außenkoordinaten. Der priorisierte Plan-Scheduler ist implementiert und getestet, aber noch nicht als eigener endloser nativer ChunkProvider aktiviert. Keine Performanceverbesserung gegenüber Vanilla behauptet.

Der Live-Vorbereitungsschritt `prepare-live` wurde für beide Testroots ohne Spielstart ausgeführt; `platform.cfg` stimmt bytegenau mit der ursprünglichen Serverinstallation überein. Das ist eine Konfigurationsprüfung, kein Netzwerktest.

Auch das aktuelle Standard-Clientpaket wurde erneut im originalen Linux-Client headless geladen und regulär beendet: `artifacts/integration/generation-client/logs/client-result.json`, Exit 0, alle Loader-/Shutdownmarker. Kein Rendering-/Netzwerktest der neuen Welten.
