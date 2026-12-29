# Spielversionen und Kompatibilität

Stand: 2026-12-24. Gebaut und geprüft gegen **7 Days to Die V3.4.0 b10**, Unity 2022.3.62f2. Der Mod startet auch mit
einer anderen Spielversion, wenn alle benötigten Schnittstellen nachweislich passen. Eine andere Versionsnummer allein ist
kein Ablehnungsgrund, eine passende Schnittstelle allein aber auch kein Spieltest. **b11, 3.5 und 4.x wurden nicht untersucht.**
Diese Prüfung ist bisher nur ohne Spiel getestet, siehe [Grenzen](#grenzen).

## Zustände

| Zustand | Bedeutung | IWE-Welt startet |
|---|---|---|
| `Verified` | Genau diese Spieldatei (SHA-256) wurde geprüft | ja |
| `CompatibleCandidate` | Alle geprüften Schnittstellen passen, im Spiel ungetestet | ja; bei offenen Punkten erst nach Freigabe |
| `PartiallyCompatible` | Pflichtteile passen, einzelne Zusatzfunktionen sind abgeschaltet | ja |
| `Incompatible` | Eine Pflichtschnittstelle fehlt oder ist anders | nein, auch nicht mit Freigabe |
| `Unknown` | Eine Pflichtschnittstelle ist nicht beurteilbar | nein, auch nicht mit Freigabe |

Pflicht sind Mod-Laufzeit, Mehrspieler-Abgleich, Geländeerzeugung, Weltkoordinaten, Chunks und Speicherung sowie
Gebäudeplatzierung. Einzeln abschaltbar sind Fernsicht, Nahgelände-Darstellung, Karte, Ortsliste, Linux-Vollbild,
Dashboard-Anbindung und Diagnose.

**Freigabe.** Sie ist nötig, wenn sich aufgerufener Spielcode, die Hauptversion, die Unity-Generation oder das Speicherformat
geändert hat. Die Meldung nennt dann einen Code. Er gilt nur für diese Spieldatei mit genau diesen Unterschieden und kommt nach einem
Backup in `.iwe-compatibility-approval` im vorbereiteten Server- bzw. Clientordner, beim Steam-Client im Ordner `Mods`, oder in `IWE_COMPATIBILITY_APPROVAL`.

**Kein Rückfall auf Vanilla-Gelände.** Kann IWE eine angeforderte IWE-Welt nicht übernehmen, beendet sich der Dedicated Server vor
dem Öffnen der Welt mit Exitcode 78 und `IWE_WORLD_START_REFUSED`. Der Supervisor startet ihn dann nicht neu. Es werden keine Weltdateien
umgewandelt. `game-versions.log` im IWE-Weltordner hält fest, mit welchen Spielversionen die Welt lief; beim Wechsel erscheint ein Backup-Hinweis.

## Eine neue Spielversion prüfen

1. Welt sichern und Server stoppen. Die alte Spielinstallation behalten.
2. Beide Rollen untersuchen. Das liest nur und startet nichts:

   ```bash
   tools/check-game-version.sh server /pfad/zum/neuen/server
   tools/check-game-version.sh client "/pfad/zum/neuen/client"
   ```

   Exitcode 0: Start erlaubt. 3: abgelehnt, mit Bauteil und Grund. 1 oder 2: Prüfung nicht durchgeführt.
3. `CompatibleCandidate`: zuerst mit einer **neuen Testwelt**, dann mit einer **Kopie** der echten Welt den
   [Testplan, Abschnitt 11](docs/INGAME_TEST_PLAN.md) durchgehen.
4. Mit Freigabecode: vorher jeden genannten Unterschied im Spielcode ansehen.
5. `Unknown` wegen geänderter Methode: Unterschied prüfen. Ist er unbedenklich, die Spieldatei als Profil aufnehmen (Schritt 6). Sonst Adapter anpassen.
6. Nach bestandenem Test die Methodenliste unter `Compatibility/`, `game-profiles.json` und `compatibility-matrix.json` ergänzen. Erst damit
   gilt die Version als `Verified`. Einträge entstehen nur aus tatsächlichen Prüfungen.

## Wie geprüft wird

Alle Stellen verwenden dieselbe Prüfung (`InfiniteWorld.Core/GameCompatibility.cs`): der laufende Mod, die Startskripte und der
Client-Launcher. Das Dashboard zeigt die Entscheidung des laufenden Servers, ohne eine eigene zu treffen.

- **Spielvertrag.** Beim Build entsteht aus der geprüften Spieldatei `IWE.GameContract` in jedem Modordner: alle verwendeten Methoden mit Signatur
  und Codeabdruck, Enumwerte und einige Konstanten. Ein Vertrag aus einer ungeprüften Datei wird abgelehnt.
- **Interface- und abstrakte Methoden.** Sie haben selbst keinen Code. Der Vertrag enthält deshalb ihre Signatur und Art, und bei den Aufrufen streng
  geprüfter Patch-Ziele zusätzlich den Code aller Implementierungen im Spiel. Eine geänderte oder neue Implementierung braucht wie anderer geänderter
  Code eine Freigabe. Aufzeichnung und Prüfung benutzen dieselben Funktionen, denn eine nur einseitig ausgelassene Methode ließ den Vertrag früher
  seiner eigenen Referenz widersprechen. Ältere Pakete ohne diese Einträge werden für ungeprüfte Spielversionen abgelehnt; neu bauen genügt.
- **Welcher Code hinter einem Interface steht**, ermittelt `InterfaceCode` selbst: aus den Klassen und Signaturen und aus den Metadatentabellen `InterfaceImpl`
  und `MethodImpl` der Datei. `Type.GetInterfaceMap` wird nicht mehr benutzt. Mono 6.12 stürzt dort nativ ab (SIGSEGV), sobald ein Interface statische Methoden
  hat; im Spiel sind das unter anderem `IChunkAccess` und `IBlockAccess`. Mono 6.14 stürzt mit anderen Bibliotheken ebenfalls ab. Aufzeichnen und Vergleichen
  benutzen denselben Code. Fehlt eine Implementierung, passen mehrere, oder lässt sich eine Klasse nicht laden, wird nichts aufgezeichnet, und beim Vergleich
  gilt die Funktion als ungeklärt. Test: `tools/test-interface-code.sh [SPIELORDNER]`; für die Server-Assembly b10 stimmen alle 28.283 Zuordnungen mit denen
  von Mono 6.14 überein.
- **Schnittstellen.** Jeder Verweis der Mod-DLLs auf Spiel und Unity wird so aufgelöst, wie es die Laufzeit täte, samt Sichtbarkeit, Basisklassen
  und überschriebenen Methoden.
- **Codeabdruck.** Er enthält Befehle und Namen statt Tokens und Adressen. Neu übersetzter, sonst gleicher Code bleibt daher gleich.
- **Andere Basisbibliothek.** Das Offline-Werkzeug läuft im Mono des Systems, der Mod im Mono des Spiels. Kann Reflection dort eine Methode nicht auflösen
  (der Indexer von `ReadOnlySpan` in `XUiC_MapArea.updateMapOverlay`), wird der Verweis aus den Metadaten gelesen. Nur genau eine passende
  Methode zählt; sonst gilt der Code als nicht lesbar.
- **Harmony-Ziele.** Nur 60 namentlich gelistete Methoden sind erlaubt, siehe [HARMONY_PATCHES.md](HARMONY_PATCHES.md).
- **Einkopierte Werte.** Der Compiler kopiert Enumwerte und Konstanten in den Mod. Sie werden mit dem laufenden Spiel verglichen.

Reflection läuft einmal beim Start, nicht während des Spiels. Gemessen wurden 0,13–0,28 ms je Methode auf Fremdassemblies, bei etwa
2000 Methoden also grob eine halbe Sekunde. Der echte Wert ist im Spiel zu messen.

Meldungen im Log: `IWE_COMPATIBILITY_CHECK`, `IWE_COMPATIBILITY_WARNING` und am Ende `IWE_COMPATIBILITY_ACCEPTED` oder `IWE_COMPATIBILITY_REJECTED`.
`IWE_COMPATIBILITY_STRICT=1` behandelt auch b10 wie eine unbekannte Version und testet so die Prüfung selbst.

## Mehrspieler

| Angabe | Muss gleich sein |
|---|---|
| Spielversion einschließlich Build | ja, das native Protokoll wird nicht übersetzt |
| Modversion, IWE-Protokollversion | ja |
| Welt, Generatorprofil, Generatorimplementierung | ja |
| Netzwerkvertrag (Paketformate) und Regelvertrag (gemeinsame Weltregeln) | ja |
| IWE-Build | nein, er wird nur zur Diagnose genannt |

Damit dürfen sich zwei IWE-Builds verbinden, die sich etwa nur im Dashboard unterscheiden. Gleiche Modversion mit anderem Paketformat wird abgelehnt.
Ältere Mods ohne diese Angaben werden abgelehnt.

## Bindungen an die Spielversion

| Bindung | Früher | Jetzt |
|---|---|---|
| Spieldatei | SHA-256 zwingend | SHA-256 ergibt `Verified`, sonst Einzelprüfung |
| Harmony-Ziele | Methodentoken und roher IL-Hash | bei b10 unverändert, sonst eindeutige Signatur und Codeabdruck |
| Build 10 in fünf Adaptern | fest im Code | ersetzt durch die gemeinsame Entscheidung |
| Unity | exakte Zeichenkette | gleiche Generation; sonst Freigabe, Fernsicht und Nahgelände am Client aus |
| Handshake | Liste erlaubter Versionen, gleicher IWE-Build | gleiche Spielversion, gleiche Verträge |
| natural-v1-Kennung | hing an Adapterquellen | an 16 geprüfte Landschaftsvergleiche gebunden, Kennung unverändert |
| Startskripte, Launcher | exakt b10 | gemeinsame Prüfung |
| Bauen der Pakete | nur geprüfte Spieldatei | unverändert, absichtlich |

Versionsneutral, ohne Spieltypen: Core, Generation, Server, Hosting, Persistence, Protocol, Admin.Core und das Dashboard.
Weiter an das Spiel gebunden: Bridge, Bridge.Server, Bridge.Client, Terrain.Experiment und die Shader-Bundles.
Server- und Clientpaket bleiben getrennt, weil beide Spielassemblies verschieden sind.

## Grenzen

- Der Vertrag für b10 entsteht erst beim Build auf einem Rechner mit den Spieldateien. Dort prüft das Buildskript auch, ob er zu b10 passt.
- Getestet ist mit erfundenen Spielassemblies: 19 simulierte Updates gegen eine unveränderte Mod-DLL. Das belegt die Prüfung, nicht eine echte Spielversion.
- Nicht erkennbar: Verhalten tiefer als eine Aufrufebene unter den streng geprüften Harmony-Zielen, geänderte Standardwerte optionaler
  Parameter, Änderungen in Spiel-XML und Assets sowie Fehler, die nur beim Spielen auftreten.
- Eine neue Hauptversion braucht immer eine Freigabe und wahrscheinlich neue Adapter. Für 4.x gibt es keine Zusage.

---

# Geprüfte Spieldateien und b9-/b10-Vergleich

Stand: 2026-11-02. Zielplattform ist **7 Days to Die V3.4.0 b10**, Unity **2022.3.62f2**, Ubuntu/Mono. Server- und Clientportierung sind kompiliert und im echten Offlinebetrieb geprüft. Grafischer Multiplayer bleibt separat abzunehmen.

| Rolle | Build | Assembly-CSharp SHA256 | Status |
|---|---|---|---|
| Dedicated Server | b10 | `00a962dbbb5ef1bb454368322221f9eb4148dc2d548ed2b77244f9bda5ecc167` | Native Chunks, Rebuild, Blockpersistenz, SQLite-Neustart und originale Admin-Bridge geprüft |
| Steam Linux Client | b10 | `749676b925e515bf79734715ecc76e68cb9fe52092fe4e154e67612a2b7de8e2` | Standardmod + Terrainmod, Lifecycle und LOD-Tile-Datenprobe headless geprüft |
| Dedicated Server | b9 | `36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43` | Unveränderte Referenzinstallation / getrenntes Regressionsprofil |
| Client | b9 | historisch `9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb` | Originalbinärreferenz fehlt; keine erneute Freigabe |

Die neue Serverinstallation liegt unter `/home/caitlin/7dtd-development/server-b10`. Versionskonstanten sind `3 / 40 / 10`; das Steam-Appmanifest nennt App `294420`, Build-ID **26310339**, Branch `v3.4.0`. Der echte Startlog bestätigt `Version: V 3.4.0 (b10)`. Die b9-Installation wurde nicht überschrieben.

## Tatsächlicher b9-/b10-Serververgleich

[SERVER_B9_B10_COMPARISON.json](Compatibility/SERVER_B9_B10_COMPARISON.json) vergleicht 1786 Methoden der World-/Chunk-/Entity-/Lifecycle-/Admin-/Netzwerkklassen einschließlich ModEvents-Typen. Keine untersuchte Signatur und kein Methodentoken änderte sich; **256 rohe IL-Hashes unterscheiden sich**. Daraus wird keine pauschale semantische Gleichheit der ganzen Engine abgeleitet.

Alle **15 konkret erfassten Terrain-/Biom-/LOD-Ziele** besitzen zwischen den beiden Serverassemblies identische Signaturen, Tokens und IL-Hashes, einschließlich beider `generateTerrain`-Überladungen und `UnityDistantTerrain.Init`. Siehe [Patchvergleich](Compatibility/PATCH_COMPARISON.md). Die b10-Clientassembly besitzt teils andere IL und behält ihr eigenes Profil. Der frühere Rollenvergleich b9 Server / b10 Client liegt weiterhin unter `Compatibility/API_COMPARISON.json`; er ersetzt keinen Serververgleich.

Eine unabhängige Mono.Cecil-Prüfung bestätigt Versionskonstanten und Initializer, 13 grundlegende Integration-/Origin-/Chunk-/Netzwerk-/RWG-Signaturen und Chunkdimensionen 16×256×16. Servermod, NativeWorldObserver/NativeRegionLink, Admin-Bridge, Handshake und beide Terrainadapter wurden gegen die tatsächlichen b10-Referenzen kompiliert. Die nativen Offlineproben bestätigen deren ausgeführte Datenpfade; Clientverbindung und Spielerkollision benötigen einen echten Client.

## Strikte Freigabe (bis Dezember 2026, ersetzt durch die Abschnitte oben)

`Compatibility/game-profiles.json` enthält ausschließlich die drei tatsächlich geprüften Profile. Die generierte Runtime-Tabelle prüft Rolle, Versionskonstanten, vollständigen Assemblyhash und Unityversion. Jeder optionale Harmony-Patch prüft zusätzlich den profilspezifischen Token, Typ, Namen, Parameterzahl und IL-Hash; die Methodenauflösung nutzt konkrete Parametertypen. Keine Prüfung wurde deaktiviert. Unbekannte Hashes/Builds werden abgewiesen.

Die mitgelieferte Harmony-DLL stimmt bei beiden Serverinstallationen und dem Client binär überein: SHA256 `c349e1a3fd13fa5a9facc9805a5e160161b14489f46f6bdd38202b8e124f78df`. Aktuelle vollständige DLL-Inventare liegen unter `artifacts/{server,client}-integration-metadata.json`; historische b9-Berichte bleiben unter `Documentation/` erhalten.

Native Handshakes verlangen denselben konkreten Spielbuild, Mod-/Protokollversion, Weltidentität und Generatorprofil samt gemeinsamer IWE-Quellcodekennung. b9/b10-Mischbetrieb, verschiedene Profile und verschiedene IWE-Builds werden abgewiesen. Der allgemeine Core-Testwert `3.4.0` ist kein nativer Buildnachweis; die Bridge erzeugt ausschließlich buildgenaue Identitäten. Der Weltnamen-/Hashalias der Generatorregistrierung bleibt geprüft.

## Pakete und Referenz

Standardbuilds verwenden jetzt `server-b10` und den b10-Steamclient. Alle vier Pakete enthalten Rolle, geprüftes Assemblyprofil und gleiche IWE-Quellcodekennung in `IWE.Package.json` sowie vollständige `SHA256SUMS`. Die installierten b10-Testumgebungen wurden damit geprüft. Die Vorbereitung lässt die native Engine ihre abgeleiteten Weltdateien zuerst offline erzeugen und kopiert diese anschließend auf den Client; Quell- und abgeleitete Dateien unterliegen weiterhin dem vollständigen SHA256-Abgleich. Siehe `Compatibility/B10_WORLD_PREPARATION.json`. Experimente bleiben außerhalb der ausdrücklich aktivierten markierten Testumgebungen deaktiviert.

`SERVER_DIR` und `CLIENT_DIR` erlauben explizite Referenzpfade; `IWE_BUILD_ROLE=server|client|both` steuert Rollenbuilds. Der b9-Quell-/Assemblyreferenzstand liegt unter `artifacts/reference/b9/`; dessen Prüfsummen und Archividentität sind in `Compatibility/B9_REFERENCE.json` dokumentiert. Er enthält keine vollständige b9-Clientinstallation und muss für langfristige Aufbewahrung separat gesichert werden.

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/test-version-compatibility.sh
bash tools/b10-live-test.sh check
```

Vollständige Abnahmegrenzen und Befehle: [B10_MIGRATION.md](B10_MIGRATION.md), [VALIDATION.md](VALIDATION.md).


## M5B – serverautorisierter Testkorridor (2026-11-03)

Die gezielte Grenz-/Strahlungsanbindung ist jetzt implementiert, aber im Survival-Multiplayer noch nicht abgenommen. Sie verlangt einen ausdrücklich aktivierten, separat gesperrten Korridormodus und echte native Bereitschaft plus individuelle Clientbestätigung. Ready ist keine Freigabe einer ganzen 512er-Region. Frühere Aussagen über unveränderte Grenzprüfungen gelten weiter für den normalen M5-Modus ohne `.iwe-playable`.

Details: [Ursachenanalyse](M5B_BOUNDARY_ANALYSIS.md), [Zulassungsarchitektur](M5B_PLAYABLE_AREAS.md), [Installation, Nachweise und Live-Abnahme](M5B_VALIDATION.md). Neue Dashboardwerte stammen aus signierten nativen Logs; `playableExpansionVerified` bleibt bis zur realen Abnahme false.

## Ungeprüfte Patches aufnehmen

Fünf Patches der Fähigkeit `Gameplay` stehen in `GameCapabilities.cs` als `N(...)`: Ihr Code wurde im Server gelesen, im Client noch nicht. Sie sind nie
kritisch, werden nur bei exakter Signatur eingesetzt und im Log als „not reviewed yet“ gemeldet. `World.SpawnEntityInWorld` und
`WeatherManager.BiomeWeather.FrameUpdate` laufen nur auf dem Server und sind mit Fingerabdruck aufgenommen.

Auf dem Haupt-PC:

1. `bash tools/test-version-compatibility.sh` baut `artifacts/ExportGameMethods.exe`. Damit die Methoden beider `Assembly-CSharp.dll` ausgeben.
2. Den Code der fünf Methoden im Client lesen und mit der Annahme in `NativeGameplay.cs` vergleichen.
3. Token und IL-Hash in `Compatibility/v340b10-server-methods.json` und `-client-methods.json` eintragen, dann `python3 tools/generate-game-profiles.py`.
4. In `GameCapabilities.cs` aus `N(...)` ein `P(...)` machen. `tools/test-compatibility-sources.py` prüft, dass beide Listen übereinstimmen.
