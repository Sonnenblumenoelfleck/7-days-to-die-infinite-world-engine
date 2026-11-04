# Meilenstein 4A – kohärente Landschaft, V3.4.0 b9

**Stand:** neue `coherent-v2`-Variante implementiert und daten-/prozessseitig geprüft. Grafische Multiplayer-/LOD-Abnahme bleibt offen. Der Betreiber berichtet sichtbares, erkundbares **height-v1**-Terrain; diese Bestätigung gilt für den bisherigen Adapter, nicht automatisch für v2.

## Umsetzung

`CoherentTerrainProvider` ist die gemeinsame unveränderliche Datenquelle für Float-Höhen, native Höhenbytes, Dichten, Klima, Biom, Oberflächenmaterial und Landschaftstyp. Konfigurierte Profile `balanced-v2` und `highlands-v2`, globaler Int64-Seed, relative ganzzahlige Noisezellen statt großer Float-Weltpositionen. Mehrskalige Noise-, Ridge-, Tal- und Schluchtenmasken liefern Ebenen, Hügel, Hochland, Gebirge, Täler und Schluchten. Das sind analytische Geländeprofile, keine behauptete hydrologische Erosionssimulation. Höhe ist auf 32..224 begrenzt.

Die native Variante benutzt die originale `TerrainGeneratorWithBiomeResource`-Befüllung weiter und speist deren relevante Abfragen. Teil-/Resetaufrufe erreichen dadurch dieselbe Quelle. Der alte height-v1-Adapter bleibt verfügbar und unverändert. v2 hat eine **eigene frische Welt**, damit vorhandene v1-Chunks nicht mit einem anderen Algorithmus vermischt werden.

Der Client ersetzt den realen `UnityDistantTerrain.Init`-Höheneingang durch ein `ITileArea<float[,]>`. Unveränderte IWE-Tiles werden in einer begrenzten LRU wiederverwendet, Innen-Tiles lesen keine Vanilla-Höhe. Die Originalengine verwaltet Sichtbarkeit, TerrainData/GPU-Objekte, Nachbarn, Clipping und Cleanup. **Keine zusätzlichen globalen IWE-Heightmaparrays.** Die vorhandene endliche Basiswelt bleibt derzeit nötig.

Ein letzter Koordinaten-/Samplecache je beteiligtem Thread vermeidet wiederholte Noiseberechnung für die vielen Dichteabfragen derselben nativen Blockspalte. Der LOD-Cache begrenzt Standardtiles auf 24 × 257² Floats, ungefähr 6 MiB pro Adapter. Höchstens zwei Adapter werden gleichzeitig angenommen. Tilefehler, Cachegrenzen und Konfiguration werden kontrolliert abgewiesen. Ein Cachemiss wird synchron bedient; mögliche Hauptthread-Spitzen beim Erstaufbau sind zu messen, nicht als verschwunden ausgegeben.

`CoherentTerrainProvider.CreatePlanGenerator(config)` bindet bestehende TerrainPlanGenerator-/WorldManager-/Prioritätsscheduler-Verträge an denselben Seed und dieselbe Quelle. Plansamples sind quantisierte native Höhenbytes, keine eigenständig autoritativen Chunks. Native Blockänderungen bleiben ausschließlich in originalen Regiondateien.

## Metadaten und Versionsabgleich

Client und Server erhalten exakt dasselbe Profil. Die bestehende IWE-Handshake-Zeichenfolge `GeneratorVersion` trägt für **IWE_CoherentLab/IWE_CoherentLab** `coherent-v2:SHA256(profil)`. Kein zusätzlicher Pakettyp, kein manuell gewählter Paket-Identifier. `GeneratorIdentityRegistry` ist begrenzt und liefert für alle anderen Welten weiterhin fixture-v1. Unterschiedliche Seeds/Parameter werden von der bestehenden Kompatibilitätsprüfung abgewiesen.

Das ist ein Konfigurations-/Versionsabgleich, keine neue Anti-Cheat-Garantie. Ablehnung über echte Netzwerkverbindung ist noch zu testen. Der Client kann beim Weltladen bereits visuelle Ableitungen vorbereiten; maßgeblich bleiben die bestätigten nativen Serverchunks und der Handshake. Keine lokal erzeugten autoritativen Blockzustände.

Unter UserDataFolder/IWE wird das kanonische Profil als Lock gespeichert. Ändert sich Seed/Profil/Bounds/Budget, wird die Wiederverwendung derselben Testdaten abgelehnt. Für ein anderes Profil eine **neue Testwelt** anlegen. Algorithmusänderungen brauchen eine neue Algorithmusversion; keine automatische Migration nativer Chunkinhalte.

## Build und Tests

```bash
bash tools/build.sh
bash tools/test-integration-unit.sh
bash tools/test-milestone3.sh
bash tools/test-generation.sh
bash tools/test-coherent.sh
bash tools/test-dashboard.sh
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
```

Neue optionale Ausgaben:

- Server: `artifacts/mods/experiment/ZZ_InfiniteWorldTerrain/`
- Client: `artifacts/mods/experiment-client/ZZ_InfiniteWorldTerrain/`

**Beide Standard-IWE-Pakete aus dem aktuellen Build und die passenden optionalen Pakete zusammen verwenden.** Die neue optionale Variante benötigt die ergänzte Generatorregistrierung im Bridge-Mod; nur eine neue Experiment-DLL zu einem alten gleich benannten 0.1.0-Paket zu kopieren genügt nicht. Der Client enthält eine reine Sampling-/LOD-Ausgabe von InfiniteWorld.Generation ohne Server-/SQLite-Abhängigkeit. Bash-Builds sind geprüft; SDK/MSBuild ist nicht installiert.

## Testwelten vorbereiten

```bash
bash tools/prepare-coherent-test.sh server artifacts/integration/MEIN_4A_SERVER
bash tools/prepare-coherent-test.sh client artifacts/integration/MEIN_4A_CLIENT artifacts/integration/MEIN_4A_SERVER
```

Alles liegt getrennt unter dem gewählten frischen Testroot. Serverwelt: **IWE_CoherentLab**, anfangs eine isolierte Navezgane-Basiskopie ohne POI-Liste, Spawn bei (500,180,8). Profil unter `.iwe-coherent-profile`:

```text
IWE-COHERENT-2
seed=414141
minX=0
minZ=0
maxX=2048
maxZ=2048
shape=balanced-v2
cacheTiles=24
```

Diese sieben Einträge sind strikt; Bounds müssen ganze 512er-Regionen innerhalb des geprüften Karteninneren umfassen. Das Defaultfenster sind 16 Regionen. Profil **vor dem ersten Start** ändern und anschließend identisch zum frischen Clientroot kopieren. Der eigene Terrainseed ist vom nativen Simulations-/RWG-Seed zu unterscheiden.

Offline-Daten-/Neustartprobe:

```bash
bash tools/run-coherent-test.sh server artifacts/integration/MEIN_4A_SERVER offline first created
bash tools/run-coherent-test.sh server artifacts/integration/MEIN_4A_SERVER offline restart restored
bash tools/run-coherent-test.sh client artifacts/integration/MEIN_4A_CLIENT offline
```

Die Serverprobe fordert zwei Zielchunks plus Nachbarn an, wartet native Dekoration ab, prüft Höhen/Biome/Oberfläche, führt einen eng begrenzten siebenparametrigen Reset einer anderen Spalte aus und speichert eine Mutation an Weltposition (497,20,1). Der zweite echte Prozess muss `marker=restored` liefern. Die Clientprobe prüft 289 Werte des realen Tile-Interface-Adapters mit einer synthetischen Außendatenquelle und null Vanilla-Innenzugriffen; **kein Rendering-/GPU-Test**. Vollständige Logs bleiben unter logs erhalten, erfolglose frühe Versuche werden nicht in Erfolge umgedeutet.

## Grafischer Linux-Multiplayertest

```bash
bash tools/run-coherent-test.sh server artifacts/integration/MEIN_4A_SERVER live
bash tools/run-coherent-test.sh client artifacts/integration/MEIN_4A_CLIENT live vulkan
```

Der Wrapper aktiviert v2 ausdrücklich, entfernt Autoquit/Probe und stellt die originale platform.cfg für Steam/EOS wieder her. `prepare-live` führt nur diesen letzten Konfigurationsschritt ohne Spielstart aus. Client über Originaloberfläche mit `127.0.0.1:26910` verbinden. EAC wie bisher für Modtests deaktiviert; Originalclient/Server exakt V3.4.0 b9.

Dashboard separat am im Serverlog gemeldeten `ADMIN_BRIDGE_READY`-Pfad starten. Keine Öffnung nach außen und keine zusätzlichen GUI-Adminrechte erforderlich.

### Abnahmeprotokoll für den Betreiber

1. Auf **beiden Seiten** `COHERENT_ARMED` mit identischem Fingerprint; Core-Handshake beidseitig angenommen. Client benötigt `COHERENT_LOD_BOUND`, nicht lediglich COHERENT_LOD_PROBE.
2. Sichtbares **und begehbares** natives Terrain, normale Kamera/Physik. Fliegen allein beweist keine Kollision.
3. Bei kleiner nativer Sichtweite Gelände aus der Entfernung betrachten, anschließend normal annähern. Keine zweite Vanilla-Landschaft/Überlagerung, keine Höheverschiebung beim Clip-/LOD-Wechsel. Screenshots/Video, Positionen und Grafikeinstellungen notieren.
4. Grenzen X=512/1024/1536 und Z=512/1024 ohne Ladebildschirm überschreiten. Das interne Fenster 0..2048 verlassen ist **keine** Weltgrenzen-Abnahme; der Außenanschluss an Vanilla ist noch nicht angepasst.
5. Alle vier Biome anhand von Dashboard-/Clientdiagnosen finden; Oberflächen, Wetter/Hazards, Vegetation und auch entfernte **Farben** vergleichen. Nicht nur ID-/Höhenübereinstimmung behaupten.
6. Zwei Spieler an verschiedenen Positionen; gemeinsame Blockänderungen. Entfernen/erneut annähern, regulärer Serverneustart und erneute Verbindung: Änderung, Collider und LOD-Abgleich wieder prüfen.
7. Mit gesichertem zweiten frischen Clientroot absichtlich anderen Seed benutzen: Handshake muss ablehnen. Vorhandenen Profil-Lock nicht löschen, um andere Weltdaten unterzuschieben.
8. Optionales Paket ohne Aktivierungsvariable in separater Vanilla-Testwelt testen; keine COHERENT_ARMED-/LOD-Bindmarker. Normale Pakete enthalten das Experiment ohnehin nicht.
9. LOD-/Sampler-Cachegrenzen und Lastspitzen im Clientlog messen. Serverdashboard kann keine GPU-/Client-LOD-Werte aus einem nicht vorhandenen Rückkanal ermitteln.

## Messwerte / Grenzen

Server: aktive native Terrainaufrufe, erfolgreiche neue Terrainaufrufe seit Prozessstart, Regionen mit mindestens einem solchen Aufruf, Sampler-Hits/Misses, Biomeabfragen, Dichtewrites, Fehler und nativeTerrainMs. **Teilweise berührte Regionen sind nicht vollständig generierte Regionen.** Explizite gesamte ChunkManager-Wartezeit, Tickzeiten und GPU-Zeiten bleiben ohne Messquelle nicht verfügbar.

Clientlog: LOD-Tileanfragen, Cachebestand/Hits/Misses/Evictions und letzte Tile-Bauzeit. Diese Werte werden noch **nicht** als Netzwerktelemetrie zum Serverdashboard übertragen. Die UI zeigt diesen Unterschied ausdrücklich an.

Bekannte offene Punkte: grafische v2-Abnahme, Splat-/POI-/Wasser-/Distant-Farbkonsistenz, alle direkten RAW-Verbraucher, Navigation, Mutationen außerhalb geladener Voxelbereiche im Distant-Fernbild, angepasster äußerer Anschluss und Weltgrenzen. Weder Strahlung noch physische Bounds werden global deaktiviert. Details der tatsächlichen Enginepfade: DISTANT_TERRAIN_ANALYSIS.md.
