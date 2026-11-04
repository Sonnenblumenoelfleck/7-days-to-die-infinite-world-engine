# IWE auf V3.4.0 b10

**Server und Client sind auf b10 portiert und als zusammengehöriges Paketpaar offline geprüft.** Der echte Vulkan-Multiplayerbeitritt, der beidseitige Netzwerk-Handshake und der grafische LOD-Übergang sind noch offen. Die Sandbox verweigert bereits lokale Sockets (`PermissionError: Operation not permitted`); `/dev/dri` ist nicht verfügbar. Headless-Läufe werden nicht als Grafik-/Netzwerktest gezählt.

## Installationen und Referenz

- Neuer Server: `/home/caitlin/7dtd-development/server-b10`, Steam-App `294420`, Build-ID `26310339`, Branch `v3.4.0`.
- SHA256 `Assembly-CSharp.dll`: `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`.
- Tatsächliche Konstanten `3 / 40 / 10`, Unity `2022.3.62f2`, echter Startlog `Version: V 3.4.0 (b10)`.
- Client: `/home/caitlin/.steam/debian-installation/steamapps/common/7 Days To Die`, ebenfalls verifiziertes b10-Profil.
- Die b9-Installation `/home/caitlin/7dtd-development/server` bleibt unverändert. Keine Save-Migration, kein Überschreiben originaler Assemblies oder produktiver Welten.

Der vorangehende b9-Quellstand einschließlich uncommitteter 4A-Arbeiten liegt unter `artifacts/reference/b9/source-before-b10.tar.gz`; dessen Hash ist in `Compatibility/B9_REFERENCE.json` erfasst. Dort sind außerdem b9-Managed-/Harmony-Referenzen und historische Analysen gesichert. Diese lokalen ignorierten Artefakte separat sichern. Eine vollständige b9-Clientbinärreferenz fehlt weiterhin.

## Was portiert und geprüft wurde

RuntimeGuard enthält nun ein unabhängig anhand der echten Dateien geprüftes b10-Serverprofil. 1786 Methoden wurden zwischen den Serverbuilds verglichen: keine geänderten untersuchten Signaturen oder Tokens, 256 unterschiedliche rohe IL-Hashes. Alle 15 erfassten Terrain-/Biom-/LOD-Ziele besitzen identische Server-IL; der Client behält ein eigenes Profil. Details: `VERSION_COMPATIBILITY.md`, `Compatibility/SERVER_B9_B10_COMPARISON.json` und `Compatibility/PATCH_COMPARISON.md`.

NativeRegionLink, NativeWorldObserver, Lifecycle, originale Admin-Bridge, Handshake sowie height-v1/coherent-v2 kompilieren gegen b10. Ihre vorhandenen passenden Schnittstellen wurden weiterverwendet. Build-, IL-, Profil-, Paket-, HMAC-, Authentifizierungs- und Handshakeprüfungen bleiben aktiv. Native Handshakes verlangen denselben Spielbuild und dieselbe IWE-Quellcode-/Generatoridentität; b9/b10-Mischbetrieb bleibt ausgeschlossen.

## Bereits vorbereitete Umgebung

```text
artifacts/integration/b10-coherent-server/
artifacts/integration/b10-coherent-client/
```

Beide Runtime-Verzeichnisse enthalten die tatsächlich installierten Pakete `Mods/InfiniteWorldEngine/` und `Mods/ZZ_InfiniteWorldTerrain/` sowie `.iwe-test-environment`, `.iwe-coherent-profile` und `coherent-test.json` auf Testroot-Ebene. Rollen-/Spielbuild-/Paketintegrität werden vor jedem Start geprüft. Auch die endlichen Testweltdateien unter `Data/Worlds/IWE_CoherentLab` sind vom Server auf den Client kopiert und werden anhand ihrer Dateilisten und SHA256 verglichen. Damit ist die Bereitstellung dieses Labors unabhängig von einem noch ungeprüften automatischen Weltdateidownload.

Gemeinsamer IWE-Quellbuild: `8bfd31b479982dced3a8bbc6`.

Gemeinsamer Coherent-Seed: `414141`; Profilfingerprint: `9c52725c73c1a7782f993a6f7d64f55350975739fb27ee593da1847678575672`. Bereich `[0,2048) × [0,2048)`, Profil `balanced-v2`, höchstens 24 LOD-Cachetiles. Die ursprüngliche native Welt besitzt in diesem neuen Save den Seed `1979279395`; dieser wird durch die originale Weltmetadatenkommunikation übertragen. Die gemeinsame IWE-Höhenquelle verwendet ausdrücklich den Coherent-Profilseed.

Installierbare Ausgaben bleiben `artifacts/mods/server/InfiniteWorldEngine`, `artifacts/mods/client/InfiniteWorldEngine`, `artifacts/mods/experiment/ZZ_InfiniteWorldTerrain` (Server) und `artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain` (Client). Server- und Clientpakete nicht vertauschen.

## Echten Vulkan-Multiplayertest starten

In jedem Terminal zunächst:

```bash
cd /home/caitlin/Projects/7-days-to-die-infinite-world-engine
```

Einmal die **bereits vorbereitete** Umgebung prüfen:

```bash
bash tools/b10-live-test.sh check
```

Terminal 1 – Server ohne automatische Testabschaltung:

```bash
bash tools/b10-live-test.sh server
```

Terminal 2 – mit laufendem Steam und grafischer Ubuntu-Sitzung:

```bash
bash tools/b10-live-test.sh client
```

Der Client wird mit `-force-vulkan -EACEnabled=false` gestartet. Die ursprüngliche Steam-/EOS-Plattformkonfiguration wird auf beiden Seiten vor dem Live-Start wiederhergestellt. Im originalen Client `127.0.0.1:26910` beitreten. Saves und XDG-Daten bleiben in den Testroots; der echte HOME-Pfad bleibt für Steam erhalten.

Terminal 3 – Dashboard der **genau zugehörigen** Serverinstanz:

```bash
bash tools/b10-live-test.sh dashboard
```

Browser: `http://127.0.0.1:8080`. Der Wrapper übergibt explizit `b10-coherent-server/userdata/IWE/Admin`, unabhängig von alten BridgeDirectory-Werten. Der bisherige Passwort-/State-Speicher bleibt bestehen; Authentifizierung, CSRF und private signierte IPC bleiben erforderlich. Nur wenn noch nie ein Dashboardpasswort angelegt wurde, einmal interaktiv `bash tools/start-dashboard.sh --set-password` ausführen.

Server regulär über den originalen `shutdown`-Befehl beenden, beispielsweise in der lokalen Telnetkonsole `127.0.0.1:18091`. Das isolierte Serverconfig nutzt ein leeres Telnetpasswort; laut originalem b10-Config bindet dies ausschließlich an Loopback. Kein SIGKILL für Persistenzabnahme.

Abnahme:

1. Beide Logs zeigen b10, beide geladenen Mods und dieselbe `modBuild`-Kennung.
2. `COHERENT_ARMED` zeigt denselben Fingerprint auf beiden Seiten.
3. Server: `HANDSHAKE_ACCEPTED`; Client: `HANDSHAKE_SERVER_VALIDATED`.
4. Grafischer Client: `COHERENT_LOD_BOUND`; Landschaft, Kollision, Biommaterialien und tatsächlichen Nah-/Fernübergang beobachten. Zwei benachbarte Regionen beim Laufen/Fahren ohne Weltneuladen überqueren.
5. Dashboard zeigt frischen Heartbeat, den tatsächlichen Spieler und seine Position/Region. Online-Adminrechte vergeben/entziehen und wirksame Berechtigungen prüfen; Offline-Adminprüfungen ersetzen dies nicht.
6. Einen konkreten Block ändern, Position notieren, regulär herunterfahren, Server erneut starten und denselben Block nach Wiederbeitritt kontrollieren.
7. Gezielt falschen Modbuild oder anderes Coherent-Profil in separater Negativumgebung ablehnen lassen; keine bestehende Profil-Lockdatei entfernen.

Logs liegen unter `logs/manual-{server,client}-DATUM-UHRZEIT.log`. Anschließend:

```bash
bash tools/b10-live-test.sh validate /absoluter/pfad/server.log /absoluter/pfad/client.log
```

Der Parser prüft Versions-/Profil-/Handshake-/Generierungs-/LOD-Marker. Auch bei Erfolg bleiben visuelle Qualität und konkrete Spieler-/Blockbeobachtungen separate Nachweise.

## Offline-Prüfungen reproduzieren

Die Vorbereitung führt zuerst einen kontrollierten nativen Offline-Weltstart ohne Blockprobe und einen regulären Shutdown aus. Der tatsächliche b10-`ChunkProviderGenerateWorldFromRaw.processFiles` erzeugt dabei nach der geänderten POI-Liste `dtm_processed.raw`, die verarbeiteten/halbierten Splatbilder und `checksums.txt`. Erst danach werden die fertigen Weltdateien zum Client kopiert. **Keine Datei wird aus dem Hashvergleich ausgenommen.** Methodentokens und IL-Nachweise: `Compatibility/B10_WORLD_PREPARATION.json`; Vorbereitungsevidenz neuer Läufe: `logs/b10-world-preparation-result.json`.

Für einen vollständigen erneuten Build und Tests einen **neuen** eindeutigen Präfix verwenden:

```bash
bash tools/test-b10-offline.sh b10-abnahme-NEUERNAME
```

Das Skript erstellt neue Server-/Clientroots, baut beide Mods und Terrainpakete, führt sämtliche Einheitentests sowie native Coherent-Erststart-/Neustart-/Client-/Dashboardproben aus und prüft die gesammelten Belege. Existierende Verzeichnisse und Logs werden nicht überschrieben.

Aktuelle Belege erneut prüfen, ohne einen Server zu starten:

```bash
python3 tools/validate-b10-offline.py \
  artifacts/integration/b10-coherent-server \
  artifacts/integration/b10-coherent-client
```

Die zusätzliche height-v1-Neustartregression liegt unter `artifacts/integration/b10-height-regression`, der Standardweltlauf mit installiertem, aber deaktiviertem Terrainexperiment unter `artifacts/integration/b10-vanilla-regression`.

Für ein weiteres frisches Live-Paar `IWE_B10_SERVER_TEST` und `IWE_B10_CLIENT_TEST` in **allen** betreffenden Terminals auf neue Pfade unter `artifacts/integration/` setzen und einmal `bash tools/b10-live-test.sh prepare` ausführen. Die Defaultumgebung existiert bereits und wird absichtlich nicht überschrieben. Standardbuilds verwenden jetzt b10; die b9-Serverreferenz ist weiterhin ausdrücklich über `SERVER_DIR` und `IWE_BUILD_ROLE=server` auswählbar.
