# Floating-Origin-Entwurf – V3.4.0 b9

Es wird weiterhin **keine globale Transformverschiebung durch IWE** ausgeführt. Int64-Adressen des Core sind logische Adressen; die aktuelle native Bridge erweitert vorhandene Int32-Blockwerte nach Int64, ohne neue native Adressräume vorzutäuschen.

## Tatsächlich vorhandenes Origin-System

Verifiziert: `Origin.position`, `Origin.OriginPos`, `MoveOriginTo` sind UnityEngine.Vector3 mit Single-Komponenten. `Origin.DoReposition(Vector3)` (Servertoken 0x06009837) konvertiert den Zielwert zunächst nach Int32 und richtet jede Achse mit einer -16-Maske aus. Es berechnet ein Delta aus altem/neuem Origin, aktualisiert `physicsCheckT.position`, den globalen Shaderwert `_OriginPos`, registrierte `RepositionObjects` und Partikel. `OriginChanged` informiert weitere Verbraucher; `ChunkManager.OriginChanged(Vector3)` ist vorhanden. `cAutoRepositionDistanceSq=67600` ist eine untersuchte Konstante, keine allgemein sichere Weltgrenze.

Dieses System arbeitet selbst mit endlichen Int32-/Single-Werten. Es löst keine Int64-Entity-/Block-/Paketadressierung. Ein zweites unabhängiges Verschieben derselben Transforms würde das Originalsystem inkonsistent machen. Auf `Entity.GetBlockPosition()` darf OriginPos nicht nochmals addiert werden.

## Erforderliche Zuordnung

Ein späterer Frame braucht eine globale Int64-X/Z-Basis, eine eindeutige Origin-Epoche und begrenzte lokale Positionen. Globale Ganzzahldifferenzen müssen vor der Floatkonvertierung berechnet werden; der vorhandene CoordinateConverter begrenzt dies bereits auf einen kleinen lokalen Radius. Relative Bruchteile und Y/Höhe sind getrennte Größen. Alte Pakete dürfen nach einer Epochenänderung nicht im neuen Frame interpretiert werden.

Die originale `NetPackageEntityPosAndRot`-Position besteht aus drei Singles. Chunkkeys sind gepackte 24-Bit-Achsen, Chunkpayloads Int32 und der Overwrite-Kopf Int16. Ohne eine gemeinsam geprüfte Serialisierungs-/Speicherzuordnung darf weder die globale Basis noch eine Epoche auf nur einer Seite eingeführt werden. Der vorhandene Hello-Handshake überträgt noch keine solche Framezuordnung.

## Zu prüfende Abhängigkeiten

| System | Erforderliche Untersuchung vor Eingriff |
|---|---|
| Kamera / lokaler Spieler | Wer besitzt Transforms, Input, Interpolation und Originwechsel; Mehrkamera-/Respawnfälle |
| Fahrzeuge / Zombies / NPCs | Entity.position versus Transform, Anhänger/Passagiere, Schlaf-/Spawnzustand |
| Physik / Kollisionen / Projektile | Rigidbody-/Colliderzustand, Broadphase, laufende Kontakte, Raycasts und Projektile beim Wechsel |
| Chunkmeshes / Distant Meshes / Partikel | Registrierte TransformLevel, Shaderorigin, spät erzeugte Meshes und gepoolte Objekte |
| Navigation / KI | Welt-/Chunkindizes und Ziele, Caches und laufende Pfadanfragen |
| Netzwerk | Positionspakete, relative Pakete, Serverkorrektur, Reihenfolge und veraltete Epochen |
| Persistenz / Karte / Quests | Originale Block-/Entityadressen, Markierungen und POIreferenzen müssen dieselbe logische Welt behalten |
| Mehrspieler | Entfernte Spieler dürfen nicht unkontrolliert einen gemeinsamen Server-Physikframe verschieben |

Für eine endliche 16K-/32K-Testwelt kann das bestehende Origin-System zunächst unverändert bleiben und gemessen werden. Eine spätere theoretisch unbegrenzte Welt braucht darüber hinaus eine nachgewiesene Virtualisierung der nativen Adressierung. Getrennte Unity-Physikszenen oder ein Servercluster sind keine bereits vorhandene 7DTD-IWE-Funktion und werden hier nicht implementiert.

## Freigabebedingungen

Vor einem ersten Originpatch: vollständige Registrierung aller bewegten Objekte, Spielthread-/Physiktickbarriere, Frame-/Netzwerkprotokoll, Rückbauplan sowie reale Client-/Servertests mit Bewegung, Fahrzeug, Projektil, KI, Disconnect/Respawn und Neustart. Erst dann einen einzelnen hash-/signaturgebundenen Versuch dokumentieren. Der aktuelle Meilenstein erfüllt diese Bedingungen nicht; IWE verändert keine Kamera-, Physik- oder Entitytransforms.
