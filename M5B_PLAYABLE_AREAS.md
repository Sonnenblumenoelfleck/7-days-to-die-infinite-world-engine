# M5B – begrenzte spielbare IWE-Bereiche

Das Experiment ist standardmäßig deaktiviert. Es erweitert ausschließlich die eigenständige b10-Testwelt im Korridor **X [1888,2112), Z [-64,64)**. Der Anlauf beginnt vor den ursprünglichen Grenzwirkungen. Die Weltmetadaten bleiben bei 4096 und ±2048; weder WorldBounds noch alle Strahlungswerte werden global verändert.

## Bereitschaft und Besitz

`PlayableAreaAuthority` ist ein threadgeschützter IWE-Kern ohne Unity-Abhängigkeit. Zustände: Unknown → Planned → Preparing → Ready → Playable, bei Shutdown Releasing. Ready verlangt 160 native Chunks im Rechteck X-Chunks 117..132, Z -5..4 einschließlich Nachbarsaum. Ein zweiter Vorbereitungsring umfasst maximal **216 unterschiedliche Chunks** (116..133, -6..5), damit die Dekoration des inneren Saums Nachbarn erhält. Höchstens 16 Requests pro 250 ms, höchstens drei Versuche je Schlüssel. Bei ausbleibender Fertigstellung wird keine Freigabe erzwungen. Das Requestbudget ist pro Weltstart begrenzt; nach dessen Ausschöpfung gibt es keine unbegrenzte automatische Wiederholung. Dauerhaftes Streaming über viele Unloadzyklen bleibt M5C.

Die native Prüfung kontrolliert tatsächliche X/Z-Identität, fehlende Chunks sowie laufendes Unload/Regeneration/Dekoration und NeedsDecoration. Der Server behauptet dadurch keine gerenderten Kollisionsmeshes. Die Clientseite prüft separat ein **5×5-Fenster** nativer Chunks mit `IsCollisionMeshGenerated` und die originale IsChunkAreaCollidersLoaded-Abfrage. Eine Bestätigung erlaubt höchstens das innere 3×3-Fenster, bei jeder Randabfrage nochmals auf vorhandene lokale Nachbarn geprüft. Die Freigabe einer ganzen 512er-Region wird daraus nicht abgeleitet: beispielsweise besitzt Region (4,0) bei vollständigem innerem Rechteck nur 25 von 1024 geprüften Chunks.

Die Freigabe hängt außerdem an einer erfolgreich initialisierten IWE-Sitzung einschließlich geprüfter SQLite-Weltidentität. Fehler aus Start oder NativeRegionLink werden sperrend veröffentlicht; beim Stop wird die Sitzung sofort als nicht bereit markiert.

Server und Client führen sämtliche zusätzlichen Engineaufrufe im UnityUpdate-/nativen Aufrufkontext aus. Netzwerk-ProcessPackage legt nur unveränderliche Daten in eine begrenzte Queue (64) und verändert keine Unityobjekte. Originale Chunkworker und die native `.7rg`-Persistenz bleiben zuständig. IWE-Regionsleases entstehen weiter über die bestehende NativeRegionLink-Beobachtung; sie ersetzen keine nativen Chunknachweise.

## Bestätigungsprotokoll

Das originale IWE-Hello muss zunächst erfolgreich sein. Die neue Generatoridentität `m5b-corridor-v1` unterscheidet aktivierte Clients von M5 mit geschlossener Zulassung. Welt-ID, Profil und Mod-Build werden weiter im Hello abgeglichen. `IwePlayablePackage` wird vom originalen NetPackageManager entdeckt; keine geratenen Paketnummern.

Das feste Kontrollpayload umfasst 35 Bytes: Formatversion, Typ (Offer/Ready/Grant), zufälliger Verbindungstoken, Revision, Sequenz, Chunk-X/Z und Bereitschaft. Ein Offer allein öffnet nichts. Server akzeptiert Ready nur vom transportseitigen, Hello-validierten ClientInfo, mit passendem Token/Revision, monotoner Sequenz, fertigem Terrain und Nähe zur serverseitigen Spielerposition. Das ist eine Bestätigung durch den passenden Modclient, keine kryptographische Attestation gegen manipulierte Clients.

Serverzulassung läuft nach zwei Sekunden aus. Der Client akzeptiert nur passende, angefragte Antworten mit weniger als einer Sekunde Laufzeit und setzt sein Ablaufdatum auf Anfragezeit+1,5 Sekunden. Kein Uhrenabgleich erforderlich. Fehlende lokale Kollisionsdaten nehmen die lokale Freigabe sofort zurück. Native Verluste ändern die Serverrevision und entziehen alle betroffenen Bestätigungen; Reconnect und Serverneustart erzeugen neue Tokens. Zusätzlich erzeugt jeder erfolgreiche serverseitige Hello-Abschluss eine neue Validierungsepoche; selbst ein wiederverwendetes ClientInfo-Objekt darf keine alte Zulassung übernehmen. Die Patchabfragen lesen hierfür einen unveränderlichen Peer-Snapshot und prüfen dessen Epoche erneut. Generierungsfehler sind bis zum neuen Weltstart sperrend. Maximal 16 Zulassungsclients.

## Ersatzlogik

Drei Postfixes ersetzen nur Abfragen innerhalb des Korridors, der passenden Welt und einer gültigen Bestätigung. InBoundsForPlayersPercent=1 verhindert die originale Randkraft an diesen Stellen; IsPositionInBounds=true erlaubt die zugehörigen nativen Prüfungen. GetRadiationAt=0 ersetzt nur die bekannte synthetische Randkarte. Andere Werte, Welten, fehlende Daten, abgelaufene Bestätigungen und andere Schadenssysteme behalten ihr originales Verhalten. Keine Teleportation, Transformverschiebung oder Veränderung von Positionspaketen.

Zulassungen werden nicht als dauerhaft spielbar gespeichert. Nach Neustart werden native Daten wieder geladen, Bereitschaft erneut geprüft und Clients neu bestätigt. Profil-, Welt- und Modussperren bleiben dauerhaft; native Blockänderungen bleiben ausschließlich in `.7rg`.

## Grenzen und Risiken

Der grafische Survivalübergang und das neue Protokoll über reale Sockets sind noch abzunehmen. Kleine Chunkdistanz, langsame Dekoration oder ausbleibende Kollisionen können die Freigabe verhindern. Verlust von Bereitschaft stellt das ursprüngliche Grenzverhalten wieder her; bei Instabilität muss im Live-Test geprüft werden, ob dadurch Rückstellbewegungen entstehen. Keine Garantie für Fahrzeuge, globale Questgrenzen oder vollständig dynamisches Außen-LOD. Das korrigierte clientseitige Binden wartet auf die tatsächliche Terraininitialisierung: im vorhandenen Live-Log erfolgt diese erst nach GameStartDone.
