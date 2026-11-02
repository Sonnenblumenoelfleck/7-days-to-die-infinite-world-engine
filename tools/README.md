# Lokale Werkzeuge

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
