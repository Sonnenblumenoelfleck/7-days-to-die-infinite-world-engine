# Kompatibilität – Ziel V3.4.0 b10, b9-Serverreferenz

> Aktuell gilt [VERSION_COMPATIBILITY.md](VERSION_COMPATIBILITY.md): Zustände, Freigabe und Prüfung neuer Spielversionen. Dieses Dokument beschreibt den früheren Stand.

> M8A/b10: separat aktivierte, versionierte Material-/Biompolitik am bestehenden verifizierten Terrain-Dichtefüllpfad. Keine neuen ungeprüften Patchziele, keine Migration von M7-Saves. M8B–E bleiben offen. [M8-Abnahme](M8_VALIDATION.md).

> Stand der b10-Portierung (2026-11-02): [Versionsmatrix](VERSION_COMPATIBILITY.md) und [Migration](B10_MIGRATION.md). b10-Server und b10-Client sind gemeinsam kompiliert und offline geprüft, einschließlich nativer Terrain-/Neustart-/Admin-Bridge-Tests. Echter Multiplayer und grafisches Vulkan/LOD bleiben offen; historische b9-Nachweise werden nicht auf b10 übertragen.


## Historische b9-Abnahme

Die folgende Matrix dokumentiert den früheren Stand. Maßgebliche aktuelle Buildprofile und b10-Nachweise stehen in VERSION_COMPATIBILITY.md und VALIDATION.md.

| Gegenstand | Verifizierter Stand |
|---|---|
| Client | Steam 251570, Branch v3.4.0, Build 26237568, Konstanten 3/40/9 |
| Dedicated Server | Steam 294420, Branch v3.4.0, Build 26237934, Konstanten 3/40/9 |
| Unity | Beide 2022.3.62f2, Header und echte Prozesslogs |
| Managed-Profil im Spiel | Environment.Version 4.0.30319.42000, mscorlib 4.0.0.0; genaue Mono-JIT-Buildnummer nicht bestimmt |
| Core | 11 Testgruppen / 3291 Assertions; zusätzlich Hosting-/Codec-Tests mit 33 Assertions |
| Server-Mod | Nativer Loader, Offline-Weltstart, SQLite, Shutdown und echte Prozessneustarts erfolgreich |
| Client-Mod | Nativer Loader und Shutdown im Headless-Lauf erfolgreich |
| IWE-Netzwerk/Handshake | Positiver externer Austausch des bisherigen Builds beidseitig belegt; neue Live-Regression offen |
| Native Chunks/Spieler | Historisch bis 289/1; neuer Tracker isoliert und im leeren Offline-Server geprüft |
| Grafik, EAC, Windows | Historischer OpenGL-Multiplayer und separater Vulkan-Start belegt; EAC/Windows nicht abgenommen |
| 16K/32K, globale native Int64-Simulation | Nicht implementiert/abgenommen |
| Andere Spielversionen/Builds | Nicht freigegeben |

Exakte Assembly-CSharp-Hashes:

- Server: `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43`
- Client: `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb`

Die Assemblyversion 0.0.0.0 ist kein ausreichender Versionsschutz. RuntimeGuard und Installationsprüfung berücksichtigen Rolle, reflektierte Spielkonstanten, Modversion und SHA-256. Ein unbekanntes Profil aktiviert keine IWE-Lifecycle-Handler und keine Patches. Die Modklasse ist dann allerdings bereits vom Original-Loader geladen: Typentdeckung/Paketmapping können weiterhin von installierten NetPackage-Unterklassen beeinflusst sein. Bei Profilabweichung Paket entfernen, bevor Vanilla-Clients verwendet werden; dies ist kein versprochener transparenter Fallback zum Vanilla-Netzwerk.

Client-/Server-DLLs werden getrennt gegen ihre jeweilige Installation kompiliert. Die ausgewählten Methodensignaturen stimmen überein, zahlreiche Assemblyhashes jedoch nicht. Roh-IL-Hashabweichungen sind nicht automatisch Verhaltensunterschiede. Belege in `Documentation/*integration-metadata.json` und `integration-comparison.json`.

Der vorbereitete Versionsaustausch prüft Spiel 3.4.0, IWE 0.1.0, Protokoll 1, Generator fixture-v1 und Weltidentität. Die exakte b9-Bindung erfolgt lokal zusätzlich über den Assemblyguard. Es handelt sich um einen Austausch **nach** dem ursprünglichen Login, noch nicht um ein getestetes Gate vor nativer Weltaktivierung. Netzwerk-/Timeout-/Fehlversiontests bleiben offen.

Für die restliche Abnahme fehlen keine Assemblies mehr. Benötigt wird eine Testumgebung mit erlaubten lokalen Sockets, funktionierenden Plattform-Backends beziehungsweise einem geprüften LAN-Betrieb sowie GPU-/Displayzugriff für den Client. Der Default-Serverlauf scheitert in der Sandbox schon ohne IWE; Offline-Lifecycle-Erfolge dürfen nicht als fehlerfreier Netzwerkbetrieb gewertet werden.


## Aktualisierung für Meilenstein 3

Der bisherige Paketstand wurde inzwischen außerhalb der Sandbox tatsächlich im Multiplayer gespielt: positiver Versionsaustausch auf beiden Seiten, bis zu 289 native Serverchunks, Spielerbewegung und Disconnect sind in vollständigen Logs bestätigt. Der konkrete Client nutzte OpenGL 4.5; ein separates Vulkan-Startlog ersetzt keinen Vulkan-Multiplayernachweis.

Der neue Build ergänzt native Snapshot-/Regionsverknüpfung, 2547 Tests, Telemetrie und Disconnect-Aufräumen der Handshakewarteliste. Das Paket-/Wireformat bleibt 0.1.0 / Protokoll 1, die frühere positive Netzabnahme ist jedoch noch keine Regression dieses neuen Codes. Die ursprünglichen 3291 + 33 Assertions bleiben erhalten. Core-Verträge wurden additiv ergänzt, einschließlich Erhalt des bisherigen WorldEvent-Konstruktors.

Neue Weltgrenzen, natives Außenweltterrain, Origin-/Physikverschiebungen und ein früher Authentifizierungs-/Weltaktivierungs-Gate sind nicht freigegeben. RuntimeGuard akzeptiert weiterhin nur die beiden genannten V3.4.0-b9-Hashes. Die kanonischen Pakete enthalten keine negative Versionswerbung; dafür gibt es ein separat kompiliertes, auf markierte Testdaten beschränktes Fixture. Anleitung und aktueller Nachweisumfang stehen in MILESTONE_3_VALIDATION.md.

## Dashboard-Erweiterung

Ziel bleibt ausschließlich **V3.4.0 b9**. Der vorhandene Profil-/Hash-Guard gilt vor Initialisierung der neuen Serverkomponente. Native Admin-/ClientInfo-/Kick-Schnittstellen wurden gegen die tatsächliche Serverassembly geprüft (Methodentabelle in DASHBOARD.md). Keine neuen Netzwerkpakete oder Harmony-Patches, keine Dashboard-Abhängigkeit im Client. Server und Dashboard verwenden ein zusätzliches signiertes Dateiprotokoll Schema 1 mit kurzlebigen Instanzkennungen.

Separater Dashboardprozess: Python ≥3.9, unter Ubuntu/Python 3.14.4 geprüft; C# Admin.Core auf Mono/Framework 4.7.2, native Bridge gegen Unity-Spielreferenzen. POSIX-Dateirechte und rename sind absichtlich Linux-spezifisch. Windows-Serverdashboard ist nicht geprüft. Moderne Browser mit BigInt/Canvas/fetch erforderlich; tatsächliche Browserabnahme noch offen. Effektive Online-Berechtigungsänderungen und Kick-Wirkung sind nicht durch Offline-Tests bewiesen.

## Optionales Terrainexperiment

Weiterhin ausschließlich **V3.4.0 b9**. Normale Server-/Clientpakete bleiben patchfrei. Das neue optionale Paket prüft Serverhash, Mod-/Spielversion und Methodentoken 0x060056b9 sowie die dreiparametrige Signatur; es verwendet die installierte 0Harmony 2.13.0.0. Es ist ohne explizite Variable und markierte Welt inaktiv. Native Vanilla-Block-/Dichte-/Paket-/Regionformate bleiben original. Rendering/Collider/Online-Synchronisierung des neuen Terrainprofils sind noch nicht abgenommen; keine daraus abgeleitete Windows-/EAC-/andere-Version-Freigabe. A/B/C-Nachweisstufen siehe WORLD_GENERATION_VALIDATION.md.

## coherent-v2 / 4A

Exakt V3.4.0 b9 und die bekannten jeweiligen Assemblyhashes bleiben Pflicht. Neue optionale Clientrolle mit originaler UnityDistantTerrain-Tile-Signatur; normale Pakete sind weiterhin patchfrei. Ein Profilhash im vorhandenen GeneratorVersion-Feld erfordert denselben Algorithmus/Seed/Parameter auf beiden Seiten, ohne neuen Pakettyp oder IDs. Bestehende Welten behalten ihre bisherige Identität. Aktuelle Standardpakete und passende optionale Pakete gemeinsam installieren; ältere gleich benannte 0.1.0-Bridges besitzen die neue Registrierungsfunktion noch nicht.

Linux-/Offline-/Datenprüfung bedeutet keine Freigabe für grafisches v2-Multiplayer, Windows, EAC, fremde Harmony-Patches oder native Außenkoordinaten. Diese bleiben offen. Aktivierung und Nachweise in MILESTONE_4A.md.


## Playable Preview 1 – zusätzlicher geprüfter b10-Biompfeil

Neues Harmony-Ziel für beide geprüften b10-Rollen:
`BiomeIntensity Chunk::GetBiomeIntensity(System.Int32,System.Int32)`,
Token `0x0600544d`, IL-SHA256
`9741232e517f0d89d310a024601354ec15681ceda1211e95f2ada9709a23c7bf`.
Signatur und IL wurden direkt aus den vorhandenen Client-/Serverassemblies
gelesen; Einträge liegen in den jeweiligen geprüften Compatibility-Manifesten.
RuntimeGuard prüft das Ziel weiterhin vor der Patchinstallation. Der Hook
gilt nur für Advanced-IWE, die gebundene Welt und dieselbe native Chunkinstanz
im Weltcache. Andere Welten bleiben im Originalpfad.

Die b10-IWorldDecorator-Anbindung verwendet einen bestehenden öffentlichen
Vertrag und fügt dafür keinen ungeprüften Harmony-Patch hinzu.
