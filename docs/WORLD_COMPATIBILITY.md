# Schutz vor nicht lesbaren Welten

Ein Spielstand, der mit einem neueren IWE-Stand gespielt wurde, kann Blöcke oder Daten enthalten, die ein älterer Stand nicht kennt.
Das Spiel selbst merkt das zu spät: Unbekannte Blöcke gehen verloren, oder der Server hängt beim Laden des Stromnetzes (`power.dat`).
IWE prüft deshalb **vor** dem Öffnen der Welt und ändert dabei nichts.

| Prüfung | Quelle | Ergebnis bei Abweichung |
|---|---|---|
| IWE-Blöcke und -Gegenstände | `blockmappings.nim`, `itemmappings.nim` des Spielstands gegen `Config/blocks.xml` und `items.xml` der installierten Mods | Start verweigert, Namen werden genannt |
| IWE-Daten | `IWE/<Welt>/features.txt`: Art und Version aller gespeicherten IWE-Daten, mit Prüfsumme | Start verweigert, Art und Version werden genannt |

Der Server beendet sich mit Code 78 und der Zeile `IWE_WORLD_START_REFUSED`; kein Gelände wird erzeugt, keine Datei geschrieben.
Dieselbe Prüfung machen Dashboard und `tools/run-selected-world.sh check|server` vor dem Start. Sie liest den installierten Stand der Welt
und schützt damit auch Welten, die noch auf einem älteren, angehefteten IWE-Stand ohne eigene Prüfung laufen. Wird ein älterer Stand ohne
diese Werkzeuge direkt gestartet, kann ihn niemand nachträglich schützen: **vor einem Wechsel auf einen neueren Stand die Welt kopieren.**

Früher hing der Prozess nach einer Ablehnung beim Weltstart, weil `Environment.Exit` in Unity auf das laufende Bild wartet. Er endet jetzt sofort.

Neue Datenarten bekommen eine Zeile in `WorldFeatures.Formats` und `files`; eine geänderte Form erhöht ihre Version. Zurückstufen und
automatisches Umwandeln gibt es nicht. Fremde Mods werden nicht beurteilt, nur Namen mit `IWE_`.

Prüfungen: `tools/test-world-features.sh`, `InfiniteWorld.Admin.Server/tests/test_save_problem.py`, im echten Server
`python3 tools/test-native-refusal.py WELT` (drei Fälle, Spielstand bleibt Byte für Byte gleich).
