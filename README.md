# Infinite World Engine (IWE)

Modulares C#-Fundament und erste Engine-Anbindung für **7 Days to Die V3.4.0 b9**. Die originale Simulation, Physik, KI, Chunkverwaltung und Darstellung bleiben beim Spiel. Keine spielbare 32K-Welt.

Der Core-Meilenstein bleibt erhalten: Int64-Koordinaten, lokale Origin-Abbildung, World Manager, Events, Regionsleases, deterministische Fixtures und transaktionale SQLite-Persistenz. **11 Testgruppen / 3291 Assertions** bestehen weiterhin.

Die neue Server-Mod wurde im echten Linux-Dedicated-Server geladen. In einer isolierten **Offline-Testwelt** funktionieren Weltstart, Core-/Managerinitialisierung, kontrollierter nativer Shutdown und Wiederherstellung nach echten Prozessneustarts. Die Client-Mod wurde im echten Linux-Client **headless** geladen und heruntergefahren. Eine Client-/Serververbindung, der Versionsaustausch über das Netz, natives Chunkstreaming zu Spielern und Vulkan/Rendering sind noch nicht abgenommen.

## Build und Tests unter Ubuntu

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/build-mods.sh
```

Der Build nutzt vorhandenes Mono und den regulären C#-Compiler aus einer lokalen Proton-Installation; alternativ `MCS_PATH` setzen. Core-/Hostingtests verwenden Framework-4.7.2-Referenzen, die Bridges die echten jeweiligen V3.4.0-b9-Spiel-/Mono-Assemblies. Keine Downloads oder Assemblymanipulationen. Ein .NET-SDK-/MSBuild-Build wurde mangels SDK nicht durchgeführt.

Installierbare Ausgaben: `artifacts/mods/server/InfiniteWorldEngine/` und `artifacts/mods/client/InfiniteWorldEngine/`. Die Linux-Server-Mod benötigt Mono.Data.Sqlite und native `libsqlite3.so.0`; der Client benötigt keine Datenbank. Spielassemblies werden nicht verteilt. EAC wird für diese Tests deaktiviert.

## Dokumentation

- [INSTALLATION_UBUNTU.md](INSTALLATION_UBUNTU.md): Werkzeuge, SteamCMD, Build, getrennte Testumgebungen und Installation.
- [SERVER_INTEGRATION.md](SERVER_INTEGRATION.md): tatsächlicher Lifecycle, lesende Engine-Anbindung und Speicherhoheit.
- [CLIENT_INTEGRATION.md](CLIENT_INTEGRATION.md): Clientpaket und präzise Testgrenzen.
- [HARMONY_PATCHES.md](HARMONY_PATCHES.md): keine IWE-Patches erforderlich oder implementiert.
- [ENGINE_ANALYSIS.md](ENGINE_ANALYSIS.md), [ARCHITECTURE.md](ARCHITECTURE.md), [ROADMAP.md](ROADMAP.md), [COMPATIBILITY.md](COMPATIBILITY.md).
- [VALIDATION.md](VALIDATION.md): ausgeführte Prüfungen, Logbelege und offene Abnahmekriterien.

Die Sandbox verweigert Sockets und bietet keinen GPU-Gerätezugriff. Der Standardserverstart scheitert bereits ohne IWE am EOS-/Netzzugriff. Die erfolgreichen Offline-Läufe ersetzen deshalb keinen vollständigen Multiplayer-Integrationstest; Meilenstein 2 ist in diesem Umfang **noch nicht vollständig abgeschlossen**.
