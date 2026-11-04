# Architektur der kontrollierten Erweiterung

Ziel: ausschließlich geprüfte V3.4.0 b10, eigenständige 4096er-Welt, standardmäßig deaktiviert.

`WorldExpansionWindow` ist eine zusätzliche **Samplinghülle** [-3072,3072) für coherent-v2. Sie verändert weder den Generatoralgorithmus noch den unveränderlichen Bootstrap-Fingerprint. Native Höhen-/Dichte-/Biome-/Materialhooks und der begrenzte LOD-Datencache verwenden denselben Provider außerhalb ±2048. Diese Hülle ist ausdrücklich keine Zusage für geladene oder begehbare Regionen. Native Rasterdaten behalten ihren ursprünglichen Mittelpunkt, damit vorhandene Koordinaten nicht verschoben werden.

Aktivierung erfordert gleichzeitig `IWE_WORLD_EXPANSION=1`, die exakt geprüfte `.iwe-expansion`, einen markierten isolierten Testroot, eigenständige Weltidentität und b10-RuntimeGuard. `expansion-mode.lock` sperrt den Modus nach dem ersten Start; abweichende Konfiguration erfordert eine neue Welt. Die Moduskennung erweitert die vorhandene Generator-Handshakkennung. Unpassende Rollenpakete, Spielhashes und Mod-Builds werden weiterhin abgewiesen.

Der explizite Offline-Probe stellt über den **originalen** `RequestChunk`-Pfad 30 Nachbarchunks bereit und wartet auf abgeschlossene native Dekoration zweier Außenchunks. Er prüft Höhen, Biome, getrennte Chunkidentitäten, 7-Argument-Rebuild und eine native Blockmarkierung. SaveAll läuft im UnityUpdate-Callback, genau wie der bisherige isolierte Probe. Kein eigener Unity-Aufruf im Hintergrundthread; die Engine besitzt ihre ursprünglichen Worker weiter. Der zweite Prozess muss die Markierung aus `.7rg` wiederherstellen.

## Nächster Integrationsschritt

Vor M5B ist ein persistiertes Bereitschaftsprotokoll nötig: Server bestätigt Welt-ID, Profil und Region erst nach erfolgreicher nativer Bereitstellung; Client bestätigt nutzbare Chunks und lokale LOD-Daten. Erst dann darf eine gezielte Ersatzprüfung für `InBoundsForPlayersPercent`, `IsPositionInBounds` und dateibasierten Weltrand greifen. Samplingbereitschaft oder ein logischer Lease reichen dafür nicht. Normale Gameplaystrahlung muss getrennt erhalten bleiben.

Das Außen-LOD benötigt zusätzlich zur getesteten Höhenquelle ein lokales, begrenztes Terrainfenster und gültige Splat-/Masken-/Wasserquellen; Config.DataWidth einfach zu vergrößern ist unzureichend. Dieser Teil ist noch nicht implementiert.

M5C soll den bestehenden RegionGenerationScheduler mit deduplizierten nativen Anfragen verbinden. Priorität aus Entfernung und Bewegungsrichtung, gemeinsame Regionsleases mehrerer Spieler, begrenzte aktive Fenster, Abbruch veralteter Vorbereitungen und native Save/Unload-Bestätigungen gehören in diese Erweiterung. Der neue Offline-Probe ist **kein** automatischer Spielerscheduler.

## Entscheidung zu 64 Bit

**A – Native Adressen erweitern:** Für den ersten 512er-Schritt ausreichend Spielraum in Key, Chunkpayload und Overwritepaket; gezielte endliche Erweiterung bleibt die erste Wahl. Daraus folgt keine freigegebene Maximalweltgröße. Single-Physik/Entitypositionen müssen in zunehmender Entfernung gemessen werden; Key- und Paketgrenzen werden vor jeder nativen Konvertierung geprüft.

**B – Lokale Fenster:** Langfristig globale Int64-Regionsidentität mit lokalen nativen Chunk-/Entityadressen. Ein einzelner globaler Unity-Origin genügt nicht für zwei weit entfernte Spieler. Benötigt werden getrennte Simulationsinseln oder eine überprüfte Koordinatenvirtualisierung sämtlicher Physik-, KI-, Paket- und Speicherpfade. Clients können unterschiedliche Ursprünge besitzen, müssen aber Paketepoch und globale Regionsidentität kennen. Wiederverbindung/Neustart stellen globale Position und Fensterzuordnung wieder her; Entityübergänge brauchen atomaren Besitzerwechsel, gemeinsame Regionen eine eindeutige Autorität. Native `.7rg` dürfen niemals allein unter wiederverwendeten lokalen Koordinaten gespeichert werden.

Entscheidung: jetzt A begrenzt untersuchen, B als eigenes späteres Protokoll-/Simulationsprojekt. Keine globale Transform-Verschiebung und keine modulo-basierte Adressierung implementiert.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.
