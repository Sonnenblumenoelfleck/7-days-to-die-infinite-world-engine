# Infinite World Engine (IWE)

> M8A/b10: separat aktivierte, versionierte Material-/Biompolitik am bestehenden verifizierten Terrain-Dichtefüllpfad. Keine neuen ungeprüften Patchziele, keine Migration von M7-Saves. M8B–E bleiben offen. [M8-Abnahme](M8_VALIDATION.md).

> M7-Teststand für b10: gezielte Rejoin-Clamp-Korrektur und optionaler prozeduraler Mesh-LOD-Renderer. Frische vorbereitete Roots `iwe-m7-20261103-{server,client}`. Native Datei-/Mesh-API-Prüfungen bestanden; echter Rejoin und Vulkan-Fernsicht noch offen. [Start und Abnahme](M7_VALIDATION.md).

> Kritischer M6-Grenzfehler (2026-11-03): echter Client feuert `GameStartDone` vor `createWorld`; die frühe M6-Weltbindung blieb dadurch ungültig. Verzögerte, handshakengesicherte Bindung und begrenzte Laufzeitdiagnostik implementiert. Survival-Reparatur noch nicht live bestätigt. Siehe [Root-Cause und Diagnoseabnahme](M6_BOUNDARY_ROOT_CAUSE.md).

> Meilenstein 4B: Eigenständige, selbst erzeugte `IWE_World_001` unter b10; nativer Offline-Weltstart, Coherent-Chunks/Rebuild/Persistenz und Dashboardmetadaten geprüft. Grafischer Multiplayer/Spawn/Kollision/LOD noch offen. Siehe [Bootstrap](IWE_WORLD_BOOTSTRAP.md), [Weltformat](IWE_WORLD_FORMAT.md) und [Abnahme](IWE_WORLD_GENERATION_VALIDATION.md).


Modulares C#-Fundament, Engine-Anbindung und erste native Regionsverknüpfung mit b9-Referenzstand und laufender Portierung auf **7 Days to Die V3.4.0 b10**. Die originale Simulation, Physik, KI, Chunkverwaltung und Darstellung bleiben beim Spiel. Keine spielbare 32K-Welt.

**Aktueller Portierungsstand:** Dedicated Server und Steam-Client sind auf **V3.4.0 b10** verifiziert. Beide Standard-/Terrainmodpakete sind mit gleicher IWE-Quellcodekennung und identischem Coherent-Profil installiert. Echte Offlineproben bestätigen native Generierung, Teil-Rebuild, Blockpersistenz und SQLite über Neustart, signierte Dashboarddaten und originale direkte Adminrechte. Der Client besteht den headless Mod-/LOD-Datenlauf. Echter b10-Multiplayer, Online-Spielerrechte und grafischer Vulkan/LOD-Übergang bleiben offen. Siehe [Versionsmatrix](VERSION_COMPATIBILITY.md), [Startbefehle](B10_MIGRATION.md) und [Abnahme](VALIDATION.md). Historische Nachweise unten beziehen sich auf b9, sofern nicht ausdrücklich anders angegeben.

Bereits vorbereitet: `bash tools/b10-live-test.sh check`, anschließend in getrennten Terminals `server`, `client` und `dashboard` als Argument verwenden. Kein erneutes `prepare` auf vorhandenen Testroots.

Der Core-Meilenstein bleibt erhalten: Int64-Koordinaten, lokale Origin-Abbildung, World Manager, Events, Regionsleases, deterministische Fixtures und transaktionale SQLite-Persistenz. **11 Testgruppen / 3291 Assertions** bestehen weiterhin.

Die neue Server-Mod wurde im echten Linux-Dedicated-Server geladen. In einer isolierten **Offline-Testwelt** funktionieren Weltstart, Core-/Managerinitialisierung, kontrollierter nativer Shutdown und Wiederherstellung nach echten Prozessneustarts. Die Client-Mod wurde im echten Linux-Client **headless** geladen und heruntergefahren. Die inzwischen ausgewerteten externen Multiplayerlogs belegen Weltbeitritt, positiven Versionsaustausch auf beiden Seiten und native Zu-/Abgänge mit bis zu 289 Serverchunks. Dieser konkrete Lauf nutzte OpenGL; Vulkan ist bisher nur in einem separaten Startlog belegt.

## Build und Tests unter Ubuntu

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/test-milestone3.sh
bash tools/build-mods.sh
```

Der Build nutzt vorhandenes Mono und den regulären C#-Compiler aus einer lokalen Proton-Installation; alternativ `MCS_PATH` setzen. Core-/Hostingtests verwenden Framework-4.7.2-Referenzen, die Bridges die echten jeweiligen V3.4.0-b9-Spiel-/Mono-Assemblies. Keine Downloads oder Assemblymanipulationen. Ein .NET-SDK-/MSBuild-Build wurde mangels SDK nicht durchgeführt.

Installierbare Ausgaben: `artifacts/mods/server/InfiniteWorldEngine/` und `artifacts/mods/client/InfiniteWorldEngine/`. Die Linux-Server-Mod benötigt Mono.Data.Sqlite und native `libsqlite3.so.0`; der Client benötigt keine Datenbank. Spielassemblies werden nicht verteilt. EAC wird für diese Tests deaktiviert.

Der neue NativeRegionTracker hält IWE-Leases anhand von Chunk-/Spielerinteressen, erkennt abgetastete Regionswechsel und begrenzt Hintergrundarbeit. **2547 neue Assertions** ergänzen die bestehenden Tests. Ein isolierter Zwei-Regionen-Höhenfeldtest an X=3072 ist persistent und randkonsistent; er erzeugt keine nativen Terrainchunks. Die Originalweltgrenzen bleiben unverändert.

## Dokumentation

- [INSTALLATION_UBUNTU.md](INSTALLATION_UBUNTU.md): Werkzeuge, SteamCMD, Build, getrennte Testumgebungen und Installation.
- [SERVER_INTEGRATION.md](SERVER_INTEGRATION.md): tatsächlicher Lifecycle, lesende Engine-Anbindung und Speicherhoheit.
- [CLIENT_INTEGRATION.md](CLIENT_INTEGRATION.md): Clientpaket und präzise Testgrenzen.
- [HARMONY_PATCHES.md](HARMONY_PATCHES.md): Standardpakete ohne IWE-Patches; optionaler Terrain-Prefix separat dokumentiert.
- [ENGINE_ANALYSIS.md](ENGINE_ANALYSIS.md), [ARCHITECTURE.md](ARCHITECTURE.md), [ROADMAP.md](ROADMAP.md), [COMPATIBILITY.md](COMPATIBILITY.md).
- [VALIDATION.md](VALIDATION.md): ausgeführte Prüfungen, Logbelege und offene Abnahmekriterien.

Die Sandbox verweigert weiterhin Sockets/GPU-Zugriff. Die neue Verknüpfung ist automatisiert und im leeren Offline-Server getestet; eine reale Mehrspielerregression des neuen Builds steht aus. **Meilenstein 3 bleibt unvollständig**, bis ein echter Übergang mit neuem nativen Terrain, Physik, Darstellung und Persistenz nachgewiesen ist.

Weitere Befunde und ausführbare Testschritte: [MILESTONE_3_VALIDATION.md](MILESTONE_3_VALIDATION.md), [WORLD_LIMITS_ANALYSIS.md](WORLD_LIMITS_ANALYSIS.md), [CHUNK_INTEGRATION.md](CHUNK_INTEGRATION.md), [FLOATING_ORIGIN_DESIGN.md](FLOATING_ORIGIN_DESIGN.md).

## Dedicated Server Dashboard

Neue separate, lokale Webverwaltung für **V3.4.0 b9**: Übersicht, Live-Spielerliste, native Administratorrechte, Regionskarte mit exakten Int64-Koordinaten, Chunk-/Performanceverläufe und IWE-Logs. Die Server-Mod stellt signierte Snapshots bereit; der Python-Prozess greift nicht auf Unity-Objekte zu. Kein zusätzlicher HTTP-Listener im Spiel und keine neuen Harmony-Patches.

```bash
bash tools/build-mods.sh
bash tools/test-dashboard.sh
bash tools/start-dashboard.sh --set-password
bash tools/start-dashboard.sh --bridge-directory /ABSOLUTER/UserDataFolder/IWE/Admin
```

Zuvor das aktualisierte Serverpaket in einer separaten Testinstallation installieren; der exakte Bridge-Pfad steht im Serverlog `ADMIN_BRIDGE_READY`. Browseradresse: **http://127.0.0.1:8080**. Installation, Konfiguration, Sicherheit, API und Live-Abnahme: **[DASHBOARD.md](DASHBOARD.md)**.

Native Snapshots und direkte Offline-Adminänderungen wurden im originalen Server getestet. HTTP-/Browserbetrieb sowie effektive Rechteänderungen eines verbundenen Spielers sind hier wegen der Socket-Sperre noch nicht nachgewiesen. Der Dashboard-Meilenstein bleibt deshalb offen. Vorhandene Core-/Integrations-/Regionsverknüpfung bleibt erhalten; die vom Betreiber gemeldeten Live-Regionswechsel (1,1) → (2,1) → (3,1) sind der Ausgangsstand, kein neuer Dashboardnachweis. Neue native Terrainchunks außerhalb der Weltgrenzen stehen weiterhin aus.

## RWG und natives Terrain – Meilenstein 3B/4

Die originale **6144er-RWG-Welt** wurde mit festem Seed erzeugt und nach echtem Serverneustart wieder geladen. Ein separates, standardmäßig deaktiviertes Experiment erzeugt außerdem echte native Block-/Dichte-Chunks in zwei benachbarten IWE-Bereichen. Eine konkrete native Blockänderung wurde aus `.7rg` nach Prozessneustart wiederhergestellt. **Rendering, Kollision und echter Spielerübergang sind noch nicht geprüft; A/B/C bleiben offen.**

```bash
bash tools/test-generation.sh
bash tools/build-terrain-experiment.sh
bash tools/prepare-generation-test.sh terrain artifacts/integration/NEUER_TERRAIN_TEST
bash tools/run-generation-test.sh artifacts/integration/NEUER_TERRAIN_TEST offline first created
bash tools/run-generation-test.sh artifacts/integration/NEUER_TERRAIN_TEST offline restart restored
```

Keine Weltgrenzen erweitert. Normale Server-/Clientpakete enthalten den Harmony-Terrainadapter nicht. Analyse, Architektur, Experiment und Nachweisstufen: [RWG_ANALYSIS.md](RWG_ANALYSIS.md), [TERRAIN_GENERATION_ARCHITECTURE.md](TERRAIN_GENERATION_ARCHITECTURE.md), [NATIVE_TERRAIN_INTEGRATION.md](NATIVE_TERRAIN_INTEGRATION.md), [WORLD_GENERATION_VALIDATION.md](WORLD_GENERATION_VALIDATION.md).

## Meilenstein 4A: gemeinsame Höhenquelle und dynamische Distant-Tiles

Die optionale neue **coherent-v2**-Variante verbindet native Float-Höhen, Dichten, Biome/Oberflächen und den tatsächlich verwendeten Client-Distant-Tile-Eingang. Originale Befüllung, Dekoration, Licht, Teil-/Resetlogik und native Speicherung bleiben erhalten. Vier Klimabiome, sechs Landschaftsformen, begrenzter LOD-Cache und Profilabgleich über den bestehenden Handshake sind implementiert. height-v1 bleibt erhalten; dessen Rendering/Erkundung wurde inzwischen vom Betreiber bestätigt.

Für **v2** ist die grafische Multiplayer-/LOD-Abnahme weiterhin offen. Originale Außenbounds/Strahlung werden nicht freigegeben. Neue Welt und passende optionale Server-/Clientpakete sind erforderlich. Tests, Grenzen und vollständige Startanleitung: **[MILESTONE_4A.md](MILESTONE_4A.md)**; tatsächlicher Clientdatenpfad: [DISTANT_TERRAIN_ANALYSIS.md](DISTANT_TERRAIN_ANALYSIS.md).

## M5 – experimentelle Außenchunks

Der neue isolierte Versuch prüft native coherent-v2-Chunks jenseits der tatsächlichen Bootstrap-Grenze **X=2048**, einschließlich nativer Neustartpersistenz. Samplinghülle und LOD-Datencache sind erweitert; die native Spielergrenze bleibt geschlossen. M5 ist noch nicht abgeschlossen. Start und genaue Abdeckung: [WORLD_EXPANSION_VALIDATION.md](WORLD_EXPANSION_VALIDATION.md).


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.


## M6 – allgemeines prozedurales Weltmodell

M6 behandelt den Bootstrap nicht mehr als globale Weltgrenze und verwendet im eigenen Modus keinen M5B-Korridor. Globale Int64-Identitäten, dynamische chunkweise Interessen und native Datenbereitschaft sind getrennt. Native Regeln/RPC/TileEntities und Neustart wurden innen, unmittelbar außen und an entfernten positiven/negativen Teststellen geprüft. Echte Spielerplatzierung, vollständige native LOD-Grafik und globale Enginevirtualisierung bleiben offen.

Details: [Weltmodell](M6_WORLD_VIRTUALIZATION.md), [b10-Audit](M6_NATIVE_WORLD_AUDIT.md), [Blockinteraktionen](M6_BLOCK_INTERACTIONS.md), [Streaming](M6_STREAMING_ARCHITECTURE.md), [Nachweise und Start](M6_VALIDATION.md). Keine vollständig grenzenlose native Welt behauptet.

## Aktueller lokaler Einstieg: Thomas-PC

Für die neue Linux-Umgebung zuerst `DEVELOPMENT_SETUP_THOMAS.md` lesen. Der
sichere Einstieg ist `tools/local-regression.py` mit einem neuen Verzeichnis
außerhalb des Repositorys. Aktuelle Ergebnisse und offene Abnahmen stehen in
`M8_FULL_VALIDATION.md`; frühere absolute Startpfade in historischen Abschnitten
sind keine lokale Konfiguration.
