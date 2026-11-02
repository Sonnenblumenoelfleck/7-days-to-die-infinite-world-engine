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
- [HARMONY_PATCHES.md](HARMONY_PATCHES.md): keine IWE-Patches erforderlich oder implementiert.
- [ENGINE_ANALYSIS.md](ENGINE_ANALYSIS.md), [ARCHITECTURE.md](ARCHITECTURE.md), [ROADMAP.md](ROADMAP.md), [COMPATIBILITY.md](COMPATIBILITY.md).
- [VALIDATION.md](VALIDATION.md): ausgeführte Prüfungen, Logbelege und offene Abnahmekriterien.

Die Sandbox verweigert weiterhin Sockets/GPU-Zugriff. Die neue Verknüpfung ist automatisiert und im leeren Offline-Server getestet; eine reale Mehrspielerregression des neuen Builds steht aus. **Meilenstein 3 bleibt unvollständig**, bis ein echter Übergang mit neuem nativen Terrain, Physik, Darstellung und Persistenz nachgewiesen ist.

Weitere Befunde und ausführbare Testschritte: [MILESTONE_3_VALIDATION.md](MILESTONE_3_VALIDATION.md), [WORLD_LIMITS_ANALYSIS.md](WORLD_LIMITS_ANALYSIS.md), [CHUNK_INTEGRATION.md](CHUNK_INTEGRATION.md), [FLOATING_ORIGIN_DESIGN.md](FLOATING_ORIGIN_DESIGN.md).
