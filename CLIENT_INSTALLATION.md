# IWE Client – Linux-Testrelease für 7 Days to Die V3.4.0 b10

Erforderlich sind der unveränderte b10-Linuxclient, dessen originale
`Mods/0_TFP_Harmony`-Installation, Python 3 und Mono. Windows und DirectX sind
nicht abgenommen. Harmony und Originalassemblies werden nicht mitgeliefert.
EAC muss ausgeschaltet sein; die Mod patcht verwalteten Spielcode und ist mit
`SkipWithAntiCheat` gekennzeichnet. Es wird keine EAC-Kompatibilität behauptet.

1. ZIP in einen eigenen neuen Ordner entpacken und die beigefügte ZIP-Prüfsumme
   mit `sha256sum -c DATEINAME.zip.sha256` prüfen.
2. Vom Serverbetreiber das öffentliche IWE-Weltprofil beziehen. Es enthält Seed
   und Generatoridentität, keine Saves oder Zugangsdaten. Das Release muss exakt
   zum IWE-Source-Build des Servers passen, nicht nur zur Modversionsnummer.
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
