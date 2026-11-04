# Abnahme – eigenständige IWE-Welt / Meilenstein 4B

Stand: 2026-11-02, tatsächliche Linux-Installation **V3.4.0 b10**. **Meilenstein noch nicht vollständig abgeschlossen:** neuer grafischer Multiplayerbeitritt, tatsächlicher Spawn, Kollision und sichtbarer LOD-Übergang bleiben offen. Der Nutzerbericht über funktionierende frühere b10-Läufe wird als solcher berücksichtigt, nicht als Abnahme dieser neu erzeugten Welt.

## Vorbereitete Welt und Provenienz

- Welt: `IWE_World_001`, eigene UUID `4f48bd0f-d1ef-4c7f-a229-e3a2a2490b74`.
- Roots: `artifacts/integration/iwe-world-001-final-{server,client}`.
- IWE-Terrainseed `414141`, Profil `balanced-v2`, Größe `4096×4096`, Bounds `[-2048,2048)` auf X/Z, Y 0…255.
- Profilfingerprint `697d79102e09290592e84ff3a7583e2aaada1d1417f769c00be5d14d743cd228`.
- Samplerimplementierung `69ad2de612ba8cc0f10d3c86f5aa0787538224b31e33f1499ecb1390f4d2f98f`.
- IWE-Quellbuild `780a1d140c3b1d6276dc6061`; beide Rollen mit passendem Standard- und Terrainpaket geladen.
- Nativer Savename `IWE_697d79102e092905`, dadurch nativer Simulationsseed `-2121163973`. Dieser abgeleitete Seed wird ausdrücklich vom IWE-Terrainseed unterschieden.
- `runtime/Data/Worlds` enthält in beiden Roots **nur diese IWE-Welt**. Kein Navezgane-, Empty-, Playtesting- oder RWG-Weltordner wurde im neuen Stagingablauf kopiert. Allgemeine Spielassets bleiben gemeinsame Enginevoraussetzung.

Die Bootstrapraster wurden mit dem kompilierten Coherent-Sampler selbst erzeugt. PNGs besitzen selbst geschriebene RGBA8-/Zlib-/CRC-Strukturen, der native Header stammt aus `WorldState.Save(Stream)`. Ein anderer Weltname über kopierten Rasterdaten wird nicht als Erfolg akzeptiert.

## Tatsächlich ausgeführte Proben

| Prüfung | Ergebnis und Scope |
|---|---|
| Neue Welt ohne fremde Weltkopie | Eigenständiger CLI-Lauf; Quellmanifest, exklusive Weltordner, Verbot von Herkunftsmarkern/absoluten Pfaden geprüft |
| Native Weltinitialisierung | Originaler b10-Dedicated-Server lädt die Welt; `IWE_NATIVE_GENESIS_WRITTEN`, `WORLD_START`, Coherent-Providerbindungen und World Manager nachgewiesen |
| Initialer Rasteraufwand | 16.777.216 Samples, gemessene Erstellungszeit 18.427,547 ms in diesem Lauf; kein Vanilla-Leistungsvergleich und keine allgemeine Performancezusage |
| Biome | Tatsächlich gezählte Pixel: Wald 10.385.016, Wüste 585.564, Schnee 5.416.194, verbrannt 390.442 |
| Landschaftsformen | Ebenen 3.878.675, Hügel 3.667.072, Hochland 2.317.768, Gebirge 5.023.189, Täler 1.377.132, Schluchten 513.380 |
| DTM-/Biomformate | Native Welt lädt; Datenvalidator prüft PNG-CRC und Orientierung sowie 14.763 DTM-/Biomstichproben je Root gegen den tatsächlichen Sampler |
| Native Blockhöhen / Materialien | Coherent-Probe liest tatsächlich erzeugte Chunks und native Blöcke; Oberfläche `terrForestGround` an der Probe bestätigt |
| Raw-/Weltkoordinaten | `IWE_BOOTSTRAP_HEIGHTS_VERIFIED`: native Raw-Indizes korrekt zentriert, U16-Quantisierungsfehler höchstens etwa 1/257 Block |
| Nativer Teil-Rebuild | Siebenparametriger Originalpfad ausgeführt; fällt nicht auf fremde Höhen zurück |
| Native Blockpersistenz | Erste Probe erzeugt Luftmarkierung bei Weltposition `(497,20,1)`; neuer Prozess stellt sie wieder her, benachbarte Referenzvoxels bleiben befüllt; originale `.7rg` vorhanden |
| SQLite / logische Regionen | UUID, IWE-Seed und vollständige Definition gesperrt; ausschließlich `IWT1`-Coherent-Planpayloads statt Lebenszyklus-Testdaten. Vier Regionpläne gespeichert, integrer DB-Neustart und transaktionaler Laufzähler nachgewiesen |
| Native / logische Zuordnung | Zwölf angeforderte native Chunks über vier logische Regionen beobachtet; native Chunkpipeline bleibt original |
| Client headless | Beide Mods laden, Weltprofil identisch, tatsächliches `ITileArea<float[,]>` liefert 289 korrekte Coherent-Samples ohne fremden Innenzugriff; Exit 0 / Shutdown |
| Dashboard-IPC / Metadaten | Tatsächlicher Serverprozess, HMAC, private Rechte, PID und Instanz passen; Welttyp, UUID, Format, Seed, Profil, Größe und gemessene Rasterzeit sichtbar; Reader-Reconnect und Offline nach Shutdown |
| Originale Adminverwaltung | Bestehende native Offlineprobe bestätigt direkte Rechtevergabe/-entzug und gespeichertes XML; effektive Rechte verbundener Spieler bleiben gesondert zu testen |
| Spawnplanung | Deterministischer Punkt `(-1456,82,-1792)` aus Coherent-Höhen; Wald, geringer lokaler Höhenunterschied, Abstand 256 vom endlichen Rand. **Kein echter Spielerspawn nachgewiesen** |
| Grenzen / Strahlung | Eigener expliziter Randraster, native Bounds-/Randprüfungen weiter aktiv. Kein freigegebenes Terrain außerhalb des Bootstrapbereichs |
| Vulkan / Beitritt / Physik / sichtbarer LOD | In dieser Sandbox nicht durchgeführt; lokale Sockets/GPU nicht verfügbar. Vorherige Betreiberberichte ersetzen diesen neuen Welttest nicht |

Native Logs und maschinenlesbare Ergebnisse:

```text
artifacts/integration/iwe-world-001-final-server/logs/bootstrap-first-result.json
artifacts/integration/iwe-world-001-final-server/logs/iwe-native-first-coherent.json
artifacts/integration/iwe-world-001-final-server/logs/iwe-native-restart-coherent.json
artifacts/integration/iwe-world-001-final-server/logs/iwe-dashboard-bridge.json
artifacts/integration/iwe-world-001-final-server/logs/iwe-world-validation.json
artifacts/integration/iwe-world-001-final-client/logs/client-coherent.json
```

Der aggregierte Offlinebericht besteht alle elf Prüfungen und setzt Grafik-/Spawn-/Kollisions-/Multiplayerflags ausdrücklich auf false. Datenvalidatoren setzen `nativeLoadTested=false`, weil eine reine Dateiprüfung keinen Spielstart belegt; dafür werden die separaten echten Prozesslogs herangezogen.

## Automatisierte Regression

- Core: 3291 Assertions, unverändert.
- Hosting-/Codec-Integration: 33 Assertions, unverändert.
- Regions-/Chunk-Verknüpfung: 2547 Assertions, unverändert.
- Planungs-/Scheduler-/SQLite-Generation: 383 Assertions, unverändert.
- Coherent-/Biom-/LOD-/Cache-/Identitätsdaten: 54459 Assertions, unverändert.
- Versionsprofile / Handshake: 19 Assertions, unbekannte Builds und Mischbetrieb werden weiterhin abgewiesen.
- Adminprotokoll: 24 Assertions; 17 Python-Dashboard-/Auth-/CSRF-/HMAC-Tests; fünf Versions-/Staging-/Parser-Tests.
- Neu: **1538 C#-Assertions** für Bootstrap, Determinismus, Raw-Dateien, Spawn, LOD, parallele Erstellung, Fehler-/Overwrite-Verhalten, kohärente Regionpläne, SQLite-Identität und Profil-Lock.
- Neu: **sechs Python-Datenprüfungen**, darunter ein absichtlich fremder Weltmarker, ein absoluter Pfad und ein verfälschtes DTM **trotz aktualisierter Dateiprüfsumme**, PNG-CRC und gespeicherter Profilkonflikt. Diese sind isolierte Validierungsfixtures und keine Spieltests.
- Dashboard-JavaScript syntaktisch geprüft, kein Browserrendering in der Sandbox.

Zusätzlich wurde `bash tools/test-iwe-world.sh iwe-world-repro` vollständig Ende zu Ende mit Exit 0 ausgeführt. Das zweite frisch erzeugte Server-/Clientpaar unter `artifacts/integration/iwe-world-repro-{server,client}` besteht dieselben elf aggregierten Offlineprüfungen. Seine UUID ist absichtlich neu; Raster/Profile sind deterministisch gleich. Die vorbereiteten Standardroots bleiben `iwe-world-001-final-{server,client}`.

Reproduktion in frischen Roots:

```bash
bash tools/test-iwe-world.sh NEUER_EINDEUTIGER_PREFIX
```

Bestehende Welt erneut prüfen, ohne neue Spieler-/Grafikerfolge abzuleiten:

```bash
python3 tools/validate-iwe-evidence.py \
  artifacts/integration/iwe-world-001-final-server \
  artifacts/integration/iwe-world-001-final-client
```

## Noch erforderliche grafische Abnahme

Die Befehle stehen in **IWE_WORLD_BOOTSTRAP.md**. Neu belegen: beidseitiger b10-Handshake mit dieser UUID, tatsächlicher Spawn über der Oberfläche, Bewegung/Kollision, sichtbare Biome, Karte, `COHERENT_LOD_BOUND`, Nah-/Fernübergang, Regionswechsel ohne Weltneuladen, manuelle Blockänderung über Shutdown/Neustart sowie Live-Spieler-/Rechtedaten im Dashboard. Erst danach ist Meilenstein 4B vollständig abgeschlossen.
