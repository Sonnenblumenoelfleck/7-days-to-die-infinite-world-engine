# Eigenständige IWE-Welt – b10

`IweWorldBootstrapper` erzeugt sämtliche Raster, Metadaten und Startpunkte selbst aus `CoherentTerrainProvider`. Der neue Ablauf kopiert **keine** Weltordner oder Raster aus dem Spiel. `IWE_STAGE_NO_WORLDS=1` unterdrückt in beiden Stagingskripten ausdrücklich die bisherigen Testweltkopien. Allgemeine Spielassets, Block-/Biome-Definitionen und originale Assemblies werden weiterhin benötigt.

## Aufbau

1. Identität und vollständiges Profil festlegen; nur ein neues, markiertes Ziel zulassen.
2. DTM und Biom-PNG zeilenweise aus derselben Samplerinstanz schreiben. Splat-/Wasser-/POI-/Rand- und Spawninformationen selbst erzeugen.
3. Quellmanifest, Verteilungsstatistik und Erstellungszeit schreiben; Verzeichnis atomar veröffentlichen. Keine nativen Voxelchunks vorab generieren.
4. Originalen b10-Dedicated-Server starten. Der aktivierte, auf die Welt begrenzte Mod schreibt `main.ttw` mittels `WorldState.Save(Stream)` und lässt die originale Engine ihre abgeleiteten Dateien erstellen.
5. Server regulär beenden; die so erzeugten eigenen Assets und dieselbe Identität auf den isolierten Client kopieren.
6. Native Chunks bei Bedarf über die Originalpipeline erzeugen. `coherent-v2` liefert Höhen, Dichten, Biome und Materialien; der Client-LOD-Adapter verwendet dieselbe Quelle. Logische Regionpläne werden nur für tatsächlich benötigte Regionen vorbereitet.
7. Originale Regionpersistenz schützt Blockänderungen. IWE-SQLite verwaltet Identität, Planung und abgeschlossene Läufe.

Details der tatsächlich geprüften Dateien/Leser: **IWE_WORLD_FORMAT.md**.

## Vorbereitete Welt

```text
artifacts/integration/iwe-world-001-final-server/
artifacts/integration/iwe-world-001-final-client/
```

Weltordner jeweils `runtime/Data/Worlds/IWE_World_001`. Dort darf keine weitere Vanilla-Welt liegen. IWE-Terrainseed 414141, 4096er-Bootstrap, `balanced-v2`, höchstens 24 Client-LOD-Cachetiles. Das Gebiet umfasst logische Regionen -4…3 auf beiden Achsen. Die Welt ist endlich und behält native Rand-/Sicherheitsprüfungen.

## Neue Welt reproduzieren

Im Projektverzeichnis:

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/prepare-iwe-world.sh NEUER_EINDEUTIGER_PREFIX 4096 414141
```

Der Präfix erzeugt zwei neue Verzeichnisse unter `artifacts/integration/`. Vorhandene Roots oder Weltverzeichnisse werden nicht überschrieben. Die Vorbereitung führt einen echten Offline-Weltstart mit anschließendem Shutdown aus. Das kann während nativer Cacheerstellung einige Zeit benötigen. Für andere Seeds immer neue Welten verwenden.

Für abweichende Roots in jedem Terminal dieselben Variablen setzen:

```bash
export IWE_WORLD_SERVER="$PWD/artifacts/integration/NEUER_EINDEUTIGER_PREFIX-server"
export IWE_WORLD_CLIENT="$PWD/artifacts/integration/NEUER_EINDEUTIGER_PREFIX-client"
```

## Live-Test außerhalb der Sandbox

Die folgenden Befehle verwenden standardmäßig die oben vorbereiteten `iwe-world-001-final`-Roots:

```bash
bash tools/run-iwe-world.sh check
```

Je ein eigenes Terminal, jeweils im Projektverzeichnis:

```bash
bash tools/run-iwe-world.sh server
bash tools/run-iwe-world.sh client
bash tools/run-iwe-world.sh dashboard
```

Clientstart erfolgt mit Vulkan und ohne EAC; Steam muss laufen. Im originalen Spiel `127.0.0.1:26910` beitreten. Dashboard: `http://127.0.0.1:8080`, bestehende Authentifizierung bleibt erforderlich. Der Bridgepfad ist ausdrücklich der Serverroot dieser Welt. Keine frei ausführbaren Browserbefehle oder Löschaktionen werden hinzugefügt.

Prüfen: Loader für beide IWE-Pakete, b10-Profil, identischer Generatorfingerprint, erfolgreicher Handshake mit Welt-UUID, tatsächlicher Spawn nahe der erzeugten Oberfläche, Gehen/Kollision, Biome, Karte und `COHERENT_LOD_BOUND`. Innerhalb des Bootstrapbereichs über X=512 laufen; nahe/ferne Höhen beobachten. Einen zusätzlichen konkreten Block ändern, regulär mit dem Originalbefehl `shutdown` beenden, erneut starten und nach Wiederbeitritt denselben Block prüfen. Native Telnetkonsole der isolierten Welt: Loopback-Port 18091.

Ein vorhandener Kopf-/Datenprobenlauf beweist weder grafisches Rendering noch einen richtigen Spieler-Spawn. Die Operatorberichte zum bisherigen b10-Labor ersetzen die Abnahme von `IWE_World_001` nicht.

## Offlineproben und Prüfungen

```bash
bash tools/test-world-bootstrap.sh
python3 tools/validate-iwe-world.py "$IWE_WORLD_SERVER"
bash tools/run-iwe-world.sh server offline iwe-native-first created
bash tools/run-iwe-world.sh server offline iwe-native-restart restored
bash tools/run-iwe-world.sh client offline
```

Eindeutige neue Loglabels verwenden; die Standardwelt hat diese beiden nativen Proben bereits durchlaufen. Die native Probe verändert ausschließlich eine bekannte Testvoxelposition in dieser markierten Welt. Sie prüft native Höhen/Biome/Oberfläche, DTM-/Indexabbildung und den siebenparametrigen Rebuild. Der zweite Prozess muss die Blockänderung wiederherstellen. Weitere Native-/Dashboardproben stehen im Abnahmeprotokoll.

Der Datenvalidator prüft Quellhashes, PNG-CRC/Zeilenformat, DTM-Abmessungen, Profil-/Welt-Lock und verbotene Herkunftsmarker/absolute Pfade. Ein separat kompilierter Oracle liest Stichproben mit dem echten Coherent-Sampler zurück; es gibt keine zweite Noise-Implementierung im Pythonvalidator.

## Verbleibende Vanilla-Abhängigkeiten

Das Spiel lädt weiterhin seine eigenen allgemeinen Assets, Simulation, Blockdefinitionen, Chunk-/Save-/Netzwerkpipeline, Unity-Rendering und Physik. Die Welt verwendet native endliche Raster und native Bounds. Wasserlandschaften, Städte, Händler/POIs, vollständige Questkompatibilität, neue Navigationssysteme und eine Aufhebung der nativen Grenzen sind nicht Teil dieses ersten Bootstraps. Initialer Rasterfortschritt erscheint im CLI; das Dashboard zeigt Metadaten und Abschluss erst, wenn die native Bridge existiert. Es legt keine Welten selbst an und löscht keine.
