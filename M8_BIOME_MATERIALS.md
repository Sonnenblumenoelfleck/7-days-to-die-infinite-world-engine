# M8A – Tatsächliche Biome und Materialschichten

## b10-Belege

Analysiert: echte `Data/Config/biomes.xml`, `blocks.xml`, `materials.xml`, Serverassembly SHA256 `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167`, Client `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2`.

Konfigurationshashes und Originaldefinitionen: `artifacts/analysis/m8/material-definitions.json`. Biomes SHA256 `9560170a6933483662c2131ee74cb518371308ed73519842fcdae59cbcd86403`, Blocks `1bb58d862b9ded1ffe36141176acf37194b416476c267c2c4d819faa54a0326e`, Materials `2d11cff65e53d2b2b97d4dc1548a3a546b535db0f7a071a1e980ec5289160cbf`.

Die Vanilla-Wüste verwendet `terrDesertGround` (Material **MDesertGround**) über Sandstein. Der separate Block **terrSand** erbt davon, hat aber **Msand**. Wüstenfarbe, Biom-ID und `GetTopmostBlockValue` allein sind daher kein Nachweis echter Sandblöcke. M8 wählt ausdrücklich terrSand; der native Resolver prüft zusätzlich `blockMaterial.id == "Msand"`.

`TerrainGeneratorWithBiomeResource.GenerateTerrain(World,Chunk,GameRandom,Vector3i,Vector3i,bool,bool)`, Token `0x06005fb5`, wählt bei IL_013b das Hauptbiom, setzt dessen ID und wählt bei IL_018c über `IBiomeProvider.GetSubBiomeIdxAt` eine weitere Schichtdefinition. Ressourcen und Basisblöcke kommen aus `BiomeLayer`. Danach schreibt der Originalkörper Blöcke und ruft `fillDensityInBlock` auf. Subbiome werden in XML direkt als `subbiome` geführt; ihre Auswirkungen dürfen nicht übersehen werden. IL-Belege unter `artifacts/analysis/m8/native-terrain.il` und `subbiome.il`.

M8 bindet an den bereits verifizierten `TerrainFromRaw.fillDensityInBlock(Chunk,int,int,int,BlockValue)`-Prefix an. Nur wenn der originale Generator gerade einen Terrainblock in der markierten M8-Welt befüllt, wird dessen Material durch die gemeinsame Säule bestimmt. Luft, Nichtterrainblöcke und nicht bearbeitete Flächen bleiben unberührt. Neue Harmony-Zielmethoden oder ungeprüfte Tokens sind dafür nicht nötig. RuntimeGuard bleibt erhalten.

## Regeln

| Biom | Normaler Oberboden | Darunter | Tiefer / Steilhänge |
|---|---|---|---|
| Forest | terrForestGround, in geeigneten Tälern Kies | terrDirt, feuchteabhängig 3–6 Blöcke | terrStone; steil freiliegender Stein |
| Desert | **terrSand**, 4–9 Blöcke | terrSandStone | Sandstein; Fels an steilen Bereichen |
| Snow | terrSnow, 1–3 Blöcke | native Erde | terrStone; starke Steilhänge freigelegt |
| Wasteland | terrDestroyedStone / terrDestroyedGrass | terrDirt | terrStone / freiliegender Fels |

Y=0..2 bleibt Bedrock. In der geprüften b10-Blockdatei wurden keine `frozen`-/`permafrost`-/`terrIce`-Blöcke gefunden; es wird kein gefrorener Untergrundblock erfunden. Das native Schneebodenmodell benutzt ebenfalls Erde/Stein darunter.

Temperatur, Feuchtigkeit und Höhe bilden kontinuierliche Gewichte; korrelierte globale 64er-Noisezonen wählen deren Übergangsmaterial/Biom. Hangneigung wird aus derselben Höhenquelle berechnet. Geologische Variation und Talform beeinflussen Schichten. Es gibt keine zufälligen Materialentscheidungen je Chunk und keine 512er-Rechtecke. Echter Wasserabstand/Erosion durch einen Flussplan sind noch nicht implementiert; Tal-Kies ist keine Behauptung eines Flussufers.

## Ressourcen

Verifizierte Blöcke: terrOreIron, terrOreLead, terrOreCoal, terrOrePotassiumNitrate, terrOreOilDeposit. Global gehashte 128er-Geologiezellen erzeugen deterministische Ellipsoide; pro Säule werden Schnittintervalle vorbereitet. Erz beginnt mindestens zwölf Blöcke unter der Oberfläche, bleibt oberhalb Bedrock; Öl ist auf Wüste begrenzt. Kein unabhängiger Zufallswurf je Voxel. Die bestehende native Material-, Harvest-, Stabilitäts-, Dichte- und Speichermechanik wird verwendet. Dies ersetzt in neu befüllten M8-Terrainzellen die ältere native Layer-Zufallswahl, ohne gespeicherte Chunks beim normalen Laden erneut zu generieren.

Teil-Reset respektiert die vom Originalgenerator bearbeiteten Koordinaten. Ein expliziter nativer Reset kann wie im Original den Zielbereich neu erzeugen; M8 setzt keine zusätzlichen Resetanforderungen. Spieleränderungen außerhalb dieses Bereichs und normale `.7rg`-Reloads dürfen nicht überschrieben werden.

## LOD und Grenzen

M7-Geometrie und native Chunks verwenden weiterhin dieselben Höhen. M8 injiziert dieselbe Biomentscheidung in die LOD-Datenklasse; es gibt keine zweite Klimakarte. Die einfachen vier M7-Farbmaterialien bilden jedoch nicht jede Fels-/Kiesschicht oder native Terraintextur ab. Grafische Materialübergänge, Harvest und Survival müssen im Vulkanclient abgenommen werden.

## Neue Diagnose auf Thomas-PC

Die installierte Clientassembly entspricht exakt dem oben genannten b10-Hash.
Der ThreadLocal-Säulencache wurde um die Generatorinstanz als Schlüssel ergänzt;
der kompilierte Adaptertest reproduziert den notwendigen Cachewechsel. Das
beweist noch nicht die Ursache der großflächigen Live-Beobachtung.

Native Proben prüfen jetzt alle 256 finalen Chunkoberflächen gegen Biomnamen-IDs
und unabhängig erzeugte 1-Meter-LOD-Daten und protokollieren zusätzlich native
Atmosphären-Biomintensitäten. Diese erweiterten Proben sind auf diesem PC mangels
Dedicated Server noch nicht ausgeführt. Kein kosmetischer UI-Biompatch wurde
eingeführt; alte gespeicherte Chunks wurden nicht verändert.


## Playable Preview 1 – Atmosphären- und Weltmodell-Konsistenz

Die übernommenen nativen Auditlogs zeigten z.B. Schnee-ID 1 bei
Atmosphären-ID 0. Die neue IWE-spezifische Intensitätsabfrage folgt der
gespeicherten Säulenbiom-ID. Im neuen nativen Audit ergeben sich entsprechend
Schnee 1/1, Ödland 8/8, Wald 3/3 und Wüste 5/5 für Chunk/Atmosphäre.
Native Materialien und unabhängig aufgebaute LOD-Arrays werden zusätzlich
gegen finale Chunkblöcke geprüft. Die Blockgenerierung erzeugt weiterhin nur
im ausgewählten Schneebiom Schneematerial; alte gespeicherte Blöcke werden
nicht nachträglich übermalt. Der World Manager und die Spielerdiagnose lesen
jetzt Advanced-Biome und finale Materialien statt des Basisklimasamplers.

Siehe `M8_PLAYABLE_PREVIEW.md` und die gesonderten Nachweise in
`M8_FULL_VALIDATION.md`. Eine verbleibende konkrete Live-Inkonsistenz ist mit
`IWE_NATIVE_BIOME_AUDIT` am betroffenen Standort zu prüfen.
