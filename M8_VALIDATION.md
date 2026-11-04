# M8 – Validierung / V3.4.0 b10

M8 wird inkrementell abgenommen. **M8A ist der implementierte erste Schritt; eine vollständige M8-Welt mit Wasser, Straßen und Städten ist nicht abgenommen.** Nutzerbestätigte M7-Funktionen (Rejoin, Außenchunks/-blöcke, Zombies und echte prozedurale Fernsicht) werden erhalten und als vorheriger Livebefund geführt.

## Vorbereitung und Reproduktion

```bash
bash tools/build-mods.sh
bash tools/build-terrain-experiment.sh
bash tools/build-world-bootstrap.sh
bash tools/build.sh
bash tools/test-m8.sh
# Immer neuer Präfix, vorhandene M7-Welten nicht kopieren/migrieren.
IWE_M7_FIXTURE_ROOT="$PWD/artifacts/integration/iwe-boundary-fix-20261103-server" \
  bash tools/run-iwe-m8.sh prepare iwe-m8-materials-fixed-20261103
bash tools/run-iwe-m8.sh offline iwe-m8-materials-fixed-20261103
bash tools/run-iwe-m8.sh validate iwe-m8-materials-fixed-20261103
```

Das optionale Player-Fixture stammt nur aus einem markierten Testroot und wird ausschließlich kopiert. Der Materialweltbootstrap wird vollständig neu erzeugt. EAC bleibt deaktiviert; Originalassemblies, b9-Referenz und produktive Saves werden nicht beschrieben.

Nach Vorbereitung jeweils eigenes Terminal außerhalb der Netzwerk-/GPU-Sandbox:

```bash
bash tools/run-iwe-m8.sh server iwe-m8-materials-fixed-20261103
bash tools/run-iwe-m8.sh client iwe-m8-materials-fixed-20261103
bash tools/run-iwe-m8.sh dashboard iwe-m8-materials-fixed-20261103
```

`IWE_ADVANCED_WORLD=1` ist im Wrapper explizit gesetzt. Root-/Weltmarker, Profil-/Implementierungslock und Handshake bleiben verbindlich. Andere Native-Koordinatenlimits werden nicht erweitert. Die 4096er-Bootstrapdaten definieren weiterhin keine neue globale Materialgrenze.

## Automatische Prüfung

M8-Kern: **72.457 Assertions**, darunter 2013 geprüfte flache Wüstenpunkte mit echtem geplantem Sand, konsistente Schichten, Schnee/Ödland, Bedrock, 14.282 Erzvoxelsamples / fünf Erzarten, globale/negative/große Koordinaten, Parallelität und Rekonstruktion. M7-LOD-Daten nutzen denselben M8-Biomplan. Diese Zahlen sind **Datenprüfungen**, keine native Harvest- oder Grafikerfolge.

Der tatsächliche bisherige Registry-/Handshakecodec wird mit M8-Identität **inklusive angehängter Softwarebuildkennung** getestet. Der erste native Versuch zeigte eine zu lange zusammengesetzte Identität; der Loader lehnte die Terrain-Mod ab. Dies wurde mit kompakter Kennung `m8a1:<vollständiger Profil-SHA256>:m6-native-v1` korrigiert. Keine Erhöhung/Deaktivierung des 128-Byte-Limits und keine Verkürzung des SHA256. Die ungültigen ersten Roots `iwe-m8-materials-20261103-*` bleiben als Fehlerbeleg erhalten und sind **keine** erfolgreiche M8-Abnahme.

Dabei wurde zusätzlich ein Testharness-Fehler korrigiert: Standard-Mod-Lifecycle allein reichte früher für den Status eines Offline-Serverlaufs. Der Test verlangt nun bei aktivem Coherent-/M6-Modus dessen eigene Initialisierungs-/Weltstartmarker und behandelt native Loaderfehler für IWE-Mods als fatal. Shaderwarnungen werden weiterhin getrennt behandelt. Vier Parserregressionen prüfen diese Unterscheidung; der frühere Log wird damit korrekt abgewiesen.

## Native Prüfkriterien

Die isolierte M8-Probe fordert fünf native Teststellen über den bestehenden begrenzten World Manager an: vier repräsentative Biome und einen Erzstandort. Für jede Stelle:

- alle Bodenblöcke einer vollständigen Säule gegen den gemeinsamen Plan prüfen, einschließlich wirklichem `terrSand`;
- native Biom-ID mit der Quelle vergleichen;
- eine konkrete Blockänderung an anderer Spalte schreiben;
- eine einzelne Säule über die echte siebenparametrige GenerateTerrain-Überladung zurücksetzen;
- korrekte neue Schichten und Erhalt der Änderung außerhalb des Resetbereichs prüfen;
- native Speicherung und später Prozessneustart/Reload prüfen.

`observedPlantBlocks` ist nur eine tatsächliche Beobachtung vorhandener nativer Dekoration, keine Bestätigung einer vollständigen M8B-Pipeline. Der Client muss beide Mods und denselben M8-Profilfingerprint initialisieren. Der Validator lässt fehlende M8-Proben/Loaderfehler nicht als Erfolg gelten.

## Grafische / Gameplayabnahme – offen

1. Neue M8-Welt verbinden, passenden Handshake kontrollieren.
2. Native Probe-Koordinaten aus den Logs verwenden; in Forest/Desert/Snow/Wasteland gehen. Echte Zielblöcke abbauen und Drops/Material/Hangschichten prüfen. Normales Survival, kein Godmode als Ersatz für Kollision.
3. Material-/Biomübergänge innen/außen sowie negative Seiten prüfen; native und ferne Geometrie vergleichen. Die M7-Farben sind weiterhin vereinfacht und keine vollständigen nativen Materialtexturen.
4. Blöcke setzen, abbrechen, ausloggen, an derselben Außenposition rejoinen; normal speichern, Server beenden und erneut starten. Änderungen an allen vier Biomen vergleichen.
5. Zombieverfolgung, zweiter Spieler, ursprüngliche Vanilla-/deaktivierte Kontrollwelt regressionsprüfen.

Flussschwimmen, Wasserpersistenz, Brückenfahrt, Straßenverbindungen, Städte/Trader/Quest-POIs können nicht als M8A-Erfolg aufgeführt werden. Dafür fehlen nachgewiesene Folgephasen und insbesondere eine sichere native Fluidanbindung außerhalb der endlichen Wasserbounds.

## Vorschau und Messwerte

```bash
bash tools/preview-m8.sh
# anderer Ausschnitt ohne Änderung der globalen Weltgröße:
bash tools/preview-m8.sh artifacts/analysis/m8/far-preview.svg 6144 -3000 8192
```

SVG zeigt Höhe, Biompolitik und geplanten Oberboden aus dem echten M8-Kern. Keine simulierten nativen Chunkzustände, Straßen oder Flüsse. Dashboard-Logs enthalten `M8_ARMED`, `M8_MATERIAL_METRIC` und die tatsächlichen Native-Generierungszeiten. Materialmetriken messen Blockschreibanzahl, Säulenplananzahl und kumulierte CPU-Planzeit. Keine behauptete Performanceverbesserung ohne Vergleichsmessung. Ein eigener Dashboard-Preview-Endpunkt wurde nicht eingeführt.

## Lokal nachgewiesener korrigierter Stand

Build **`0d565322e24a060cc0d44233`**, M8-Profilfingerprint **`d0eb9c02c43fb5a2c1a38fff6a7d87c6b625a9516e1a17057a9eb63e63b36df2`**. Frische installierte und geprüfte Roots: `artifacts/integration/iwe-m8-materials-fixed-20261103-{server,client}`. Die ersten fehlgeschlagenen M8-Roots sind nicht wiederverwendet worden.

- Alle bisherigen automatisierten Core-/Integrations-/M3-/Generation-/Coherent-/Versions-/Admin-/Dashboard-/Bootstrap-/Boundary-/M7-Prüfungen bestanden; M8 zusätzlich 72.457 Assertions und vier neue Loaderfehler-Parsertests.
- Originaler b10-Server: eigene M8-, Coherent- und M6-Initialisierung vollständig erreicht, regulärer Shutdown / Exit 0. Der Native-Laderfehler der ersten Version ist behoben und wird nun zuverlässig als Testfehler erkannt.
- Fünf native M8-Probestellen: **alle** geprüften Säulenschichten und Biom-IDs korrekt, Teil-Reset korrekt, Änderung an anderer Spalte erhalten. Nach vollständigem Prozessneustart alle fünf Markierungen wiederhergestellt. Wüstenoberfläche tatsächlich `terrSand`, Schnee `terrSnow`, Wald `terrForestGround`, Ödland `terrDestroyedGrass`; am separaten Erzstandort 13 native Erzvoxels verifiziert.
- Bestehende vier native M6-RPC-/Container-/TileEntity-Proben über Neustart bestanden; SQLite-Integrität `ok`. Native PlayerDataFile-Probe für Außenpositionen und Orientierung ebenfalls bestanden; kein neuer echter Rejoin.
- Originaler headless Client initialisiert dasselbe M8-Profil; bestehende LOD-Daten-/Unity-Meshprobe bleibt erfolgreich. Keine grafische M8-Abnahme.
- Erste vier ferne Materialstandorte: null beobachtete gespeicherte Pflanzenblöcke; näherer Wald-Erzstandort: 230. Diese Beobachtungen bestätigen **keine** vollständige Vegetationsintegration. Die zusätzliche endliche DecoManager-Belegungsstruktur ist in M8_VEGETATION.md dokumentiert.
- Native Dashboard-/Admin-Bridge-Regression mit expliziten synthetischen Interessen bestanden; echte Instanz/IPC-Signaturen und Rechteänderungen an der Offline-Testidentität geprüft. Keine Rechteprüfung eines verbundenen Spielers.

Die ungefähren besuchbaren nativen Testpunkte aus derselben Quelle (Y ist Oberfläche+2, kein bewiesener sicherer Teleport):

| Biom | X | Y | Z | Oberfläche |
|---|---:|---:|---:|---|
| Snow | -8184 | 68 | -8184 | terrSnow |
| Wasteland | -7800 | 34 | -8184 | terrDestroyedGrass |
| Forest | -6776 | 118 | -8184 | terrForestGround |
| Desert | -5240 | 64 | -8184 | terrSand |
| Forest / Erzprobe | -1336 | 74 | -2040 | terrForestGround |

CSV: `artifacts/analysis/m8/native-locations.csv`. Der erzeugte Startpunkt liegt tatsächlich in einem geplanten Forest bei X=-1456, Z=-1792.

M8A ist **nativ offline nachgewiesen**, Harvest/Materialdarstellung/Multiplayer bleiben live offen. M8B, M8C, M8D und M8E sind **nicht abgeschlossen**. Die Sandbox verweigert weiterhin lokale Sockets (`Operation not permitted`), `/dev/dri` fehlt. Keine neue Vulkan-/Multiplayerabnahme und keine vollständig unbegrenzte Spielwelt behauptet.

### Gemessene Kosten der ersten korrigierten Native-Probe

Im Lauf `m6-first` wurden 441 Aufrufe der instrumentierten nativen Terrainphase erfasst: Median **19,013 ms**, Maximum **52,851 ms**. Der zusätzliche M8-Säulenplaner meldet kumuliert **112.901 Säulen / 1048,668 ms** CPU-Planzeit sowie **8.911.616** Materialblockschreibungen. Die Zahlen sind diesem Offline-Lauf zugeordnet; native Deko, vollständige Chunkbereitschaft, GPU und Live-Netzwerk sind keine Bestandteile derselben Zeitmetrik. Kein Vanilla-Vergleich und keine behauptete Beschleunigung. Rohbelege unter `artifacts/analysis/m8/` und im Testrootlog.
