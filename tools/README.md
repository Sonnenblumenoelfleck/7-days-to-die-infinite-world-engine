# Lokale Werkzeuge

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](../VERSION_COMPATIBILITY.md) und [Migration](../B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


`build.sh` bevorzugt reguläres `mcs`. In dieser Umgebung fehlen .NET SDK und MSBuild. Verfügbar sind System-Mono 6.14.1 und der reguläre Mono-C#-Compiler 6.13.0.0 in der Proton-Installation. Das Skript findet dessen `mcs.exe`; alternativ lässt sich `MCS_PATH` explizit setzen. Das Skript verwendet explizite 4.7.2-Referenzassemblies. `FRAMEWORK_REFERENCE_DIR` und `SQLITE_PROVIDER_DLL` erlauben abweichende Installationspfade. Alle Projekte werden mit Warnungen als Fehler kompiliert. Keine Downloads und keine Änderungen an Compiler-, Spiel- oder Systemdateien. SDK-Build und Unity-Ausführung sind weiter offen.

Ein anfänglich untersuchter Bootstrap der System-Compilerbibliothek wurde verworfen: Diese Bibliothek war kein zuverlässiger Ersatz für den regulären Compiler. Er ist kein Bestandteil des Builds oder der Abnahme.

`assembly_inventory.py <assembly> [type-substrings ...]` liest PE-/ECMA-335-Metadaten offline ohne Reflection-Ausführung. Ausgabe enthält Hash, Referenzen, Methoden und IL-Hex zur lokalen Analyse. Der Parser ist bewusst kein vollständiger IL-Decompiler. Keine Unity-/Spiel-APIs werden aus Namensvermutungen übernommen.

`inspect_game.py <installation>` schreibt einen reproduzierbaren Clientbefund und prüft das bekannte V3.4.0-b9-Profil. Auch ein passender Befund aktiviert keine Harmony-Patches und ersetzt keinen Spieltest.

`VerifyGameMetadata.cs` ist eine unabhängige Gegenprüfung mit Mono.Cecil (hier 0.11.1 aus dem System-GAC). Mit `mcs -r:/pfad/Mono.Cecil.dll -out:artifacts/VerifyGameMetadata.exe tools/VerifyGameMetadata.cs` bauen, anschließend `mono artifacts/VerifyGameMetadata.exe /pfad/Assembly-CSharp.dll` ausführen. Es werden ausschließlich Metadaten gelesen.

## Phase-2-Werkzeuge

- `compiler-env.sh`: gemeinsamer regulärer Mono-Compiler und Frameworkreferenzen für Core/Hosting.
- `build-mods.sh`: strikte Profile, vorhandene Module, getrennte spielgebundene Server-/Clientpakete.
- `inspect_integration.py` / `compare-integration.py`: installierte Profile, konkrete Methoden-/Feldtypen, Hashinventare. Roh-IL-Fingerprints sind keine semantische Gleichheitsprüfung.
- `DumpMetadata.cs`: Mono.Cecil-Inspektion konkreter Typen; `IWE_DUMP_IL=1` zeigt IL, Typnamen mit abschließendem `*` wählen einen Präfix. Keine Spielcode-Ausführung.
- `test-integration-unit.sh`: unabhängige Session-/Codec-Prüfung; zuerst `build.sh` ausführen.
- `package_manifest.py` und `install-mod.sh`: Paketdateien prüfen, Rolle/Spielprofil prüfen und vorhandene Installationen nicht überlagern.
- `stage-test-runtime.sh`, `run-server-test.sh`: isolierte echte Serverprozesse; Offline-Modus ausdrücklich wählen.
- `stage-client-test.sh`, `run-client-probe.sh`: isolierte Headless-Ladeprobe, kein Rendering-/Verbindungsnachweis.

Die SDK-Projekte sind IDE-/Buildvorbereitung. Der tatsächlich geprüfte Modbuild ist Bash/Mono gegen die Spielreferenzen; ein SDK-Build ist mangels SDK nicht abgenommen. Die Skripte führen weder sudo noch Installation/Updates von Spiel oder Werkzeugen aus.

## Meilenstein 3

`test-milestone3.sh` prüft nach build.sh/test-integration-unit.sh die native Koordinatenmodellierung, Snapshot-/Regionsbesitzer, Fehler-/Rückstaufälle und isolierte Höhen-Fixtures. `analyze-native-world.sh` exportiert die gezielt untersuchten Methoden beider verifizierten Assemblies. DumpMetadata unterstützt dafür zusätzlich `IWE_METHODS` als kommagetrennte Methodennamen.

`analyze-multiplayer-logs.py` exportiert nur IWE-Auszüge und zusammengefasste Metadaten, keine Authentifizierungstokens aus vollständigen Logs. `summarize-native-metrics.py` berechnet Messwertstatistiken ohne erfundene Native-Ladezeiten oder Performancevergleiche. `prepare-m3-test.sh`, `run-m3-multiplayer.sh` und `validate-m3-multiplayer.py` bereiten getrennte reale Bedienertests vor. `prepare-m3-negative-client.sh` kompiliert eine ausschließlich für markierte Testdaten zugelassene negative Wire-Versionsantwort; kanonische Pakete bleiben unverändert.

Der tatsächliche Außenweltübergang ist nicht implementiert; aktuelle Grenzen stehen in WORLD_LIMITS_ANALYSIS.md. Alle neuen Skripte sind über Bash/Python aufrufbar und ändern keine produktiven Spielstände oder Originalassemblies.

## RWG-/Terrain-Werkzeuge (V3.4.0 b9)

`analyze-rwg.sh` prüft beide Profile und exportiert konkrete Metadaten/ausgewählte IL unter artifacts/analysis. `test-generation.sh` prüft die reine Planungs-/Queue-/SQLite-Schicht. `build-terrain-experiment.sh` baut das separate opt-in Paket nach build.sh/build-mods.sh. `prepare-generation-test.sh rwg|terrain NEUER_TESTROOT` erstellt ausschließlich frische Testdaten. `run-generation-test.sh TESTROOT offline LABEL [created|restored]` führt den echten Offline-Prozess und die Datenprüfung aus; `live` stellt die originale Plattformkonfiguration wieder her und startet den manuellen Netzwerkserver ohne Probe/Autoquit. `prepare-live` prüft nur diese Wiederherstellung ohne Spielstart. `validate-generation.py` prüft gespeicherte Offline-Evidenz und kennzeichnet alle A/B/C-Abschlüsse weiterhin false. Keine Skripte erweitern Weltgrenzen oder verteilen Originalassemblies. Vollständige Client-/Collider-/Übergangsabnahme steht in NATIVE_TERRAIN_INTEGRATION.md.

## Meilenstein 4A

`analyze-coherent-terrain.sh` exportiert die tatsächlichen v3.4.0-b9-Höhen-/Biome-/Bounds- und UnityDistantTerrain-Layouts/IL. `test-coherent.sh` prüft ausschließlich Daten-/Cache-/Profilverträge. `build-terrain-experiment.sh` erzeugt nun getrennte optionale Server-/Clientpakete; Standardpakete bleiben getrennt. `prepare-coherent-test.sh` und `run-coherent-test.sh` bereiten frische gleich profilierte Testroots vor, testen offline oder starten explizite Liveprozesse. `validate-coherent-test.py` trennt native Offline-Voxel-/Reset-/Persistenzdaten und Headless-Tile-Proben von den offenen Grafik-/Netzwerknachweisen. Kein Tool setzt pauschal Strahlung/Bounds außer Kraft. Anleitung und Aktivierungsparameter in MILESTONE_4A.md.

## Versionsbezogene Vorbereitung

Für die aktuelle b10-Portierung die Schritte in `../B10_MIGRATION.md` verwenden. `prepare-b10-server.sh` beschafft ausschließlich eine neue Installation und gibt unbekannte Assemblies nicht automatisch frei. `b10-live-test.sh` bündelt Vorbereitung, Server-, Vulkan-Client- und Dashboardstart. Die neue Installation `server-b10` und die vorbereiteten `b10-coherent-{server,client}`-Testroots verwenden b10; die alte b9-Installation bleibt Referenz.

## b10-Paar und Abnahme

`b10-live-test.sh check|server|client|dashboard|validate` verwendet das vorbereitete zusammenpassende b10-Paar. `prepare` ist ausschließlich für neue Testroots und erzeugt die nativen Weltcaches vor der Clientkopie. `test-b10-offline.sh NEUER_PREFIX` reproduziert den vollständigen Build-/Test-/Neustart-/IPC-Lauf; `validate-b10-offline.py SERVER_ROOT CLIENT_ROOT` prüft die vorhandenen echten Offlinebelege. Die aktuelle vollständige Reproduktion unter `b10-repro-final-{server,client}` ist erfolgreich. Vulkan und Netzwerk-Handshake bleiben echte externe Liveprüfungen; vollständige Befehle stehen in B10_MIGRATION.md.

## Eigenständige IWE-Welt (4B)

`build-world-bootstrap.sh` baut den unabhängigen Rasterbootstrapper und den Sampler-Oracle. `prepare-iwe-world.sh NEUER_PREFIX 4096 414141` erzeugt neue markierte Server-/Clientroots ohne Vanilla-Weltkopien. `run-iwe-world.sh check|server|client|dashboard` startet das vorbereitete IWE_World_001-Paar. `validate-iwe-world.py` prüft Dateien/Profil/Provenienz, `validate-iwe-evidence.py` die tatsächlichen Offlineprozessbelege. `test-iwe-world.sh NEUER_PREFIX` reproduziert den vollständigen Build-/Test-/Welt-/Neustart-/IPC-Lauf; unter `iwe-world-repro` vollständig erfolgreich. Grafik und Multiplayer werden dadurch nicht automatisch abgenommen. Details: IWE_WORLD_BOOTSTRAP.md und IWE_WORLD_GENERATION_VALIDATION.md.

## Spielversionen

- `check-game-version.sh server|client SPIELORDNER` untersucht eine Spielinstallation, ohne sie zu starten. Ablauf: [VERSION_COMPATIBILITY.md](../VERSION_COMPATIBILITY.md).
- `test-compatibility.sh` prüft die Entscheidung mit simulierten Spielupdates, ohne Spieldateien.
- `setup-local-mono.sh NEUER_ORDNER` entpackt Mono, Compiler und Mono.Cecil aus den Ubuntu-Paketen in einen Ordner, ohne Root.
- `game_compatibility.py` verbindet Startskripte und Launcher mit derselben Prüfung.
- `SignatureCrossCheck.cs` vergleicht die Methodennamen mit Mono.Cecil an einer beliebigen Assembly.

## Stabilität

- `test-stability.sh [ABSCHNITTE]` prüft Fehlerbehandlung, Dateien, Datenbank, Netzwerk, Start/Stopp (`runtime`) und abgebrochene Schreibvorgänge (`kill`).
- `test-soak.sh [SEKUNDEN] [SEED] [SPIELER]` ist der Dauerlauf mit simulierten Spielern, Fehlern und Neustarts; `test-soak.sh scale` misst die Kosten eines Serverdurchlaufs für 2 bis 64 Spieler. Beides ohne Spiel. Ergebnisse: [Zweites Stabilitätsaudit](../docs/STABILITY_AUDIT_2.md).
