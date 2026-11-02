# Harmony-Patchkatalog – V3.4.0 b9

**Standardpakete: 0 IWE-Patches. Optionales Terrainexperiment: 1 verifizierter Prefix.** Der Harmony-Verweis liegt ausschließlich im separat aktivierten Experimentpaket; kein `PatchAll`-Aufruf.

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

## Optionales Terrainexperiment – V3.4.0 b9

Normale Server-/Clientpakete bleiben ohne IWE-Patches. Ausschließlich im separat installierten, explizit aktivierten `ZZ_InfiniteWorldTerrain`-Paket existiert ein Prefix auf `void ChunkProviderGenerateWorld.generateTerrain(World,Chunk,GameRandom)`, Servertoken **0x060056b9**, Harmony-ID `iwe.v340b9.terrain.experiment`. Zweck: native Block-/Dichtebefüllung zweier begrenzter Testbereiche. Exakter Serverhash, Version, Methodensignatur/-token, markierte Testdaten, Weltname und aktiver Provider werden geprüft. Keine Patchall-Suche, keine permanente Assemblyänderung, kein Clientpatch und kein Bounds-Patch.

Risiken: siebenparametriger Rebuildpfad nicht abgedeckt, originale RAW-Höhen-/Karten-/Distant-/Nav-Abfragen können abweichen; native Dekoration/Persistenz braucht Nachbarn und Abschluss. Client-/Physiknachweis offen. Core-Guard protokolliert vor Aktivierung weiterhin seinen eigenen Patchstand; der zusätzliche `TERRAIN_EXPERIMENT_ARMED`-Marker kennzeichnet den Experimentpatch ausdrücklich. Vollständige Aktivierung, Threadregeln und Testgrenzen: NATIVE_TERRAIN_INTEGRATION.md.

Verwendet wurde die tatsächlich installierte **0Harmony 2.13.0.0**, SHA256 `c349e1a3fd13fa5a9facc9805a5e160161b14489f46f6bdd38202b8e124f78df`, aus `Mods/0_TFP_Harmony`. Keine heruntergeladene oder ersetzte Harmony-Version.
