# M7A – Spielerpositionen / V3.4.0 b10

## Ursache und nachgewiesener Pfad

Der Nutzer bestätigt M6-Außenterrain, ausbleibende künstliche Strahlung und persistente Außenblöcke. Im echten Clientlog `artifacts/integration/iwe-boundary-fix-20261103-client/logs/manual-client-20261103-025529.log` steht beim Rejoin:

`Trying to respawn at invalid world position (2077.56, 87.86, 12.21) adjusting to (1958.00, 87.86, 12.21)`.

Damit ist die ursprüngliche Außenposition bis in den Respawnpfad erhalten. Die Rücksetzung geschieht beim Laden/Positionieren, nicht zwingend beim Speichern.

b10-IL, vollständig unter `artifacts/analysis/m7/{server,client}-il.txt`:

- `PlayerDataFile` Dateiversion 62, `EntityCreationData` Version 38. `ecd.pos` und `ecd.rot` sind `UnityEngine.Vector3`, also jeweils drei Single-Werte.
- `PlayerDataFile.FromPlayer(EntityPlayer,StreamModeWrite)`, Token `0x0600985b`, übernimmt die Entitydaten. `Save(string,string)` (`0x06009860`) und `Load(string,string)` (`0x0600985d`) verwenden native `.ttp`-Dateien. `ToPlayer(EntityPlayer,StreamModeRead)` (`0x06009859`) überträgt die geladenen Daten zur Entity. Native Schreib-/Backupformate bleiben erhalten.
- `GameManager.RequestToSpawnPlayer(ClientInfo,int,PlayerProfile,int)` (`0x06009138`) verwendet bei geladenem Profil dessen `ecd.pos` für den Spawn. `SavePlayerData(ClientInfo,PlayerDataFile)` (`0x0600913f`) und die vorhandenen Netzwerkprofile bleiben unverändert.
- `PlayerMoveController.updateRespawn()` ruft bei **IL_057a** `World.ClampToValidWorldPos(Vector3)` auf und schreibt das Ergebnis nach `spawnPosition.position` (IL_057f). Bei einer Abweichung folgt die oben zitierte Meldung und `Entity.SetPosition`.
- `World.ClampToValidWorldPos(Vector3): Vector3`, Token **0x06005cb5**, liest `GetWorldExtent` und klemmt X/Z mit Randabstand. Hier entsteht bei der 4096er-Welt X=1958.
- Danach prüft `updateRespawn` bei IL_0607 weiterhin `World.IsPositionAvailable(Vector3)` und wartet auf die Umgebung. Kollisionsprüfung, M6-Lease, Clientbestätigung, native Chunkpriorisierung und vertikale Sicherheitsmechanismen bleiben erhalten.

## Änderung

Ein zusätzlicher Harmony-Prefix auf `World.ClampToValidWorldPos` erhält eine technisch gültige native IWE-Position unverändert. Voraussetzungen sind die **tatsächlich gebundene IWE-Welt**, passende Handshakeidentität auf dem Client, endliche Zahlen, gültige vertikale Position und die vorhandene konservative native Koordinatenabbildung. Es gibt keinen Bootstrap-/Korridortest und keine Freigabe fehlender Kollisionen. Nicht-IWE-Welten und nicht unterstützte Positionen laufen im Original weiter.

Die Methode wird auf beiden Rollen über exakte Signatur, b10-Assemblyhash, Token und IL-Hash geprüft. Der Prefix erhält nur die Position; er ersetzt nicht die folgende Bereitschaftsprüfung. Er betrifft auch andere Aufrufer dieser allgemeinen Clamp-Methode innerhalb der aktivierten IWE-Welt. Fahrzeuge, Todesspawn-/Bettwahl und sämtliche Respawn-Sicherheitsentscheidungen sind damit nicht vollständig virtualisiert.

## Eine Positionsquelle

**Kein zusätzlicher SQLite-Positionsstore:** Für die derzeitige native Identitätsabbildung kann das originale Spielerprofil die benötigten Positionen einschließlich Orientierung darstellen. Ein zweiter Store würde konkurrierende Zustände schaffen. Weltzuordnung erfolgt über die gesperrte IWE-Weltidentität und das isolierte native World/GameName-Spielerverzeichnis. Profil-/Weltmigrationen werden nicht eingeführt.

Globales Int64-Blockmodell und native Single-Spielerposition sind weiterhin verschiedene Darstellungen. Bei ±6144 ist die Floatauflösung ausreichend; hieraus folgt keine Int64-Spielerpositionspersistenz bei beliebiger Entfernung. Technische Reichweite, Physik und Netzwerkgrenzen aus M6 bleiben bestehen.

## Diagnose und Tests

`IWE_PLAYER_DIAGNOSTICS=1` protokolliert native `FromPlayer`, `Save`, `Load`, `ToPlayer`, die ersetzte Spawn-Clamp und die finale lokale Position. Native Profil-IDs/Plattformkennungen und Dateinamen werden nicht ausgegeben. Gleiche Stufen werden höchstens alle zwei Sekunden protokolliert; die Diagnose verändert keine Position. Es gibt keine erfundene IWE-Positionsquelle: die globale Abbildung ist derzeit native Identität. Die IWE-Welt-ID steht in der Diagnose.

Optionaler nativer Offline-Test: Eine **Kopie** eines `.ttp` aus einem markierten Testroot wird unter `fixtures/player.ttp` abgelegt. `IWE_M7_PLAYER_PROBE=1` lädt und schreibt ausschließlich eine weitere Kopie unter `userdata/IWE/M7PlayerProbe`. Sie prüft X=2050/3000/6144/-6144, negatives Z, Floatanteile und Orientierung mit originalem Save/Load sowie der tatsächlich gepatchten World-Clamp. Das ist kein echter Rejoin, keine Clientkollision und keine neue Loginfreigabe.

Reale Abnahme: bei diesen Koordinaten ausloggen, Serverlog und Clientlog vergleichen, erneut verbinden, exakte Position/Heading prüfen; danach vollständiger Serverneustart, zwei Spieler, Disconnect während Generierung und Vanilla-Kontrollwelt. Falls native Bereitschaft länger als die originale Respawn-Wartefrist aussteht, bleibt dessen Timeoutpfad separat zu prüfen.
