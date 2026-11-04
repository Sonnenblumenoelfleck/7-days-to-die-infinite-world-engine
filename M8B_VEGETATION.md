# M8B – globaler Ankerplaner, native Platzierung offen

Neuer Code: `InfiniteWorld.Generation/DecorationPlanning.cs`.
`IweDecorationPlanner.Plan(minX,minZ,width,depth,layer)` liefert unveränderliche
Ankerbeschreibungen für ein halboffenes Rechteck bis 512×512 Blöcke.

Canopy-Kandidaten liegen in globalen 24er-Zellen, Bodendekoration in 4er-Zellen.
Symmetrische Prioritätsausdünnung gegen acht Nachbarzellen gewährleistet
Mindestabstände von 12 beziehungsweise 2 Metern auch über Abfragegrenzen.
IDs enthalten Planversion, Seed, Ebene und vollständige Int64-Zellkoordinaten;
es gibt keine gekürzten Hash-IDs und keine endliche Belegungsmap.

Biom, Oberflächenmaterial, Hang, Feuchtigkeit und korrelierte 96er-Patches
bestimmen Eignung und Lichtungen. Die Auswahl verwendet den vorhandenen
AdvancedWorldGenerator. Es gibt keinen global wachsenden Zustand und keinen
Chunk- oder Unityzugriff. Parallelabfragen hängen nicht voneinander ab.

Vier Biompaletten für Bäume/Kakteen und vier für Bodendekoration enthalten
18 Einträge. Alle wurden gegen die tatsächlich installierten `blocks.xml`
und die zugehörigen Biomdekorationen geprüft.

Tests prüfen geteilte Abfragen in umgekehrter Reihenfolge, Abstände,
ID-Eindeutigkeit, Parallelität, negative Koordinaten, ehemalige Weltgrenzen,
große Int64-Positionen sowie entfernte Anker aller vier Biome einschließlich
Kakteen. Sie beweisen **keine native Vegetation**.

Der tatsächliche b10-Client bestätigt den historischen Blocker:
`DecoManager.GetDecoOccupiedFromMap` und `DecoOccupiedMap.Get` prüfen eine
endliche Karte und liefern außerhalb Wert 8 (`NoneAllowed`). Neue IL-Belege
stehen unter `artifacts/local/thomas-takeover-20261103/deco-water-client-il.txt`.

Der Planer wird noch nicht in die native Dekoration eingehängt. Ankerabstände
sind keine verifizierten Baum-/Mehrblock-Footprints. Es fehlen Asset-Footprints,
globale Reservierungen für überlappende Objekte, native Platzierungsfreigaben,
einmalige persistente Commits/Tombstones und die Integration mit Netzwerk-
und DecoManager-Speicherpfaden. Wasser-, Straßen- und POI-Reservierungen sind
noch nicht implementiert. Normale `.7rg`-Reloads werden nicht verändert.

Der Planer besitzt eine eigene Version, ist aber absichtlich noch nicht Teil
eines aktivierten Vegetations-Generatorprofils. Vor nativer Aktivierung müssen
Profilfingerprint, Handshake und Persistenzvertrag gemeinsam versioniert werden.

## Neuer nativer Befund (2026-11-04)

Der Dedicated Server ist jetzt lokal vorhanden und geprüft. Die neuen nativen
Materialproben bestätigen weiterhin null gespeicherte Vegetationsblöcke an vier
entfernten Biomstandorten und Pflanzen am näheren Waldstandort. Der Ankerplaner
ist weiterhin nicht nativ aktiviert. Es fehlen die sparse Belegungs-/Commit-
Integration und echte Fäll-/Reload-/Netzwerkprüfungen; kein M8B-Abschluss.


## Playable Preview 1 – 2026-11-04

Native Vorschau: `NativeFeatureDecorator` verwendet jetzt den bestehenden globalen Ankerplaner im öffentlichen b10-Dekorationsvertrag. Acht vererbte Modellblöcke umgehen den endlichen Distant-Deco-Pfad; vertikale Mehrblockkinder und native Speicherung bleiben erhalten. Aktivierung ausschließlich in frischen Vorschauwelten. Details und Grenzen: [M8_PLAYABLE_PREVIEW.md](M8_PLAYABLE_PREVIEW.md).
