# IWE-LOD in den Grafikeinstellungen

PP7 adds **Regenerate Loaded LOD** to both IWE settings layouts. It refreshes derived LOD only; it never regenerates native world blocks. Progress is exposed in the settings status and HUD. See [PP7 report](M8_PLAYABLE_PREVIEW_7.md) for validation status.


Die normalen b10-Grafikfenster `optionsVideo` und `optionsVideoSimplified`
erhalten einen zusätzlichen Tab **IWE – Fernlandschaft / IWE – Distant Terrain**.
Das Menü verwendet native TabSelector-, ComboBox- und Button-Controller.
Die Mod ergänzt XML unter `Config/XUi_Menu/windows.xml`; keine Originaldatei
wird bearbeitet. Deutsch und Englisch sind in `Config/Localization.txt` enthalten.

Die tatsächlichen b10-Signaturen und die Typauflösung wurden aus der installierten
Assembly gelesen. Der eigene Controller wird assemblyqualifiziert durch
`ReflectionHelpers.GetTypeWithPrefix` geladen. Es werden keine neuen Harmony-
Patches für das Menü und keine zusätzlichen Vanilla-GamePrefs-Enumwerte erfunden.

## Stand LOD 2.0

Alle Optionen wirken im laufenden Spiel. Jede Einzeländerung stellt das Profil auf „Benutzerdefiniert“.

| Option | Performance | Balanced | Quality | Ultra |
|---|---|---|---|---|
| Sichtweite (bis 16.384) | 2.048 | 4.096 | 8.192 | 16.384 |
| Geometrie / Material | niedrig | mittel | hoch | hoch |
| Bäume (echte Modelle) | Leistung | Ausgewogen | Qualität | Ultra |
| Gebäude mit echten Blöcken bis | 192 | 320 | 512 | 768 |
| Hinter Chunks (erste Stufe) | Leistung, 32 Blöcke | Ausgewogen, 64 | Qualität, 112 | Nahezu nativ, 176 |
| Schatten | Niedrig | Mittel | Hoch | Ultra |
| Übergang (Vorbereitung) | kurz | normal | normal | weit |
| CPU-Cache (Kacheln) | 64 | 128 | 256 | 512 |
| Mesh-Uploads pro Frame | 1 | 2 | 3 | 4 |

- **Sichtweite** ist die größte Entfernung vom Spieler, unabhängig vom Blickwinkel. Davor läuft der Nebel aus.
- **Hinter Chunks** ist der Streifen direkt hinter den geladenen Chunks. Er nutzt die Meshes und Materialien des Spiels und echte 3D-Bäume. „Nahezu nativ“
  sieht am besten aus und braucht am meisten Grafikspeicher und Rechenzeit.
- **Dunst**: „Klar“ verdünnt den Dunst bei gutem Wetter, damit die gewählte Weite erkennbar ist. „Wie im Spiel“ ändert nichts.
- **Geladene Chunks (Radius)** ist die Chunkdistanz des Spiels, 4 bis 64. Sie wirkt sofort, der Server entscheidet. Er erzeugt etwa 45
  neue Chunks je Sekunde (gespeicherte lädt er schneller); 32 bedeutet 4.489 Chunks. Bei schneller Fahrt durch neues Land füllt sich der
  äußere Ring deshalb nicht.

Technik und Messwerte: [M8_LOD_REWORK.md](M8_LOD_REWORK.md). Die folgenden Abschnitte beschreiben ältere Stände.

## Verfügbare, wirksame Optionen

Seit dem [LOD-Rework](M8_LOD_REWORK.md) gilt: „Geometrie“ bestimmt den
erlaubten Höhenfehler (3 / 1,5 / 0,75 Pixel) und das Raster je Kachel (64 / 128 / 128 Zellen), „Material“ hebt
das Raster bei hoher Stufe auf bis zu 256 an. „Statische Objekte und Bäume“ betrifft die echten Modelle in
der Nähe; ferne Wälder und Gebäude gehören zur Kachel und zeigen in jeder Stufe die
Bilder der installierten Baummodelle und die echten Blockfarben. Je höher die Stufe, desto weiter reicht jeder einzelne Baum. Die Tabelle beschreibt sonst den Stand vor dem Rework.

| Option | Verhalten |
|---|---|
| Prozedurales LOD ein/aus | Zusätzliche Meshes/Jobs freigeben; native Chunks bleiben unverändert |
| Performance / Balanced / Quality / Ultra / Benutzerdefiniert | Reale Geometrie-, Material- und Streamingparameter |
| 1 / 2 / 4 / 8 / 16 km | Bewegliches Planungsfenster; 16 km experimentell |
| Geometrie niedrig/mittel/hoch | Basisraster 33/65/129, unterschiedliche Fehlergrenzen |
| Material niedrig/mittel/hoch | Native Texturidentität mit unterschiedlichem Mipmap-Bias |
| Parallele CPU-Meshjobs | 1–4 begrenzte Meshjobs |
| Mesh-Uploads pro Frame | 1–4; für die erste Stufe hinter den Chunks ein Zeitfaktor statt einer Anzahl (2 = normal), siehe [Hand-over](docs/PERFORMANCE.md#hand-over-in-small-steps) |
| CPU-Cache | 32–512 Tiles |
| Budget aktiver Tiles | 128 oder 256; komplette Fernabdeckung durch gröbere Tiles erhalten |

Bei individuellen Änderungen wird „Benutzerdefiniert“ gewählt. Der Button
**IWE-Einstellungen anwenden** speichert und aktiviert den Entwurf. Fehler beim
Speichern werden im Menü angezeigt; die bisherige Konfiguration bleibt aktiv.
Der normale Vanilla-Anwenden-Button ist davon unabhängig.

PP8 ergänzt „Statische Objekte und Bäume“ mit Aus/Leistung/Ausgewogen/Qualität. Der Regler steuert echte Snapshot-, Distanz-, Geometrie- und Instanzbudgets. Die Zusatzdaten bleiben begrenzt und haben geringere Priorität als Terrain. Ein Geomorphing-Regler wird weiterhin nicht angeboten. Details und Abnahmegrenzen: M8_PLAYABLE_PREVIEW_8.md.

## Speicherung und Priorität

Die Datei liegt unter `GameIO.GetUserGameDataDir()/IWE/client-lod.ini`, nicht in
einem gemeinsam gespeicherten Weltverzeichnis. Pro isoliertem Clientroot gibt
es eine eigene lokale Konfiguration. Schema `IWE-LOD-1` enthält keine Seeds,
Generatorflags oder Serverparameter.

Schreiben erfolgt über eine eindeutige temporäre Datei, Flush und atomaren
Replace/Move. Fehlende Werte verwenden Defaults beziehungsweise Presetwerte.
Unbekannte Schemas, beschädigte oder zu große Dateien führen zu Defaults und
einer Diagnose; die beschädigte Datei wird beim Laden nicht überschrieben.

Priorität:

1. Entwickler-Overrides nur bei **`IWE_LOD_DEBUG_OVERRIDES=1`**.
2. Gespeicherte Spieleroptionen.
3. Balanced-Defaults.

Alte `IWE_LOD_RADIUS`, `IWE_LOD_QUALITY` oder `IWE_LOD_V2`-Exports überschreiben
Spielerwerte ohne diesen expliziten Debugschalter nicht. Im Debugbetrieb weist
das Menü auf die abweichende Priorität hin. Der Release-Launcher entfernt alte
IWE-Test-/Probevariablen und erhält ausschließlich bewusst aktivierte LOD-Debug-
Overrides. Die Weltaktivierung stammt weiterhin vom geprüften öffentlichen Profil.

## Laufzeit

Eine Konfigurationsrevision ersetzt Renderparameter, cancelt alte CPU-Jobs und
plant neu. Unveränderte Geometriecaches bleiben bei reinen Radius-/Budgetwechseln
möglichst erhalten. Geometrie-/Materialwechsel invalidieren die betroffenen
Renderdaten; der vorherige Plan bleibt bis zum vollständigen GPU-Ersatz sichtbar.
Asynchrone Planungsarbeit bleibt auf einen Planjob begrenzt. Unity-Mesh-/Material-
Aufrufe erfolgen im vorhandenen Hauptthreadpfad.

Ein Budgetwechsel kann während der Umstellung alten und neuen Plan gleichzeitig
halten; insgesamt bleiben höchstens 512 Meshslots vorgesehen. Ein harter VRAM-
Bytehaushalt fehlt noch. Einzelne Meshaufbauten sind nicht präemptierbar und
können das Uploadzeitziel überschreiten. Keine nativen Chunks werden dafür
generiert oder verändert; Spielerposition und Generatorfingerprint bleiben gleich.

Die grundlegende LOD-V2-Verbesserung im Vulkanclient ist ein übernommener positiver
Livebefund. Die neue Menügestaltung und Änderungen während tatsächlichen Renderns
benötigen zusätzlich eine eigene Vulkan-Abnahme. CPU-, XML- und native Headless-
Controllerprüfungen sind davon zu unterscheiden; Stand siehe `M8_FULL_VALIDATION.md`.


## Playable Preview 1 – 2026-11-04

Runtime-Korrektur: identische Werte erzeugen keine Settingsrevision. Geometriewechsel verwerfen alte Worker/Cache-Daten und erzwingen Meshuploads. Niedrig/Mittel/Hoch verwenden adaptive 16–32 / 32–64 / 64–128 Zellen. Reine Grafikänderungen verändern weiterhin keinen Weltfingerprint. Die grafische Join-/Umschaltabnahme dieses Fixes steht separat aus.


## Playable Preview 2 – 2026-11-04

Preview 2 instrumentiert tatsächlich aktive Meshzellzahlen und Übergangszustände. Ctrl+F8 aktiviert das separate persistente HUD, Ctrl+F10 Details, Ctrl+F11 Debugdarstellung, Ctrl+F9 JSON. Es gibt keinen wirkungslosen neuen Grafikmenüeintrag für unimplementierte Funktionen. Siehe M8_PLAYABLE_PREVIEW_2.md.
