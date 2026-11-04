# M6 – dynamische Chunkinteressen

Der M6-Pfad verwendet weder einen festen Korridor noch die vollständige Bereitschaft einer starren Region. Jede Spielerposition wird identisch behandelt.

1. Globalen Chunk aus der Position berechnen, einschließlich negativer Floor-Division.
2. Interessenfenster Radius 3 erzeugen: höchstens 49 Chunks je Akteur, maximal 16 Akteure und insgesamt 1024 gewünschte Schlüssel.
3. Gemeinsame Chunks deduplizieren und Referenzen zählen. Bei Bewegung/Disconnect entfallen obsolete Interessen.
4. Nach Entfernung und grober Bewegungsrichtung priorisieren.
5. Tatsächlich vorhandene native Chunks prüfen; fehlende identitätsabbildbare Chunks über den originalen RequestChunk-Pfad anfordern.
6. Höchstens 8 zusätzliche Requests pro 250 ms. Der verifizierte native RequestChunk-Pfad dedupliziert per HashSetList unter SyncRoot. M6 prüft unter demselben Lock zusätzlich die native Queuegröße und fügt bei 128 offenen Einträgen keine weiteren Aufträge hinzu.
7. Native Identität, Dekoration und Unload-/Regenerationsflags prüfen. Erst dann Datenbereitschaft veröffentlichen.
8. Client prüft sein 5×5-Kollisionsfenster und bestätigt dieses über das bestehende, rollen-/profilgebundene Kontrollpaket. Kurzlebige Bestätigung für den inneren Bereich; lokale Kollisionsbereitschaft wird bei jeder Bewegung nochmals geprüft.

Native Erstgenerierung und Wiederherstellung erfolgen ausschließlich durch den originalen Provider und dessen RegionFileManager. Bestehende `.7rg` werden vor der Generierung gelesen. Core-Interessen erzeugen keine zweite Blockdatenbank. Native Chunkworker bleiben original; zusätzliche Engineaufrufe erfolgen in UnityUpdate bzw. im ursprünglichen Engineaufrufkontext. Netzwerkempfang stellt nur unveränderliche, begrenzte Kontrollframes bereit.

## Ressourcen und Abbruch

Core-Interessen, Peerzahl, LOD-Cache und Kontrollinbox sind begrenzt. Aktuelle Modulrequests werden pro Schlüssel zusammengeführt; Wiederholungen erfolgen frühestens nach fünf Sekunden. Alte Modulinteressen werden verworfen. Bereits in die native Queue übergebene Jobs werden **nicht** durch ungeprüfte Eingriffe abgebrochen; ein belegter Cancel-Vertrag fehlt. Die zusätzliche Queueprüfung begrenzt Modsubmissionen, ist aber keine Garantie für sämtliche Requests anderer Enginekomponenten.

Natives Entladen bleibt beim originalen Chunkmanager und dessen Spielerbeobachtern; IWE entfernt Interessen und reagiert auf tatsächliche Cacheänderungen. Eine zusätzliche native Pin-/Unload-Schnittstelle ist nicht implementiert. Die bestehenden NativeRegionTracker-Leases werden erst nach den entsprechenden nativen Beobachtungen freigegeben. Langzeitstabilität, sehr schnelles Reisen und Speicherverhalten mit vielen Spielern sind noch live zu messen.

## Bewegung und Weltgültigkeit

`WorldBoundsUpdate` wird in der aktiven M6-Welt ersetzt: keine Rückstellkraft und keine End-of-World-Meldung aus dem Bootstrap. An seine Stelle tritt der originale `canEntityMove`-Pfad mit zusätzlicher Prüfung von Zielumgebung und gültiger Clientbestätigung. Bei fehlenden Daten bleibt der Bewegungsprädikatwert false. Wie sich Schwerkraft und schnelle Reisen dabei im echten Client verhalten, bleibt Live-Abnahme; es wird kein kollisionssicheres Teleportationssystem behauptet.

`IsPositionInBounds` ist im bekannten nativen Format nicht mehr vom Raster abhängig. `InBoundsForPlayersPercent` ist für Interaktionsverbraucher eine Datenbereitschaftsantwort: auf dem Server aus tatsächlich vorhandenen Chunks, auf dem Client zusätzlich aus lokalen Kollisionsdaten. Servergeometrie benötigt keinen speziellen Spieler-Korridor oder Vollregions-Grant. Trader-, Landclaim-, Sender- und sonstige native Prüfungen bleiben erhalten.

Ein unbekanntes natives Mapping ist ein technischer Wartezustand. Globale Int64-Gültigkeit wird dadurch nicht verändert. M6C ist erst nach realem Mehrspieler-, Reconnect-, Unload/Reload- und Langzeittest abgenommen.
