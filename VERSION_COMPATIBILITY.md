# Verifizierte Versionsmatrix

Stand: 2026-11-02. Zielplattform ist **7 Days to Die V3.4.0 b10**, Unity **2022.3.62f2**, Ubuntu/Mono. Server- und Clientportierung sind kompiliert und im echten Offlinebetrieb geprüft. Grafischer Multiplayer bleibt separat abzunehmen.

| Rolle | Build | Assembly-CSharp SHA256 | Status |
|---|---|---|---|
| Dedicated Server | b10 | `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167` | Native Chunks, Rebuild, Blockpersistenz, SQLite-Neustart und originale Admin-Bridge geprüft |
| Steam Linux Client | b10 | `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` | Standardmod + Terrainmod, Lifecycle und LOD-Tile-Datenprobe headless geprüft |
| Dedicated Server | b9 | `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43` | Unveränderte Referenzinstallation / getrenntes Regressionsprofil |
| Client | b9 | historisch `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb` | Originalbinärreferenz fehlt; keine erneute Freigabe |

Die neue Serverinstallation liegt unter `/home/caitlin/7dtd-development/server-b10`. Versionskonstanten sind `3 / 40 / 10`; das Steam-Appmanifest nennt App `294420`, Build-ID **26310339**, Branch `v3.4.0`. Der echte Startlog bestätigt `Version: V 3.4.0 (b10)`. Die b9-Installation wurde nicht überschrieben.

## Tatsächlicher b9-/b10-Serververgleich

[SERVER_B9_B10_COMPARISON.json](Compatibility/SERVER_B9_B10_COMPARISON.json) vergleicht 1786 Methoden der World-/Chunk-/Entity-/Lifecycle-/Admin-/Netzwerkklassen einschließlich ModEvents-Typen. Keine untersuchte Signatur und kein Methodentoken änderte sich; **256 rohe IL-Hashes unterscheiden sich**. Daraus wird keine pauschale semantische Gleichheit der ganzen Engine abgeleitet.

Alle **15 konkret erfassten Terrain-/Biom-/LOD-Ziele** besitzen zwischen den beiden Serverassemblies identische Signaturen, Tokens und IL-Hashes, einschließlich beider `generateTerrain`-Überladungen und `UnityDistantTerrain.Init`. Siehe [Patchvergleich](Compatibility/PATCH_COMPARISON.md). Die b10-Clientassembly besitzt teils andere IL und behält ihr eigenes Profil. Der frühere Rollenvergleich b9 Server / b10 Client liegt weiterhin unter `Compatibility/API_COMPARISON.json`; er ersetzt keinen Serververgleich.

Eine unabhängige Mono.Cecil-Prüfung bestätigt Versionskonstanten und Initializer, 13 grundlegende Integration-/Origin-/Chunk-/Netzwerk-/RWG-Signaturen und Chunkdimensionen 16×256×16. Servermod, NativeWorldObserver/NativeRegionLink, Admin-Bridge, Handshake und beide Terrainadapter wurden gegen die tatsächlichen b10-Referenzen kompiliert. Die nativen Offlineproben bestätigen deren ausgeführte Datenpfade; Clientverbindung und Spielerkollision benötigen einen echten Client.

## Strikte Freigabe

`Compatibility/game-profiles.json` enthält ausschließlich die drei tatsächlich geprüften Profile. Die generierte Runtime-Tabelle prüft Rolle, Versionskonstanten, vollständigen Assemblyhash und Unityversion. Jeder optionale Harmony-Patch prüft zusätzlich den profilspezifischen Token, Typ, Namen, Parameterzahl und IL-Hash; die Methodenauflösung nutzt konkrete Parametertypen. Keine Prüfung wurde deaktiviert. Unbekannte Hashes/Builds werden abgewiesen.

Die mitgelieferte Harmony-DLL stimmt bei beiden Serverinstallationen und dem Client binär überein: SHA256 `c349e1a3fd13fa5a9facc9805a5e160161b14489f46f6bdd38202b8e124f78df`. Aktuelle vollständige DLL-Inventare liegen unter `artifacts/{server,client}-integration-metadata.json`; historische b9-Berichte bleiben unter `Documentation/` erhalten.

Native Handshakes verlangen denselben konkreten Spielbuild, Mod-/Protokollversion, Weltidentität und Generatorprofil samt gemeinsamer IWE-Quellcodekennung. b9/b10-Mischbetrieb, verschiedene Profile und verschiedene IWE-Builds werden abgewiesen. Der allgemeine Core-Testwert `3.4.0` ist kein nativer Buildnachweis; die Bridge erzeugt ausschließlich buildgenaue Identitäten. Der Weltnamen-/Hashalias der Generatorregistrierung bleibt geprüft.

## Pakete und Referenz

Standardbuilds verwenden jetzt `server-b10` und den b10-Steamclient. Alle vier Pakete enthalten Rolle, geprüftes Assemblyprofil und gleiche IWE-Quellcodekennung in `IWE.Package.json` sowie vollständige `SHA256SUMS`. Die installierten b10-Testumgebungen wurden damit geprüft. Die Vorbereitung lässt die native Engine ihre abgeleiteten Weltdateien zuerst offline erzeugen und kopiert diese anschließend auf den Client; Quell- und abgeleitete Dateien unterliegen weiterhin dem vollständigen SHA256-Abgleich. Siehe `Compatibility/B10_WORLD_PREPARATION.json`. Experimente bleiben außerhalb der ausdrücklich aktivierten markierten Testumgebungen deaktiviert.

`SERVER_DIR` und `CLIENT_DIR` erlauben explizite Referenzpfade; `IWE_BUILD_ROLE=server|client|both` steuert Rollenbuilds. Der b9-Quell-/Assemblyreferenzstand liegt unter `artifacts/reference/b9/`; dessen Prüfsummen und Archividentität sind in `Compatibility/B9_REFERENCE.json` dokumentiert. Er enthält keine vollständige b9-Clientinstallation und muss für langfristige Aufbewahrung separat gesichert werden.

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/test-version-compatibility.sh
bash tools/b10-live-test.sh check
```

Vollständige Abnahmegrenzen und Befehle: [B10_MIGRATION.md](B10_MIGRATION.md), [VALIDATION.md](VALIDATION.md).


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.
