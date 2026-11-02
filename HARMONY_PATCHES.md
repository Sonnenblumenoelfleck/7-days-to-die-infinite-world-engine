# Harmony-Patchkatalog – V3.4.0 b9

**Implementierte IWE-Patches: 0.** Es gibt keinen IWE-Harmony-Verweis und keinen `PatchAll`-Aufruf.

Die installierte TFP-Harmony-Wrapper-Mod 1.1.0.4 lädt im echten Server-/Clientprozess. Ihre 0Harmony-Assembly meldet 2.13.0.0; beide Distributionen liefern denselben Hash. Das bezeichnet keine von IWE verifizierte NuGet-Paketversion. Das Verhalten des Wrapper-Mods ist kein IWE-Patchtest.

| Funktion | Tatsächlich verwendete Schnittstelle | Patch |
|---|---|---|
| Modinitialisierung | `IModApi.InitMod(Mod)` | keiner |
| Weltstart | `ModEvents.GameStartDone` mit `ref SGameStartDoneData` | keiner |
| Weltende | `ModEvents.WorldShuttingDown` mit `ref SWorldShuttingDownData` | keiner |
| Prozessende | `ModEvents.GameShutdown` mit `ref SGameShutdownData` | keiner |
| Lesende Beobachtung | `ModEvents.GameUpdate`, nativer Chunk-Read-Lock | keiner |
| Versionspayload | native NetPackage-Unterklasse und Paketentdeckung | keiner |

Die früher dokumentierten Kandidaten `Origin.DoReposition(Vector3)`, `ChunkManager.DetermineChunksToLoad()`, `ChunkCluster.UnloadChunk(Chunk)`, `ChunkProviderGenerateWorldFromRaw.GetWorldExtent(Vector3i&,Vector3i&)` und `VersionAuthorizer.Authorize(ClientInfo)` bleiben **unveränderte Untersuchungsstellen**. Es wurden keine Karten-/Weltgrenzen aufgehoben und kein nativer Chunk-Lebenszyklus ersetzt.

Vor jeder zukünftigen Patchimplementierung sind Zielhash auf Server und Client, vollständige Signatur, Originalfluss, Zweck, Thread, Risiken, Wechselwirkungen und Rückbau zu dokumentieren. Ein passender Versionsstring allein reicht nicht. Die aktuelle RuntimeGuard ist keine Freigabe für spätere Patches.

## Meilenstein 3

Weiterhin **0 IWE-Patches**. Neue Snapshot-/Lease-/Regions-/Testkomponenten arbeiten ohne native Methodenänderung. GetWorldExtent und IsPositionInBounds wurden im konkreten IL untersucht, aber wegen endlicher Terrain-/Biome-/Clientdaten nicht pauschal erweitert. Keine Transformverschiebung. Für Navezgane ist die Sonderprüfung ±2900 zusätzlich zum RAW-Extent ±3072 dokumentiert. Der isolierte Höhenfeldtest ist keine Patch-Freigabe.

## Dashboard

Auch das Server Dashboard benötigt **keinen IWE-Harmony-Patch**. Erfassung und Command-Dispatch verwenden das verifizierte `ModEvents.UnityUpdate`; Rechteverwaltung und Kick benutzen native öffentliche APIs der V3.4.0-b9-Serverassembly. Es gibt keine zusätzlichen Patchziele oder Assemblymanipulationen. Methoden und Prüfrisiken: [DASHBOARD.md](DASHBOARD.md).
