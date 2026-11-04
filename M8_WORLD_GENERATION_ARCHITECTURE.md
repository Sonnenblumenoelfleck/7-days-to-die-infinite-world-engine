# Gemeinsame Weltgenerierung – tatsächlicher Stand

`CoherentTerrainProvider` bestimmt aus Seed und globalen Koordinaten die
gemeinsamen Höhen/Klimadaten. `AdvancedWorldGenerator` bestimmt Biom,
Oberflächen-/Untergrundschichten, Hangfreilegung und Erzkörper.

Native Ausgabe: `CoherentTerrainMod` bindet ausschließlich geprüfte Provider;
`AdvancedWorldAdapter.Write` ersetzt Terrainmaterialien im originalen
Befüllpfad. Gespeicherte Chunks werden weiterhin vom nativen RegionFileManager
geladen. Int64-Interessen, Handshake, RuntimeGuard und `.7rg` bleiben erhalten.

Renderausgabe: `ProceduralLodData` und `AdaptiveLodBuilder` verwenden dieselben
Höhen und M8-Oberflächenentscheidungen ohne Blockarrays, Kollision oder native
Regiondateien. `LodSurfaceStore` überlagert beobachtete persistente Höhenänderungen.
Die Summary-Implementierung erfasst noch keine Material- oder POI-Änderungen.

Neue Vegetationsplanung: `IweDecorationPlanner` verwendet dieses Weltmodell für
globale Anker. Sie ist zustandslos und begrenzt pro Abfrage, aber noch nicht
nativ aktiviert. Regionsweise native Commits, Footprints, Feature-Reservierungen
und übergreifende Änderungszustände sind noch zu entwickeln.

Die native M8-Probe wurde um einen Vergleich aller 256 finalen Chunkoberflächen
und Biom-IDs erweitert. Zusätzlich wird unabhängig erzeugtes 1-Meter-LOD mit
den tatsächlich gespeicherten nativen Blockdaten verglichen. Diese erweiterte
Probe ist kompiliert, auf diesem Rechner mangels Server aber **nicht ausgeführt**.

Hydrologie, Straßen und Siedlungsplaner existieren noch nicht als funktionierende
Pipeline. Keine zusätzlichen Generatorflags werden als fertige Features ausgegeben.
Reine Client-Qualitätsprofile sind außerhalb der Weltidentität definiert.


## Playable Preview 1 – 2026-11-04

Die optionale Stufe `roads-huts-native-deco-preview-v1` verbindet den globalen Ankerplaner mit nativer Dekoration und ergänzt einen begrenzten Korridorplaner. `AdvancedWorldGenerator.Sample` liefert finale Geometrie und Basisklimakanäle; das finale M8-Biom und die Materialschichten kommen aus `Column/Biome`. Der `TerrainSample.Biome`-Basisklimawert ist deshalb keine geeignete M8-Spieleranzeige. `CoherentWorldSource` setzt jetzt ausdrücklich die finalen Column-Werte ein. Native Höhe/Dichte, Bootstrap, Regionpläne und beide LOD-Pfade verwenden die geformten Straßenhöhen. Vollständige Details: [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).
