# Architektur – Ziel 7 Days to Die V3.4.0

> M8 (b10): versionierter Material-/Klimakern `advanced-materials-v1` für neue, explizit markierte Welten; echter Sand, Schichten und korrelierte Erzcluster. M8B–E sind nicht fertig. Nutzer bestätigt M7-Rejoin, Zombies und prozedurale Fernsicht; neue M8-Grafik-/Gameplayabnahme getrennt. [Architektur](M8_WORLD_GENERATION.md), [Materialien](M8_BIOME_MATERIALS.md), [Abnahme](M8_VALIDATION.md).

> M7 (b10): Nutzer bestätigt M6-Außenwelt und Blockpersistenz. Rejoinclip in `PlayerMoveController.updateRespawn → World.ClampToValidWorldPos` identifiziert und gezielt ersetzt; optionaler prozeduraler Quadtree-Meshrenderer sowie lokale native Höhensummaries implementiert. Echter Rejoin-/Vulkan-Nachweis bleibt offen. Siehe [M7-Abnahme](M7_VALIDATION.md), [Spielerpersistenz](M7_PLAYER_PERSISTENCE.md), [LOD-Architektur](M7_LOD_ARCHITECTURE.md).

> Meilenstein 4B: Eigenständige, selbst erzeugte `IWE_World_001` unter b10; nativer Offline-Weltstart, Coherent-Chunks/Rebuild/Persistenz und Dashboardmetadaten geprüft. Grafischer Multiplayer/Spawn/Kollision/LOD noch offen. Siehe [Bootstrap](IWE_WORLD_BOOTSTRAP.md), [Weltformat](IWE_WORLD_FORMAT.md) und [Abnahme](IWE_WORLD_GENERATION_VALIDATION.md).


> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


IWE bindet den originalen Client und Dedicated Server V3.4.0 b9 erstmals über verifizierte Mod-Events an. Der erste Meilenstein ist eine eigenständig testbare C#-Bibliothek. Er ist keine spielbare Welt und ersetzt keine Simulation.

## Implementierungszuschnitt

- `InfiniteWorld.Core`: unveränderliche 64-Bit-X/Z-Koordinaten, geprüfte lokale Abbildung, Grenzen, Konfiguration, Weltmodell, Events und kleine ModAPI-Verträge.
- `InfiniteWorld.Server`: logischer World Manager, begrenzte Regionsslots, gemeinsame Ladeoperation, referenzgezählte Leases, deterministische Testdaten.
- `InfiniteWorld.Persistence`: transaktionale Metadaten-/Testdatenablage über injizierte `DbConnection`; SQLite wird im Prototyp mit Mono.Data.Sqlite getestet.
- `InfiniteWorld.Tests`: ausführbares, dependencyarmes C#-Testprogramm mit eigenständigem Neustartprozess und temporärer Datenbank.

Zusätzlich implementiert: `InfiniteWorld.Hosting` besitzt den privaten Zwei-Fixture-Lifecycle und wartet vor dem Datenbankschluss auf seine Operationen; `InfiniteWorld.Protocol` enthält den begrenzten Versionspayload-Codec; `InfiniteWorld.Bridge` kapselt Profilprüfung, native Koordinatenbeobachtung und NetPackage-Anbindung. `InfiniteWorld.Bridge.Server` und `.Client` stellen getrennte native Mod-Einstiege bereit. `InfiniteWorld.IntegrationTests` prüft Hosting und Codec unabhängig vom Spiel.

Core-/Server-/Persistenzquellen des ersten Meilensteins wurden nicht neu geschrieben. Generation und eigenständige ModAPI-Projekte bleiben vorerst geplant. Die Fixturegenerierung ist kein Terrain-/RWG-Generator. Es gibt installierbare getrennte Server-/Clientpakete, aber keinen IWE-Harmony-Patch.

## Koordinaten und Grenzen

`WorldPosition(long X,long Z)` beschreibt horizontale ganze Blöcke. Höhe bleibt künftig eine getrennte lokale Komponente. Floor-Division liefert auch bei negativen Werten korrekte Chunk-/Regionsadressen; Reste sind nichtnegativ. Regiongröße ist konfigurierbar, positives Vielfaches der Chunkgröße. Regionen sind halboffene Rechtecke. Die endliche Int64-Domäne wird niemals als mathematisch unendlich ausgegeben; Überläufe werden abgewiesen.

Lokale Position = globale Ganzzahldifferenz zum expliziten Origin plus Bruchteil. Subtraktion erfolgt vor jeder Float-Konvertierung mit Overflowprüfung. Lokale Reichweite ist begrenzt. Rückabbildung verwendet Floor und garantiert dadurch auch für negative Bruchteile denselben Block. Originwechsel sind nur rechnerisch getestet; eine Unity-Repositionierung ist nicht implementiert. Jede Verbindung braucht später einen expliziten Origin und eine Epochennummer, damit alte Pakete nach einem Wechsel verworfen werden können.

## Lebenszyklus, Besitz und Ressourcen

Der Manager hält maximal konfigurierte Regionsslots. Jede Region hat einen gemeinsamen Prepare-/Restore-Vorgang; gleichzeitige Anfragen teilen ihn. Erfolgreiche Acquire-Aufrufe liefern je ein Lease. Freigabe ist idempotent. Unload verweigert aktive Leases und entfernt den Slot erst nach erfolgreichem Save. Fehlgeschlagene Vorbereitung gibt Slots frei und kann erneut versucht werden. Ein Semaphore begrenzt Generatorarbeit; für den Prototyp werden DB-Zugriffe serialisiert.

Status Preparing, Generated, Prepared, Loaded, Active, Inactive, Saved und Unloaded bezeichnet verschiedene Aspekte: Generation, Vorbereitung, Laden, Nutzung und aktueller Persistenzstand sind zusätzlich getrennte Statusflags; bei nicht residenten Regionen sind diese Flags unbekannt und zunächst false. Historische Generation/Persistenz sind Metadaten, keine Garantie aktiver Simulation. Active bedeutet im Core ausschließlich logische Nutzung durch Leases. Native KI-/Unity-Aktivierung bleibt der Bridge vorbehalten. Fehlende Kapazität führt zu einem ausdrücklichen Fehler; automatische Spielerpriorität, Preemption, Bytebudgets und Hintergrundcache folgen erst nach Messungen. Ein Slotlimit ist noch kein RAM-Bytebudget.

Events sind typisiert und abonnierbar. Beobachter dürfen Zustandsübergänge nicht durch Exceptions rückgängig machen; Fehler werden an einen injizierten Logger gemeldet. Handler laufen synchron außerhalb von Managerlocks und dürfen nicht synchron auf noch laufende Acquire-Vorgänge warten. Geladen-Events werden vor Abschluss der gemeinsamen Acquire-Task veröffentlicht. Module erhalten kontrollierte Dienste über Verträge. Registry/Lifecycle-Automatisierung und Chunk-/Player-Events folgen mit echten Produzenten; keine künstlichen Spielereignisse.

## Persistenz und Autorität

SQLite besitzt nur IWE-Metadaten und ausdrücklich markierte Testpayloads. Native Chunkdaten, Inventare, Blockänderungen und Entities gehören weiterhin dem Spiel. Eine spätere Bridge benötigt ein dokumentiertes Commit-/Recovery-Protokoll zwischen beiden Speicherwelten; eine gemeinsame atomare Transaktion wird nicht behauptet.

Datensätze tragen Schema-, Generator-, Seed- und Payloadinformationen. SQLite-Transaktionen und Integritätsprüfung schützen die Testablage. WAL, FULL synchronous und busy_timeout sind für die SQLite-Verbindung gesetzt. Welt-ID und Konfiguration verhindern versehentliche Wiederverwendung fremder Daten. `UpdatePayload` ist bis zum erfolgreichen Unload-Save nur im RAM; Autosave/Flush ist noch offen. Neue Schema-/Generatorversionen werden abgelehnt; Migrationen sind noch nicht implementiert. Backups nur bei geschlossenem Provider bzw. über SQLite-Backupverfahren; laufende WAL-Datenbanken nicht durch Kopieren der Hauptdatei sichern. Stromausfall-/Dateisystemgarantien müssen auf dem Zielserver getestet werden.

Der einzige schreibende Welteigentümer ist ein Dedicated Server. In Meilenstein 1 ist dies ein eigenständiger Testprozess. Der Versionspayload ist nun als native NetPackage-Unterklasse mit begrenzter Empfangsqueue und Übergabe an Game-/UnityUpdate angebunden, aber sein Transport und Join-Verhalten sind noch nicht getestet. Es gibt kein nachgewiesenes Gate vor nativer Weltaktivierung. Perspektivisch erlaubt die Dienstgrenze Sharding; ein Cluster gehört nicht in den Prototyp.


## Phase-2-Brücke und Datenfluss

Native Mod-Events lesen auf dem Spielthread Weltidentität, Seed und Koordinaten. Nur kopierte Werte gelangen zur Hintergrund-Session; Unity-Objekte bleiben auf dem Spielthread. Die Session hält genau zwei eigene Fixture-Leases. Ihr Manager steuert weiterhin keine nativen Chunks. Native Beobachtung erfolgt unter dem Chunkcache-Read-Lock als abgetastete Koordinatendifferenz, nicht als vollständige Chunk-Eventquelle.

Der Server speichert IWE-Daten unter dem eigenen UserData/IWE-Verzeichnis. Originale Save-/Chunkpfade werden nicht ersetzt. Weltende wartet synchron auf ausschließlich hintergrundfähige Hosting-/DB-Arbeit, danach schließt der Provider. Ein allgemeiner Shutdown für beliebige zukünftige Modul-Leases fehlt weiterhin; aktuelle Integrationstests decken die explizit besessenen Fixture-Operationen ab.

RuntimeGuard und Build-/Installerprüfungen binden die Rolle an die konkreten V3.4.0-b9-Assemblyhashes. Das native Paketmapping entdeckt den gemeinsamen Hello-Pakettyp. Dieser Versionsaustausch startet nach dem ursprünglichen Login und besitzt noch keine Transportabnahme. Weitere Weltzustände, Chunkdaten oder Transformkorrekturen werden nicht über IWE synchronisiert.


## Meilenstein 3: native Interessen und isolierte Außenbereichs-Fixtures

Der Core ergänzt unveränderliche NativeWorldSnapshot-/NativePlayerSample-Daten sowie einen zusätzlichen WorldEvent-Konstruktor mit Chunk-/Spieler-/Sampled-Kontext. Der bisherige Zweiargument-Konstruktor bleibt erhalten. Server, Koordinatenmathematik und bestehende Tests wurden nicht ersetzt.

Hosting.NativeRegionTracker ordnet native Chunk- und Spielerwerte den vorhandenen logischen Regionen zu. Getrennte Interessenbestände halten genau ein eigenes Lease pro benötigter Region. Ein einzelner Worker verarbeitet höchstens den neuesten wartenden Snapshot. Abgelöste Regionen werden kontrolliert freigegeben und logisch gespeichert; fremde Leases bleiben geschützt. Der Manager verwaltet damit erstmals den zur nativen Beobachtung passenden IWE-Metadatenbestand, aber weiterhin keine nativen Chunkobjekte. Shutdown wartet zuerst auf Tracker und dessen Saves, danach auf die bisherigen Fixture-Leases.

Die Serverabtastung erfolgt alle zwei Sekunden. IWE-Ereignisse aus der Reconciliation laufen auf dem Worker und enthalten ausschließlich Werte. Erweiterungsmodule dürfen aus solchen Handlern keine Unity-Objekte anfassen oder synchron auf denselben Worker warten; erforderliche Unity-Arbeit muss zum Spielthread übergeben werden. Natives Snapshotlesen selbst bleibt auf GameUpdate unter dem nativen Read-Lock.

Generation.BoundaryHeightFixture ist ein isoliertes, deterministisches Höhenfeld mit gemeinsamer Geisterkante und eigener Generatorversion. Es wird nur in Tests eingesetzt, nicht in die native RAW-/Terrainpipeline injiziert und nicht mit Session-fixture-v1-Datensätzen vermischt. Ein realer Außenweltprovider und eine gemeinsame Frame-/Epochensynchronisation fehlen weiterhin.

## Eigenständiges Server Dashboard (V3.4.0 b9)

`InfiniteWorld.Admin.Core` definiert signierte DTOs, Eingabeprüfung und eine begrenzte Main-Thread-Queue. `GameAdmin` im bestehenden Server-Bridge-Projekt erfasst native Spieler-/Adminzustände auf `UnityUpdate`, liest die vorhandenen Chunk-Snapshots und die neue schreibgeschützte `WorldManager.Inspect()`-/Region-Interest-Sicht. Der bisherige Core-Lifecycle und die Speicherhoheit bleiben erhalten.

Der separate Python-Standardbibliothek-Prozess `InfiniteWorld.Admin.Server` liefert API und Weboberfläche. Keine HTTP-Threads in Unity. Private, HMAC-signierte und atomar ersetzte Dateien transportieren Snapshots und kurzlebige, bestätigte Aktionen. Gemeinsamer Cache statt Chunkscan je Browser, begrenzte Queues/Ringbuffer/Auditrotation. Authentifizierung, CSRF, Host-/Origin-Allowlist und Loopback-Bindung gehören zum Webprozess; die native Seite prüft zusätzlich Instanz, Ablauf, Plattform-ID, Entity-Zuordnung und zulässige Aktion. Ausfall des Webprozesses löst keinen Spielshutdown aus.

Rechteänderungen benutzen die originale Adminverwaltung, inklusive Crossplattform-/Gruppenprüfung und schreibgeschützter Kontrolle der nativen Speicherdatei. Offline-Direkteinträge und effektive Online-Rechte werden ausdrücklich getrennt. Details, Protokoll und verbleibende Abnahme: [DASHBOARD.md](DASHBOARD.md).

## RWG / Terrainplanung – V3.4.0 b9

`InfiniteWorld.Generation` enthält nun koordinatenbasierte Terrain-/Biom-/Featureplanung und einen begrenzten Prioritätsscheduler als Fassade um den bestehenden `WorldManager` (Referenz auf `InfiniteWorld.Server`). Die native Speicherhoheit bleibt unverändert. Logische Pläne benutzen die vorhandenen `IWorldGenerator`-/SQLite-Verträge mit separater Welt-/Generatoridentität; native Blöcke bleiben in `.7rg`.

Der optionale `InfiniteWorld.Terrain.Experiment`-Mod wird separat gebaut und nur in mehrfach markierten Testwelten aktiviert. Sein verifizierter Prefix ersetzt einen Terrain-Befüllungsschritt innerhalb eines festen Rechtecks, keine Grenzen oder Netzwerke. Plan-Scheduler und endloser nativer Streamer sind noch nicht gekoppelt. Details: TERRAIN_GENERATION_ARCHITECTURE.md / NATIVE_TERRAIN_INTEGRATION.md.

## 4A: CoherentTerrainProvider / Client-LOD

Eine unveränderliche CoherentProfile-Instanz beschreibt Seed, Algorithmusprofil, kontrolliertes Fenster und Cachebudget; CoherentTerrainProvider berechnet Höhe, Dichtekonvention, Klima, Biom und Oberfläche. Int64 wird erst nach lokaler Gitterzerlegung in Float/Double überführt. `CreatePlanGenerator` bindet die bestehende Scheduler-/WorldManager-Planpipeline daran, ohne native Mutationen in SQLite zu duplizieren.

coherent-v2 bindet native TerrainFromRaw-/Image-Biomeprovider ausschließlich der frischen benannten Testwelt. Die originale siebenparametrige Terrainbefüllung bleibt bestehen. Ein eigener Client-ITileArea-Adapter ersetzt den realen UnityDistantTerrain-Höheneingang mit begrenztem LRU. Unity-Objekte und deren Freigabe bleiben bei der Originalengine. Providerbindungen sind schwach; auslaufende Worker bekommen weiterhin dieselbe Quelle, während die aktuelle LOD-Freigabe beim Weltende zurückgesetzt wird.

Eine begrenzte GeneratorIdentityRegistry im vorhandenen Handshake registriert nur die exakte Testwelt; alle anderen Welten behalten fixture-v1. Kein weiterer Pakettyp. Clientpakete enthalten nur Sampling-/LOD-Generationstypen ohne Server-/SQLite-Code. Grenzen dieser noch endlichen Anbindung und Live-Abnahme: MILESTONE_4A.md.

## Buildprofile und Installationsgrenzen

Die geprüfte Positivliste liegt unter `Compatibility/`; daraus wird die Core-Runtime-Tabelle erzeugt. Modpakete tragen Rolle, Assemblyprofil und gemeinsame Quellcodekennung. RuntimeGuard prüft Assemblyidentität und Unityversion, Harmony-Ziele zusätzlich ihren Token und IL-Hash. Native Handshakes prüfen den konkreten Spielbuild und das Generatorprofil einschließlich Quellcodekennung. Die Generatorregistrierung bildet nun sowohl den Weltnamen als auch seinen SHA256-Schlüssel ab; damit greift das Profil auch im Server-Handshake. Die Coherent-Vorbereitung führt sämtliche Paket-/Versionsprüfungen vor der Runtime-Erstellung aus. Dashboard-Discovery bleibt außerhalb Unity und liest nur verifizierte private IPC-Snapshots laufender gleicher Benutzerprozesse.

## Eigenständiger Weltbootstrap / 4B

```mermaid
flowchart LR
  CLI[IweWorldBootstrapper / eigener Prozess] --> Inputs[Eigene Raster + Identität + Profil]
  Inputs --> Native[Originaler b10-Weltloader / Native-Genesisserializer]
  Source[CoherentTerrainProvider] --> CLI
  Source --> Chunks[Originale Chunkpipeline]
  Source --> LOD[Client-LOD-Tiles / begrenzter Cache]
  Source --> Plans[Asynchrone logische Regionpläne]
  Native --> Chunks
  Chunks --> RegionFiles[Native .7rg / Blockänderungen]
  Plans --> SQLite[SQLite: UUID / Profil / Pläne / Laufstatus]
  Native --> Snapshot[Main-Thread-Snapshot / private signierte IPC]
  Snapshot --> Dashboard[Unabhängiges Dashboard]
```

Die neue `StandaloneWorldIntegration` ist eine IWE-Registrierung, keine erfundene Spiel-API. Die aktivierte Terrainkomponente registriert den Coherent-Planer vor Weltstart. `ServerWorldSession` behält den bisherigen Fixturepfad als Default, verwendet für eigenständige Welten jedoch echte logische Coherent-Pläne und einen separaten SQLite-Laufzähler. Native Voxeldeltas werden niemals in Planpayloads gespiegelt. Die gemeinsame Definition wird vor Start validiert und im DB-Identitätsdatensatz gesperrt.

Neue Welten benötigen weiterhin endliche native Metadaten-/Rasterdateien. Bootstrap und native Chunks sind getrennt: die Raster sind endlich vorgeneriert, die Voxelchunks werden bedarfsgesteuert bereitgestellt. Die spätere Erweiterung muss unter anderem DTM-Arrays, Bounds/Rand, Karte, Netzwerkpositionen und Physikkoordinaten ersetzen oder übersetzen.


## M5: kontrollierter Außenbereich (V3.4.0 b10)

Siehe [MILESTONE_5.md](MILESTONE_5.md), [b10-Grenzpfade](WORLD_BOUNDARY_ANALYSIS_B10.md), [Erweiterungsarchitektur](WORLD_EXPANSION_ARCHITECTURE.md) und [Nachweise/Startbefehle](WORLD_EXPANSION_VALIDATION.md). Die Samplinghülle und Außenchunkprobe sind experimentell; spielbarer Grenzübergang und automatisches natives Streaming sind nicht abgenommen. Kein neuer WorldBounds-/Strahlungs-Patch. Dashboard: `observedOutsideBootstrapChunks` zählt nur die im signierten Snapshot enthaltenen nativen Chunks; bei gekürzter Chunkkarte ist dies eine Untergrenze. Nicht mit erzeugten vollständigen Regionen oder begehbarem Terrain gleichsetzen.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.


## M6 – allgemeines prozedurales Weltmodell

M6 behandelt den Bootstrap nicht mehr als globale Weltgrenze und verwendet im eigenen Modus keinen M5B-Korridor. Globale Int64-Identitäten, dynamische chunkweise Interessen und native Datenbereitschaft sind getrennt. Native Regeln/RPC/TileEntities und Neustart wurden innen, unmittelbar außen und an entfernten positiven/negativen Teststellen geprüft. Echte Spielerplatzierung, vollständige native LOD-Grafik und globale Enginevirtualisierung bleiben offen.

Details: [Weltmodell](M6_WORLD_VIRTUALIZATION.md), [b10-Audit](M6_NATIVE_WORLD_AUDIT.md), [Blockinteraktionen](M6_BLOCK_INTERACTIONS.md), [Streaming](M6_STREAMING_ARCHITECTURE.md), [Nachweise und Start](M6_VALIDATION.md). Keine vollständig grenzenlose native Welt behauptet.

## Übernahme auf Thomas-PC / experimentelles LOD V2 (2026-11-03)

Der aktuelle lokale Aufbau und die tatsächlich neu geprüften Komponenten stehen
in `DEVELOPMENT_SETUP_THOMAS.md` und `M8_FULL_VALIDATION.md`. Neue Quellmodule:
`DecorationPlanning.cs` (reiner globaler Ankerplaner, noch keine native Deko) und
`LodQuality.cs` (clientseitige Detail-/Bildfehlersteuerung). Der optionale V2-Renderer
verwendet variable Gitter und tatsächliche M8-Oberflächenklassen. Siehe
`M8_WORLD_GENERATION_ARCHITECTURE.md`, `M8B_VEGETATION.md`, `M7_LOD_V2.md`.

Der native M8-Säulencache trennt jetzt Generatorinstanzen. Neue native Proben
vergleichen vollständige Chunkoberflächen mit LOD-Daten; diese Proben wurden
hier nur kompiliert, nicht im Dedicated Server ausgeführt. Frühere native
Abnahmen oben bleiben historische Nachweise.

## Client-Releases und Grafikoptionen (2026-11-04)

`tools/build-client-release.sh` verwendet die vorhandenen Compilerpipelines in
einem frischen Snapshot und veröffentlicht ausschließlich allowgelistete Dateien.
Versions-/Source-Build-Attribute, rekursive Manifeste und ZIP-Manipulationstests
sichern die Paketprovenienz. Öffentliche Weltprofile und ein isolierter Launcher
erhalten die bestehenden RuntimeGuard-/Handshake-/Weltprofilregeln.

`LodGraphicsSettings` kapselt lokale, atomar gespeicherte Renderoptionen; der
XUi-Controller ergänzt einen Tab der normalen Grafikseite. Der Renderer übernimmt
Revisionen ohne Terrainregenerierung. Eigene Kamera-/Material-/Meshänderungen
bleiben auf dem Hauptthread; Planung und Geometriedaten sind CPU-Arbeit.
Details: `CLIENT_RELEASE_BUILD.md`, `LOD_GRAPHICS_SETTINGS.md`.


## Playable Preview 1 – 2026-11-04

`AdvancedWorldGenerator.Sample/Column` liefern die finale gemeinsame Oberfläche für native Ausgabe, Bootstrap, World Manager und beide LOD-Höhenpfade. Optionaler `IweInfrastructurePlanner`: 64 gecachte, deterministische Korridorabschnitte; `NativeFeatureDecorator`: einmalige Platzierung auf frisch erzeugten Chunks im vorhandenen IWorldDecorator-Vertrag. Ein exakt geprüfter b10-Biomintensitätshook hält die Atmosphäre bei der gespeicherten Säulenbiom-ID. Siehe [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).


## Playable Preview 2 – 2026-11-04

Preview 2 ergänzt atomare ConnectActor-Anmeldung mit dem Modellprofil, reine Damage-Beobachter ohne Berechtigungsbypass, gemeinsame LOD-Coverage-/Seamregeln und ein zustandsarmes Client-HUD. Ein CPU-Task fragt begrenzte deterministische Pläne ab; Debugging lädt keine nativen Chunks oder SQLite-Daten. Straßenroute und Höhenzustand werden gemeinsam gesucht; Gebäude verwenden woodShapes:cube. Siehe M8_PLAYABLE_PREVIEW_2.md.


## Playable Preview 3

PP3 uses the native persistent TopSoil bit to select original block material encoding before the first terrain mesh. Original prefab discovery/registration is separated from fresh-chunk copying; a global descriptor and verified original base-layer summary feed native terrain and LOD. See M8_PLAYABLE_PREVIEW_3.md for limits.

## Playable Preview 4 additions

See [M8_PLAYABLE_PREVIEW_4.md](M8_PLAYABLE_PREVIEW_4.md) for the scoped native terrain mask bindings, verified shader-weight encoding, lazy settlement/parcel planning and original prefab catalog. `AdvancedWorldGenerator` supplies final city and original-prefab terrain heights to native chunks and LOD. `PoiSpatialIndex` persists partitioned Int64 metadata; native registrations and client metadata replication remain bounded. The new handshake-authorized public POI package does not expose server secrets or grant block authority. Quest candidate publication is withheld pending reset validation.

## PP5 regional planning and native rendering

See `M8_PLAYABLE_PREVIEW_5.md`. `RegionalWorldSettings` persists generation controls;
`RegionalRoadPlanner` builds canonical bounded east/north regional edges and a
spatial segment index. Cities retain a shared fitted terrain surface with variable
street spacing and a radial outer blend. Mapped original prefab loading and four
native rotations replace the previous unmapped catalog. Native rendering uses
scoped per-column halo masks and a private b10 shader bundle that neutralizes the
negative-coordinate sentinel. Original arrays, game assemblies and saved chunks
remain authoritative; no LOD or debug query generates native chunks.

## Playable Preview 6

PP6 extends the existing planners with a canonical metadata catalog, five
settlement classes, weighted zoning and bounded rural access planning.
`RuralPlanning.cs` shares the final height/material sampler with native chunks
and LOD. Runtime POI metadata uses a revisioned nearby window with upserts and
removals; the native teleporter list is refreshed on opening and while visible.
See [M8_PLAYABLE_PREVIEW_6.md](M8_PLAYABLE_PREVIEW_6.md) for compatibility states,
cache budgets, validation evidence and remaining limitations.


## PP7 finalization candidate: static coverage and map

`BuildingLodCoverage` computes whole-POI ownership from global stable registry IDs and renderer-ready source chunks. POIs sharing a source chunk switch as a group. `BuildingLodOwnership` arbitrates resident native imposters against custom chunk meshes without deleting POI metadata. Known modified chunks forbid pristine fallback. This is a bounded transitional fallback architecture; full distant hierarchical city coverage remains incomplete.

`GlobalMapViewport` separates an Int64-capable logical map center from small native UI offsets. `InfiniteMapAdapter` retains the native exploration database, marker metadata and map controls while replacing finite pan/recenter projection. Raster work and the additional tile-color cache are bounded; map panning never generates gameplay chunks. Native waypoint/teleport serialization remains Int32 and unsafe huge destinations are rejected. See `M8_PLAYABLE_PREVIEW_7.md` for exact validation limits.

A coherent client publishes its generator identity only after required runtime patches and event handlers have initialized. The handshake rejects a missing ready identity; reviewed original game method hashes remain mandatory.


## PP8 static object and coverage pipeline

See `M8_PLAYABLE_PREVIEW_8.md`. Tile meshes retain the source chunks actually excluded from their uploaded geometry; transitional terrain proxies are retired only when no visible height mesh needs them. Origin-only rebasing reuses tile-local geometry. Whole-building native fallback yaw converts IWE's pre-rotated prefab convention explicitly. Static model roots come from the authoritative snapshot/revision path, with deterministic native vegetation included in unseen snapshots. The client reads shared installed model LODs without instantiation and submits bounded instanced batches. No dynamic entity capture or distant gameplay activation is introduced. World-generation fingerprints and native saved data remain unchanged.

## Playable Preview 10

See [PP10 implementation and measured validation](M8_PLAYABLE_PREVIEW_10.md).
The shared generator now has 27 fingerprinted options, a catalog derived from
Vanilla biome definitions, and bounded wilderness planning. The existing admin
server provides authenticated world management and a preview using the same C#
planner. Map cache painting is separated from native exploration validation.
Existing saves are not silently migrated to the new generator fingerprint.
