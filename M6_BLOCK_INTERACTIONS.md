# M6 – native Blockinteraktionen

> Kritischer M6-Grenzfehler (2026-11-03): echter Client feuert `GameStartDone` vor `createWorld`; die frühe M6-Weltbindung blieb dadurch ungültig. Verzögerte, handshakengesicherte Bindung und begrenzte Laufzeitdiagnostik implementiert. Survival-Reparatur noch nicht live bestätigt. Siehe [Root-Cause und Diagnoseabnahme](M6_BOUNDARY_ROOT_CAUSE.md).

## Tatsächlich untersuchte b10-Kette

Die exakten Signaturen/Token stehen zusätzlich in den rollenweisen Abhängigkeitsdateien unter Documentation/M6_NATIVE_DEPENDENCIES_*.tsv.

| Schritt | Verifizierte Methode | Befund |
|---|---|---|
| Vorschau/Benutzung | `BlockToolSelection.PlaceBlock(ItemInventoryData,BlockPlacement.Result,ItemInventoryData,Block,BlockValue): bool`, Token `0x06000d47` | Ruft blocktypbezogene und WorldBase-Validierung auf. Keine pauschale Rückgabe true eingeführt |
| Itemplatzierung | `ItemActionPlaceAsBlock.ExecuteAction(ItemActionData,bool): void` | Zusätzlicher Platzierungseinstieg, im IL-Inventar enthalten; keine veränderten Inventarregeln |
| Blocktyp | `Block.CanPlaceBlockAt(WorldBase,Vector3i,BlockValue,bool): bool`, `0x06000674` | Unter anderem Y>253-Abweisung und blockabhängige Belegung/Unterstützung. Bleibt original |
| Welt/Schutz | `World.CanPlaceBlockAt(Vector3i,PersistentPlayerData,bool): bool`, `0x06005c8e` | Tradercheck → InBoundsForPlayersPercent-Schwelle 0.5 → Landclaimprüfung. M6 ersetzt nur die geografische Abfrage durch tatsächliche Datenbereitschaft |
| Landclaim | `World.CanPlaceLandProtectionBlockAt(Vector3i,PersistentPlayerData): bool`, `0x06005c8b` | Ebenfalls Prozentfilter, danach Schutzabstände/Trader. Keine globale Deaktivierung |
| Lokales RPC | `World.SetBlocksRPC(List<BlockChangeInfo>): void`, `0x06005c47`; `WorldBase.SetBlockRPC`-Überladungen | Baut originale Blockänderungen auf und übergibt an GameManager |
| Netzwerk | `NetPackageSetBlock.ProcessPackage(World,GameManager): void` | ValidEntityIdForSender; serverseitige Zuordnung zu Client/Sender. Unverändert |
| Servermutation | `GameManager.ChangeBlocks(PlatformUserIdentifierAbs,List<BlockChangeInfo>): void`, `0x0600914e` | Native Dichte-/Blockänderungen, Chunkregeneration, TileEntity-Ersetzung, Trigger-/Quest- und Texturupdates. Keine direkte GetWorldExtent-Abfrage in dem untersuchten Körper |
| Verteilung | `GameManager.SetBlocksRPC(List<BlockChangeInfo>,PlatformUserIdentifierAbs): void`, `0x06009150`; `SetBlocksOnClients(int,NetPackageSetBlock)`, `0x06009152` | Originale Weiterleitung und Synchronisierung bleiben bestehen |
| Persistenz | Chunk/TileEntity-Schreiber und RegionFileManager | Native `.7rg`; keine Blockkopie in IWE-SQLite |

M6 patcht weder das Paket noch ChangeBlocks pauschal auf erfolgreich. Die originale Sender-, Besitz-, Trader- und Landclaimlogik wird nicht umgangen. Für Datenbereitschaft gibt es keinen Unterschied zwischen dem bisherigen Innenbereich und einem Chunk bei X=6144.

## Native Offlineprüfung

Der Probe prüft an vier gleichwertigen Stellen tatsächliche Chunkidentität, Höhen und Biome. Er ruft World.CanPlaceBlockAt auf, führt Platzieren und Entfernen über **World.SetBlocksRPC** mit nativen BlockChangeInfo/Dichtewerten aus und prüft das Ergebnis im Chunk. Dies ist umfangreicher als SetBlockRaw, jedoch weiterhin eine serverinterne RPC-Ausführung ohne echten Spieler.

Zusätzlich wird der in b10-`blocks.xml` verifizierte Block `cntWoodWritableCrateInsecure` verwendet: Klasse CompositeTileEntity mit Storage- und Signable-Feature. Der Probe legt ihn in einer geleerten Zelle an, verlangt eine native TileEntity und prüft deren Erhaltung nach vollständigem Prozessneustart. Inventarinhalte, Benutzerrechte, Öffnen im Client und Türbedienung werden dadurch nicht bewiesen.

## Offene grafische Multiplayerabnahme

Vor tatsächlicher Freigabe sind alle folgenden Fälle zu testen, sowohl innen als auch jenseits X=2048, bei ±6144 und in Z-Richtung:

- Vorschau sichtbar/gültig, normaler Survivalspieler, Originalinventarverbrauch.
- Platzierung über Clientpaket, Bestätigung durch Server und Sichtbarkeit beim zweiten Spieler.
- Blockabbau und Blockschaden, Upgrade/Reparatur, Beleuchtung und Stabilität.
- Tür mit allen Teilblöcken öffnen/schließen, ab- und wieder aufbauen.
- Container öffnen, Gegenstände einlegen, Reconnect/Neustart, Inhalte wiederfinden.
- TileEntity-Synchronisierung, Sperren, Landclaim innen/außen, geschützte Fremdgebiete weiterhin gesperrt.
- Rasches Unload/Reload und beschädigte Regiondateien ohne stille Neugenerierung.

Beschädigte native Regiondateien und alle originalen Wiederherstellungszweige sind **noch nicht** unabhängig validiert. Die originale Engine bleibt für diese Formate zuständig; daraus wird keine neue Absturz-/Korruptionsgarantie abgeleitet. Ein Offline-RPC-Probe zählt ausdrücklich nicht als Spielerplatzierung im Multiplayer.
