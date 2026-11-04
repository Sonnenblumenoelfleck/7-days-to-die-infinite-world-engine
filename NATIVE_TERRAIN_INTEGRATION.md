# Native Terrainintegration – V3.4.0 b9

**Status: echter nativer Daten-/Persistenz-Prototyp; spielbare Nachweisstufe B noch offen.** Normale Server-/Clientpakete enthalten das Experiment nicht. Es wird als separates optionales Paket unter `artifacts/mods/experiment/ZZ_InfiniteWorldTerrain/` gebaut.

## Verifizierter Patch

Ein Harmony-Prefix auf die exakte Servermethode:

```text
ChunkProviderGenerateWorld.generateTerrain(World, Chunk, GameRandom) : void
MetadataToken 0x060056b9
```

Server-SHA256 und Version werden über den vorhandenen `RuntimeGuard` geprüft, zusätzlich Methode/Parametertypen/Token. Keine Originalassembly wird überschrieben. Zweck: nur bei **neuen** nativen Chunkanforderungen im isolierten Experimentrechteck den Terrain-Befüllungsschritt ersetzen; Pool, Chunk-Identität, native Dekoration, Beleuchtung, Cache, Speicherung und Netzwerk bleiben bei der Originalengine.

Aktivierung erfordert zusammen:

- optionales Experiment-Modpaket;
- `IWE_NATIVE_TERRAIN=height-v1`;
- `IWE_TEST_ROOT` mit `.iwe-test-environment` und passendem `.iwe-terrain-experiment`-Algorithmusprofil;
- UserDataFolder exakt `TEST_ROOT/userdata`;
- GameWorld und GameName exakt **IWE_TerrainLab**;
- passender aktiver nativer Provider; Initialisierung der Block-/Biomewerte auf dem Hauptthread.

Ohne Aktivierungsvariable kehrt InitMod sofort zurück, ohne Patch. Außerhalb des Rechtecks X=0..1023, Z=0..511 (Chunk-X 0..63, Z 0..31) führt der Prefix die Originalmethode aus. Keine Erweiterung von WorldBounds/Spielergrenzen. Das Rechteck besteht aus IWE-Regionen (0,0) und (1,0), Übergang X=512. Der frühere X=3072-Prototyp bleibt ein separater logischer Test, dessen Anschluss an Navezgane weiterhin unbelegt ist.

## Tatsächliche native Daten

`BoundaryHeightFixture.Height` liefert deterministische Höhen aus dem vom Spiel tatsächlich gemeldeten `World.Seed`. Native `terrStone`-/`terrDirt`-Blockwerte und `pine_forest`-ID werden aufgelöst, keine numerischen IDs geraten. Pro Chunk werden originale `SetBlockRaw`, `SetDensity`, `SetBiomeId`, `SetHeight`, `SetTerrainHeight` verwendet. Solide Dichte = natives `MarchingCubes.DensityTerrain`, Luft = `DensityAir`.

Die Befüllung läuft auf dem originalen Generierungsworker und verwendet dieselben Chunkdatenoperationen wie die verifizierte native Terrainpipeline. Keine Transform-, Kamera-, Textur- oder sonstigen Unity-Objektaufrufe auf IWE-Hintergrundthreads. Hauptthread-Probe benutzt originale Request-/Cache-/Save-Schnittstellen.

## Isolierte Welt vorbereiten

```bash
bash tools/build.sh
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/prepare-generation-test.sh terrain artifacts/integration/MEIN_TERRAIN_TEST
```

Das Skript kopiert die Navezgane-**Testkopie** in eine neue Welt `IWE_TerrainLab`, entfernt dort die POI-Liste und setzt einen Testspawn bei X=500,Y=120,Z=8. Die RAW-/Splat-/Kartenbasis bleibt endlich und stammt aus der Kopie; sie ist **nicht** auf das neue lokale Höhenprofil umgeschrieben. Keine Änderungen an installierten Welten oder produktiven Spielständen. Wiederholtes Präparieren desselben Verzeichnisses wird verweigert.

Offline-Probe und echter Prozessneustart:

```bash
bash tools/run-generation-test.sh artifacts/integration/MEIN_TERRAIN_TEST offline first created
bash tools/run-generation-test.sh artifacts/integration/MEIN_TERRAIN_TEST offline restart restored
```

Die Probe (`IWE_TERRAIN_PROBE=1`, nur offline) fordert die Zielchunks (31,0)/(32,0) plus Nachbarn X=30..33, Z=-1..1 an. Die Nachbarn erlauben den **nativen Dekorationsabschluss**. Geprüft werden Blocktypen, Terrainhöhen und eine Änderung an Chunk (31,0), lokal (1,40,1) = Welt (497,40,1). Dort wird testweise Luft gesetzt und native Speicherung angefordert. Erst ein nachfolgender Lauf mit `marker=restored` belegt die Wiederherstellung. Die ursprüngliche Zwei-Anforderungen-Probe ohne Nachbarn regenerierte nach Neustart, weil `NeedsDecoration` die Speicherung verhinderte; dieser Lauf zählt nicht als Persistenzerfolg.

`tools/validate-generation.py` schreibt `*-generation.json`, prüft Logmarker, native Regiondateien und signierte Dashboarddaten. Alle A/B/C-Abschlussflags bleiben für Offline-Tests false. Zielchunks=2 bedeutet nicht, dass insgesamt nur zwei Chunks angefordert oder beobachtet werden.

## Reale Clientabnahme außerhalb der Sandbox

```bash
bash tools/run-generation-test.sh artifacts/integration/MEIN_TERRAIN_TEST live
```

Separate Client-Testinstallation mit bestehendem IWE-Client vorbereiten:

```bash
bash tools/prepare-m3-test.sh client artifacts/integration/MEIN_TERRAIN_CLIENT
bash tools/run-m3-multiplayer.sh client artifacts/integration/MEIN_TERRAIN_CLIENT vulkan
```

Über die originale Clientoberfläche `127.0.0.1:26910` verbinden. Steam/EOS/EAC-Voraussetzungen wie bisher; EAC ist im Test deaktiviert. Dashboard separat mit dem geloggten `ADMIN_BRIDGE_READY`-Verzeichnis starten. Der Live-Wrapper stellt nach Offline-Läufen die originale `platform.cfg` aus der markierten Serverinstallation wieder her; er startet nicht versehentlich weiter im Local-Plattformmodus. Die Online-Variante setzt **keine Probe**, verändert also nicht heimlich den Testmarker beim Beitritt.

Zu prüfen und mit vollständigen eigenen Logs/Video/Positionen zu dokumentieren:

1. Handshake beidseitig, Welttransfer, richtiger Seed/Weltname, beide Spielerzustände im Dashboard.
2. Sichtbares Terrain aus nativen Blöcken/Dichten; laufen, springen, graben und stehen können. Flymode allein beweist keine Kollision.
3. X≈500→520 bei Z≈8 ohne Weltneuladen überschreiten, in beide Richtungen; native Chunks/Regionen (0,0)/(1,0), keine Naht/Leerstelle und keine unsichtbaren Kollisionswände.
4. Mindestens zwei Spieler in getrennten Bereichen, übereinstimmende Änderung an einer dokumentierten Blockposition.
5. Entfernen/wiederannähern: natives Ent-/Laden und unveränderte Mutation. Regulärer Serverneustart, beide Spieler erneut verbinden und Änderung/Kollision erneut prüfen.
6. Karte, Distant Terrain, Vegetation, Wasser-/Höhenabfragen gezielt auf Diskrepanzen prüfen. Ergebnisse nicht mit dem engen nativen Voxeltest gleichsetzen.

## Bekannte Grenzen/Risiken

- Nur die dreiparametrige Terrainmethode wird gepatcht. Der siebenparametrige Rebuild-/Teilresetpfad ist **nicht** ersetzt; keine Reset-/Editor-Regenerationsversuche mit diesem Prototyp.
- Normale RAW-Height-/Normalabfragen sowie Distant-/Karten-/Navigationsdaten bleiben teilweise original. Sie können zum neuen lokalen Chunkprofil widersprüchlich sein. Vegetationsplatzierung kann solche Abfragen benutzen. Ein vollständig konsistenter nativer TerrainGenerator-Wrapper ist noch nicht integriert.
- Der Außenrand des Experimentrechtecks ist nicht an Navezgane angepasst; dort sind Klippen/Inkonsistenzen möglich. Der relevante erste Übergang liegt **zwischen den beiden IWE-Bereichen** bei X=512.
- Keine neuen Wasser-/Straßen-/Stadt-/POI-Generatoren. Keine unbegrenzten Außenkoordinaten, keine Floating-Origin-Spielintegration und kein eigener Netzwerkpayload.
- Native `.7rg` bleiben alleiniger Speicherort für native Blockänderungen; SQLite speichert IWE-Pläne/Metadaten separat. Originale Engine-Absturzgarantien werden nicht durch einen einzelnen erfolgreichen Save-Aufruf bewiesen.
- Rendering, Collider, tatsächliche Übertragung und echter Übergang brauchen den Clienttest. Der vorhandene Server-Höhentest wird ausdrücklich nicht als spielbare Welt ausgegeben.
