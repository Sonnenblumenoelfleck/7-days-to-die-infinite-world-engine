# M8 und LOD – Integration der Übernahme

Implementiert sind gemeinsame Höhen und, im experimentellen LOD-V2-Pfad,
repräsentative tatsächliche M8-Oberflächenmaterialien. Die neue native Probe
vergleicht finale Blockdaten mit unabhängig gebauten LOD-Arrays; ihr nativer
Durchlauf ist noch offen. CPU-Samplervergleiche allein ersetzen diesen nicht.

Der Vegetationsplaner liefert globale IDs und Anker, die künftig auch LOD nutzen
kann. Aktuell werden weder Baummeshes noch Billboards erzeugt. Native Vegetation
ist ebenfalls nicht aktiviert. Wasser-, Straßen-, Brücken- und Siedlungsdaten
existieren noch nicht und werden nicht als Fernfeatures dargestellt.

Höhenänderungen verwenden die vorhandenen begrenzten Summary-Caches. Material-
und Gebäudeänderungen werden noch nicht persistent zusammengefasst. Vollständige
native Chunks werden für die neue Fernsicht nicht erzeugt.


## Playable Preview 1 – 2026-11-04

Die Vorschau integriert native Straßenhöhen und Asphaltmaterialien in die gemeinsame LOD-Datenquelle. Native Säulen werden unabhängig gegen erzeugte LOD-Arrays geprüft. Neue Chunks verursachen keine globalen Dauervalidierungen mehr; lokale Terrainänderungen invalidieren berührte Tiles. Fernvegetationsmodelle und Gebäude-Repräsentationen bleiben offen, ebenso tatsächliche Vulkan-Abnahme von Join und Runtime-Rebuild. Siehe [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).
