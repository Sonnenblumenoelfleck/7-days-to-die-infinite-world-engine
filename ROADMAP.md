# Roadmap – Ziel V3.4.0 b9

> M8 (b10): versionierter Material-/Klimakern `advanced-materials-v1` für neue, explizit markierte Welten; echter Sand, Schichten und korrelierte Erzcluster. M8B–E sind nicht fertig. Nutzer bestätigt M7-Rejoin, Zombies und prozedurale Fernsicht; neue M8-Grafik-/Gameplayabnahme getrennt. [Architektur](M8_WORLD_GENERATION.md), [Materialien](M8_BIOME_MATERIALS.md), [Abnahme](M8_VALIDATION.md).

> M7 (b10): Nutzer bestätigt M6-Außenwelt und Blockpersistenz. Rejoinclip in `PlayerMoveController.updateRespawn → World.ClampToValidWorldPos` identifiziert und gezielt ersetzt; optionaler prozeduraler Quadtree-Meshrenderer sowie lokale native Höhensummaries implementiert. Echter Rejoin-/Vulkan-Nachweis bleibt offen. Siehe [M7-Abnahme](M7_VALIDATION.md), [Spielerpersistenz](M7_PLAYER_PERSISTENCE.md), [LOD-Architektur](M7_LOD_ARCHITECTURE.md).

> Aktueller b10-M6-Grenzfehler: Lifecycleursache nachgewiesen, verzögerte Clientbindung korrigiert; echte Survivalabnahme weiterhin offen. [Methoden, Patchdiagnosen und Live-Schritte](M6_BOUNDARY_ROOT_CAUSE.md).

> Meilenstein 4B: Eigenständige, selbst erzeugte `IWE_World_001` unter b10; nativer Offline-Weltstart, Coherent-Chunks/Rebuild/Persistenz und Dashboardmetadaten geprüft. Grafischer Multiplayer/Spawn/Kollision/LOD noch offen. Siehe [Bootstrap](IWE_WORLD_BOOTSTRAP.md), [Weltformat](IWE_WORLD_FORMAT.md) und [Abnahme](IWE_WORLD_GENERATION_VALIDATION.md).


> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


## Erreicht

1. **Core-Meilenstein:** unveränderte Koordinaten-/Regions-/Event-/SQLite-Implementierung; 11 Testgruppen, 3291 Assertions.
2. **Phase 2, lokaler Integrationskern:** echte Dedicated-Server-Assemblies analysiert und mit dem Client verglichen; installierbare getrennte Pakete; Hash-/Rollenprüfung; native Mod-Events; lesende Weltanbindung; World Manager und SQLite im echten Offline-Server; kontrollierter Shutdown und Wiederherstellung über echte Prozessneustarts. Client-Mod im echten Headless-Prozess geladen und heruntergefahren. Keine IWE-Harmony-Patches.

## Vor vollständigem Abschluss von Phase 2 offen

- Normaler Serverstart mit funktionierenden Sockets/Plattform-Backends und Vergleich zur Vanilla-Baseline außerhalb der Sandbox.
- Echter Clientbeitritt, Versionspakete in beiden Richtungen, falsche/fehlende Mods, Timeout, Disconnect und erneuter Beitritt.
- Native Chunks und Spieler in nichtleeren Beobachtungen; Ladung/Entladung und originale Spielmechaniken regressionsprüfen.
- Linux-Client mit GPU/Display und Vulkan; Rendering und Navigation. EAC und Windows separat untersuchen.
- Optionaler allgemeiner Manager-Drain für weitere Modul-Leases, laufende Flushes/Autosave und dokumentierte Backup-/Restore-Verfahren.

Die erfolgreichen Offline-Läufe und der Headless-Clienttest reichen für eine vollständige Multiplayer-/Rendering-Abnahme nicht aus. Meilenstein 2 bleibt deshalb insgesamt offen.

## Danach

3. **Generierung:** RWG-Eignung experimentell prüfen, keine Abschnittsunterstützung voraussetzen. Erst nachgewiesene Provider-/Dateipipeline, dann Terrain-/Biomkontinuität, Gewässer, Straßen und POIs.
4. **Multiplayer-Weltverwaltung:** zwei entfernte Spieler, gemeinsame Regionen, authoritative Änderungen, Wiederverbindung, Paketverlust und Crash/Restore. Ein frühes Versions-/Weltaktivierungs-Gate gesondert verifizieren.
5. **Skalierung:** 16K vor 32K; RAM, Tickzeit, Generierung, DB, Mesh-/Physiklast und Bandbreite messen. Int64 im Core ist weiterhin kein Beleg für unbegrenzte native Simulationskoordinaten.

Nach wesentlichen Änderungen kompilieren, relevante Tests ausführen und Ergebnisse mit ihren Grenzen dokumentieren. Keine Freigabe ausschließlich aufgrund vorhandener Interfaces oder kompilierbarer Patches.


## Meilenstein 3 – aktueller Arbeitsstand

Übernommen und gegengeprüft: reale Multiplayerlogs des bisherigen Builds. Neu umgesetzt: Chunk-/Spielerwerte -> IWE-Regionsinteressen mit geschützten Leases, abgetasteten Übergangsereignissen, begrenzter Hintergrundarbeit und Shutdown-Drain. Native Datentypen und mehrere voneinander unabhängige Grenzen wurden untersucht. Zwei persistent gespeicherte Höhen-Fixtures teilen eine deterministische Kante bei X=3072; sie sind kein natives Terrain.

Als Nächstes außerhalb der Sandbox: neue Pakete im Multiplayer regressionsprüfen, positive Regionswechsel innerhalb der bestehenden Karte, negative Versionsantwort, Wiederverbindung und konkrete native Blockpersistenz. Vulkan separat von OpenGL abnehmen. Danach eine vollständige, endliche Testwelt-Dateipipeline und Terrain-/Biome-/POI-/Map-/Physik-/Netzpfade für echte Außenchunks nachweisen. Keine pauschale Grenzaufhebung vor Bereitstellung gültiger Daten.

Der reale Übergang über eine ursprüngliche native Weltgrenze bleibt offen. Details und Tests in MILESTONE_3_VALIDATION.md; kein Abschluss allein wegen des isolierten Höhenfeldtests.

## Dedicated Server Management Dashboard – V3.4.0 b9

- Implementiert: separater lokaler Webprozess, authentifizierte API, native Snapshot-/Command-Bridge, Spieler-/Regions-/Chunkansichten, relative Int64-Karte, begrenzte Metrikhistorie, IWE-Logviewer, Diagnoseexport, native Rechteänderung und Kick-Anforderung.
- Automatisch geprüft: HMAC/Queue/Thread-Dispatch, API/Auth/CSRF/Host, Int64, Parallelität, Offline/Reconnect, Simulationstrennung. Native Offline-Rechtevergabe und -entfernung inklusive XML-Speicherung über echten Server nachgewiesen.
- Noch offen: Browserabnahme über echte HTTP-Sockets, verbundene Spieler im neuen Dashboard, effektiver Online-Rechteentzug/Crossplattform-/Gruppenfälle, echter Kick und fortlaufender Spielbetrieb während Dashboardausfall. Abnahmeplan in DASHBOARD.md.
- Ban/Unban/Teleport bleiben sichtbar deaktiviert. Keine zusätzlichen Weltgrenzen oder nativen Terrainchunks durch das Dashboard. Keine gemessene Performanceverbesserung behauptet.
- Der Dashboard-Meilenstein ist **teilweise umgesetzt, nicht vollständig abgenommen**.

## Meilenstein 3B/4 – RWG / natives Terrain

- Originale 6144er-RWG-Welt mit festem Seed generiert, gestartet, gespeichert und erneut gestartet: offline nachgewiesen.
- Deterministische Planungsinterfaces, überregionale Geisterkanten, reservierte Featurekorridore, priorisierte/budgetierte Schedulerfassade, separate Leases und SQLite-Reopen: 383 neue Assertions.
- Optionaler nativer Befüllungsadapter: echte Chunks, native Dichten/Blöcke/Höhen, native Dekoration und konkrete `.7rg`-Mutation über Prozessneustart nachgewiesen. Standardmäßig nicht installiert/aktiv.
- Offen: A = neuer RWG-Multiplayerlauf; B = Clientübertragung/Rendering/Kollision; C = echter Spielerübergang über X=512 und gemeinsame Persistenz. Kein Stufenabschluss aus Offline-Daten abgeleitet.
- Nächster technischer Schritt: Live-Abnahme, danach konsistente native Höhen-/Normal-/Reset-/Clientmap-Abhängigkeiten und Integration der Plan-Queue. Keine bloße Vergrößerung erlaubter Spielerpositionen, kein unbelegtes abschnittsweises RWG.

## Meilenstein 4A

- Implementiert: gemeinsame deterministische v2-Terrain-/Dichte-/Biomedaten, native Layers/Oberflächen, sechs Formklassen, kontrolliertes Fenster aus 16 Regionen, begrenzte dynamische LOD-Tilequelle am realen Clientpfad, Wiederverwendung/Freigabe und Profilidentität im vorhandenen Handshake.
- Daten-/Prozessnachweise: native Höhen/Biome/Oberfläche, siebenparametriger Teilreset, konkrete Mutation über Prozessneustart; Headless-Client mit 289 Tile-Interface-Stichproben ohne Vanilla-Innenzugriffe. Bestehende Tests erhalten.
- Offen: tatsächliche v2-Darstellung/Kollision, sichtbarer Near/Far-Übergang, negativer Netzwerkprofiltest, mehrere Spieler, volle Farb-/Wasser-/POI-/Nav-Konsistenz und äußere Weltbereiche. Das ältere height-v1-Rendering wurde vom Betreiber gemeldet, ersetzt diese v2-Abnahme aber nicht.
- Keine globale Strahlungs-/Boundsabschaltung, kein unbegrenzter Native-WorldExtent und keine Performanceverbesserung behauptet. **4A bleibt teilweise offen**, bis der Live-Abnahmeplan in MILESTONE_4A.md erfüllt ist.

## Portierung auf b10 – Offlineabnahme erfolgreich, Liveabnahme offen

- Tatsächlicher b10-Server mit eigenem Profil freigegeben, Originaldateien unverändert; sämtliche Standard-/Terrainpakete gegen b10 kompiliert.
- NativeRegionLink, Coherent-Generierung, Teil-Rebuild, Blockmutation/SQLite über Neustart sowie signierte Dashboard-/Admin-Bridge am echten b10-Server geprüft. height-v1-Neustart und Standardwelt mit deaktiviertem Experiment ebenfalls erfolgreich.
- Client und Server mit identischem Profil und IWE-Build vorbereitet; Client headless einschließlich LOD-Datenquelle erfolgreich.
- Offen: echter Netzwerk-Handshake, beitretende Spieler mit Online-Rechten und Vulkan/LOD-Rendering. Befehle in B10_MIGRATION.md. Keine automatische Save-Migration und kein gemischter b9/b10-Betrieb.

## Meilenstein 4B – eigenständiger endlicher Bootstrap

Implementiert und offline geprüft: selbst geschriebene Raster/Metadaten/Spawnpunkte, native `main.ttw`-Serialisierung ohne Weltkopie, 4096er-Weltstart unter b10, native Coherent-Chunks und Teil-Rebuild, `.7rg`-Mutation über Neustart, UUID-/Profil-/Sampler-Lock, Coherent-Regionplanung in SQLite, Metadaten im Dashboard und Headless-LOD-Datenquelle. Bestehende Module und Tests bleiben erhalten.

Offen: neuer grafischer Multiplayerbeitritt, echter Spawn, Kollision, Karte und sichtbarer LOD-Übergang. Kein Abschluss von 4B vor dieser Abnahme. Danach: eigenes Wasser-/Feature-/Vegetationsplanning und Ersatz der endlichen Raster-/Bounds-/Koordinatenverbraucher. Keine unbegrenzte Welt aus einem selbst erzeugten 4096er-Raster ableiten.


## M5: kontrollierter Außenbereich (V3.4.0 b10)

Siehe [MILESTONE_5.md](MILESTONE_5.md), [b10-Grenzpfade](WORLD_BOUNDARY_ANALYSIS_B10.md), [Erweiterungsarchitektur](WORLD_EXPANSION_ARCHITECTURE.md) und [Nachweise/Startbefehle](WORLD_EXPANSION_VALIDATION.md). Die Samplinghülle und Außenchunkprobe sind experimentell; spielbarer Grenzübergang und automatisches natives Streaming sind nicht abgenommen. Kein neuer WorldBounds-/Strahlungs-Patch. Dashboard: `observedOutsideBootstrapChunks` zählt nur die im signierten Snapshot enthaltenen nativen Chunks; bei gekürzter Chunkkarte ist dies eine Untergrenze. Nicht mit erzeugten vollständigen Regionen oder begehbarem Terrain gleichsetzen.


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.

## M6 – autoritatives Weltmodell statt Testkorridor

M6A: allgemeines IweInfiniteWorld, getrennte Gültigkeit/Bereitschaft, globale Identitäten, native Fenster- und Clientrenderprojektionen sowie systematisches b10-Abhängigkeitsinventar implementiert. Der vollständige Engine-Audit bleibt fortzuführen.

M6B: allgemeine Terrainhooks und native Interaktionsbereitschaft statt geografischer Sonderfreigabe; native Regeln/RPC/TileEntities und Wiederherstellung an vier Stellen einschließlich ferner und negativer Koordinaten getestet. Echte Spielerplatzierung und grafische Survivalabnahme bleiben offen.

M6C: spielerabhängige, priorisierte und deduplizierte Chunkinteressen/Requests implementiert. Native Queuebudgetierung vorhanden, ursprüngliches Unload und Regiontracking weiterverwendet. Mehrspieler-, schneller Reise-, Abbruch- und Langzeitnachweise fehlen.

M6D: exakte Koordinatenfenster und globale Persistenzidentitäten als isolierte Komponenten implementiert; keine tatsächliche Unity-/Netz-/Entity-/Dateivirtualisierung. Native LOD-Renderfenster, Wasser, AI-/Spawn-/Map-/Fahrzeuggrenzen und korrupte native Dateien bleiben technische Blocker. Keine grenzenlose native Welt behaupten.

Siehe M6_WORLD_VIRTUALIZATION.md, M6_NATIVE_WORLD_AUDIT.md, M6_BLOCK_INTERACTIONS.md, M6_STREAMING_ARCHITECTURE.md und M6_VALIDATION.md.

## Übernahme Thomas / neuer Teilmeilenstein (2026-11-03)

- Lokale b10-Clientassembly bestätigt, isolierte Build-/Regression-Snapshots und
  portable Installationstests eingerichtet; historische Artefakte bleiben erhalten.
- M8-Cachefehler beim Wechsel der Generatorinstanz behoben. Die beobachtete
  großflächige Forest/Schnee-Abweichung ist noch nicht abschließend aufgeklärt.
- Globaler Vegetations-Ankerplaner implementiert und offline geprüft. Native
  Platzierung, Footprints, Persistenz und synchronisierte DecoMap bleiben offen.
- Experimentelles LOD V2 implementiert: variable Raster, projizierte
  Fehlerabschätzung, Oberflächenklassen, 16-km-Planung und Qualitätsprofile.
  Vulkan-/Übergangs-/GPU-Abnahme und vollständige Featureintegration fehlen.
- M8C/M8D/M8E bleiben offen; keine Gewässer, Straßen oder Städte behauptet.

Nächster kritischer Schritt: separat installierten Dedicated Server exakt prüfen,
neue native 256-Säulen-/LOD-Probe ausführen und Spieleranzeige/gespeicherte
Biomdaten am Fehlerstandort abgleichen. Keine Bestandswelt regenerieren.
Details: `M8_FULL_VALIDATION.md`, `DEVELOPMENT_SETUP_THOMAS.md`.

## Release-/Optionsmeilenstein (2026-11-04)

Implementiert: reproduzierbares Linux-Client-ZIP, strenge Release-Allowlist und
Source-Build-Prüfungen, öffentlicher Profil-Export, isolierter Client-Launcher,
IWE-Tab in den nativen Grafikeinstellungen, lokale Persistenz und Laufzeitrevisionen.
Native Controllerprüfungen sind von der noch fehlenden grafischen Vulkan-Abnahme
getrennt. Die grundsätzliche V2-Verbesserung ist ein neuer positiver Nutzer-Livebefund.

Die erweiterte native M8-Probe besteht auf diesem Rechner auch nach Neustart:
256 finale Säulen je Standort, fünf Standorte, Native-/LOD-/Biomkonsistenz und
Blockmarker. Der konkrete Forest/Schnee-Livefehler ist noch nicht lokalisiert.
Native Vegetation, Hydrologie, Straßen, Brücken, Städte und Gameplay-POIs bleiben
folgende eigenständige Meilensteine; keine Aktivierung durch diesen Release.


## Playable Preview 1 – 2026-11-04

Playable Preview 1 implementiert den Join-/Runtime-Streamingfix, gemeinsame finale Oberflächen, native Vegetation sowie erste Asphalt-/Feldwege und Blockhütten. Vulkan-/Fahrzeug-/Multiplayerabnahme, vollständige Original-POIs, Brücken und Hydrologie bleiben eigene offene Schritte. Detailstand und Abnahmebefehle: [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).


## Playable Preview 2 – 2026-11-04

Playable Preview 2: Profilfehler der nativen Spieleranmeldung und Actor-Leak korrigiert; Native-Damage-Beobachtung, optionales HUD, stabilisierte LOD-Auswahl/Nahtgeometrie, stark gefilterte Straßen und echte Würfelhütten implementiert. Vollständige Spieler-/Netzwerk-/Spielweltabnahme ist offen; die frische Clientroot verlangt persönliche EULA-Bestätigung. Siehe M8_PLAYABLE_PREVIEW_2.md.


## Playable Preview 3

PP3: native rendering input repair and first registered original remnant are under native validation. Full prefab catalog selection, populated loot validation, client POI metadata replication, sleepers/quests, configurable density and paged native registry remain open. See M8_PLAYABLE_PREVIEW_3.md.

PP3 native milestone passed: 21 regression commands, b10 generation/restart, native original-POI position finder and POI/tree DamageBlock API persistence. Matching headless UI/mesh tests passed. Clean live pair `pp3-live-01` is prepared. No pixel or multiplayer acceptance; loot-bearing POIs and extended registry integration remain open. Evidence: `artifacts/validation/playable-preview-3-20261105T223424Z/SUMMARY.json`.

## Playable Preview 4 status

Implemented: deterministic hamlets/villages/small towns, blended terrain plane and lot preparation, arterial/residential orthogonal grids, grade-checked rural exits, six audited original prefab types and tier/tag-preserving client metadata delivery. Scoped native shader-input correction replaces finite biome masks for IWE terrain. See [PP4 evidence and limitations](M8_PLAYABLE_PREVIEW_4.md). Mandatory visual color comparisons, native difficulty/finder UI acceptance, live loot/sleeper behavior and quest resets require separate evidence. Future work includes active-player-aware registration eviction, arbitrary grid orientations and complete inter-city routing.

PP4 final dated evidence: `artifacts/validation/playable-preview-4-20261106-f4d3d199/`. Final build `eecd174626c021365c33abc4`: visible native finder with 36 POIs and native tier 1/2 entry UI verified in an actual OpenGL multiplayer client. See `M8_PLAYABLE_PREVIEW_4.md` for source-build distinctions, successful native persistence tests and remaining color/Vulkan/loot-interaction/sleeper/quest limitations. This is a partial acceptance.

### PP5 implementation

Mapped native prefab loading and four rotations, coordinate-sentinel terrain
shader correction, per-column biome halo masks, persisted regional settings,
four settlement sizes, variable street spacing, radial city blending and a
canonical connected regional road backbone are implemented. See
`M8_PLAYABLE_PREVIEW_5.md` for measured acceptance and remaining road-earthwork,
biome lifecycle, asset-diversity, vehicle, Vulkan and quest work.
