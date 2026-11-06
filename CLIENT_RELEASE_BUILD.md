# Reproduzierbarer Client-Release-Build

```bash
bash tools/build-client-release.sh
```

Der Befehl lädt `config/local.env`, prüft den realen b10-Client und baut in
einem neuen Quellsnapshot unter `artifacts/releases/client/ZEIT-ID/source`.
Die bestehenden `build-mods.sh` und `build-terrain-experiment.sh` kompilieren
die DLLs. Historische Artefakte werden nicht als Buildinputs verwendet und
nicht überschrieben. Die Originalinstallation wird nur gelesen.

Ausgabe: ein neuer Stagingordner, ZIP und `.zip.sha256`. `latest.json` zeigt auf
das zuletzt erfolgreich geprüfte ZIP. Die IWE-Version stammt aus ModInfo und
dem bestehenden Versionsvertrag (aktuell 0.1.0); die DLL-Version ist 0.1.0.0.
Commit, Dirty-Status, UTC-Zeit, Protokoll 1, Source-Build, b10-Profil sowie
Generator-/Rendererinformationen stehen in `RELEASE.json`.

Jede neue DLL/EXE trägt zusätzlich `AssemblyMetadata("IWE.SourceBuild", ID)`.
Die Prüfung vergleicht dieses Attribut und die tatsächliche Assemblyversion
mit dem Manifest. Dadurch reicht das Neuberechnen von Dateihashes nicht aus,
um eine veraltete DLL in ein neues Release einzuschleusen.

Die Allowlist in `tools/client_release.py` enthält ausschließlich:

- `Mods/InfiniteWorldEngine`: Core, Protocol, Bridge, Bridge.Client und Manifeste.
- `Mods/ZZ_InfiniteWorldTerrain`: Generation, Terrainclient, Grafik-XML,
  Lokalisierung und Manifeste.
- Öffentliche Installation, Releasemetadaten, Hashliste, isolierten Launcher
  und den verwalteten Client-Bootstraphelper.

Nicht enthalten sind Originalassemblies, Harmony, Server-DLLs, SQLite-Provider,
Welt-/Save-Dateien, Logs, lokale Konfiguration, Tokens oder Dashboarddateien.
Debugsymbole werden nicht verteilt. Ein Pfadscanner prüft UTF-8- und UTF-16-
Inhalte auf private Entwicklungspräfixe. Datei- und rekursive Modmanifeste werden
kontrolliert. Manipulations-, Auspack-, Datenschutz- und Stale-DLL-Tests gehören
zum Buildbefehl. Ein fehlgeschlagener Lauf setzt den Latest-Zeiger nicht weiter.

## Plattform und Installation

Implementiert ist ausschließlich `--platform linux`. Eine Windowsoption wird
nicht angeboten. Die eigenen Laufzeit-DLLs sind verwaltet; daraus folgt keine
Abnahme der plattformabhängigen Unity-, Harmony-, Dateisystem- oder Grafikseite.
Der Launcher benötigt Python 3, Mono und das originale b10-Harmony aus dem Spiel.
Ein automatisches Installieren in Steam-Mods oder `--install-local` gibt es nicht.
Stattdessen erzeugt der mitgelieferte Launcher ausschließlich unabhängige Roots.

Installation und EAC-Regeln: `CLIENT_INSTALLATION.md`.

## Kompatibler Server und öffentliches Weltprofil

Server und Client benötigen denselben Source-Build, dieselbe Protokollversion
und dasselbe Generatorprofil. Die bestehenden strengen Handshake-/RuntimeGuard-
Prüfungen bleiben erhalten. Der Release-Build installiert keine Servermods.
Ein Serverbetreiber baut die Serverpakete aus demselben Snapshot separat und
installiert sie nach seinem üblichen kontrollierten Verfahren.

Das öffentliche Profil lässt sich aus einem markierten Serverroot exportieren:

```bash
python3 tools/export-client-world-profile.py "$SERVER_TEST_ROOT" public-world.json
```

Es werden ausschließlich die vier öffentlichen Welt-/Generator-/Modusmarker
und die Paketidentität exportiert. Das Ziel muss neu sein. Kein `.7rg`, Player-
Save, Serverconfig, Token, Log oder absoluter Serverpfad wird übernommen.
Der Launcher erzeugt daraus seine eigenen deterministischen Bootstrapraster.
Profile dürfen nicht von Hand auf eine andere Build-ID umgeschrieben werden.

## Prüfungen

```bash
python3 tools/client_release.py validate "$CLIENT_ZIP"
python3 tools/test-client-release.py "$CLIENT_ZIP"
```

Die Codec-Prüfung verwendet getrennt kompilierte Prüfer gegen echte Server-
und aus dem ZIP entpackte Clientbibliotheken (`tools/VerifyReleaseHandshake.cs`).
Sie ist kein Netzwerk- oder Rejoin-Test. Echte Beitritte mit dem konkreten ZIP
müssen zusätzlich im passenden Server-/Vulkanclient geprüft werden.

## Passendes natives Testpaar reproduzieren

Nach einem erfolgreichen Release-Build:

```bash
bash tools/prepare-client-release-test.sh NEW_PREFIX
```

Der Wrapper baut ausschließlich die Serverrolle im zugehörigen Release-Snapshot,
prüft dieselbe Source-Build-ID und verwendet dann die bestehende M8-Bootstrap-
pipeline für neue Server-/Clientroots. Er startet dabei den Server offline zur
Weltinitialisierung und beendet ihn wieder. Bestehende Präfixe werden abgelehnt.
Am Ende werden der passende Snapshot und das öffentliche Weltprofil ausgegeben.
Die Originalinstallation und produktive Saves bleiben unverändert.


## Playable Preview 1 – 2026-11-04

Das Client-Allowlist-Paket enthält jetzt zusätzlich `Config/blocks.xml` mit acht mod-eigenen nativen Vegetationsmodellen. `bash tools/run-client-release-test.sh ROLE PREFIX` startet ein vorbereitetes passendes Releasepaar; der öffentliche Weltprofil-Launcher übernimmt die Vorschaukennung. Siehe [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).


## Playable Preview 2 – 2026-11-04

Preview 2 erhält den Quellbuild- und RuntimeGuard-Pfad. Der Launcher akzeptiert OpenGL/Vulkan; das ZIP enthält HUD und neue Diagnostik. `tools/refresh-client-release-docs.py` erstellt bei Bedarf eine **zusätzliche** Dokumentationsrevision aus unveränderten Binärdateien und erhält das ursprüngliche ZIP. Siehe M8_PLAYABLE_PREVIEW_2.md.


## Playable Preview 3

PP3 keeps build-client-release.sh and the isolated renderer-selectable launcher. Use IWE_WORLD_FEATURES=1 with prepare-client-release-test.sh and a new prefix; show-preview3-plans.sh emits actual original-POI coordinates. The original prefab is supplied by the installed b10 game, not distributed in the ZIP. See M8_PLAYABLE_PREVIEW_3.md.

## Preview 4 development pairing

The release command remains `bash tools/build-client-release.sh`. A new immutable source build must be paired with its own server using `IWE_WORLD_FEATURES=1 IWE_CITY_DENSITY=100 bash tools/prepare-client-release-test.sh NEW_PREFIX`. This explicitly enables the PP4 development city profile; never reuse an older world. Use `bash tools/show-preview4-plans.sh NEW_PREFIX` for actual town/POI coordinates. Detailed limitations and evidence: [M8_PLAYABLE_PREVIEW_4.md](M8_PLAYABLE_PREVIEW_4.md).

Final PP4 prepared pair: `pp4-live-04`; source `eecd174626c021365c33abc4`. The current ZIP is identified by `artifacts/releases/client/latest.json`; its source folder also contains the matching server build and `pp4-live-04-public-world.json`. Actual OpenGL finder and tier-1/tier-2 entry UI were verified. Documentation-only ZIP revisions retain the same binary identity and prepared roots.

### PP5 shader build prerequisite

The existing Mono/Bash build now creates a small private b10 terrain shader bundle
from the verified installed client bundle. It ships shader objects only, not
original texture arrays. Set `IWE_ASSET_PYTHON` to a Python executable with UnityPy
and LZ4; this workstation currently uses the pre-existing
`/tmp/iwe-pp4-assets-env/bin/python` environment. Original game assets remain
unchanged. `bash tools/build-client-release.sh` and fresh matching-pair preparation
remain the supported release workflow. PP5 acceptance is recorded in
`M8_PLAYABLE_PREVIEW_5.md`.

## PP6 release pinning

`tools/run-client-release-test.sh` accepts `IWE_RELEASE_ZIP=/absolute/path/to/release.zip`.
Set this before starting an older prepared pair after another release has moved
`latest.json`. The launcher checks both prepared source builds against that ZIP.
Preparation still targets the current `latest.json` and refuses existing roots.
PP6 catalog generation and native audit are described in [M8_PLAYABLE_PREVIEW_6.md](M8_PLAYABLE_PREVIEW_6.md).
