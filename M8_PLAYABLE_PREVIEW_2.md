# Playable Preview 2 – Gameplay Repair, LOD, Roads and Debug HUD

Stand: 2026-11-04. Abschließender Source-Build: `4ba95276d91ff8bc6d27a6e4`.
Ziel: tatsächlich geprüfte Client-/Serverassemblies V3.4.0 b10.
Diese Vorschau ist implementiert und nativ offline geprüft. **Die vollständige
Spielwelt-/Spieler-/Multiplayerabnahme ist noch offen.**

## 1. Nachgewiesene Fehlerursache der Spielerfreigabe

Die tatsächlichen PP1-Live-Serverlogs unter
`20261104T011448Z-c0de819b/source/artifacts/integration/playable-live-01-server/logs/`
zeigen zunächst `Unmatched actor/world/profile`, danach `Actor budget reached`.

`IweInfiniteWorld` wurde seit PP1 mit dem Advanced-Terrainfingerprint erstellt,
während die Multiplayeranmeldung weiterhin `definition.ProfileFingerprint`
(Basiskohärenzprofil) an `Connect` übergab. Vor dem fehlgeschlagenen Connect
wurde jeweils ein neuer Akteur hinzugefügt, ohne Rollback. Die fehlende
Spielerfreigabe sperrte anschließend den Bereitschaftspfad. Die tatsächliche
b10-Methode `ItemActionAttack.Hit` setzt bei
`World.InBoundsForPlayersPercent(target) < 0.5` ihren Blockschadensfaktor auf null.
Die vorhandenen Offline-Proben ohne angemeldeten Spieler erkannten das nicht.
`BlockDamagePlayer` war laut tatsächlichem Live-Log 100, nicht 0.

Korrektur:

- Native Anmeldung verwendet **Model.Profile** des tatsächlich gebundenen Modells.
- `ConnectActor` prüft Welt/Profil vor der Akteurmutation und führt Registrierung
  und Connect atomar mit Rollback aus. Fehlversuche verbrauchen keine Actorplätze.
- Regression: 32 abgewiesene Basisprofil-Anmeldungen, danach erfolgreiche
  Advanced-Anmeldung ohne erschöpftes Budget.
- Keine Damage-/Claim-/Trader-/Serverautorisierungsprüfung wird übergangen.

Neue Beobachter für `ItemActionAttack.Hit` und `Block.OnBlockDamaged` lesen
Anforderung, tatsächlichen Blockzustand, HP-Differenz und Typwechsel. Die
Harmony-Ziele wurden aus beiden originalen b10-Assemblies gelesen und in die
geprüften Compatibility-Listen aufgenommen. Die Beobachter sind void-Prefixes/
Postfixes und unterdrücken keine Originalmethode. Die letzten 32 lokalen
Ergebnisse werden begrenzt gespeichert.

Ein Eintritt in `Hit` ist **kein** Nachweis eines gesendeten Schadenspakets.
Ein serverseitiger HP-Test mit synthetischem Angreifer ist **kein** normaler
Spielerangriff. Das HUD zeigt fehlende entfernte Serverentscheidungen als N/A;
es wurde kein Debug-Netzwerkkanal und kein Autorisierungsbypass eingeführt.

## 2. LOD-Lifecycle und Nähte

Die Renderauswahl verwendet eine gemeinsame, getestete Überdeckungsregel.
Bestehende Parents bleiben sichtbar, bis der vollständige Ersatzplan bereit
ist. Bereits sichtbare Flächen werden nicht zusätzlich durch überlappende
Pending-Tiles belegt. Nach dem atomaren Commit werden nicht mehr benötigte
Meshes freigegeben. Qualitätswechsel brechen alte Jobs ab, verwerfen passende
Caches und ersetzen bestehende Tile-Meshes; tatsächliche Meshauflösungen werden
separat von den konfigurierten Parametern gemessen.

Neben der eigenen Tileauswahl wurde der parallel vorhandene Vanilla-
Fernterrainpfad berücksichtigt: dessen tatsächliche Renderer und
Terrain-Höhenflächen werden beim aktiven IWE-Rendering deaktiviert und beim
Abschalten wiederhergestellt. Nur das Parent-GameObject auszublenden war als
Schutz gegen erneute native Aktivierung unzureichend.

Feine Randvertices werden auf die interpolierte Randgeometrie gröberer
Nachbarn gelegt. Nach Änderungen benachbarter Daten werden betroffene Nähte
neu hochgeladen. Weltweit gesampelte Höhengradienten liefern auflösungsunabhängige
Normalen; die bisherigen lokal berechneten Normalen inklusive tiefer Skirts
konnten quadratische Beleuchtungskanten erzeugen. Skirts reichen jetzt 2 m
statt 16 m nach unten. UV-Phase und Materialabfragen bleiben deterministisch.

Ein nativer Unity-Meshtest vergleicht **finale Meshvertices** einer 128er-Kante
mit einer 16er-Nachbarkante: 129 Punkte, maximale Abweichung 0 im getesteten Paar.
Das beweist keine vollständige grafische Nahtfreiheit aller Quadtree-Konstellationen.
Insbesondere komplexe Mehrfach-T-Junctions, gespeicherte Terrainänderungen und
alle nativen Übergänge brauchen weitere sichtbare Prüfung.

Die HUD-Überlappungszahl bezieht sich auf ausgewählte eigene Tiles. Sie ist
keine automatische Erkennung aller sichtbaren Artefakte oder fremder Renderer.
Eine laufende vollständige geometrische Fehleranalyse aller GPU-Kanten ist
nicht instrumentiert. Sichtbare Fehler werden deshalb nicht als null behauptet.

## 3. Straßen und Gebäude

Neue Generatorstufe: `roads-huts-native-deco-preview-v2`. Neue isolierte Welten
sind erforderlich; alte Welten werden weder migriert noch neu dekoriert.

Route und Höhe werden gemeinsam per dynamischer Programmierung auf einem
32-m-Raster gesucht. Zustände enthalten seitliche Position und Höhe:

- maximal 2 m Höhenänderung je 32 m Längsstation (6,25 %, unter dem 8-%-Ziel),
- maximal 6 m Einschnitt/Aufschüttung, zusätzlich alle 4 m entlang Fahrbahn und
  Rändern kontrolliert,
- identische Abschnittsendpunkte/-höhen über Regionsgrenzen,
- Ablehnung ungeeigneter Abschnitte statt künstlicher 64-/168-m-Endpunktklemmen,
- breitere, weiche Geländeübergänge,
- Dirt-Abzweige höchstens 12 % mit begrenzten Erdarbeiten und geprüften Pads.

Asphalt verwendet weiterhin den tatsächlich geprüften b10-Block `terrAsphalt`,
Unterbau `terrGravel`, Feldwege `terrDirt`. Numerische IDs werden nicht geraten.
Native Ausgabe, Bootstrap, Regionplan und LOD verwenden dieselbe finale Höhe
und Materialentscheidung.

Die harten Grenzen führen aktuell zu **sehr sparsamen und teilweise
unterbrochenen Straßen**. Im dokumentierten Suchfenster (561 Abschnitte)
werden 11 akzeptiert, 550 verworfen und zwei Hütten geplant. Das ist noch kein
zusammenhängendes, vollständiges regionales Straßennetz. Bei abgelehnten
Abschnitten können Straßen enden. Befahrbarkeit bleibt live abzunehmen.

Ursache der zuvor nicht sichtbaren Hütten: `woodMaster` ist in b10 eine
Materialvorlage ohne eigenes Modell/Shape. Die Platzierung verwendet jetzt
`woodShapes:cube`, die tatsächliche native Würfelform mit Kollisions-, HP-,
Reparatur- und Upgradeeigenschaften. Die 7×7-m-Hütte besitzt Boden, Dach,
Wände, Fensteröffnungen und einen offenen, zur Feldwegseite gerichteten Eingang.
Die Platzierung wird chunkweise deterministisch geschnitten; keine Fremdchunks
werden nachgeladen oder beschrieben. Native Speicherung respektiert Änderungen.
Es gibt noch keine funktionierende Tür, Einrichtung, Lootcontainer, Sleeper,
Quest- oder Händlerregistrierung. Vegetationsreservierungen bleiben aktiv.

## 4. Debug-HUD

Standardmäßig aus. Drei gespeicherte Detailstufen:

- **Minimal:** Position, Biom, finale Oberfläche, Seed, konfigurierte LOD-Werte,
  native Chunk-/Regiongruppen, FPS und Frametime.
- **Standard:** tatsächlich angewendete Parameter und Meshauflösungen, aktive/
  gezeichnete Tiles, Jobs/Abbrüche, Cache, Uploads, nächste Features im begrenzten
  Suchfenster, geladener Chunk, Zielblock/HP, lokale Schadensbeobachtungen.
- **Erweitert:** Generierungsphase, Modified-Flag, geplante und tatsächlich
  beobachtete Flora im geladenen Chunk, lokale Damagezähler und Managed Memory.

Serverpersistenz, entfernte Entscheidungen, VRAM und nicht verlässlich gemessene
Werte bleiben N/A. Ein geladener fehlender Gebäudefloor wird als abwesend/
verändert beschrieben, nicht fälschlich als sicher „nie generiert“.

Hotkeys:

| Aktion | Taste |
|---|---|
| HUD ein/aus | **Ctrl+F8** |
| Minimal/Standard/Erweitert | **Ctrl+F10** |
| LOD-Farben, Tileumrisse und Straßen-/POI-Marker | **Ctrl+F11** |
| JSON-Snapshot | **Ctrl+F9** |

Die normalen F8-FPS-Funktionen des Spiels können je nach nativer Belegung
zusätzlich reagieren; der HUD-Modifier verbraucht keine Spielinteraktion.
Toggle- und Snapshot-Taste sind in `userdata/IWE/client-debug-hud.ini`
konfigurierbar. Änderungen der Datei werden beim Clientstart geladen.
F10/F11 sind für die festen Detail-/Overlaykombinationen reserviert; diese
nicht gleichzeitig als frei konfigurierte Aktionen verwenden.

Snapshots liegen lokal unter `userdata/IWE/Diagnostics/snapshot-*.json`.
Sie enthalten Version/Build/Profil, Position (oder null), LOD-Konfiguration und
Runtimebeobachtungen, Detail-/Intervallwerte, lokale Damagehistorie und lesbare
Worldgen-/Chunkdiagnose. Keine Admin-Tokens, Kennwörter oder Zugangsdaten.
Die lokale Grafik-/HUD-Konfiguration verändert keinen Generatorfingerprint.

Debugansichten zeigen Level-Farben, Tile-Footprints und Level-/Zellbeschriftung,
Asphaltmittellinien und Breite, Feldweganbindung sowie Gebäude-/Pad-Footprints.
Eine vollständige Triangle-Wireframe-Ansicht und eine automatische visuelle
Artefakterkennung sind nicht implementiert.

Leistung: GUI rendert gecachten Text; Standardrefresh 500 ms, konfigurierbar
100–5000 ms. Nächste Planmerkmale werden auf einem CPU-Task in einem begrenzten
9×3-Abschnittsfenster gesucht, nicht in nativen Chunks oder SQLite.
Dies ist **keine Garantie für das global nächste POI**. Bei seltenen Gebäuden
kann die lokale Suche leer bleiben; dann die CLI-Koordinaten unten verwenden.
Keine Debugfunktion fordert native Chunks an. Bei deaktiviertem HUD werden
keine neuen HUD-Planungsjobs oder Chunk-/Blockscans gestartet.

## 5. Tatsächliche Tests

- 21 erfolgreiche Teilaufrufe der isolierten Regression: Core 3291,
  M7 7458, M8 468264 Assertions; weitere Pipeline-/Boundary-/Releaseprüfungen.
- Acht Release-ZIP-/Allowlist-/Hash-/Manipulations-/Versionsprüfungen.
- Echter Dedicated b10, erster Lauf und Neustart: vier M6-Standorte,
  fünf M8-Standorte, sechs Featurestandorte; finale native/LOD-Säulendaten.
- Native DamageBlock-API: fünf Materialtypen an vier Standorten, innerhalb und
  außerhalb alter Bounds; positive HP-Schäden, negative HP-Reparatur,
  Zerstörung und Wiederherstellung als Luft nach Neustart.
- Vier Biom-Baumtypen über DamageBlock entfernt; separate Testmod prüft nach
  Reload alle Wurzel-/Kindpositionen als Luft.
- Native Unity-Vertices an einer gemischten Naht geprüft.
- Nativer Headless-Client: neun Grafikcontrols, HUD-Config, sicherer fehlender
  Weltzustand und JSON-Snapshot.
- Tatsächlicher OpenGL-Prozess: `-force-glcore`, OpenGL 4.6 im nativen Log.
  Echte Tastaturereignisse aktivieren das HUD, wechseln Detail und exportieren
  einen syntaktisch gültigen Snapshot. Der Screenshot zeigt den davor liegenden
  EULA-Dialog; daraus wird **keine sichtbare HUD-/Spielweltabnahme** abgeleitet.

Ein echter lokaler Netzwerkversuch startete Server und Client. Die normale
Direktverbindungs-UI erreichte wegen des noch nicht persönlich bestätigten
EULA-Dialogs keinen IWE-Handshake. Keine Multiplayer- oder Mausdamage-Abnahme.
Dieser Dialog wurde nicht stellvertretend angenommen oder technisch umgangen.

Fehlversuche bleiben erhalten: Compilerfehler während inkrementeller Arbeiten,
ein zunächst zu streng verworfener alter Straßenfixture sowie der nicht
abgeschlossene Netzwerkversuch. Die abschließende Regression besteht.

Offen: normale Mausangriffe und Netzwerkreplikation, tatsächliche Werkzeug-
Reparatur/Upgrades, Rejoin/Zombies im neuen Build, volle sichtbare Low→High→Low-
Sequenzen mit Bewegung, Kameranähte, VRAM-/Frametimeprofil, Fahrzeuge,
sichtbare/betretbare Gebäude und echte Vulkan-Spielweltabnahme.
Vulkan-Alt-Tab-Abstürze sind nicht als behoben deklariert.

## 6. Startbefehle auf diesem Rechner

Im Repository:

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
# Bereits vorbereitetes, passendes abschließendes Releasepaar:
bash tools/run-client-release-test.sh server pp2-final-01
```

Zweites Terminal:

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
bash tools/run-client-release-test.sh client pp2-final-01 opengl
# alternativ, nicht gleichzeitig:
bash tools/run-client-release-test.sh client pp2-final-01 vulkan
```

Drittes Terminal:

```bash
cd /home/thomas/Projects/IWE/7-days-to-die-infinite-world-engine
bash tools/run-client-release-test.sh dashboard pp2-final-01
```

Server: 127.0.0.1:26910. Dashboard: http://127.0.0.1:8081.
Der Wrapper verwendet bestehende Dashboardauthentifizierung im Hauptrepository.
Die Testwelt enthält absichtlich die nativen Prüfeingriffe. Für eine vollständig
unberührte weitere Spielprobe einen **neuen** Prefix vorbereiten:

```bash
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh pp2-live-01
```

Dann in den Startbefehlen `pp2-final-01` durch `pp2-live-01` ersetzen.
Die frische isolierte Clientroot benötigt gegebenenfalls deine persönliche
EULA-Bestätigung. Anschließend der passenden privaten Adresse beitreten.
Bei Teleports zunächst native Chunkbereitschaft abwarten; das HUD zeigt die
Readiness des Zielblocks. Nicht aus noch fehlender Freigabe auf defektes HP schließen.

Zukünftige Builds:

```bash
bash tools/build-client-release.sh
source config/local.env
python3 tools/local-regression.py /tmp/iwe-pp2-regression-NEU --client "$CLIENT_DIR"
bash tools/show-preview2-plans.sh pp2-final-01
```

Der Releasewrapper verwendet `latest.json`. Nach einem Neubuild gehören alte
Prefixes weiter zu ihrem alten Snapshot; sie werden nicht automatisch migriert.
Originalclient `/mnt/SSD_Data/steamapps/common/7 Days To Die`,
Dedicated `/home/thomas/Projects/IWE/server-b10`; beide dienen als geprüfte,
schreibgeschützte Quellen für getrennte Laufzeitverzeichnisse.

## 7. Reproduzierbare Diagnosekoordinaten

Aus der tatsächlichen Weltplanung des geprüften Seeds 414141:

| Merkmal | X | Y | Z |
|---|---:|---:|---:|
| Asphaltmittellinie außerhalb Bootstrap | 12800 | 70 | -12096 |
| Feldwegabzweig | 12800 | 70 | -12096 |
| Hütten-Floorblock | 12800 | 82 | -12192 |
| Beobachtungspunkt vor dem Eingang | 12800 | 85 | -12184 |
| Geplanter nativer Baum außerhalb Bootstrap | 4140 | 115 | 4098 |
| Weiterer Vegetationsanker | 4243 | 104 | 4103 |

Der Beobachtungspunkt liegt vor dem jetzt straßenseitigen Nord-Eingang.
Ein unveränderter Plan ist keine Aussage, dass der Client den zugehörigen Chunk
bereits geladen hat. Erst beim Annähern/Teleport lädt normales Streaming ihn.
Die CLI erzeugt einen neuen `plans.json`-Nachweis ohne Chunkgenerierung.

## 8. Release und Nachweise

ZIP:
`artifacts/releases/client/20261104T132909Z-48dc7004/IWE-Client-v0.1.0-b10-linux-4ba95276d91ff8bc6d27a6e4-docs-cfbf2e31.zip`.

Passender Source-/Server-/Client-Snapshot:
`artifacts/releases/client/20261104T132909Z-48dc7004/source/`.

Native Roots:
`source/artifacts/integration/pp2-final-01-{server,client}` innerhalb dieses Snapshots.
Validator: `tools/validate-preview2.py SERVER_ROOT CLIENT_ROOT`.
Gesammelte aktuelle Nachweise: `artifacts/validation/playable-preview-2-20261104/`.

Keine originalen Assemblies, produktiven Saves oder alten Referenzwelten wurden
überschrieben. Änderungen am Terrainprofil verlangen frische Welten.


## Native Abnahme reproduzieren

Nur einen zusätzlichen frischen Prefix verwenden; die Proben zerstören dort
absichtlich Testbäume und setzen/beschädigen synthetische Testblöcke.

```bash
IWE_WORLD_FEATURES=1 bash tools/prepare-client-release-test.sh pp2-check-01
bash tools/test-preview2.sh pp2-check-01
```

Dieser Befehl automatisiert die hier einzeln ausgeführten Prüfbestandteile.
Er ersetzt keine normale Spieler-, OpenGL-Spielwelt- oder Multiplayerabnahme.
Nachweislabels und bereits verwendete Testroots werden nicht überschrieben.
