# Harmony-Patches

Maßgeblich ist die Liste `Patches` in `InfiniteWorld.Core/GameCapabilities.cs`: 60 Methoden, davon 35 in beiden Rollen und 25 nur im Client.
`tools/test-compatibility.sh` vergleicht sie mit den geprüften b10-Methodenlisten und stellt sicher, dass jede Datei mit einem Patch vorher `RuntimeGuard.RequirePatchTarget` fragt.

| Bereich | Streng | Nur Schnittstelle | Bei Abweichung |
|---|---|---|---|
| Geländeerzeugung | 12 | 3 | Weltstart gesperrt |
| Weltkoordinaten | 2 | 4 | Weltstart gesperrt |
| Fernsicht | 2 | 4 | Funktion aus |
| Karte | 11 | – | Funktion aus |
| Nahgelände-Darstellung | 2 | – | Funktion aus |
| Ortsliste | 2 | – | Funktion aus |
| Linux-Vollbild | 1 | – | Funktion aus |
| Diagnose | – | 17 | Funktion aus |

- **Streng:** IWE ersetzt die Methode oder verlässt sich auf ihren Inhalt. Geänderter Code ist ungeklärt und braucht eine Prüfung.
- **Nur Schnittstelle:** Aufruf, Parameter und Ergebnis zählen. Geänderter Code wird gemeldet; in Pflichtbereichen ist eine Freigabe nötig.
- Auf b10 werden zusätzlich Methodentoken und roher IL-Hash verglichen, wie bisher.
- Gesucht wird genau eine Methode mit genau dieser Signatur. Verschobene oder ähnlich benannte Methoden werden nicht erraten.
- Es gibt nur Prefix-, Postfix- und Finalizer-Patches, kein `PatchAll` und keine Transpiler.

---

# Historischer Patchkatalog – V3.4.0 b9

> M8A/b10: separat aktivierte, versionierte Material-/Biompolitik am bestehenden verifizierten Terrain-Dichtefüllpfad. Keine neuen ungeprüften Patchziele, keine Migration von M7-Saves. M8B–E bleiben offen. [M8-Abnahme](M8_VALIDATION.md).

> Aktueller b10-M6-Grenzfehler: Lifecycleursache nachgewiesen, verzögerte Clientbindung korrigiert; echte Survivalabnahme weiterhin offen. [Methoden, Patchdiagnosen und Live-Schritte](M6_BOUNDARY_ROOT_CAUSE.md).

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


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

## Meilenstein 4A: optionale coherent-v2-Variante

Standardpakete bleiben ohne Harmony-Patches. height-v1 behält seinen einen Prefix. coherent-v2 ist ein getrennt aktivierter Modus mit den folgenden Zielmethoden; beide Modi sind über dieselbe Aktivierungsvariable gegenseitig ausgeschlossen. Bestehender exakter Spiel-/Assemblyhash-Guard auf beiden Rollen; zusätzliche vollständige Reflection-Signaturen und vorhandene Methodenrümpfe werden vor Installation geprüft. Harmony bleibt die installierte 2.13.0.0.

| Methode | Hook / Zweck |
| --- | --- |
| WorldBiomeProviderFromImage::.ctor(string,string,WorldBiomes,int) | Postfix, native Biome-/Materialdefinitionen nur der benannten Testwelt binden |
| WorldBiomeProviderFromImage.Init(int,string,WorldBiomes,string,string) | Postfix für denselben Bindevertrag bei diesem Initpfad |
| TerrainFromRaw.Init(HeightMap,IBiomeProvider,int) | Postfix, schwache Bindung an den zugehörigen Biomeprovider |
| ChunkProviderGenerateWorldFromRaw.GetHeight(int,int) | Prefix, bekannter direkter Welt-Höhenzugriff |
| TerrainFromRaw.GetTerrainHeightAt(int,int) | Prefix, gemeinsame Float-Höhe |
| TerrainFromRaw.GetTerrainHeightByteAt(int,int) | Prefix, native Rundung |
| TerrainFromRaw.GetDensityAt(int,int,int,BiomeDefinition,float) | Prefix, passende Basisterraindichte |
| TerrainFromRaw.fillDensityInBlock(Chunk,int,int,int,BlockValue) | Prefix, gemeinsame native Dichtekonvention |
| WorldBiomeProviderFromImage.GetBiomeAt(int,int) | Prefix, kontinuierlich geplante Klimabiome |
| WorldBiomeProviderFromImage.GetBiomeAt(int,int,out float) | Prefix, derselbe Biomwert; originale Ausgabekonvention 1 |
| WorldBiomeProviderFromImage.GetBiomeOrSubAt(int,int) | Prefix, konsistente Biomeabfrage |
| WorldBiomeProviderFromImage.GetTopmostBlockValue(int,int) | Prefix, gültige Oberflächenblöcke |
| ChunkProviderGenerateWorld.generateTerrain(World,Chunk,GameRandom) | **Nur Server:** Prefix/Postfix/Finalizer messen den Originalaufruf; keine Ersetzung. Finalizer erhält Ausnahmen und beendet den Aktivzähler |
| UnityDistantTerrain.Init(GameObject,Config,int,Material,Material,int,byte[],ITileArea<float[,]>,TileArea<Color32[]>,TileArea<Color32[]>,TileArea<Color32[]>) | **Nur Client:** Prefix ersetzt Parameter 7 durch die begrenzte IWE-Tilequelle |

Damit 13 Zielmethoden je Rolle (12 gemeinsam plus rollenspezifischer Mess-/LOD-Hook). Keine Strahlungs-, Bounds-, Transform-, Netzwerkserialisierungs- oder globale HeightMap.GetAt-Patches. Schwache Providerbindungen bleiben für auslaufende native Worker gültig, ohne alte Welten dauerhaft festzuhalten; die aktuelle Client-LOD-Freigabe wird beim Weltende separat zurückgesetzt.

Risiken: synchroner Tile-Cachemiss auf dem Unity-Lade-/Hauptthread, noch offene GPU-/LOD-/Farbabnahme, weitere direkte RAW-/POI-/Wasser-/Navigationspfade, Interaktionen mit fremden Patches und unveränderte endliche Native-Configs. Reset verwendet weiterhin Originalflags und kann bei ausdrücklich angefordertem Reset Änderungen im ausgewählten Bereich zurücksetzen; IWE darf daraus keinen allgemeinen Mutationsschutz gegen administrative Resets ableiten. Analyse und Aktivierung in DISTANT_TERRAIN_ANALYSIS.md / MILESTONE_4A.md.

## b10-Port: profilabhängige Freigabe

Die aktuelle Positivliste und alle konkreten Signaturen/Tokens/IL-Hashes stehen in `Compatibility/v340b10-client-methods.json`, `Compatibility/v340b10-server-methods.json` und `Compatibility/v340b9-server-methods.json`; der Vergleich steht in `Compatibility/PATCH_COMPARISON.md`. Die b9-Server-IL wird nicht für den b10-Client akzeptiert. Das b10-Dedicated-Profil wurde anhand der echten Installation geprüft; alle 15 erfassten Serverziele besitzen dieselbe IL wie b9.

- `generateTerrain(World,Chunk,GameRandom)`: height-v1-Serverersatz beziehungsweise Coherent-Generierungszeitmessung. Der überladene Resetpfad und die verwendeten Terrainabfragen bleiben gesondert erfasst. b10-Server: native Generierung und siebenparametriger Teil-Rebuild offline geprüft.
- `TerrainFromRaw.Init`, `GetTerrainHeightAt`, `GetTerrainHeightByteAt`, `GetDensityAt`, `fillDensityInBlock`, `ChunkProviderGenerateWorldFromRaw.GetHeight`: Bindung der gemeinsamen Coherent-Höhen-/Dichtequelle; Risiken sind Reset, native Materialien und Koordinatenkonventionen.
- `WorldBiomeProviderFromImage`-Konstruktor, `Init`, beide `GetBiomeAt`-Überladungen, `GetBiomeOrSubAt`, `GetTopmostBlockValue`: deterministische Biom-/Oberflächenquelle innerhalb des markierten Experiments. Keine globale Änderung von Vanilla-Biomen oder Strahlung.
- `UnityDistantTerrain.Init` mit den elf verifizierten Parametern: Austausch der experimentellen LOD-Höhendatenquelle. Der echte b10-headless Client prüft Patchinstallation und Tile-Interface; grafische Bindung, Meshübergänge und Ressourcenfreigabe benötigen Liveabnahme.

RuntimeGuard prüft vor jeder Installation Assemblyprofil und Ziel-IL. Experimente bleiben ohne explizite Aktivierung aus. Core-/Admin-/Handshakefunktionen benötigen weiterhin keine eigenen Harmony-Patches. Normale Welten und die ursprünglichen Assemblies werden nicht modifiziert.

## M5 Außen-Sampling (b10)

Keine neuen Harmony-Zielmethoden. Die vorhandenen, rollenweise gegen Hash/Token/Signatur/IL geprüften coherent-v2-Hooks erhalten bei ausdrücklicher M5-Aktivierung einen größeren **Sampling**bereich. `WorldExpansionWindow` ist IWE-Code, keine native API. Native Welt-/Spielergrenzen und Strahlung werden nicht gepatcht. Verifizierte Methodentokens bleiben in den bestehenden Compatibility-Manifests; Analyse zusätzlicher Methoden ist keine Patchfreigabe. Das veränderte Hookverhalten ist durch eine eigene Moduskennung im bestehenden Generatorhandshake getrennt.

## M5B – bedingte b10-Korridorfreigabe

Drei zusätzliche **Postfixes**, ausschließlich mit `IWE_PLAYABLE_CORRIDOR=1` und geprüfter `.iwe-playable` in einer eigenständigen IWE-Testwelt:

| Ziel | Token | Zweck |
|---|---|---|
| `World.InBoundsForPlayersPercent(UnityEngine.Vector3): Single` | `0x06005caf` | Nur bei serverautorisierter und lokal geprüfter Bereitschaft 1 liefern; verhindert die davon abgeleitete Rückstellkraft. |
| `World.IsPositionInBounds(UnityEngine.Vector3): Boolean` | `0x06005cae` | Dieselbe begrenzte Geometrie für native Gültigkeitsabfragen zulassen. |
| `WorldBiomeProviderFromImage.GetRadiationAt(Int32,Int32): Single` | `0x06005fe0` | Nur den hashgeprüften synthetischen Bootstrap-Rand für bestätigte Positionen ersetzen. |

Signaturen, Token und IL-Hashes wurden in den beiden b10-Manifeste ergänzt; Server-/Client-IL der World-Methoden ist unterschiedlich und separat geprüft. RuntimeGuard und vollständige Assemblyprüfung bleiben erhalten. b9 erhält keine neuen Ziele. Keine Änderung von WorldBounds, Positionen, Bewegungs-/Teleportpaketen, Entity.CheckPosition, EntityPlayer.CheckPosition oder Buffdefinitionen. Unbestätigte, fehlende und abgelaufene Bereiche behalten die Originalergebnisse. Risiken und offene Survivalabnahme: M5B_BOUNDARY_ANALYSIS.md, M5B_PLAYABLE_AREAS.md, M5B_VALIDATION.md.

## M6 – allgemeine Weltbereitschaft

Der eigene `.iwe-infinite`-Modus verwendet keine M5B-Korridore. Die vorhandenen b10-Ziele World.InBoundsForPlayersPercent, World.IsPositionInBounds und WorldBiomeProviderFromImage.GetRadiationAt werden nur für die eigene aktivierte Welt allgemein an Bereitschaft bzw. die nachweislich künstliche Randkarte gebunden. Native Schutz-/Sender-/Landclaim-/Blocktypregeln bleiben erhalten.

Zusätzliche, tatsächlich gegen die b10-Clientassembly geprüfte Ziele:

- `System.Void EntityPlayerLocal::WorldBoundsUpdate()`, Token `0x06002750`, IL SHA256 `c56802675ee07669cf38562365d4e17757837a85fe119b6ad88eb93e6c9ba2e6`: ersetzt die lokale geografische Rückstellkraft/Endmeldung in IWE-Welten.
- `System.Boolean EntityPlayerLocal::canEntityMove()`, Token `0x06002749`, IL SHA256 `c73aa272c8a10de3191c0f88ab4181318ef2fce814d3169b674204e89f2ae4f2`: bestehende Kollisionsprüfung bleibt; zusätzliche lokale Zielumgebung/Clientbestätigung kann Bewegung vorübergehend sperren.

Beide Ziele stehen ausschließlich im überprüften b10-Clientmanifest. Server erhält keinen künstlichen lokalen Playerpatch. Kein globaler WorldExtent-Patch und keine Entfernung von NaN-, Y<0- oder Fahrzeugrettungen. Die Ersatzbewegung und tatsächliche Survivalinteraktion sind noch live abzunehmen; Details M6_NATIVE_WORLD_AUDIT.md und M6_VALIDATION.md.
