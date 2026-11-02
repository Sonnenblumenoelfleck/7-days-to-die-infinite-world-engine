# Infinite World Engine (IWE)

Modulares C#-Fundament, Engine-Anbindung und erste native Regionsverknüpfung für **7 Days to Die V3.4.0 b9**. Die originale Simulation, Physik, KI, Chunkverwaltung und Darstellung bleiben beim Spiel. Keine spielbare 32K-Welt.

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
