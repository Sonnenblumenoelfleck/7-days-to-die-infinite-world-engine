# M6 – allgemeines Weltmodell und native Virtualisierung

Ziel: 7DTD V3.4.0 b10 unter Linux. M6 ist **nicht vollständig abgeschlossen**. Das neue Modell ersetzt den M5B-Korridor als Architektur; die Originalengine besitzt weiterhin nicht virtualisierte endliche Systeme.

## Autorität und Schichten

`IweInfiniteWorld` kennt keine Bootstrapgröße und kein äußeres Weltrechteck. Jede horizontale Int64-Blockposition ist logisch gültig. `WaitingForData`, `NativeReady`, `ClientReady` und `RequiresNativeMapping` sind unterschiedliche Zustände; fehlende Daten sind keine geografische Ungültigkeit. Region- und Chunkidentitäten verwenden dieselbe Floor-Division wie der bestehende Core. Globale Chunks entsprechen 16×16 Blöcken, Regionen 32×32 Chunks.

Das Modell besitzt Welt-ID, Seed, Profil, Terrainservice, Interessen/Referenzen und individuelle Clientbestätigungen. `CoherentWorldSource` delegiert Höhe, Biom, Material und Dichte an den vorhandenen unveränderten coherent-v2-Sampler. Native Terrainhooks und der LOD-Datencache verwenden denselben Provider. Kein neuer konkurrierender Höhenalgorithmus.

Der originale WorldManager/NativeRegionTracker verwaltet weiter logische Regionsleases und SQLite-Pläne. Die native Chunkbereitstellung wartet **nicht** auf die Erstellung eines vollständigen 512er-Plans. Native Cachebeobachtungen verbinden tatsächlich geladene Chunks mit den vorhandenen Regionsleases; deren Lebensdauer ist von der neuen chunkweisen Bereitschaft getrennt.

Das Bootstrap-Raster bleibt für originale Weltinitialisierung, Welttransfer und noch endliche Renderer erforderlich. Es bestimmt im neuen Core weder gültige Weltpositionen noch Interessenfenster, Terrainhöhe oder native Blockgeometrie. M6 hat ein eigenes explizites Weltprofil `.iwe-infinite` und darf nicht mit `.iwe-playable` oder `.iwe-expansion` kombiniert werden. Alte Experimente und deren Tests bleiben als historische Referenz erhalten; der M6-Pfad verwendet sie nicht.

## Koordinatenverträge

| Domäne | Darstellung | Transformation / Schutz |
|---|---|---|
| Globale Blöcke | WorldPosition: Int64 X/Z; native vertikale Ebene separat | FloorDivide durch 16; keine Bootstrapprüfung |
| Globale Chunks | ChunkCoordinate: Int64 | FloorDivide durch 32 → Region; positive Reste 0..31 |
| Globale Persistenzidentität | Welt-ID / Region-X / Region-Z / lokaler Chunk-X/Z | Invariante Dezimalstrings, keine abgeschnittenen oder modulo-basierten globalen Adressen |
| Natives Simulationsfenster | NativeCoordinateWindow: globale Chunkorigin + Epoche | Dezimaldifferenz, geprüfter nativer Bereich; Restore prüft Epoche und Überlauf |
| Clientrenderursprung | ClientRenderView: eigene globale Blockorigin und Epoche | Vorhandener CoordinateConverter; exakte relative Projektion, Radiusprüfung; getrennt vom Serverfenster |
| Aktuelles Kontrollpaket | Int32 Chunk-X/Z mit expliziter Int16-Sicherheitsgrenze | Kein globales Int64-Protokoll; gleicher Mod-/Generatorhandshake und Verbindungsepochen |
| Originale Entitypositionen | Unity Single / native Positionspakete | Unverändert; keine behauptete globale Int64-Physik |

Die aktuelle native Integration verwendet ausschließlich die **Identitätsabbildung**, Ursprung (0,0). Der konservative Adapterbereich folgt dem kleinsten bekannten Overwrite-/Kontrollformat: Chunkachsen -32768..32767, Blockachsen -524288..524287, mit zusätzlichem Nachbarschaftsbedarf. Das ist eine Formatgrenze des heutigen Adapters, kein neues Weltrechteck im globalen Modell und kein Nachweis spielbarer Physik über diesen gesamten Bereich. Tatsächlich geprüfte native Teststellen stehen in M6_VALIDATION.md.

## M6D bleibt Integrationsarbeit

Die überprüfbaren Fenstertransformationen sind reine Komponenten, keine verschobene Unitywelt. Zwei ClientRenderViews können weit entfernte, unterschiedliche Ursprünge haben, ohne den Serverursprung zu verändern. Die Engine nutzt diese Views noch nicht.

Nicht-nullige Simulationsursprünge dürfen erst verwendet werden, wenn Netzpakete globale Regionidentität/Mappingepoche tragen, native Block-/Entityreferenzen übersetzt und `.7rg` unter einer global eindeutigen Speicherung eingebunden werden. `NativeCoordinateWindow.DirectNativePersistence` kennzeichnet ausdrücklich, dass nichtidentische Fenster ihre lokalen Dateinamen nicht unverändert als globale Persistenz verwenden dürfen. Noch kein solcher nativer Speicheradapter implementiert.

Für mehrere weit entfernte Spieler braucht der Server entweder nachgewiesen hinreichende native Koordinaten oder getrennte Simulationsinseln mit atomarem Entity-/Chunkbesitzerwechsel. Ein globaler Transform-Shift löst das nicht. Reconnect/Neustart müssen globale Position, Welt-ID und Mappingepoche wiederherstellen. Die heutigen Tokens werden neu erstellt; sie sind kein dauerhaftes Positionsformat.
