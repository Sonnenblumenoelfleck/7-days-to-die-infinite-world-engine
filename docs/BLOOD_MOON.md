# Blutmond-Planer

Seite „Welt → Blutmondnacht“ im Dashboard. IWE bestimmt den **Tag** der nächsten Blutmondnacht, sonst nichts:
Warnung, roter Himmel, Horden, Dauer und Ende am Morgen bleiben die des Spiels.

| Modus | Wirkung |
|---|---|
| Vorgabe des Spiels | Standard, auch für bestehende Welten. IWE schaut nur zu und merkt sich die letzte Nacht. |
| Keine Blutmondnacht (0) | Es gibt keine. |
| Fester Abstand | alle *n* Spieltage, 1 bis 10000 |
| Zufällig | kleinster und größter Abstand in Tagen, dazu die Mindestpause in Nächten |

Der zufällige Abstand wird gleichverteilt aus `[max(kleinster Abstand, Mindestpause + 1), größter Abstand]` gezogen.
Beispiel: 4–10 Tage, 3 Nächte Pause ergibt 4 bis 10 Tage Abstand. Lassen die Werte keinen Tag übrig, lehnen Dashboard
und Server sie mit Begründung ab; Eingaben werden nie stillschweigend geändert.

## Regeln

* Gerechnet wird in Spieltagen. Pausen und ein gestoppter Server verschieben nichts.
* Neue Werte während einer Blutmondnacht warten bis zu deren Ende.
* Nach der Warnstunde (ohne Warnung: 18 Uhr) kommt durch eine Änderung keine Nacht mehr für denselben Abend hinzu.
* Ausgefallene Nächte nach einem Zeitsprung werden nicht nachgeholt; der Rhythmus läuft weiter.
* Eine von jemand anderem für heute angesetzte Nacht (Konsole, Spielereignis) findet statt. Im Zufallsmodus zählt die
  Mindestpause ab ihr. Jeder andere fremde Tag wird durch den Plan ersetzt, damit nie zwei Pläne gelten.
* Der Kalender im Dashboard zeigt die tatsächlich folgenden Tage, solange der Plan nicht geändert wird.
* Warnzeit und Zombiezahl stehen in den Servereinstellungen des Spiels. Steht die Zahl dort auf 0, weist das Dashboard darauf hin.

## Technik

`InfiniteWorld.Core/BloodMoon.cs` (Regeln, Plan, Datei), `InfiniteWorld.Terrain.Experiment/NativeMoon.cs` (einziger Eingriff:
`AIDirectorBloodMoonComponent.CalcNextDay`, dort wählt das Spiel jeden Tag), `InfiniteWorld.Bridge.Server/MoonServer.cs`.
Gespeichert wird `IWE/<Welt>/bloodmoon.txt` mit Prüfsumme und vorigem Stand: Modus, Werte, nächste und letzte Nacht, Seed und
Zustand des Zufalls. Ist die Datei beschädigt, plant das Spiel allein; sie wird nicht überschrieben, bis ein Administrator neu
speichert. Passt das Spiel nicht zur geprüften Schnittstelle, wird nur der Planer abgeschaltet (`BloodMoon`).
Aktion der Schnittstelle: `moon_configure` mit Revision; freie Befehle gibt es nicht.

## Prüfungen

`tools/test-blood-moon.sh` (Plan ohne Spiel), `tools/test-dashboard.sh`, und im echten Server
`tools/test-native-server.sh --probe moon --cycles 2`: Spieltag wird übernommen, Änderung während der Nacht, Ausschalten, fremder Tag,
25 zufällige Nächte, Neustart mitten in der Blutmondnacht. **Nicht geprüft:** Horden mit Spielern und die Anzeige im Spiel.
