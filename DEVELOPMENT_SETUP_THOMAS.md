# Entwicklungsumgebung Thomas – Übernahme 2026-11-03

Diese Datei beschreibt neue lokale Prüfungen. Ältere VALIDATION-Abschnitte und
`artifacts/integration/` bleiben historische Referenzen.

## Bestätigte Installation

- Betriebssystem: Manjaro Linux, x86-64.
- Repository: `/home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine`.
- Client: `/mnt/SSD_Data/steamapps/common/7 Days To Die`.
- Assembly: **V3.4.0 b10**, SHA256
  `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`.
- Unity: Profil/Bundle `2022.3.62f2`; neuer nativer Spielprozess nicht gestartet.
- Steam-Client-Build-ID: `26309840`, Branch `v3.4.0`.
- Dedicated Server: **keine vollständige kompatible Installation gefunden**.
  In beiden ermittelten Steam-Bibliotheken fehlt Appmanifest 294420.
- Mono/mcs 6.12.0; .NET SDK 8.0.129 und 10.0.110; Python und SQLite vorhanden.
- Frameworkreferenzen: `/usr/lib/mono/4.7.2-api`.
- SQLite-Provider: `/usr/lib/mono/4.5/Mono.Data.Sqlite.dll`.
- Harmony: im bestätigten Client unter `Mods/0_TFP_Harmony/0Harmony.dll`.
- Node startet wegen fehlender `libabsl_raw_hash_set.so.2608.0.0` nicht.
  Dashboard-Syntaxprüfung verwendet das vorhandene JavaScriptCore.
- In der Agentenumgebung fehlt `/dev/dri`. DISPLAY/Wayland-Variablen allein
  sind kein Vulkan-Nachweis.

Die inventarisierten Referenzartefakte enthalten **1832 IntxLNK-Dateien**:
serialisierte Symlinks, häufig zu nicht vorhandenen früheren Verzeichnissen.
Beispielsweise ist `runtime/7DaysToDieServer_Data/Managed` eine Datei und kein
Managed-Verzeichnis. Diese Artefakte werden weder repariert noch gestartet.

## Sichere lokale Builds und Tests

Eine zentrale Beispielkonfiguration steht in `config/local.env.example`.
Sie kann ausdrücklich gesourct werden; optional unter `config/local.env`
ablegen. Diese lokale Datei ist von Git ausgeschlossen.

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
source config/local.env.example
python3 tools/local-regression.py /tmp/iwe-thomas-check-02
```

Das Ziel muss neu sein und außerhalb des Repositorys liegen. Der Runner
kopiert Quellen ohne historische Artefakte und führt Builds und Regressionen
in dieser Kopie aus. Er startet weder Spiel noch Server. Ergebnisse liegen
unter `results.json` und den nummerierten Logs. Fehlende Serverinstallationen
werden als übersprungene Installationstests ausgewiesen, nicht als bestanden.

Der geprüfte Build dieser Übernahme liegt unter
`/tmp/iwe-thomas-validation-20261103/source/artifacts/`. `/tmp` ist nicht
dauerhaft; Logs werden zusätzlich unter
`artifacts/local/thomas-takeover-20261103/` aufbewahrt.

Weitere reproduzierbare Aufrufe:

```bash
python3 tools/audit-local-environment.py /tmp/iwe-environment-02.json \
  --client '/mnt/SSD_Data/steamapps/common/7 Days To Die'
cd /tmp/iwe-thomas-validation-20261103/source
export CLIENT_DIR='/mnt/SSD_Data/steamapps/common/7 Days To Die'
IWE_BUILD_ROLE=client bash tools/build-mods.sh
IWE_BUILD_ROLE=client bash tools/build-terrain-experiment.sh
bash tools/test-m7-coverage.sh
bash tools/test-m8.sh
bash tools/benchmark-lod-v2.sh
```

Die herkömmlichen Buildskripte schreiben weiterhin nach `artifacts/` relativ
zu ihren Quellen. Deshalb im neuen Snapshot ausführen, nicht über historischen
Paketen im ursprünglichen Repository. Die neuen Modpakete werden nicht in die
Originalinstallation kopiert.

## Dedicated Server reproduzierbar bereitstellen

`steamcmd` ist nicht im PATH. Eine historische SteamCMD-Kopie unter
`artifacts/steamcmd-home/` wurde gefunden, aber weder gestartet noch aktualisiert.
SteamCMD zunächst unabhängig bereitstellen. Anschließend kann der vorbereitete
Installer ausdrücklich aufgerufen werden:

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
source config/local.env.example
bash tools/install-dedicated-isolated.sh /tmp/iwe-dedicated-b10-thomas
```

**Nicht ausgeführt.** Der Installer lehnt vorhandene Ziele und Ziele innerhalb
des Repositorys/Clients ab. Er lädt App 294420 aus Branch `v3.4.0` und prüft
danach die exakte bereits geprüfte b10-Serverassembly. Der Branchname allein
garantiert keine Version. Ein anderer Downloadbuild wird nicht akzeptiert.
Es gibt keinen Fallback auf `public` und kein Update bestehender Installationen.

## Spiel- und Serverstart nach erfolgreicher Serverprüfung

Der nachfolgende Pfad ist ein **vorbereitetes Installationsziel**, kein bereits
bestätigter Server. Diese Schritte erst nach erfolgreichem Installer ausführen.
Vorher existiert keine vollständige neue native Testwelt für einen Spielstart.

```bash
cd /tmp/iwe-thomas-validation-20261103/source
export CLIENT_DIR='/mnt/SSD_Data/steamapps/common/7 Days To Die'
export SERVER_DIR=/tmp/iwe-dedicated-b10-thomas
python3 tools/inspect_integration.py server "$SERVER_DIR"
unset IWE_BUILD_ROLE
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/run-iwe-m8.sh prepare thomas-live-01
bash tools/run-iwe-m8.sh offline thomas-live-01
```

Für echte Multiplayer-/Vulkanprüfungen anschließend in getrennten Terminals
mit denselben Exportvariablen:

```bash
# Terminal 1, im selben Snapshot:
bash tools/run-iwe-m8.sh server thomas-live-01
# Terminal 2, im selben Snapshot:
IWE_LOD_V2=1 IWE_LOD_QUALITY=Balanced IWE_LOD_RADIUS=4096 \
  bash tools/run-iwe-m8.sh client thomas-live-01
```

Die Wrapper verwenden ausschließlich die neu markierten Roots
`artifacts/integration/thomas-live-01-{server,client}` des Snapshots.
Ein erneutes Prepare mit demselben Namen wird abgelehnt. Keine produktiven
Spielstände und keine Vanilla-Welt kopieren.

## Dashboard

Im Snapshot zunächst eigene Zugangsdaten setzen; dann nach Serverstart:

```bash
bash tools/start-dashboard.sh --set-password
bash tools/run-iwe-m8.sh dashboard thomas-live-01
```

Ohne nativen Server ist nur der klar gekennzeichnete Demobetrieb möglich:

```bash
bash tools/start-dashboard.sh --demo
```

Der Snapshot besitzt einen eigenen Dashboard-Zustand. Demoanzeigen sind kein
Nachweis einer laufenden nativen Welt.

## Noch abzunehmen

Die Liveursache der großflächigen Biom-/Materialabweichung ist noch offen.
Native Vegetationsplatzierung und Persistenz sind nicht implementiert.
LOD V2 benötigt Vulkan-, Fog-, Übergangs- und Performanceabnahme. Hydrologie,
Wasser, Straßen, Brücken, Städte, POIs und Händler bleiben offen.
Siehe `M8_FULL_VALIDATION.md` und `M7_LOD_V2.md`.

## Aktualisierung 2026-11-04

Dedicated Server jetzt bestätigt: `/home/thomas/Projects/IWE/server-b10`,
`v340b10-server`, SHA256 `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`.
`config/local.env` enthält nun tatsächliche SERVER_DIR- und CLIENT_DIR-Exports.
Die Dashboardkonfiguration verwendet **8081**; 8080 wird nicht als frei angenommen.
Neue Einstiegspunkte: `tools/build-client-release.sh` und optional
`tools/prepare-client-release-test.sh NEW_PREFIX`. Siehe `CLIENT_RELEASE_BUILD.md`.
Die grundlegende bessere Vulkan-Darstellung von LOD V2 ist vom Nutzer bestätigt;
die neu hinzugefügte Menü-/Runtimeintegration benötigt eigene Grafikabnahme.


## Playable Preview 1 – 2026-11-04

Aktuell geprüft: Client `/mnt/SSD_Data/steamapps/common/7 Days To Die`, Dedicated `/home/thomas/Projects/IWE/server-b10`, beide V3.4.0 b10. Originale Assembly-SHA256 unverändert (Client `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`, Server `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`).

Build: `bash tools/build-client-release.sh`. Frische Vorschau vorbereiten: `IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh playable-live-01`. Start jeweils mit `bash tools/run-client-release-test.sh server|client|dashboard playable-live-01` (jeweils eine Rolle statt der Alternativen angeben). Der Server ist im geprüften Testprofil auf 26910 konfiguriert. Dashboard: 8081; vorhandene Zugangsdaten im Hauptrepository sind vorhanden und werden vom neuen Startwrapper wiederverwendet. Alle Daten landen im jeweiligen Release-Snapshot unter `source/artifacts/integration/`. Details und komplette kopierbare Befehle: [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).
