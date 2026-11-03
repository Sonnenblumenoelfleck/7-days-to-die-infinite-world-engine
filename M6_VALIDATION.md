# M6 – Validierung und Linux-Liveabnahme

> Neuer Nutzer-Livebefund für M7: Außenterrain wird dargestellt, künstliche Randstrahlung entfällt und Außenblockänderungen persistieren. Der weiterhin vorhandene Rejoinclip ist separat in [M7-Spielerpersistenz](M7_PLAYER_PERSISTENCE.md) aufgeklärt. Historische Offline-/Livegrenzen dieses Dokuments bleiben zeitlich eingeordnet.

> Kritischer M6-Grenzfehler (2026-11-03): echter Client feuert `GameStartDone` vor `createWorld`; die frühe M6-Weltbindung blieb dadurch ungültig. Verzögerte, handshakengesicherte Bindung und begrenzte Laufzeitdiagnostik implementiert. Survival-Reparatur noch nicht live bestätigt. Siehe [Root-Cause und Diagnoseabnahme](M6_BOUNDARY_ROOT_CAUSE.md).

Zielversion 7 Days to Die V3.4.0 b10. **M6 ist nicht als grenzenlose native Welt abgeschlossen.** Der Stand trennt allgemeines Coremodell, native Offlinefunktion, grafischen Multiplayer und noch offene Virtualisierung.

## Reparaturprüfung 2026-11-03

Build `70fdbacad1a9131a54ae7506`: alle bestehenden Regressionen plus 11 Lifecycle-Assertions, 13 kompilierte Clientverträge und sechs Diagnoseparserprüfungen bestanden. Der reale alte Clientbuild fällt beim neuen Lifecycle-Regressionscheck durch. Frische Roots `iwe-boundary-fix-20261103-{server,client}` enthalten passende Pakete und aktive Diagnosevorbereitung. Native Erststart-/Neustart-/RPC-/TileEntity-/SQLite-Prüfungen und headless Client-Patchinstallation erfolgreich. Echter Survivalgrenzübergang bleibt offen; siehe [genaue Belege und Startbefehle](M6_BOUNDARY_ROOT_CAUSE.md).

## Reproduzieren

```bash
bash tools/test-iwe-m6.sh NEUER_PREFIX
```

Dies baut beide Standard- und Terrainrollenpakete, führt die bestehenden Regressionen und M6-Architekturprüfungen aus, erzeugt eine neue unabhängige Bootstrap-Welt und startet zwei echte native Serverprozesse sowie den headless Client. Neue Verzeichnisse sind zwingend; bestehende Welten werden nicht überschrieben oder automatisch migriert.

Einzelschritte nach dem Paketbau:

```bash
bash tools/run-iwe-infinite.sh prepare iwe-m6-live
bash tools/run-iwe-infinite.sh offline iwe-m6-live
bash tools/run-iwe-infinite.sh validate iwe-m6-live
```

M6 verwendet `.iwe-infinite` mit eigener Modussperre und Generatorhandshakekennung. Es verwendet keine M5-Korridormarker. Experimente bleiben standardmäßig deaktiviert; RuntimeGuard, Rollenprüfung, Methodenprüfung und bestehende Dashboardauthentifizierung bleiben aktiv. Die 4096er-Raster werden ausschließlich selbst für die Initialisierung erzeugt; kein Navezgane-Kopieren.

## Native Proben

Der explizite `IWE_M6_PROBE=1` liefert synthetische Interessenpositionen, **keine erfundenen Spieler oder Clientbestätigungen**. Die Engine generiert/lädt echte Chunks:

| Teststelle | Native Chunkkoordinate | Blockmarkierung | Native Regiondatei |
|---|---|---|---|
| Innerhalb Bootstrap | (0,0) | (1,20,1) | r.0.0.7rg |
| Früherer positiver Rand | (128,0) | (2049,20,1) | r.4.0.7rg |
| Mehrere Regionen entfernt | (384,192) | (6145,20,3073) | r.12.6.7rg |
| Negative entfernte Stelle | (-384,-192) | (-6143,20,-3071) | r.-12.-6.7rg |

An jeder Stelle verlangt der Probe reale Identität, Höhe und Biom, logische Gültigkeit und Interaktionsbereitschaft. World.CanPlaceBlockAt wird aufgerufen; Platzieren/Entfernen erfolgt über World.SetBlocksRPC, nicht nur SetBlockRaw. Zusätzlich wird `cntWoodWritableCrateInsecure` angelegt und eine echte TileEntity verlangt. Im Neustart müssen Luftmarkierung und Container samt TileEntity wiederhergestellt sein. Das beweist native serverinterne Regeln/RPC/Persistenz, **keine Platzierung aus einem echten Clientinventar**.

Der Clientprobe prüft den originalen ITileArea-Datenadapter an positiven/negativen entfernten Tiles. `M6_LOD_DATA_PROBE` bedeutet gemeinsame Höhenwerte ohne Vanilla-Fallback, nicht erzeugte GPU-Terrainobjekte oder visuell korrekte Splat-/Materialdaten.

## Core- und Architekturprüfungen

69 zusätzliche M6-Assertions prüfen unter anderem Int64-Gültigkeit unabhängig vom Bootstrap, negative Floor-/Modulo-Abbildung, gleiche 49-Chunk-Interessen an verschiedenen Orten, gemeinsame Referenzen, Wechsel weit entfernter Interessen, Missing-/Ready-/Mappingzustände, individuelle Bestätigungen, Ablauf/Unload, Parallelität und getrennte Clientrenderursprünge. Vier zusätzliche coherent-Prüfungen betreffen globale LOD-Daten und gemeinsamen Terrainservice. Die bestehenden Tests bleiben erhalten.

`tools/test-m6-architecture.py` verhindert die Wiedereinführung von Bootstrap-/Korridorkonstanten in den generischen Pfad, prüft das getrennte Bewegungsprädikat und verbietet einen globalen GetWorldExtent-Patch. Das sind Quellregressionen, keine formale Vollständigkeitsgarantie.

## Grafische Liveabnahme

Vorbereitete Umgebung bzw. einen eigenen Prefix in drei Terminals starten:

```bash
bash tools/run-iwe-infinite.sh server iwe-m6-ready
bash tools/run-iwe-infinite.sh client iwe-m6-ready
bash tools/run-iwe-infinite.sh dashboard iwe-m6-ready
```

Client mit Vulkan, Verbindung `127.0.0.1:26910`, EAC deaktiviert; Dashboard standardmäßig 127.0.0.1:8080 mit bestehender Anmeldung. Die Offlineprobe wird beim Livestart entfernt. Neue Anfragen entstehen aus echten Spielerpositionen, nicht aus den vier Teststellen.

Abnahme zu Fuß und ohne God-/Flymode:

1. Normaler Join und Spawn; Chunk-/Clientbereitschaft abwarten.
2. X≈2000,Z≈0 erreichen, über X=2048 laufen; keine Endmeldung, künstliche Strahlung oder Rückstellkraft.
3. Stehen, springen, landen; außerhalb platzieren/abbauen, Inventarverbrauch und Synchronisierung prüfen.
4. Mehrere Regionen weitergehen, Rückweg, negative X-/Z-Richtungen. Ein einzelner Übergang ist kein Unendlichkeitsnachweis.
5. Türen, Containerinhalte, Schaden/Upgrade, TileEntities, Landclaims und blockabhängige Regeln prüfen.
6. Zweiter Spieler in anderem Bereich; Disconnect/Reconnect, Unload/Reload und vollständiger Serverneustart. Änderungen und Containerinhalte müssen erhalten bleiben.
7. Schnelle Bewegung und künstlicher Rückstau: fehlende Daten dürfen nur temporär Bewegung blockieren, nicht zu falscher Weltgültigkeit oder Fallthrough führen.
8. LOD, Materialien, Vegetation, Wasser, Spawn/Respawn, Fahrzeuge und AI getrennt prüfen; bekannte offene Pfade im Audit berücksichtigen.

`M6_CLIENT` protokolliert lokale Kollisionsbereitschaft und Aufnahme des korrelierten Grants. `M6_MAPPING_REQUIRED` ist eine native Übersetzungsgrenze, kein geografisches Weltende. `M6_METRIC` sind gemessene Interessen/Requests; keine simulierten Spielerzahlen. FELLTHROUGHWORLD, unbekannte Patches und Handshakefehler sind Abnahmefehler.

## Noch nicht nachgewiesen

Kein neuer grafischer Multiplayerlauf, keine echte Spielerplatzierung, keine vollständige native LOD-Grafik, kein globaler Int64-Entitytransport und kein funktionsfähiger nichtidentischer Simulationsursprung. Bootstrap-Clamps für einzelne Spawn-/Quest-/Map-/Fahrzeugpfade sowie Wasser/Materialabhängigkeiten sind nicht vollständig ersetzt. Beschädigte `.7rg` und sämtliche nativen Fehler-/Recoverypfade sind noch separat zu validieren. Keine Performanceverbesserung behauptet.

Die tatsächlich ausgeführten Laufpfade, Buildkennung und Testergebnisse werden im Abschlussabschnitt festgehalten; frühere M5B-Godmode-/Renderingbeobachtungen werden nicht als M6-Survivalnachweis übernommen.

## Ausgeführter Stand – 2026-11-03

Endgültiger Paket-/Quellbuild `ca727a65baca9f125daf7058`. Vorbereitet: `artifacts/integration/iwe-m6-ready-server` und `iwe-m6-ready-client`. Beide Standard- und Terrainrollenpakete stimmen mit dem aktuellen C#-Quellhash und den b10-Assemblies überein.

Erfolgreich ausgeführt:

- Bootstrapstart, nativer Erstlauf, vollständiger Prozessneustart und headless Client: Exitcode 0, Lifecycleauswertung ohne IWE-Fehler.
- An allen vier Stellen: echte native Identität, gemeinsame Höhen/Biome, logische Gültigkeit unabhängig vom Bootstrap, native Platzierungsgeometrie, Block-RPC sowie Container-Tile-Entity.
- `m6-first.log`: alle vier Markierungen und TileEntities created. `m6-restart.log`: alle vier restored.
- Client: `M6_LOD_DATA_PROBE samples=578 outsideBootstrap=true nativeGraphics=false`.
- `logs/m6-validation.json`: SQLite-Integrität ok, Laufzähler nach Dashboardlauf 4, keine behauptete Spielerplatzierung oder native LOD-Grafik.
- Core: bestehende 3291 Assertions + 50 M5B + 69 M6; Integration 33; M3 2547; Generation 383; coherent 55596; Version/Handshake 19; Adminprotokoll 24; Bootstrap 1538.
- Python-Kompatibilität 5, Dashboard einschließlich neuester Telemetrie 21, Bootstrap 6, Außenevidenz 7, M5B-Liveparser 3, M6-Architektur 5. JavaScript-Syntax erfolgreich.

Die nativen Nachweise verwenden exakt denselben Codepfad an allen Teststellen; nur die ausdrücklich als Offlinefixture gekennzeichnete Interessenquelle enthält deren Koordinaten. Die Zielpunkte sind keine erlaubten Weltzonen.

Nicht ausgeführt: echter Vulkan-/Multiplayerlauf, echte Spielerplatzierung, Türen-/Inventar-/Landclaim-Synchronisierung, AI/Wasser/Fahrzeuge in entfernten Regionen, globale Fenstertranslation, korrupte native Regionen und Langzeit-/Backpressurebenchmark. M6A–D bleiben entsprechend teilweise offen. Das technische Int16-Abbildungslimit ist nicht als getestete Reichweite ausgegeben; tatsächlich belegt sind die vier oben aufgeführten nativen Offlinepunkte.

Zusätzlich erfolgreich: `logs/m6-dashboard-bridge.json` – echte signierte Bridge, erkannte Instanz/PID, Leser-Reconnect, originaler Offline-Adminrechtezyklus und Offlinezustand nach Shutdown. WorldType ist `IWE procedural / native prototype`, maximal 49 gemessene Zielchunks im Probelauf. Keine simulierten Online-Spieler oder Clientzulassungen. Loopback-Socketprobe weiterhin PermissionError/Operation not permitted; `/dev/dri` fehlt.

Native Kontrollprüfung: `artifacts/integration/m6-vanilla-control` startet eine getrennte Navezgane-Kopie mit passivem Standard-IWE und deaktiviertem optionalem Terrainpaket. Exitcode 0, keine M6-/coherent-/Korridoraktivierung, regulärer Shutdown. `logs/m6-control-validation.json`. Das ist eine echte deaktivierte Nativeprüfung, jedoch kein grafischer Vanilla-Spieltest. Originalinstallation und produktive Spielstände bleiben unberührt.
