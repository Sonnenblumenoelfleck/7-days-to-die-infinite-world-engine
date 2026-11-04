# M7B/C – Renderer und verändertes Terrain

## Aktivierung

Nur in der eigenständigen, markierten M6-Testwelt:

```bash
IWE_PROCEDURAL_LOD=1 IWE_LOD_RADIUS=2048
```

Der M7-Startwrapper setzt dies und die Spielerdiagnose. Ohne explizite Aktivierung bleibt der bisherige LOD-Pfad erhalten. Der Generator-/Softwarehandshake bleibt verbindlich. Das Shader-/Materialverhalten und die Vulkan-Grafik müssen im echten Client geprüft werden.

## Abgeleitete Änderungsdaten

`LodSurfaceStore` speichert **nur abgeleitete native Spaltentop-Höhen**, keine Blöcke. Welt-ID, Profilfingerprint, Formatversion, Int64-Chunkidentität, 256 Floatwerte und SHA256 sichern die Zuordnung und Integrität. Je Snapshot wird höchstens eine kleine Datei gelesen; niemals eine `.7rg` für einen entfernten LOD-Request. RAM-Cache 128 Summaries, atomarer Dateiersatz und Flush beim Schreiben. Die kanonische Speicherung bleibt ausschließlich die native Regiondatei. Beschädigte oder fremde Summaries führen zu einer klaren LOD-Fehlermeldung, nicht zu einer Blockmigration.

Quelle sind ausschließlich bereits vom Server empfangene native Clientchunks. Neue native Meshbereitschaft und originale `GameManager.ChangeBlocks`-Mutationen markieren betroffene Chunks. Maximal 512 Dirty-Identitäten, eine Erfassung/Schreibaufgabe gleichzeitig. Native Spaltentops werden auf dem Hauptthread kopiert; Vergleich/kleines Datei-I/O geschieht im Worker. Wenn alle Spalten dem erwarteten Basisterrain entsprechen, wird keine zusätzliche Summary gespeichert beziehungsweise eine frühere entfernt.

Nach einer Summaryänderung wird der CPU-LRU invalidiert. Laufende Tiles mit älterer Summaryrevision werden verworfen, die GPU-Tiles anschließend budgetiert erneuert. Bei Eviction gehen keine nativen Änderungen verloren; vorhandene Summarydateien sind erneut ladbar. Das lokale Derivat ist keine zweite Gameplayautorität.

**Bekannte Einschränkungen:** Es existiert noch kein serverseitiges Summary-Abo für entfernte, dem Client unbekannte Änderungen. Ein anderer Spieler kann einen entfernten Berg verändern, ohne dass dieser Client sofort die neue Fernform erhält. Erst native Übertragung/erneute Beobachtung aktualisiert diesen Zustand. Lokale Summaries können daher nach Abwesenheit zeitweilig veraltet sein. Die Erfassung hängt von der nativen Heightmap-Aktualisierung ab; deren genaue Konvention und große Abgrabungen müssen live geprüft werden. Große Bauwerke werden nur als Top-Höhen angenähert; Farben bleiben Biomefarben. Höhlen, Überhänge, Wasseränderungen und Materialdetails fehlen. POI-/Feature-Summaries benötigen später eine zusätzliche versionierte Quelle.

## Messwerte

`M7_LOD_METRIC` im Clientlog unterscheidet LOD-GPU-Meshes von nativen Chunks und enthält Radius, Stufen, CPU-Tiles, Hits/Misses, Jobs, fertiggestellte Tiles, Uploads, Bereitschaftsübergänge, Summarycache/Invalidierungen/Dirty-Chunks. `nativeChunks` in dieser Zeile zählt kollisionsbereite native Chunks, nicht alle Serverchunks. `lodLastUploadMs` misst CPU-Zeit für Meshaufbau/Unity-Submission, keine GPU-Frametime. RAM/VRAM werden nicht als gemessen ausgegeben.

Die serverseitige Dashboard-Chunkzählung bleibt unverändert. GPU-Zahlen werden aktuell **nicht** als Servermetriken übertragen; die Clientlogmetriken sind die tatsächliche Diagnosequelle. Eine sichere Clienttelemetrieanbindung ans Dashboard ist offen.

Keine Behauptung einer Performanceverbesserung. Defaultbudgets sind Implementierungsgrenzen, keine Messwerte für RX 7900 XTX/Ryzen 5900X. Vulkanabnahme: 1024/2048/4096 (optional 8192) testen, tatsächliche Frametimes, CPU/RAM/VRAM und Logzähler protokollieren.
