# Native Chunk-/Regionsverknüpfung – V3.4.0 b9

Die neue Bridge verknüpft native **Snapshots** mit dem bestehenden World Manager. Sie übernimmt weder Erzeugung noch Versand, Speicherung oder Freigabe nativer Chunkobjekte.

## Datenfluss und Threading

Auf dem GameUpdate-Thread liest NativeWorldObserver den nativen Chunkcache unter dessen Read-Lock. Es werden nur X/Z-Werte kopiert. Alle Spieler werden über ihre verifizierten `Entity.entityId` und `GetBlockPosition()` erfasst; die bisherige Begrenzung auf acht betrifft nur Textdiagnosen, nicht die Regionszuordnung. Nach dem Unlock hält die Bridge keine Chunk-/Entity-/Unityreferenz im Snapshot. Sequence ist ein monotoner Stopwatch-Zeitstempel; die DTO-Koordinaten bleiben Int64-Werte.

NativeWorldSnapshot besitzt Kopien und schreibgeschützte Listen, lehnt doppelte Chunks/Spieler und Samples oberhalb 100000 Chunks beziehungsweise 4096 Spieler ab. NativeCoordinateCodec dokumentiert signierte 24-Bit-Schlüssel, prüft deren Bereich statt stiller Maskierungsaliasse und bietet einen separaten Int16-Overwrite-Guard. Dieser Codec ist ein getestetes IL-Modell, keine Erweiterung des ursprünglichen Paketformats.

ServerWorldSession veröffentlicht nach erfolgreichem Start den NativeRegionTracker. Der Server erfasst derzeit alle zwei Sekunden einen Snapshot. Der Client bleibt bei seinen bisherigen Zehn-Sekunden-Diagnosen und besitzt keine autoritative Regionsverwaltung. Die Übergabe hält höchstens einen laufenden Worker und den neuesten wartenden Snapshot; Zwischenzustände können zusammengefasst werden. Unity-Arbeit läuft nie im Worker.

## Regionbesitz

Chunk -> Region erfolgt mit Floor-Division durch RegionSize/ChunkSize, ohne große globale Float-Koordinaten. Spielerblöcke werden mit dem bestehenden CoordinateConverter zugeordnet. Ein Interessenbestand enthält getrennte Chunk- und Spielerzahlen. Ein gemeinsames IWE-Lease pro benötigter Region reicht aus, solange mindestens eine dieser Kategorien die Region benötigt.

Veraltete Interessen werden vor neuen Acquires freigegeben, um den begrenzten Resident-Bestand bei Bewegung wiederverwenden zu können. Der integrierte Servermanager erlaubt 64 logische residente Regionen einschließlich der zwei bisherigen Lifecycle-Fixtures. Ist die Kapazität für alle gleichzeitig benötigten Regionen zu klein, meldet die Verknüpfung einen Fehler, hält bereits erworbene Ressourcen kontrolliert und kann beim nächsten Snapshot erneut versuchen. Die originale Chunkverwaltung läuft unabhängig weiter.

Ein anderer Regionsbesitzer, etwa die vorhandenen zwei Session-Fixtures, verhindert weiterhin ein echtes IWE-Unload. Fällt ein Save aus, bleibt der Managerdatensatz erhalten; die nächste Aktualisierung kann den Release erneut versuchen. Shutdown schließt die Snapshotannahme, wartet auf den Worker, gibt alle Link-Leases frei und versucht sämtliche Link-Saves. Erst danach gibt die Session ihre bisherigen Fixtures frei und schließt den Provider. Savefehler werden nicht als Erfolg protokolliert.

Es werden **nur logische Testpayloads** unter dem bestehenden IWE-Speicherpfad verwaltet. Ein nativer Chunk wird dadurch weder nach SQLite kopiert noch als IWE-Terrain erzeugt. Native Änderungen bleiben ausschließlich im Originalsave.

## Ereignisse

WorldEvent behält seinen bisherigen Zweiargument-Konstruktor und ergänzt optionale ChunkCoordinate-, PlayerEntityId- und Sampled-Felder über einen weiteren Konstruktor. Der Tracker veröffentlicht ChunkLoaded/ChunkUnloaded und PlayerEnteredRegion/PlayerLeftRegion mit Sampled=true. Bereits bekannte Zustände erzeugen keine doppelten Übergangsereignisse.

Diese Ereignisse bezeichnen Unterschiede zwischen erfolgreich verarbeiteten Snapshots. Sie erfassen keine Chunks, die zwischen zwei Samples vollständig erschienen und verschwunden sind. Bei Überlast können weitere Zwischen-Samples entfallen. Ein Shutdown des Trackers ist kein beobachtetes natives Chunk-Unload und erzeugt dafür keine künstlichen nativen Ereignisse. Eine vollständige Callback-Instrumentierung bleibt offen; die ungeschützte native Callbackliste wird nicht neben laufenden Originalthreads verändert.

## Diagnose und Messung

- NATIVE_SAMPLE_METRIC: captureMs für den Beobachtungsaufruf inklusive DTO/Diagnose, nativeScanMs für Read-Lock-Wartezeit plus Cacheiteration.
- NATIVE_REGION_ACQUIRED/RELEASED: logische Vorbereitung beziehungsweise Release/SQLite-Zeit. Dies ist **keine** native Terrain-Generierungs-/Ladezeit.
- NATIVE_REGION_LINK: letzter angewandter Chunk-/Spieler-/Regionsbestand und Reconcilezeit.
- REGION_PLAYER_ENTER/LEAVE: Spieler-ID, Region und sampled=true.
- NATIVE_REGION_LINK_STOPPED: Worker und eigene Link-Leases beendet.

`python3 tools/summarize-native-metrics.py LOG...` berechnet Anzahl, Mittelwert, p95 und Maximum. Fehlende Messwerte bleiben null und werden nicht als 0-ms-Erfolg ausgegeben. Ein Vanilla-Vergleich oder eine Performanceverbesserung ist nicht gemessen. Für native Anforderungs-/Generierungs-/Mesh-/Versandlatenzen fehlen korrelierte Start-/Endereignisse; Snapshotabstände dürfen nicht dafür eingesetzt werden.

Native Cache-Mitgliedschaft bedeutet weder fertiges Mesh noch sichtbaren Chunk oder aktive KI-/Physiksimulation. Die Ereignisse sind deshalb als sampled markiert; Erweiterungen dürfen daraus keine native Spawn-/Physikbereitschaft ableiten. Shutdown kann bei langsamen oder fehlerhaften Datenträgern auf mehrere ausstehende Saves warten; Last-/Fehlerlatenzen sind noch zu messen.
