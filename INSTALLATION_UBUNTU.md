# Ubuntu-Installation und Tests – V3.4.0 b9

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


Die Installation `~/7dtd-development/server` war bereits vorhanden und wurde nicht erneut installiert oder aktualisiert. SteamCMD liegt unter `/usr/games/steamcmd`. Das lokale Appmanifest bestätigt App **294420**, Beta `v3.4.0`, Build `26237934`; Assemblies und echtes Startlog bestätigen **V3.4.0 b9**. Die aktuelle Verfügbarkeit des Remote-Beta-Branches wurde nicht abgefragt, weil keine Installation nötig war und die Umgebung DNS-/Socketzugriffe sperrt.

## Falls die Installation auf einem anderen Ubuntu-Rechner fehlt

Keine pauschale Installation des aktuellen öffentlichen Branches ausführen. Zuerst mit einem bereits installierten offiziellen SteamCMD den App-/Branchstatus abrufen, etwa:

```bash
mkdir -p "$HOME/7dtd-development/server" "$HOME/7dtd-development/test-environment"
steamcmd +login anonymous +app_info_update 1 +app_info_print 294420 +quit
```

Nur wenn der ausgegebene Branch `v3.4.0` verfügbar ist und zur gewünschten Version gehört:

```bash
steamcmd +force_install_dir "$HOME/7dtd-development/server" \
  +login anonymous +app_update 294420 -beta v3.4.0 validate +quit
```

Diese Installationsbefehle wurden hier nicht ausgeführt. `v3.4.0` allein garantiert nicht dauerhaft Build b9: Nach Installation zwingend Metadaten prüfen und anschließend das echte Versionslog kontrollieren. Wenn der Branch verschwunden, geschützt oder auf einen anderen Build geändert ist, stoppen und die korrekte Distribution beschaffen; nicht stillschweigend `public` verwenden. SteamCMD und gegebenenfalls dessen 32-Bit-Laufzeit müssen über die offiziellen Ubuntu-/Valve-Installationswege verfügbar sein. Das Projekt führt kein `sudo`, keine Paketinstallation und keine systemweite Änderung aus.

## Werkzeuge und native Bibliotheken

Hier vorhanden: System-Mono 6.14.1, regulärer C#-Compiler 6.13.0.0 aus Proton, Framework-4.7.2-Referenzassemblies, Mono.Data.Sqlite und `libsqlite3.so.0`. Kein dotnet SDK, MSBuild, mcs/csc im PATH. Bash-Skripte finden den regulären Proton-Compiler; alternativ `MCS_PATH`, `FRAMEWORK_REFERENCE_DIR`, `SQLITE_PROVIDER_DLL` setzen. Die Bridge wird ausschließlich gegen die tatsächlichen jeweiligen Spiel-/Unity-/netstandard-/Mono-Referenzen gebaut. Mit Framework-Referenzen allein scheitert sie an der netstandard-2.1-/ReadOnlySpan-Grenze.

`ldd` auf Serverexecutable und UnityPlayer fand alle direkt benötigten Bibliotheken. Das Spiel lädt weitere Bibliotheken dynamisch; vorhandene ldd-Auflösung beweist keine Backend-/Grafikfunktion. Native SQLite wurde im echten Unity-Serverprozess erfolgreich verwendet. Windows-Dedicated-Server bleiben ungetestet.

## Build und Profilprüfung

Im bestehenden Repository:

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
SERVER_DIR="$HOME/7dtd-development/server" \
CLIENT_DIR="$HOME/.steam/debian-installation/steamapps/common/7 Days To Die" \
  bash tools/build-mods.sh
```

Die Skripte verändern keine installierten Assemblies. Der Build erstellt getrennte Pakete unter `artifacts/mods/server/InfiniteWorldEngine` und `artifacts/mods/client/InfiniteWorldEngine` samt SHA256SUMS. Die Befehle sind wiederholbar; byteidentische Ausgabe des Mono-Compilers ist nicht nachgewiesen. SDK-Projekte sind vorhanden, ihr MSBuild-Build wurde nicht ausgeführt. Bei Verwendung eines SDK müssen `GameManagedDirectory` und `SqliteProviderPath` für die jeweils getrennte Client-/Server-Ausgabe gesetzt werden.

## Separate Server-Testumgebung

```bash
bash tools/stage-test-runtime.sh "$HOME/7dtd-development/server" artifacts/integration/my-test
bash tools/install-mod.sh server artifacts/integration/my-test/runtime
bash tools/run-server-test.sh artifacts/integration/my-test first offline
bash tools/run-server-test.sh artifacts/integration/my-test second offline
```

Staging erstellt eigene Executable-/Konfigurationsdateien, Mods, HOME-/XDG-/UserData-Pfade und eigene Kopien der Navezgane-/Empty-/Playtesting-Weltvorlagen. Große unveränderte Engine-/Assetdateien werden verlinkt. Kein produktiver Save wird kopiert oder geöffnet. Tests sind nur innerhalb markierter `artifacts/integration/`-Verzeichnisse zulässig. Für einen Baseline-Start zuerst eine zweite frische Stagingumgebung erzeugen und **kein** IWE-Paket installieren.

`offline` schaltet explizit auf die verifizierte lokale Plattform und deaktiviert die Netzwerktransporte. Der ursprüngliche Informationssocket kann trotzdem mit Access denied fehlschlagen. Das Ergebnis ist ausschließlich ein Offline-Lifecycle-Test. `normal` verwendet wieder die ursprüngliche Plattformkonfiguration; hier scheitert dieser Start am EOS-/Socketzugriff.

Bei IWE fordert ein nur für markierte Testverzeichnisse aktivierter Zehn-Sekunden-Timer nach Weltstart den nativen Shutdown an. Ohne Mod beendet das Baseline-Skript den Prozess nach erkanntem Start per SIGINT; das ist nur ein Startnachweis. Timeout-/Signalbeendigungen modifizierter Läufe zählen nicht als erfolgreicher Shutdown. Logs und maschinenlesbare Resultate liegen im jeweiligen `logs/`-Verzeichnis.

## Clientprobe und echte Verbindung

```bash
bash tools/stage-client-test.sh \
  "$HOME/.steam/debian-installation/steamapps/common/7 Days To Die" \
  artifacts/integration/my-client
bash tools/install-mod.sh client artifacts/integration/my-client/runtime
bash tools/run-client-probe.sh artifacts/integration/my-client
```

Das ist ausschließlich eine Headless-Ladeprobe. Kein Vulkan- oder Verbindungstest. Für eine echte Sitzung sind GPU-/Displayzugriff, lokale TCP-/UDP-Sockets und gegebenenfalls die originalen Plattform-Backends erforderlich. EAC-Kompatibilität wird nicht vorausgesetzt; die Testläufe schalten EAC ausdrücklich aus.

## Installation in einer eigenen Entwicklungsinstallation

`bash tools/install-mod.sh server /absoluter/serverpfad` beziehungsweise `client /absoluter/clientpfad` prüft Profil und Paketmanifest und kopiert danach nach `Mods/InfiniteWorldEngine`. Das Skript überschreibt keine vorhandene IWE-Mod. Vor einem Update den Server/Client beenden und das alte Verzeichnis **außerhalb von Mods** sichern, damit der Loader keine zweite Kopie lädt. Nicht beide Paketrollen gemeinsam installieren. Der Defaultbetrieb besitzt keinen automatischen Shutdown-Timer.

SQLite-Backups nur nach sauberem Stop beziehungsweise mit einem geeigneten SQLite-Backupverfahren sichern; die Hauptdatei einer laufenden WAL-Datenbank allein ist kein vollständiges Backup. Installations-/Savetargets außerhalb des aktuellen Workspace können in einer eingeschränkten Agentenumgebung nicht beschreibbar sein; deshalb wurden alle tatsächlichen Tests hier im Repository durchgeführt.

## Aktueller Meilenstein 3

Zusätzlich `bash tools/test-milestone3.sh` ausführen. Die neuen Pakete enthalten eine native Snapshot-/Regionsverknüpfung, aber keine Grenzpatches. Für positive/negative Live-Sitzungen die frischen Staging- und Startskripte aus MILESTONE_3_VALIDATION.md benutzen; bestehende Multiplayer-Saves nicht überlagern. Die historischen externen Logs bestätigen einen OpenGL-Multiplayerlauf, nicht Vulkan in derselben Sitzung.

## Versionsbezogene Vorbereitung

Für die aktuelle b10-Portierung die Schritte in `B10_MIGRATION.md` verwenden. `prepare-b10-server.sh` beschafft ausschließlich eine neue Installation und gibt unbekannte Assemblies nicht automatisch frei. `b10-live-test.sh` bündelt Vorbereitung, Server-, Vulkan-Client- und Dashboardstart. Die neue Installation `server-b10` und die vorbereiteten `b10-coherent-{server,client}`-Testroots verwenden b10; die alte b9-Installation bleibt Referenz.
