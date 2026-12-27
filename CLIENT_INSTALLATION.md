# IWE Client – Linux-Testrelease für 7 Days to Die V3.4.0 b10

Geprüft ist b10. Der Launcher untersucht andere Spielversionen und startet nur bei
passenden Schnittstellen. Nach einem Spielupdate einen neuen Client-Root verwenden.

Erforderlich sind der unveränderte Linuxclient, dessen originale
`Mods/0_TFP_Harmony`-Installation, Python 3 und Mono. Windows und DirectX sind
nicht abgenommen. Harmony und Originalassemblies werden nicht mitgeliefert.
EAC muss ausgeschaltet sein; die Mod patcht verwalteten Spielcode und ist mit
`SkipWithAntiCheat` gekennzeichnet. Es wird keine EAC-Kompatibilität behauptet.

1. ZIP in einen eigenen neuen Ordner entpacken und die beigefügte ZIP-Prüfsumme
   mit `sha256sum -c DATEINAME.zip.sha256` prüfen.
2. Vom Serverbetreiber das öffentliche IWE-Weltprofil beziehen. Es enthält Seed
   und Generatoridentität, keine Saves oder Zugangsdaten. Das Release muss
   denselben IWE-Build oder denselben Netzwerk- und Regelvertrag haben wie der Server.
3. Den isolierten Launcher aufrufen:

```bash
python3 launch-iwe-client.py --game "$GAME" --world-profile public-world.json --root "$NEW_CLIENT_ROOT"
```

`GAME` bezeichnet die eigene Steam-Spielinstallation. `NEW_CLIENT_ROOT` ist ein
neues, davon getrenntes Verzeichnis. Der Launcher schreibt keine Originaldateien.
Er erzeugt die unveränderten Bootstrap-Raster deterministisch aus dem öffentlichen
Profil und kopiert die beiden mitgelieferten Mods in seinen eigenen Mods-Ordner.
Die öffentlichen Raster werden erst lokal erzeugt und sind nicht Teil des ZIP.
Für spätere Starts denselben Aufruf und denselben Root benutzen. Mit
`--prepare-only` wird kein Spielprozess gestartet.

4. Im Spiel dem vom Betreiber genannten Multiplayer-Server beitreten. Kein eigenes
   Vanilla-Spiel aus diesem IWE-Testroot erstellen. Der Port stammt vom Betreiber.

Ein bloßes Kopieren der beiden Mods in produktive Steam-Mods-Verzeichnisse reicht
derzeit nicht: Die Weltintegration benötigt das passende isolierte Profil. Dafür
ist der Launcher vorgesehen. Keine fremden Save-Dateien oder Testroots übernehmen.

Das Release enthält `RELEASE.json`, Datei-/Modmanifeste und Versionsinformationen.
Bei einem Konflikt das passende neue Release und Weltprofil anfordern; keine
Profillocks ändern oder Generatorprüfungen umgehen. Der Server muss aus demselben
Quellstand gebaut sein. Logs liegen im eigenen Clientroot unter `logs/client.log`.
Logs vor dem Weitergeben auf Spielernamen, IPs und andere private Daten prüfen.

LOD V2 ist experimentell. Die grundsätzliche Verbesserung im Vulkanclient wurde
vom Nutzer bestätigt; maximale Sichtweite, alle Übergänge und die neue Options-UI
bedürfen eigener Live-Abnahme. Native Vegetation, Wasser, Straßen und POIs sind
nicht vollständig umgesetzt. Die Multiplayerfreigabe dieses konkreten ZIP muss
gesondert erfolgen; ein Codec-/Manifesttest ist kein echter Netzwerkbeweis.


## Playable Preview 1 – 2026-11-04

Optionale Vorschauwelten transportieren ihre Featurekennung im öffentlichen Weltprofil. Der beigepackte Launcher aktiviert sie automatisch. Client und Server müssen weiterhin denselben Source-Build und Weltgeneratorfingerprint besitzen. Einzelne DLLs aus unterschiedlichen Releases dürfen nicht gemischt werden.

## Playable Preview 2

Ziel bleibt V3.4.0 b10 mit deaktiviertem EAC und passendem Server-Source-Build.
Der eigenständige Launcher unterstützt `--renderer opengl` (Standard) und
`--renderer vulkan`. Die neue Weltkennung wird aus dem öffentlichen Profil gelesen.

Debug-HUD: **Ctrl+F8** ein/aus, **Ctrl+F10** Detailstufe, **Ctrl+F11** Overlays,
**Ctrl+F9** JSON-Snapshot. Einstellungen: `userdata/IWE/client-debug-hud.ini`.
Snapshots: `userdata/IWE/Diagnostics`. Serverentscheidungen ohne zuverlässige
Übertragung werden als N/A angezeigt. Keine Admin-Zugangsdaten sind enthalten.

Die frische isolierte Installation kann deinen persönlichen EULA-Dialog zeigen.
Bitte selbst lesen/bestätigen; der Launcher umgeht ihn nicht. OpenGL-Start und
native/API-Prüfungen sind belegt, eine vollständige Spielwelt-/Multiplayerabnahme
wird dadurch nicht behauptet. Die Straßen-/Gebäudeplanung ist noch sehr sparsam.


## Playable Preview 3

Neue PP3-Profile benötigen einen passenden frischen Source-Build und eine neue
Testwelt. Bestehende PP2-Saves nicht durch Ändern der Profillocks migrieren.
Die erste originale Prefab-Anbindung verwendet `remnant_oldwest_03`, ein kleines
Remnant mit Original-Tags; vollständige Häuser-, Quest- und Sleeperintegration
sind noch nicht abgenommen. Die native Materialauswahl wurde korrigiert; die
sichtbare OpenGL-/Vulkan-Farbabnahme dieses konkreten Builds steht noch aus.
Die HUD-Hotkeys und beide Rendereroptionen bleiben erhalten.

## Preview 4 test worlds

Use the server's matching client source build and exact b10 game version. Original POI assets are loaded from the installed game; the ZIP does not redistribute those assets. PP4 has a new world-generator fingerprint, so use the prepared fresh test world. Headless release validation does not certify visible color correction or difficulty UI. See [PP4 live-test instructions](M8_PLAYABLE_PREVIEW_4.md).

Preview 4 Linux acceptance: an actual OpenGL multiplayer client displayed the native POI finder and Tier-1/Tier-2 entry difficulty. Original container persistence was tested through native server APIs. Vulkan visual acceptance, full color comparisons, sleeper activation and quests remain open. The test-only screenshot/UI observers are not included in this package.

## Playable Preview 5

PP5 verwendet `cities-native-pois-preview-v5` und benötigt eine neue passende Welt.
PP4-Saves und Profillocks bleiben unverändert. Das ZIP enthält einen privaten,
auf die geprüften b10-Shader abgestimmten Terrain-Fix; Originaldateien bleiben
unverändert. OpenGL bleibt der bevorzugte Test-Renderer. Native Tests und sichtbare
Abnahme sind in `M8_PLAYABLE_PREVIEW_5.md` getrennt dokumentiert.

## Linux Vulkan startup (PP10 compatibility)

The prepared-release launcher defaults to Vulkan in a window and skips b10's
intro scene. This avoids reproduced black/fullscreen and native intro failures
on the tested RADV/XWayland system. OpenGL remains explicitly available:

```bash
bash tools/run-client-release-test.sh client pp10-vulkan-01 vulkan
bash tools/run-client-release-test.sh client pp10-vulkan-01 opengl
```

Use the matching prepared release pair; do not point old saves at mismatched mod
builds. `IWE_VULKAN_PRESENTATION=native` restores the saved presentation choice;
`fullscreen` forces fullscreen for diagnostics. Those fullscreen paths remain
unresolved on the tested machine. `IWE_VULKAN_DEVICE_INDEX` optionally selects an
explicit Unity Vulkan GPU index; none is guessed automatically. Explicit
`VK_ICD_FILENAMES`/`VK_DRIVER_FILES` paths must exist (this machine has
`/usr/share/vulkan/icd.d/radeon_icd.json`). Steam's per-game arguments are not
inherited by a separately launched executable. See
[M8_PP10_VULKAN_COMPATIBILITY.md](M8_PP10_VULKAN_COMPATIBILITY.md) for evidence and
limitations. No global driver or original Steam files are changed.

## Regulärer Spielbetrieb mit Dashboard-Weltauswahl

`run-managed-world.py` berücksichtigt bereits ohne Welt-ID die persistierte
Dashboard-Auswahl. Der bequemere Einstieg dafür ist jetzt:

```bash
bash tools/run-selected-world.sh check
bash tools/run-selected-world.sh server
bash tools/run-selected-world.sh client opengl
# Alternative:
bash tools/run-selected-world.sh client vulkan
bash tools/run-selected-world.sh dashboard
```

Zuerst im Dashboard eine Welt für den nächsten Start auswählen. Jeder Aufruf liest
`selected.json` im konfigurierten WorldStateDirectory erneut. Server und Client
verwenden das gespeicherte passende Paar und dessen zugehörigen Source-Launcher;
`latest.json` und ein fester Testprefix bestimmen die Auswahl hier nicht.
Bestehende UserData-/Save-Verzeichnisse bleiben erhalten. Es wird nichts erzeugt,
kopiert oder migriert. Die vorhandenen Identitäts-/Paketprüfungen bleiben aktiv.

Ein laufender Server wird niemals automatisch beendet oder ausgetauscht. Vor einem
Weltwechsel regulär speichern und herunterfahren. Dashboard-Port 8081 und Serverport
26910 werden auf Belegung geprüft; keine zweite Instanz wird absichtlich gestartet.
Ein bereits laufendes Dashboard weiterverwenden; um seine Monitoring-Verbindung
auf die neue Auswahl zu setzen, das Dashboard separat neu starten oder den Server
über dessen vorhandene Startfunktion starten. Der Dashboard-Launcher startet nur
die Oberfläche und keinen Spielserver.

`run-client-release-test.sh` bleibt für feste isolierte Testwelten unverändert.
Validierung: `python3 tools/test-selected-world.py` (2 Tests), außerdem erfolgreicher
`run-selected-world.sh check` gegen die aktuelle Auswahl. Kein neuer nativer oder
sichtbarer Clientstart wurde für diese Launcher-Ergänzung behauptet.

## PP11 LOD performance candidate

Der PP11-Kandidat liegt unter `artifacts/releases/client/20261115T211246Z-81f8f373/`.
Die passende isolierte Paarung heißt `pp11-lod-performance-01`.

```bash
export IWE_RELEASE_ZIP="$PWD/artifacts/releases/client/20261115T211246Z-81f8f373/IWE-Client-v0.1.0-b10-linux-3b2316107958a1661234769f.zip"
bash tools/run-client-release-test.sh server pp11-lod-performance-01
bash tools/run-client-release-test.sh client pp11-lod-performance-01 opengl windowed
# alternativ, nicht gleichzeitig mit demselben Clientprofil:
bash tools/run-client-release-test.sh client pp11-lod-performance-01 vulkan windowed
```

CPU-Generierung bietet Auto Low Impact/Balanced/Fast/Maximum sowie manuelle
Worker-Grenzen. Auto berücksichtigt Framezeit, Upload-Rückstau und Speicher.
Messwerte und Einschränkungen stehen in `M8_PLAYABLE_PREVIEW_11.md`.

`run-selected-world.sh` verwendet weiterhin das vorhandene passende Paket der
Dashboard-Auswahl. Ein PP11-Build aktualisiert diese Welt nicht automatisch.
Ein bestehender Spielstand darf nur nach Sicherung und Prüfung der unveränderten
Generator-/Profilidentität gemeinsam mit passenden Server- und Clientpaketen
übernommen werden. Keine Marker oder Spielstände einer anderen Welt kopieren.

## PP13 private Vulkan backend

Normal `vulkan` starts select AMDVLK 2024.Q4.2. OpenGL needs no additional driver.
No AMD driver or validation layer is installed system-wide. The Linux x86_64
AMDVLK library is deliberately a separate, pinned, user-supplied dependency rather
than a portable driver bundled into IWE or server Mods.

Use the exact `amdvlk-2024.Q4.2-1-x86_64.pkg.tar.zst` package (SHA256
`373b7a7100d87b00d1557dc136d4024f020a8ba51aba55ffdaf1d1cb61018c80`). The
installer checks this archive and the tested library hash, preserves its MIT
license, verifies ELF architecture and checks dynamic dependencies. It never runs
pacman or requires root. Runtime dependencies include the Vulkan loader, glibc,
libm, libz and libzstd; incompatible systems fail explicitly.

For an extracted client release, prepare with `--renderer vulkan` and optionally
`--amdvlk-archive PACKAGE` on `launch-iwe-client.py`. If the package is already in
the normal pacman cache it is found automatically. Alternatively, install once:

```bash
python3 Tools/install-private-amdvlk.py CLIENT_ROOT/runtime/IWE.Vulkan/amdvlk-2024.Q4.2-linux-x86_64 --archive PACKAGE
```

For repository launchers, provision the versioned backend store once:

```bash
python3 tools/install-private-amdvlk.py artifacts/runtime-backends/amdvlk-2024.Q4.2-linux-x86_64 --archive PACKAGE
```

Then use ordinary `client vulkan` commands, without driver or resolution flags.
The ICD contains a relative library path and works independently of working
directory. Both VK_DRIVER_FILES and VK_ICD_FILENAMES are set to that same manifest
only in the child environment, supporting current and older Vulkan loaders.
Inherited system ICD choices cannot silently restore RADV. A small device query
checks actual driver identity before starting the game; game logs and loaded
library observation provide additional evidence after startup.

Missing/corrupt runtimes fail without RADV fallback. Reinstall explicitly with
`--repair` while the affected client is stopped; the previous directory is backed
up. An explicit `client opengl` remains available. Developers may explicitly use
`IWE_VULKAN_BACKEND=radv` for a diagnostic launch; it is never saved as a graphics
preference. The normal path does not force resolution/fullscreen/VSync/FPS limits.
Unity PlayerPrefs remain authoritative; old IWE sidecars are retained as diagnostic
records, not used to overwrite the user's chosen mode.

Selected-world starts retain their matching prepared client/server Mods and saves.
The host launch policy can select this private backend without changing those
DLLs. New mod builds still require an explicit compatible runtime update: use the
stopped-pair clone workflow and verify generator identities; a normal server start
never upgrades its runtime. See the PP13 report for tested scope and limitations.

### Explicit update of an existing selected world's mod build

Backend selection in the host launchers does not replace prepared Mod DLLs.
To adopt a newer compatible mod build, save and stop the matching old server and
client first. Build the new release and matching server tools, then use:

```bash
python3 tools/clone-compatible-release-test.py OLD_RELEASE_SOURCE NEW_RELEASE_SOURCE OLD_PREFIX NEW_PREFIX
```

This refuses active source processes, incompatible generator identities and used
target names. It preserves both original roots as backups, copies the saves and
preferences, and installs matching new client/server packages into new roots.
Select the cloned runtime in the dashboard only after verifying its unchanged
world UUID/profile. Existing selections are never changed by a normal launch.
Install the private backend into the new client if it was not already present.
