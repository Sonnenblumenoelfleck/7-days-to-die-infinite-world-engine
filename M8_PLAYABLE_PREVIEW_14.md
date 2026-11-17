# Playable Preview 14 — Entwicklungsstand

Aktueller Stand: native Integration in einer frischen Entwicklungswelt implementiert; Wasser im tatsächlichen Spiel sichtbar und gespeichert. Brückendeck sichtbar, wegen Stufen noch nicht als befahrbar abgenommen. Kein Release. Die folgenden frühen Planungsangaben bleiben als Historie erhalten; siehe die native Fortsetzung am Ende.

## Historischer Stand der ersten Planungsetappe am 16. November 2026

**PP14 ist nicht fertig und nicht als spielbar freigegeben.** Dieser Bericht
beschreibt die erste Planungsimplementierung und deren tatsächliche Prüfungen.
Es existiert noch kein PP14-Release-ZIP und kein vorbereiteter PP14-Spielstand.
Native Wasserflächen, befahrbare Brücken und organische Stadtviertel sind noch
nicht im Spiel nachgewiesen. Die funktionierenden PP13-Laufzeiten bleiben erhalten.

Ausgangscommit: `d7faaad` (Vulkan working with amdvlk). Git-Arbeitsbaum war zu
Beginn dieser Etappe sauber. Keine Originalassembly, gespeicherte Welt,
Dashboard-Auswahl oder Grafikpräferenz wurde geändert.

## Bestehende Architektur

- `CoherentTerrainProvider` berechnet Höhen, Klima und Landschaft aus globalen
  Koordinaten. Valley/Gorge sind zwei Noise-Masken mit Höhenabzug; sie bilden
  keinen Abflussgraphen. Es gibt keine bestehende Flussakkumulation.
- `AdvancedWorldGenerator` legt Materialien, Stadtflächen, Regionalstraßen und
  Grundstückshöhen auf die gemeinsame Terrainquelle.
- `AdvancedWorldProfile.Canonical` kennzeichnet Hydrologie ausdrücklich als
  `hydrology=disabled`. Das wurde in dieser Etappe nicht fälschlich aktiviert.
- `RegionalRoadPlanner` besitzt kanonisch besessene Ost-/Nordverbindungen,
  Terrain-Portalwahl, Fahrbahnprofile und begrenzte Caches.
- `IweSettlementPlanner` erzeugt regelmäßige Grundstücksraster; `Sample` greift
  arithmetisch auf `Lots[iz*n*2+ix]` zu. Eine Veränderung der Grundstücksliste
  allein würde diese native Zuordnung beschädigen. Die aktuelle Broad-City-
  Höhenanpassung ist radial, die eigentlichen Straßen-/Grundstücksgrenzen
  überwiegend quadratisch.
- `NativeFeatureDecorator` dekoriert markierte frische Chunks vor deren nativer
  Finalisierung. Native POI-Kopie, Tile-Entities und Entity-Stubs werden vom
  bestehenden Vanilla-Adapter übernommen. Geladene Speicherstände dürfen nicht
  erneut dekoriert werden.
- LOD und Bootstrap verwenden gemeinsame Quellen; eine separate blaue
  Wasser-Heightmap wäre keine korrekte Integration.

## Neue Hydrologieplanung

`InfiniteWorld.Generation/HydrologyPlanning.cs` enthält einen reinen,
Unity-unabhängigen Prototypen (`endorheic-drainage-v1`):

1. Kanonische 4096-Block-Einzugsgebiete mit vollständigem Quell-/Endsee-Kontext.
   Diese sind hydrologische Planungseinheiten, keine nativen Chunkgrenzen.
2. Ein begrenztes 33×33-Terraingitter mit 112 Blöcken Abstand.
3. Deterministische Suche des niedrigsten Gitterknotens als Endsee und ein
   kostenbewerteter Dijkstra-Baum. Kosten berücksichtigen Strecke und Gelände-
   Höhenänderungen. Der Elternabstand nimmt streng ab: keine Zyklen.
4. Wasserhöhenhülle mit identischen Höhen an Zusammenflüssen und maximal 2,5 %
   geplanten Längsgefälle. Quellen werden aus vier räumlichen Kandidatengruppen
   gewählt. Quellenanzahl der ausgewählten Pfade wird an Zusammenflüssen exakt
   addiert; daraus wachsen Breite und Tiefe flussabwärts.
5. Prüfung der ganzen diskreten Mittellinie jeder Routingkante. Die Wasserlinie
   liegt mindestens einen Block unter vorhandenem Terrain; Abtrag höchstens 16
   Blöcke. Ungeeignete Quellpfade werden vollständig verworfen, nicht abgeschnitten.
6. Unveränderliche Planobjekte und höchstens 64 residente Catchment-Pläne.
   Lazy-Publikation pro residentem Schlüssel; Berechnung außerhalb des Cache-Locks.
   Es werden keine eigenen Workerthreads oder unbegrenzten Tasks erzeugt.
7. Objektidentitäten enthalten Algorithmusversion, Terrainprofil-Fingerprint,
   Dichte-/Größenparameter und globale Catchment-/Knotenkoordinaten.
   Int64-Ursprünge werden nicht zuerst in Floatkoordinaten umgerechnet.

**Grenzen:** Dies ist ein Prototyp geschlossener Einzugsgebiete. Er löst noch
keinen großräumigen Verbund verschiedener Catchments, mäandert noch nicht und
verwendet nicht die gesamte verfügbare Feuchtigkeits-/Biomplanung. Seen/Ufer
benötigen zusätzliche Flächen- und Bankvalidierung. Der Prototyp ersetzt daher
noch nicht die geforderte gesamte PP14-Hydrologie. Er ist nicht mit aktiven
Weltprofilen, nativem Terrain, Dashboard oder LOD verbunden. Vor Aktivierung sind
Generatorimplementierung und Profilkanonisierung gemeinsam zu versionieren.
Es wurden keine Fingerprint-Prüfungen umgangen.

### Wichtige Diagnose während der Entwicklung

Der erste grobe Test lieferte 16 geeignete Catchments und 105 Abschnitte.
Die nachfolgende Prüfung des tatsächlichen Terrains zwischen Routingknoten
zeigte ungeeignete Wasserlinien. Diese Ergebnisse sind **keine gültige
physische Hydrologieabnahme**. Nach dichterem Routing und vollständiger
Mittellinienprüfung bleiben im festen Satz sechs Catchments mit 21 Abschnitten.
Eine zeitweise fehlgeschlagene Testausführung bleibt Entwicklungsbefund;
Sicherheitsbedingungen wurden nicht gelockert, um die ursprüngliche Flusszahl
wiederherzustellen. Eine pauschale Mindestzahl von zehn nassen Catchments wurde
als unbegründetes Dichteziel entfernt; getestet wird stattdessen die tatsächliche
Geometrie und dass überhaupt geeignete Flüsse entstehen.

## Brückenplanung

`InfiniteWorld.Generation/BridgePlanning.cs` bestimmt exakte Schnittpunkte
zwischen bestehenden Straßenpolylinien und geplanten Flussmittellinien.
Berücksichtigt werden Kreuzungswinkel, Wasserhöhe, vorhandene Fahrbahnhöhe,
Uferzuschlag, mindestens vier Blöcke Freibord und eine rechnerische 8-%-Rampe.
Zu große Spannweiten (>128) oder Rampen (>256) werden als Umplanungsbedarf
markiert. Überlagerte Schnittpunkte am selben Knoten werden zusammengefasst;
kanonische Sortierung und Objektidentitäten verhindern einfache Doppelreservierung.

Das sind **Reservierungen**, keine fertigen Brücken. Fahrbahnprofil, Widerlager,
Fundamente, Geländer, Kollision und native Blockstruktur fehlen noch. Seen und
Straßen, die längs im Wasser liegen, benötigen zusätzliche Konfliktbehandlung.
Der Regionalstraßenplaner darf erst zusammen mit diesen Bedingungen auf
Hydrologie umgestellt werden. Es wird keine Befahrbarkeit behauptet.

## Tatsächliche native b10-Wasser-API

Die installierte Clientassembly wurde ausschließlich gelesen. Die Metadaten/IL
wurden mit dem Entwicklungswerkzeug `tools/InspectHydrologyApi.cs` geprüft:

- `WaterValue.Full`, `Empty`, `GetMass`, `SetMass` und Massendaten existieren.
- `Chunk.GetWater`, `SetWater` und `SetWaterRaw` existieren.
- `SetWaterRaw` prüft `WaterUtils.CanWaterFlowThrough` und schreibt in den
  separaten `chnWater`-Kanal. Ein bloßer Wasserblock ersetzt diesen Zustand nicht.
- `blocks.xml` enthält `water` (Biomwasser) und `terrWaterPOI` (Prefabwasser)
  mit `Class=Liquidv2` und `Shape=Water`.

Artefakte: `artifacts/analysis/pp14/native-water-contract.txt`,
`b10-methods.txt`, `b10-fields.txt`. Das ist API-Evidenz, kein erfolgreicher
Wasser-Simulations-, Speicher- oder Spieltest. Nativer Füllstand, Simulation,
Quellnachschub, Uferdichtigkeit und Reload müssen noch praktisch getestet werden.

## Noch offene Integrationsarbeit

| Bereich | Tatsächlicher Stand |
|---|---|
| Native Flussbetten/Wasserdaten | nicht integriert |
| Brückenkonstruktion/Autofahrt | nicht implementiert/nicht getestet |
| Fahrbahnmarkierungen | Vanilla-Ressourcenprüfung begonnen; keine erfundenen Block-IDs |
| Organische Stadtform/Straßengraph | bestehende Rasterabhängigkeit analysiert, noch unverändert |
| Zoning/POI-Nachbarschaft | bestehende Klassifikation analysiert, noch unverändert |
| Fahrzeuge/Schutt | originale Blockmetadaten geprüft, keine native Platzierung |
| Persistenz neuer Objekte | noch keine native Neuerzeugung, keine Abnahme |
| LOD/Wasser/Brücken | noch nicht integriert |
| Weltkarte/Dashboard/Preview | unverändert; zeigt keine vorgetäuschten neuen Wasserflächen |
| Worldgen-Version/Profil | Aktivierung und neue PP14-Kanonisierung stehen aus |
| Release/Testwelt | noch nicht vorbereitet |

Die originalen Fahrzeugdefinitionen enthalten unter anderem CompositeTileEntity-
und mehrblockige Varianten. Der bisherige Vegetations-Placer akzeptiert nur
vertikale Multiblock-Offsets und darf dafür nicht blind wiederverwendet werden.
Road-Paint-Blocknamen dürfen ebenfalls nicht angenommen werden: die installierten
Daten enthalten terrAsphalt und Brückenbauteile, aber keine entsprechend den
anfänglichen Suchbegriffen benannten fertigen Straßenmarkierungsblöcke.

## Tests und Performance

`bash tools/test-hydrology.sh` kompiliert den reinen Planer und testet:
negative/große Koordinaten (Catchment-Index bis ±244140625000), neue Planer,
Cacheverdrängung, Parallelzugriffe, Höhengleichheit an Zusammenflüssen,
flussabwärts nicht abnehmende Breite/Quellenzahl, keine frei abgeschnittenen
Pfadenden, begrenzten Cache, deaktivierte Dichte sowie Brückenreservierungen.
Zusätzliche Tests prüfen die gesamte diskrete Mittellinie gegen echtes Terrain.

Zwischenmessung vor den zusätzlichen Mittellinien-Assertions: 214 Prüfungen,
sechs nasse Catchments/21 Abschnitte; Gesamtlauf einschließlich mehrfacher
Neuberechnung und 80 Cache-Verdrängungsanforderungen 6048 ms. Dies ist weder
Chunkgenerierungszeit noch FPS. Finaler Lauf mit den zusätzlichen Mittellinien-Assertions: **4960 Prüfungen
bestanden**, sechs nasse Catchments/21 Abschnitte, 6026 ms Gesamtlauf. Planningkosten müssen vor Laufzeitintegration
weiter profiliert und in das vorhandene Hintergrundbudget eingeordnet werden.

Bestehende Regressionen dieser Etappe:
- Generation/Scheduler/SQLite: 383 Assertions bestanden.
- Coherent Terrain/Biome/LOD/Cache/Identität: 55.596 Assertions bestanden.

Kein neuer nativer Multiplayer-/Fahrzeug-/Wasser-/OpenGL-/AMDVLK-Spieltest wurde
als PP14-Abnahme ausgeführt. Keine Screenshots oder FPS-Werte werden erfunden.
Der PP13-Start-/AMDVLK-/Grafikpräferenzcode wurde nicht verändert. Es gibt
keinen neuen Release, daher wird auch keine neue Paketabnahme behauptet.

## Nächster notwendiger Integrationsschritt

Das native Wasser-Füllstands-/Speicherverhalten in einer frischen isolierten
Welt prüfen, anschließend Flussbett, Straße und Brückendeck als gemeinsamen
Konfliktplan verdrahten. Erst danach Worldgen-Parameter, LOD und deterministische
Preview aktivieren. Der Prefix `pp14-rivers-cities-01` ist ein Vorschlag, noch
kein existierender geprüfter Kandidat. Die Selected-World-Startbefehle behalten
ihren bisherigen kompatiblen Runtime-Build und aktualisieren keine Welt.


## Native Fortsetzung — frische Welt und tatsächliche Nachweise

Neue isolierte Entwicklungswelt: `artifacts/integration/pp14-native-water-01-{server,client}`.
Dies ist kein Releasepaket. Seed 414141, Bootstrap 1024, Optionen `riverDensity:100`,
Welt-ID `9b096607-a284-4779-b400-898001e6893f`, Basisprofil
`7075d4caa1bc01f3c34d0f7cef1da66ea70ac446b301d0006487c76553adc46e`.
Installierter erster Entwicklungsbuild: `e31a875ac937f1d0ca357c35`,
Generatorimplementierung `0eb8b763e8b50a542456e8d49a8903b480e26829933c4f0c6cf685d78db3ea6b`.
Die inzwischen weiterentwickelten Quellen werden NICHT über diese laufenden
DLLs kopiert. Weitere Worldgen-Korrekturen erhalten eine neue Testwelt.

Implementierte Integration:

- `AdvancedWorldGenerator` legt das hydrologische Bett nach den Gelände-/Straßen-
  Anpassungen auf. So wird der Fluss nicht durch eine Straßen-Erdaufschüttung
  verschlossen. Flussbetten erhalten Gravel, in der Wüste Sand.
- Siedlungsreservierungen, ländliche Grundstücke und Zufahrten prüfen Gewässer
  vor POI-Kopie. In diesem Stand werden ganze konfliktbehaftete Siedlungen
  konservativ abgelehnt; flussintegrierte Stadtformen sind noch offen.
- Regionalstraßen berücksichtigen Wasserfreiheit und Anrampung. Native Decks,
  Geländer und Stützen verwenden den verifizierten Block `bridgeConcreteBlock`
  mit Vanilla-Material `Mbridge_concrete` (Mass 10, stability_glue 400).
- `NativeHydrology.WriteFresh` schreibt nur über den bestehenden Fresh-Chunk-
  Dekorator. Es füllt echte `Chunk.SetWaterRaw`-Wasserkanäle und native Brückenblöcke.
  Geladene gespeicherte Chunks werden nicht erneut dekoriert.
- Gemeinsame statische Quellen enthalten dieselben Deck-/Stützenblöcke und
  native Wassermassen. Snapshotformat 2 transportiert, komprimiert und hasht
  `WaterMass`; dadurch geht der separate native Wasserkanal nicht verloren.
- Hydrologieparameter gehören zum Options-/Profilfingerprint. Die neue Advanced-
  Profilversion und implementierungsabhängige Prüfsumme lehnen alte Generator-
  Konfigurationen weiterhin ab. Alte ausgewählte Welten laufen mit ihren alten
  vorbereiteten Runtime-Paaren weiter; keine Migration wurde durchgeführt.

### Native Datenprüfung und Speicherung

`pp14-native-hydro-audit-01` erreichte WORLD_MANAGER_INITIALIZED und SESSION_READY,
prüfte echte generierte Chunks und endete mit vollständigen Shutdown-/Save-Markern
nach 237,59 s. Prüfstellen:

| Stelle | X | Z | Tatsächliche Wasserzellen | Brückenblöcke in Prüfspalte |
|---|---:|---:|---:|---:|
| See | 1264 | 3168 | 3 | 0 |
| Straßenquerung | -3504 | 6524 | 2 | 1 |

Wassermassen und Brückenblöcke wurden aus den tatsächlichen nativen Chunks gelesen;
Snapshot Encode/Decode/ContentHash behielt die Wasserdaten bei. Dieser erste
Prüflauf verwendete einen expliziten **test-only** Region-Actor, keinen Spieler,
und ist daher kein Gameplay-/Fahrzeug-/FPS-Abnahmenachweis.

Der anschließende Neustart `pp14-native-persistence-and-client-02` fand dieselben
Wasserzellen/Massen und Deckblöcke wieder. Die Zielchunks (79,198) und (-219,407)
wurden dabei nicht neu dekoriert. Dieser Lauf endete jedoch mit Exit 143 ohne
vollständigen Shutdownnachweis und wird nicht als erfolgreich beendeter Gesamttest
gezählt. Die nachfolgende manuelle Serverinstanz wurde separat gestartet.

### Echter AMDVLK-Spielbeitritt und sichtbares Wasser

Der erste Clientversuch scheiterte nachvollziehbar an `platform=Local` im isoliert
gestagten Client. Der Diagnosepfad hatte den vorhandenen `prepare-live`-Schritt
übersprungen. Keine Änderung an Server-Plattformrechten oder Handshake wurde
vorgenommen. Der Diagnose-Launcher verwendet nun denselben strikten Live-Preflight
und die unveränderte Originalkonfiguration (`Steam`, `EOS`) wie der normale
Clientstart. Ein Regressionstest deckt diesen Schritt ab (jetzt 11 Diagnosesicherheitstests).

Der Server protokollierte danach Steam-/EOS-Autorisierung und HANDSHAKE_ACCEPTED.
`pp14-steam-gameplay-03` stellte die tatsächliche Welt mit 3840×2160
FullScreenWindow unter privatem AMDVLK dar. Menü-/Ladehintergründe waren geschlossen,
native Meshes vorhanden, der normale Spieler samt nativem God-Buff wurde bestätigt.
Kein Spectator, kein deaktiviertes AI-/LOD-System. Nach dem Teleport ans Seeufer
wurde ein tatsächliches gerendertes 3D-Bild geprüft:
`screen-frame-210252.png`, diagnostische verkleinerte Kopie
`artifacts/analysis/pp14/native-lake-shore-preview.png`.
Die Aufnahme zeigt native Wasseroberfläche, Unterwasserboden, Kiesufer und Vegetation.
Die kreisförmige, steile Uferkante ist noch sichtbar unnatürlich und kein finales
hydrologisches Qualitätsergebnis. Das Originalbild bleibt unverändert.

Dieser Lauf wurde nach 207,763 s regulär beendet. Ein danach versuchter Teleport
kam zu spät; der Client wurde für `pp14-bridge-gameplay-04` mit längerem begrenzten
Testfenster neu gestartet. Der Teleporthelfer prüft nun einen frischen In-world-
Heartbeat mit geschlossenem Menü und bestätigtem God-Buff vor jedem Teleport.

### Sichtbare Brückenmängel und laufende Korrektur

`screen-frame-210823.png` aus `pp14-bridge-gameplay-04` zeigt echtes Betondeck
und Geländer. Die Aufnahme bestätigt aber auch harte Höhenstufen. **Keine
Befahrbarkeitsabnahme und keine gefahrene Fahrzeugstrecke wird daraus abgeleitet.**
Diagnosekopie: `artifacts/analysis/pp14/native-bridge-approach-preview.png`.

Quellkorrekturen für die nächste frische Welt:
- durchgehend flaches Deckprofil über dem Gewässer, gemeinsame 8-%-Rampen-
  Höhenhülle und abgestimmte MC-/Blockdeckhöhe statt einzeln gerundeter Stufen;
- glattere Seeufer und Vereinigung der Fluss-/Seebetten, damit eine Uferfläche
  keine Einmündung als trockenen Damm überschreibt;
- Vegetation darf geeignete trockene Ufer besetzen, bleibt aber aus Wasser und
  Straßenreservierungen ausgeschlossen;
- gedrosselte LOD-Invalidierung nativer Wasser-Simulationsänderungen (höchstens
  einmal je Chunk/20 s, begrenzte Wartemenge) statt falscher unveränderlicher Wasserprojektion.

Weiterer tatsächlich reproduzierter Fehler: `WaterValue.MAX_MASS_VALUE=65535`
ist NICHT `WaterValue.Full` (19500) und darf nicht linear für Teilfüllstände
verwendet werden. Der Test mit tatsächlicher b10-Arithmetik lieferte vor der
Korrektur für Soll 0,01 den Wert 0,02986044. Der Adapter invertiert nun
`GetMassPercent`; sechs entsprechende Arithmetikprüfungen bestehen. Der reine
Mono-Test benötigt System-Mono zuerst im prozesslokalen MONO_PATH; ein erster
Harness-Aufruf mit Unitys mscorlib scheiterte und ist kein Spiel-/Treiberfehler.
Diese Änderung wurde noch nicht in die alte Testwelt installiert.

Nach den ersten Integrationsänderungen bestanden weiterhin 4960 Hydrologie- und
55.596 Coherent-Regressionen. Aktuell kein PP14-ZIP, keine Städte-/Dekorations-
Fertigmeldung, keine Fahrzeug-/Quest-/Mehrspieler-Abnahme, kein vollständiger
Wasser-/Brücken-LOD- oder Dashboard-Abnahmenachweis. Diese Punkte bleiben offen.


### Ergänzung: überhöhte Straßenbänder

Die Live-Beobachtung des Nutzers wurde an den unveränderten installierten
Erstbuild-Quellen reproduziert: am alten Kreuzungspunkt (-3504,6524) liegt
unverändertes Terrain bei 50,4205, das alte Straßenprofil bei 102,2960 und Wasser
bei 38,6379. Die Straße lag also 51,88 Blöcke über natürlichem Terrain. Ein
vertikal begrenztes Profil ohne passende horizontale Geländeroute hatte eine
schmale hohe Aufschüttung erzeugt. Dies wird nicht durch einen pauschalen
Y-Offset verborgen.

Neue Quellen: `TerrainRoadRouting.cs` sucht eine begrenzte deterministische
XZ-/Höhenroute, berücksichtigt Fahrbahnbreite, Grundstücke, Wasser und Steigung.
Nicht bebaute regionale Knoten werden auf geeignete Geländestellen gelegt.
Eine unlösbare Route wird ausdrücklich zurückgewiesen, nicht als hoher Damm
rekonstruiert. Dadurch bleibt die Terrainabdeckung vollständig; die vollständige
Straßengraph-Konnektivität aller Regionen ist aber noch separat abzunehmen.

Für die geprüfte frühere Problemverbindung entstanden 899 Profilpunkte,
maximale Aufschüttung 3,9866, maximaler Einschnitt 11,9725 und maximale Steigung
9 %. Erster gemessener Planungsaufwand ca. 0,48–0,68 s einschließlich kalter
benachbarter Pläne. Das ist ein reiner Quell-/Planungsnachweis. Brückendecks
sind von Erdaufschüttungen getrennt; außerhalb von Bauwerken gilt Fill<=4,
Cut<=12. Beide Werte und Suchaufwand werden im tatsächlichen RoadPlan erfasst.
Es gibt weiterhin keine abschließende FPS-/Graph-Konnektivitätsabnahme.

Nach der Umplanung existiert die alte Querung nicht mehr. Eine tatsächlich
berechnete neue Querung liegt bei **X=-256/Z=-2656**, geplante Fahrbahnhöhe 36,5,
Spannweite 19,80. Sie stammt aus `native-test-sites-terrain-routes-03.txt`.
Die folgende neue isolierte Welt muss diese Geometrie bestätigen; die alte
laufende Welt wurde nicht angepasst. Native Prüfpunkte werden künftig aus einer
expliziten Fixturedatei statt aus unveränderlich alten Koordinaten gelesen.

### Straßen-Höhenfehler: zusätzliche Regression

Der wiederholbare Quelltest `bash tools/test-pp14-roads.sh` prüft die
ursprüngliche Problemverbindung unabhängig gegen die natürliche, gegebenenfalls
siedlungsangepasste Geländeoberfläche. Nach Integer-Koordinaten-Rasterung
reserviert die Suche Steigungs-Spielraum (8,5 % Suche, 9 % Übergangshülle),
damit die Übergangsanpassung nicht den gemeinsamen Knoten um 0,0223 m anhebt
und dadurch die gesamte gültige Route zurückweist. Unzulässige Routen bleiben
explizit zurückgewiesen; es gibt keinen hohen Erd-Damm als Ersatz.

Aktueller Lauf: 903 Prüfungen, 899 Profilpunkte, maximal 3,9866 m
Aufschüttung / 11,9725 m Einschnitt, maximale Profilsteigung 7,0711 %,
11.126 expandierte Suchzustände, ca. 501 ms Routenplanung (ein Lauf).
383 Generationstests, 4.960 Hydrologieprüfungen und 55.596 Coherent-Prüfungen
bestanden. Die Hydrologie-Testfixture wurde an die erweiterten optionalen
RoadPlan-Konstruktorparameter angepasst. Kein nativer Fahrtest dieses neuen
Straßenstands und keine FPS-Abnahme werden dadurch behauptet.

Der neue native Entwicklungsstand hat Build-ID `6a7387283c47a01d765f2344`,
AdvancedGenerationId `5e86666a098bb226996a6ada2517198246679ac6d7759b4bc392c512068f8349`.
Client, Server und Bootstrap wurden mit `check-world-build.sh` als identisch
geprüft. Frische Vorbereitung: `pp14-native-water-02` (Seed 414141, 1024,
riverDensity:100), Log `artifacts/analysis/pp14/road-fix-fresh-world-preparation.log`.
Keine Änderung an `pp14-native-water-01` oder ausgewählten Dashboard-Welten.
Zusätzlich 10 Produktions-Trennungstests und 11 Diagnose-Sicherheitstests bestanden.

Die frische Vorbereitung offenbarte einen zusätzlichen offenen Engpass:
Bootstrap und unabhängige VerifyBootstrapSource-Neuberechnung beanspruchen
mit dem kalten geländebasierten Straßenplan jeweils mehrere Minuten. Die
Rasterprüfung bestand, der anschließende echte native Bootstrap-Start wurde
ausgeführt. Dieser Aufwand ist keine akzeptierte Performanceverbesserung;
Planungswiederverwendung, regionale Erstabfrage und native Startlatenz bleiben
zu untersuchen. Die Höhenkorrektur ist deshalb noch keine native Spielabnahme.

### Native Bootstrap 02: fehlgeschlagen, nicht als spielbar freigegeben

`bootstrap-first-result.json`: nach 190,37 s kontrolliert unterbrochen,
`startup_observed=false`, WORLD_MANAGER_INITIALIZED/SESSION_READY fehlen.
Der relevante Initialisierungsfehler ist `Patch token/signature not reviewed`
für `WaterSimulationApplyChanges.ApplyChanges(Chunk,Dictionary<int,WaterValue>)`.
Das ist ein fehlender b10-Prüfmanifesteintrag des neuen Wasseränderungs-Hooks,
kein Beweis, dass die Straßenplanung den nativen Start allein blockierte.
Auch eine DecoManager-KeyNotFoundException während des Abbruchs wurde erfasst.
Die native Fehlerrückweisung blieb aktiv.

Client und Server wurden gegen die fest geprüften Assembly-SHA256 erneut
ausgelesen: Token 0x060064e9, zwei Parameter, identischer IL-SHA256
`6457e3a43c9c24f0612290bfcc949ba8a59f5aaf947dc1619f311117ad27aba4`.
Beide Compatibility-Manifeste und die generierten Profile enthalten jetzt
diese konkrete geprüfte Methode. Die RuntimeGuard-Prüfung wird nicht umgangen.
Diese nachträgliche Ergänzung benötigt einen neuen passenden Build und eine
erneute native Prüfung; Welt 02 bleibt als fehlgeschlagener Nachweis erhalten.
Kein PP14-Release und keine erfolgreiche native Straßenabnahme.

## Dashboard-Workflow-Korrektur (17.11.2026, laufende Abnahme)

### Reproduzierter 1-%-Job

Job `d46bd551d3c34786968819ed41f63162` hatte tatsächlich sein Terrainraster
bis 100 % erzeugt und danach die unabhängige VerifyBootstrapSource-Prüfung
ausgeführt. Der verwaiste Erstellungsprozess lief weiter, während kein
Dashboard auf 8081 lauschte. Die Jobdatei blieb bei 1 %, weil der alte Worker
Zwischenstände nur im RAM änderte. Anschließend scheiterte die native
Initialisierung mit dem fehlenden WaterSimulationApplyChanges-Prüfeintrag
im noch installierten Build `6a7387283c47a01d765f2344`.
Dieser Job wurde bei Wiederherstellung ausdrücklich als Failed gespeichert,
mit tatsächlicher EXC, statt erneut als dauerhaft Generating angezeigt.
Alle bisherigen Artefakte wurden erhalten.

Neue Worker persistieren Status/Phase, PID, Laufzeit, Aktualisierungszeit und
Loggröße. Die Bootstrapprozente werden auf 5–70 % des Gesamtworkflows
abgebildet; Raster fertig/Quellprüfung = 70 %, native Initialisierung = 85 %,
native SESSION_READY = 92 %, Finalisierung = 97 %. Das sind explizite
Workflow-Meilensteine, keine erfundene Restzeit. Ein Exitcode 0 reicht nicht:
Bootstrap-Ergebnis und WORLD_MANAGER_INITIALIZED/SESSION_READY sind Pflicht.
Native Adapter-Initialisierungsfehler lösen im nativen Testrunner einen
kontrollierten Abbruch aus. Dashboard-Fehler zeigen die eigentliche Exception.
Die Wiederherstellung prüft den exakten festen Worker und Request-Pfad im
Prozess-Commandline; ein gespeicherter PID allein wird nicht vertraut.

### Registry und Auswahl

Die Registry zeigt auch unvollständige Codex-/Managed-Paare mit konkreten
Ablehnungsgründen, Welt-ID, Generatorversion, beiden Builds und Speicherort.
Ein admin-authentifizierter, CSRF-geschützter Import registriert ausschließlich
eine bereits vom Server entdeckte Kandidaten-ID. Er verschiebt keine Dateien.
Auswahl erfordert übereinstimmende Weltprofile, Rollen-/Core-/Terrain-Builds,
passenden eigenen Launcher-Quellstand und bestandenen nativen Bootstrap.
Aktueller Build und historisch passendes Runtime-Paar werden unterschieden:
eine PP10-Welt wird dadurch nicht als PP14 aktualisiert dargestellt.
Der Launcher/Start prüft den tatsächlichen ServerPort dieser Welt.
Die bisherige Auswahl `pp10-fullscreen-01`, Build `fb0880ac453bb94ecc8a15ee`,
bleibt ein historisches Runtime-Paar; kein automatisches Update.

### Stand der Stadtüberarbeitung, ausdrücklich keine Vollständigkeitsbehauptung

| Bestandteil | Im aktuellen Code | Prüfung / native Abnahme für PP14 |
|---|---|---|
| Organische, nichtquadratische Grenzen | Nicht implementiert; Sample verwendet weiterhin quadratische Maximalabstände | Offen |
| Hierarchischer Graph mit T-Kreuzungen / Sackgassen | Hauptachse und regelmäßiges Raster vorhanden; neuer Graph fehlt | Offen |
| Wohnviertel | Bestehende Residential-/Dichteklassen | Bestehende Planungstests; keine neue PP14-Viertelabnahme |
| Industrie | Bestehende zonierte Randstreifen-Heuristik | Keine neue zusammenhängende PP14-Industrieplanung abgenommen |
| Einkauf / Gewerbe | Bestehende Commercial-Hauptachsen und MixedUse | Keine neue PP14-Shopping-Cluster-Abnahme |
| Logische POI-Nachbarschaften | Bestehende Zonen-/Katalogauswahl; neue Nachbarschaftsconstraints fehlen | Offen |
| Grundstücke / Eingänge zur Straße | Bestehende Rastergrundstücke und Rotationen; neuer organischer Zugangsnachweis fehlt | Offen |
| Wracks / Polizeiautos / Straßendekoration | Verifizierte Vanilla-Kandidaten untersucht; native PP14-Platzierung nicht implementiert | Offen |

Diese Funktionen werden erst nach zuverlässiger Worldgen-Pipeline weiter
umgesetzt; es gibt weiterhin keinen vollständig abgenommenen PP14-Release.

### Hydrologieoptionen und Vorschau

`riverDensity` 0..100, `riverSize` 25..200, `lakeFrequency` 0..100 und
`dryRiverbeds` 0/1 werden validiert, kanonisch persistiert und gehasht.
Dichte wählt ganze deterministische Einzugsgebiete/Flusssysteme aus.
Seehäufigkeit entscheidet unabhängig über erweiterte terminale Seebecken;
ohne See endet der Kanal am gemeinsamen hydrologischen Sink. Trockene
Flussbetten behalten dieselbe zusammenhängende Kanalplanung, erzeugen aber
keine nativen Wasserfüllstände. Dafür werden keine Wasserbrücken reserviert.
Neue Implementierung: `advanced-materials-pp14-v3` /
`endorheic-drainage-v3-options`; neue inkompatible isolierte Welten erforderlich.
Die optionale Vorschau zeigt echte RiverReach-/Catchment-/BridgePlanner-Daten.
Das Raster ist ausdrücklich Grundterrain plus exakte Hydrologie; die
Stadt-/Straßennivellierung wird in dieser reduzierten Vorschau ausgelassen.
Wildnis-POI-Planung ist eine explizite zusätzliche Ebene, damit nicht jede
Vorschaukachel die vollständige entfernte Nachbarschaft vorplanen muss.

### Gemessene regionale Erstplanung / abgeleitete Caches

Diagnostischer reiner CPU-A/B-Lauf, gleicher Seed 414141, Sample (0,0),
keine FPS-/Gameplay-Abnahme: Cache64 106.975 ms, 191 Misses, davon
105.302 ms Straßenplanung; Cache256 72.347 ms, 126 Misses, davon
70.647 ms Straßenplanung. Beide Höhe 75,09084. Begrenzter Road-Cache jetzt
256 Pläne. Neu: bis zu 512 abgeleitete Straßenpläne pro Welt, binär,
Profil-/Implementierungsfingerprint, Prüfsumme, begrenzte Länge, atomare
Writes und sichere Neubildung bei fehlenden/veralteten/beschädigten Dateien.
Der Bootstrap legt diese Pläne an; native Runtime kann sie wiederverwenden.
Die unabhängige erste Quellprüfung wird weiterhin wirklich neu berechnet.
Wiederholte Prüfungen dürfen ein erfolgreiches Oracle-Zertifikat nur bei
unveränderten bereits gehashten Weltdateien, Generator-/Core-DLLs, Oracle und
Validator wiederverwenden. `IWE_FORCE_SOURCE_VERIFICATION=1` erzwingt die
vollständige Wiederprüfung. Keine Generator-Fingerprintprüfung wurde entfernt.

### Aktueller HTTP-/Native-Integrationstest

`tools/test-pp14-dashboard-native.py --run-native --case workflow-http-native-01`
verwendet den normalen Dashboard-HTTP-Server auf 8081 und die normale
World-Registry, jedoch separate Test-Anmeldedaten (keine Änderung der
bestehenden Admin-Zugangsdaten). Kein direkter Codex-Worldgen-Sonderpfad.
Job `57c2330bbe714c299733817fe1f9b81f`, Build `c0df8e488a16a8a9cd7fa5a7`,
Seed 414141, Bootstrap 1024, Flussdichte 100. Login, Zurückweisung
unangemeldeter Zugriffe/ungültiger Eingaben und echte gemeinsame Vorschau
mit fünf Flussabschnitten bestanden. Native Fertigstellung, Auswahl und
Clientbeitritt sind zum Zeitpunkt dieses Eintrags noch nicht abgenommen.
36 Dashboardtests, 4.972 Hydrologieprüfungen, 903 Straßenprüfungen,
383 Generationstests, 9 Road-Store-Prüfungen und 10 Produktionspolicytests
bestanden. Native und visuelle Ergebnisse werden separat nachgetragen.

### Konkreter nativer Dashboard-Nachweis, 17.11.2026

Job 57c2330bbe714c299733817fe1f9b81f erreichte Ready/100 % nach
291,1 s. Raster fertig/Quellprüfung bei 127,1 s, native Initialisierung bei
237,1 s, SESSION_READY-Phase bei 265,1 s. Bootstrap-Ergebnis: 43,86 s,
Exit 0, interrupted=false, keine fehlenden Marker und keine IWE-Fehler.
WORLD_MANAGER_INITIALIZED und SESSION_READY vorhanden. Profilfingerprint
stimmt mit dem validierten Dashboardentwurf überein. Beide Pakete haben
Build c0df8e488a16a8a9cd7fa5a7. Registry, Metadatenimport ohne Verschieben,
explizite Auswahl und Serverstart über den normalen Dashboard-HTTP-Endpunkt
inklusive erneuter nativer SESSION_READY erfolgreich.

Der Client wurde tatsächlich mit
`bash tools/run-selected-world.sh client vulkan` gestartet, vom isolierten
Diagnosesupervisor kontrolliert. Aktive AMDVLK-Bibliothek beobachtet,
Vulkan/FullScreenWindow 3840×2160, keine Auflösungs-Startflags. Normale
Simulation, LOD aktiv, normaler Spieler mit nach Rejoin bestätigtem God-Buff.
`screen-frame-231512.png` zeigt echte Welt/Hände/God-HUD ohne globale
Menü- oder Ladehintergründe. Nach Teleport (1296,38,3168) zeigt
`screen-frame-231806.png` echtes natives Wasser und geneigte Ufer.
LOD nach dem Teleport war noch im Aufbau; keine lückenlose Fernansicht
oder FPS-Abnahme wird aus diesem Bild behauptet.

Der erste Clientlauf endete mit kontrolliertem supervisor-stop-requested,
Exitcode 0 (nicht als nativer Crash gewertet). Ein Teleportversuch wurde
vom Schutz gegen fehlenden aktiven Spieler abgewiesen. Danach Client
wirklich neu gestartet, frischen Weltbeitritt/God-Buff bestätigt und erst
dann zur geplanten Brückenanfahrt (-277,40,-2677) teleportiert. Native
Konsole bestätigte anschließend Spielerposition (-276,1;36,8;-2670,4).
Planer-Brücke bei (-256,-2656), Spannweite 19,799 m. Noch kein
Fahrzeug-Fahrtest, keine abschließende Brückenabnahme.

Neue minimale lokale Launcher-/Oracle-Pins konservieren den passenden
Host-Stand eines Managed-Paars statt spätere Repositoryänderungen still
zu übernehmen. Keine Benchmark-Probes/Testtreiber werden in den Pin
kopiert; vulkan_probe.py ist die leichte reguläre Backend-Erkennung.
Im vorliegenden ersten HTTP-Lauf wurde der Pin nach Ready explizit
angelegt und anschließend durch den echten Selected-World-Clientstart
verwendet. Automatische Pin-Erstellung beim Finalisieren ist ergänzt
und separat getestet; ein weiterer vollständiger HTTP-Erstellungslauf
mit dieser nachträglichen Ergänzung bleibt noch aus.
38 Dashboardtests inklusive Pin-Unveränderlichkeit und 12 Vulkan-
Diagnose-Sicherheitstests bestanden. Es gibt weiterhin keinen
vollständig abgenommenen PP14-Release.

### Fortsetzung: Startschutz, hydrologische LOD und native Sichtweite (Arbeitsstand)

**PP14 bleibt offen; kein vollständig abgenommener Release.** Die historische
Dashboard-Welt `57c2330bbe714c299733817fe1f9b81f` bleibt unverändert auf v3.
Die folgenden Änderungen erfordern eine frische v4-Welt und passende Pakete.

**Startautomatik:** Alte isolierte AutoJoin- und Fullscreen-Testmods konnten durch
liegengebliebene Dateimarker aktiviert werden. Der gemeinsame Client-/Serverstart
verschiebt bekannte Testkomponenten jetzt aus `runtime/Mods` in einen getrennten,
erhaltenen Bereich `test-components`; normale Starts bereinigen Test-Steuervariablen.
Restaurierung erfordert explizites `IWE_ISOLATED_TEST_COMPONENTS=1`, exakt passenden
`IWE_AUTOMATION_ROOT`, beide Isolationsmarker und eine konkrete Komponentenliste.
AutoJoin akzeptiert einen alten Dateimarker nicht mehr als Startfreigabe.
Produktionspakete enthalten weiterhin keine dieser Testassemblies.

Echter normaler Vulkan-Start, Beobachtung ohne Verbindungs-/Spawnsteuerung:
`pp14-native-startup-safety-01-client`, 75,014 s im initialisierten Hauptmenü,
connected=false, player=false; Vulkan 3840×2160 FullScreenWindow. Ein absichtlich
zurückgelassener alter AutoJoin-Mod wurde geparkt. Gesicherter und visuell geprüfter
Frame: `artifacts/integration/pp14-native-startup-safety-01-client/logs/normal-startup-main-menu.png`.
Dieser Test verwendet den historischen kompatiblen c0-Runtime; er validiert den
normalen Startschutz, nicht die neuen v4-Wasser-/Brückenfunktionen. OpenGL-Wiederholung
und Paketprüfung eines neuen Kandidaten sind separat erforderlich.

**Hydrologie v4:** Terrain-aware, flache Kanalsohle mit breiteren kontinuierlichen
Ufern, hydrologische Formung vor Straßen statt nachträglichem Zerschneiden fertiger
Straßenanschlüsse. Seen besitzen ein zusammenhängendes, terrainbeschränktes 16-m-
Uferfeld, unregelmäßige Umrisse und gelegentliche verwurzelte Inseln. Neue wirksame
Profilwerte `lakeSize` (25..200 %) und `largeLakeFrequency` (0..100 %).
Seen sind auch ohne aktivierte Flüsse möglich. Gemeinsamer Plan für Vorschau und
Native; die Vorschau zeigt abgetastete Uferzellen einschließlich Inselaussparungen
statt generischer Kreise. Vorschau bleibt eine ausdrücklich auflösungsbegrenzte
Darstellung. Endorheische 4096-m-Einzugsgebiete sind weiterhin eine Einschränkung;
ein weltumspannendes offenes Abflussnetz ist damit nicht nachgewiesen.

Planungsfixture (49 Einzugsgebiete, Seed 414141, lakeSize=150,
largeLakeFrequency=100): 17 Seen, eine Insel, größte geplante Fläche 368384 m²,
maximal abgetastete Wassertiefe 3,7901 m, Banksteigung P95 0,445312 m/m
(einschließlich ursprünglicher Geländevariation). Keine native/visuelle Abnahme.
Hydrologie-Regression: 4506 Prüfungen; Straßenfixture: 1203 Prüfungen, maximaler
Fill 3,7493 m / Cut 11,9725 m, keine tatsächliche Fahrzeugfahrt.

**Planbasierte Fernrepräsentation:** HydrologyLodMesh extrahiert adaptive Terrain-
und Wasserflächen direkt aus demselben Plan, unabhängig vom vorherigen Besuch.
Persistierte bekannte Wasser-/Terrainrevisionen haben Vorrang. Wasser erhält eine
separate, nicht schattenwerfende Fernfläche; Standard-Transparent ist ein expliziter
Fallback, kein ungeprüftes Binden des spezialisierten nativen Wassershaders.
Native Wasser-Chunks maskieren ihre Fernfläche. Planbasierte Brückenchunks werden
für bestehende autoritative Blockproxies reserviert, mit Deck/Struktur statt Terrain-
Fill; gespeicherte Revisionen bleiben vorrangig. CPU-Meshtest: 23319 Prüfungen,
16384 m² lückenlose Terrainfläche, 2433 Terrain-/5351 Wasservertices, ca. 150 ms
für das isolierte Fixture. Renderqualität, Wasserhöhe, Maskierungskosten, Übergänge
und Fernbrücken sind noch im echten Spiel zu prüfen. Unveränderte native Masken
lösen für räumlich unbetroffene Tiles keine erneuten Uploads aus.

**Brückenanschluss:** Native Cube-Vertices sind 0..1; die vorherigen halbzahlig
geplanten Deckhöhen passten nicht zur ganzzahligen nativen Deckplatzierung.
Deckprofile werden nun gemeinsam ganzzahlig geplant; Wasser bleibt unter dem Deck,
Terrain-Fill wird dort unterdrückt. Das ist eine Implementierungskorrektur, noch kein
Nachweis eines kollisionssicheren Fahrzeugübergangs.

**Native Sichtweite:** b10-IL geprüft: Clientrequest wird auf 12 begrenzt,
Serverakzeptanz auf 4..12 und auf das Serverlimit. `ChunkObserver.viewDim` ist ein
Observer-Ringwert, kein garantierter metrischer Radius. Numerische Auswahl 4..12
im nativen und IWE-Menü; gespeichert über GamePrefs, Status zeigt Wunschwert,
aktiven Observer und Serverlimit. Keine erfundene Unterstützung über die native
12er-Grenze hinaus. Quadratische Kostenzunahme transparent; Laufzeitmessung von
sichtbaren Chunks/RAM/FPS bei größerer Einstellung steht aus.
IL-Belege: `artifacts/analysis/pp14/native-view-distance-il.txt`,
`native-chunk-observer-il.txt`, `native-cube-shape-il.txt`.

**POI-Zugang:** Echte XML-`RoadExit`-Marker aus dem installierten b10-Katalog,
Quell-XML-Prüfsummen im `road-exit-metadata-audit.json`. Verifizierte native Rotation:
537244 Oberflächen-/Höhenproben ohne Abweichung; 538687 Access-Prüfungen mit
336 rotierten Marker-Prefabs und 360 Eingängen. Landnutzung Wildnis impliziert
keine Zugangsfreiheit. Verbindungen enden an diesen tatsächlichen Randmarkern,
berücksichtigen Eingangshöhe und äußere Anfahrtsrichtung, vermeiden nasse Querungen
und begrenzen Steigung/Fill/Cut. Ohne sichere Verbindung wird der Kandidat verworfen.
Unbekannte Zugänge sind konservativ eingeschränkt; die explizit verifizierte
zugangsfreie Ausnahme ist derzeit die kleine Blueberry-Fläche. Weitere geprüfte
Overrides/POI-Vielfalt und echte Eingangstests stehen aus. Kein Namensraten als
Ersatz für Marker. Native Eintritts-/Fahr-/Persistenztests bleiben erforderlich.

Produktionspolicy: 10 Tests; Startisolierung: 3 Tests; Generation: 383 Prüfungen.
Keine neue FPS-/P99-Verbesserung oder vollständige PP14-Spielbarkeit behauptet.
Organische Städte/Zoning bleiben gemäß vorheriger Statusübersicht offen und werden
nicht durch diese Hydrologieänderungen als abgeschlossen erklärt.

Ergänzende tatsächliche Ergebnisse: OpenGL-Normalstart in frischem isoliertem
Profil `pp14-native-startup-safety-02-client`: 75,013 s initialisiertes Hauptmenü,
connected=false/player=false, 3840×2160 FullScreenWindow. Screenshot aufgenommen
und als `artifacts/analysis/pp14/opengl-normal-menu-preview-01.png` visuell geprüft.
Keine Verbindung/Spielerautomatik; danach kontrolliert beendet.

Erster v4-Dashboard-Erstellungsjob `e291fe74086945d5aaaa8be5776d45c6`,
Build `5c934dccf94de75b5958c0c0`, erreicht Ready/100 % nach 525,3 s.
Bootstrap-native Ergebnis: 44,88 s, Exit 0, keine fehlenden Startmarker,
keine IWE-Fehler, WORLD_MANAGER_INITIALIZED/SESSION_READY vorhanden.
Raster fertig nach ca. 239 s; 1-%-Vorplanung ca. 209 s. Der HTTP-Testtreiber
endete vorher mit Signalstatus 143; sein `result.json` ist deshalb unvollständig.
Kein Auswahl-/Clientbeitrittsnachweis aus diesem Lauf behauptet. Die Erstellung
lief getrennt weiter und ihr tatsächliches Job-/Native-Ergebnis ist gesichert.

Zusätzlich fand die Produktionsprüfung, dass reguläre Dashboard-Erstellung bisher
auch lokal gebaute **Entwicklungspakete mit eingebetteten deaktivierten Probes**
verwenden konnte. `create-managed-world.py` prüft jetzt alle vier Pakete vor dem
Anlegen einer Welt mit der gleichen IL-/Typ-/Steuervariablenpolicy. Solche Pakete
werden klar zurückgewiesen; ein passender Build mit `IWE_RELEASE_BUILD=1` ist
zwingend. Historische Runtime-Dateien werden dabei nicht still überschrieben.
Der gerade genannte erste v4-Lauf war vor dieser zusätzlichen Vorprüfung gestartet;
er ist ein Entwicklungs-/Native-Diagnoselauf, kein produktionsbereinigter Release.

### Produktionsbereinigter Dashboard-/Spielnachweis und Brückenrandfehler

Job `a5d3a36bbd3d42a2bd339468ad7d35ba`, Build
`cc08aaa19da7184627eda651`, explizites Große-Seen-Profil (Seed 414141,
riverDensity=100, riverSize=200, lakeFrequency=100, lakeSize=150,
largeLakeFrequency=100): Ready nach 595,3 s, native Startmarker vorhanden.
HTTP-Registry/Import ohne Verschieben, Profilprüfung, Auswahl des passenden
Paars und echter Dashboard-Serverstart auf isoliertem Port 26950 bestanden.
`natural-water-production-03/result.json`: passed=true,
normalDashboardServerReady=true, selectionRestored=true. Wiederhergestellt wurde
die beim Start tatsächlich ausgewählte v3-Welt `57c2330bbe714c299733817fe1f9b81f`.
Der historische Server wurde nicht beendet. Der neue, später spielerlose
Testserver wurde über saveworld/shutdown geordnet gespeichert/beendet.

Echte AMDVLK/Vulkan-Sitzung, 3840×2160 FullScreenWindow, sichtbare 3D-Welt,
normaler Spieler/Simulation/LOD und erneut bestätigter nativer God-Buff.
Screenshot `production-water-gameplay-first-01.png` visuell geprüft. Teleport erst
nach frischem sichtbare-Welt/God-Heartbeat und tatsächlichem verbundenem Spieler
zur aus diesem Profil berechneten Insel (-2874,57,5837); bestätigte spätere
Spielerposition (-2877,8;53,5;5832,7). Geplanter See: Mittelpunkt
(-2720,49,4357605,6256), Fläche 219392 m², eine Insel. Geplanter größerer See
im gleichen Profil: (-9568,62,5439911,15008), 368384 m². Diese Koordinaten gelten
nicht für alte v3-Welten oder andere Generatorprofile.

Wasser-LOD lief tatsächlich: zuletzt 17 Wasser-Meshes / 220087 Vertices,
shared-plan-plus-authoritative-revisions, viewMissingMeshes=0 und
failedBuilds/failedUploads=0 in der Terrain-Diagnostik. Das ist noch keine
visuelle Höhen-/Handoff-Abnahme. Die Blickrichtungs-Fixierung des Test-Probes
verursachte unbrauchbar verwischte Aufnahmen; die Probe wurde beendet, ohne
Grafikeffekte abzuschalten. Eine erste diagnostische 4K-Frame-Serie lieferte
56,70 FPS, P99 53,93 ms, 1%-Low 10,12 FPS (2865 Samples, VSync=1,
kein VSync-Override). Keine kontrollierte Vorher/Nachher-Abnahme und kein Nachweis
stabiler 60 FPS. Der begrenzte Supervisor stoppte später wegen stale heartbeat;
Exit 0 nach kontrolliertem Interrupt. Kein unbelegter nativer Crash behauptet.
Beim Beenden zwei Vanilla-Animation-StepSound-NullReferences protokolliert.

Der Live-Lauf deckte außerdem einen echten Brückenrandfehler auf:
`NativeHydrology.Plan` wies eine nichtganzzahlige Deckhöhe ab. Ursache:
`RegionalRoads.Sample` verwendete OR für die Deckkennzeichen beider Segmentenden.
Damit wurde der interpolierte Rampenabschnitt als horizontales natives Deck
klassifiziert. Jetzt gilt AND: Deck nur zwischen zwei Deckstützpunkten;
Rampen behalten ihr kontinuierliches Straßenprofil. Die ganzzahlige
Deck-Schutzprüfung bleibt unverändert aktiv. Straßenplanversion v5,
neuer AdvancedGenerationId `e879a7348f3534492f9278aec52d9ea0660b4c82b103ff8fa0bd203efbdac6b5`.
Keine gespeicherten v3/v4-Regionen werden damit nachträglich umgeschrieben.

Real-Road-Regression: 102 Prüfungen / 68 Deckproben bestanden. Kontrollierte
Wiederherstellung des alten OR-Verhaltens in einer separaten Diagnoseassembly
scheitert erwartungsgemäß bei (-3263,-5407), interpolierte Höhe 63,6.
Dieses Red/Green-Ergebnis ersetzt weiterhin keinen Fahrzeugtest.
Ein tatsächlicher Brückenplan für das flachere Testprofil
(heightVariation=25, mountainHeight=0, roughness=0, valleyDepth=25,
übrige Hydrologie wie oben): Seed 414141, `regional-v1:-2:-2:E`,
Deckbeginn (-3259,64,-5403). Neue passende Welt wird dafür separat erstellt.

Zusätzliche LOD-Autoritätsprüfungen: 117389 Prüfungen über Level 0/1/2,
negative Koordinaten und globale Positionen nahe ±10^15. Vollständige
Terrainflächen und expliziter Vorrang einer autoritativen Wasserentfernung
gegenüber dem prozeduralen Wasserplan bestanden. Reine CPU-Komponentenprüfung,
keine native/visuelle Abnahme. Startisolierung jetzt vier Tests inklusive
Symlink-Verweigerung; auch zurückgelassener IsolatedRuntimeTestControl wird
beim normalen Start aus Mods entfernt und erhalten archiviert.

Brückenprofil-Job `120de2d441e84068b20681b76e3733c2`, Build
`684baebfbbd6fce812e54569`, Generator e879a734…: Ready nach 474,2 s;
Profilfingerprint `2c091138c9e03a4ceff506560c95623a7eb0daf1cd42b46a346df9866f338ce4`.
Dashboard-Auswahl und normaler Serverstart erfolgreich. Native Clientanforderung
12 und serverseitige Grenze 12 im Heartbeat tatsächlich beobachtet; Server schrieb
186625 Terrainspalten (=729 Chunks). Noch **kein erfolgreicher sichtbarer
12er-Spielbeitritt**: Beobachter 12, nativeMeshes=0, LoadingScreen=true bis zum
begrenzten 25-s-Stale-Heartbeat-Watchdog; schließlich kontrollierte Hard-Cleanup
nach ausbleibendem Abschluss. Keine Behauptung eines nachgewiesenen GPU-/Treiberhangs.
Nächster ausdrücklich diagnostischer Ladeversuch darf bis 120 s Heartbeatpause
zulassen, weiterhin mit harter Gesamtfrist. Das verändert keine Laufzeitsteuerung
und ist kein Performance-Fix.

Der reale b10-Start fand außerdem einen UI-Paketfehler: leerer
XML.SetByXPath-Ersatz von `localization_prefix` ist in b10 ungültig. Jetzt
nichtleerer eigener Prefix plus verifizierte numerische Lokalisierungsschlüssel
4..12. Zwei Packaging-Vertragstests verhindern erneute leere Attribut-Setzer.
Native Prüfung dieser nachträglichen UI-Korrektur steht noch aus.
Dieser reine UI-Build verändert nicht den Worldgen-Fingerprint. Für weitere
Versuche wird das gestoppte eigene Testpaar ausschließlich in neue Testroots
kopiert und mit passenden bereinigten Paketen bestückt; keine Aktualisierung
historischer oder aktiver Welten. `clone-isolated-runtime.py` verweigert andere
Generatorimplementierungen, laufende Quellen und belegte Zielpräfixe.

### Neue Live-Rückmeldungen: Pflanzen, grobes LOD, Ufermaterial und Karte

Nutzer bestätigt bessere Flussuferneigung, meldet aber Pflanzen-Dellen,
abweichendes grobes LOD, sandige Straßen-/Brückenlücken und Kartenglitches.
Aktueller Screenshot ohne Kamera-/Positionsänderung gesichert:
`artifacts/analysis/pp14/user-map-glitch-01.png` (originaler 4K-Frame im
Runtime-05-log). Sichtbar ist die **große Ingame-Karte**, keine separate Minimap.
Das aktuelle flache Gelände ist die ausdrücklich isolierte Lowlands-Brückenfixture
(heightVariation=25, mountainHeight=0); Standardprofile wurden nicht so geändert.

Konkrete Quellursachen und Änderungen, native Neuabnahme noch ausstehend:

- `NativeFeatureDecorator.Put` ersetzte auch bei natürlicher Vegetation die
  fraktionale Luft-Dichte über dem Boden durch vollständige DensityAir. b10s
  SetBlockRaw verändert diese Dichte nicht; der originale Biomedekorator verwendet
  ebenfalls den Block-Setter und überspringt Terrain-Snapping für
  IsTerrainDecoration. Dichte-Oracle zeigt bis zu 0,4941 Block Absenkung durch
  die alte Zwangs-Air-Dichte. Neue natürliche Dekoration erhält die vorhandene
  Dichte; kompakte statische LOD-Snapshots verwenden dieselbe Regel. Keine
  willkürliche pauschale Pflanzen-Y-Verschiebung. Native Modell-/Snapping-
  Verträglichkeit ist in einer neuen Welt zu prüfen.
- Fast Preview benutzte tatsächlich die unabhängige rohe Coherent-Höhe, während
  erst die Verfeinerung Hydrologie und Straßen übernahm. Neuer gemeinsamer
  Macro-Surface-Sampler verwendet denselben Terrain-/Hydrologie-/Stadt-/Regional-
  Straßen-Vertrag wie die native Generierung, mit weniger Samples und vorhandenen
  Höhenzusammenfassungen. Ländliche Grundstücks-/Zufahrtdetails bleiben ein
  Refinement-Schritt, damit die erste Darstellung keine globale Rural-POI-Planung
  erzwingt. Vorschau bleibt grob, aber nicht mehr eine andere Fluss-/Straßenwelt.
  Kaltstartzeit und neue visuelle Übergänge müssen erneut gemessen werden.
- Die bisher **zuletzt** angewendete Hydrologie-Materialregel überschrieb Straßen
  und ganze breite Auen mit Sand/Kies. Bankmaterial kommt jetzt vor Infrastruktur;
  Asphalt-Rampen behalten Asphalt, Brückendecks bleiben eigene native Strukturen.
  Keine generelle Sand-/Kiesfläche über der gesamten Aue: Biom-Böden bleiben,
  kleine deterministische Kies-/Steinbereiche nur im Kanal/unmittelbaren Ufer.
- b10s updateMapSection mischt Fog-of-War-Ränder abhängig von **acht Nachbar-
  Kartenrecords**. Der IWE-Pixelcache verglich bisher nur die eigenen Farbwerte.
  Neue Nachbarerkennung ist Bestandteil des visuellen Cache-Revisionsvergleichs;
  bereits erkundete Nachbarbereiche können so keine veralteten FOW-Kachelränder
  im Cache hinterlassen. Es wird keine Erkundung hinzugefügt und keine
  Worldgen-Vorschau in die Spielerkarte geschrieben. Screenshot-Glitch ist damit
  noch nicht pauschal als behoben erklärt.

Die gebündelten nativen Änderungen werden als
`advanced-materials-pp14-v5-surface-contracts` fingerprint-geschützt.
Keine nachträgliche Umformung der derzeit bespielten Testwelt.

### Buildprüfung nach den Oberflächenkorrekturen

Produktionsbuild `5627f6c685a66472c58013d1`, AdvancedGenerationId
`98cf302b7ac6ff8ef91cfdd33db95a9126ad0903e9f889bb3ec05bab6412131a`:
Client-/Server-Mods, Terrainpakete, Bootstrap und WorldManager kompiliert;
`check-world-build.sh` bestätigt übereinstimmende Identitäten. Alle vier
Produktionspakete bestehen die Komponentenprüfung. UI-Tests 2/2 und
Startup-Isolation 4/4 erfolgreich. Kein Runtime-Update bestehender Welten.
Die aktuelle flache Brückentestwelt ist ausdrücklich das Lowlands-Testprofil;
Standard-Terrainparameter wurden dafür nicht global reduziert. Der Nutzer
bestätigt den verbesserten Flussgradienten. Die neuen Biom-Ufermaterialien,
Pflanzendichte-Erhaltung, Macro-Preview und Kartenrevision benötigen weiterhin
eine frische native Sichtprüfung; dies ist keine vollständige PP14-Abnahme.
