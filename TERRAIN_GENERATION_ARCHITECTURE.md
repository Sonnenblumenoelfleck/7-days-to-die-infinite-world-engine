# Generierungsarchitektur – V3.4.0 b9

Die vorhandene Weltverwaltung und alle bisherigen Testgeneratoren bleiben erhalten. Die neuen Komponenten liegen im vorhandenen `InfiniteWorld.Generation`-Projekt; die native, optionale Bridge ist ein eigenes Experimentpaket. Keine aktive globale Terrainproduktion im normalen Server-Mod.

## Implementierte Bausteine

- IWE-`ITerrainGenerator`, `IBiomeGenerator`, `IWorldFeaturePlanner`: rein verwaltete, koordinatenbasierte Planungsinterfaces. Keine APIs des Spiels. Das **native globale `ITerrainGenerator`** ist ein anderer Typ und besitzt andere Methoden.
- `HeightTerrainGenerator`: unveränderter ganzzahliger Sampler `BoundaryHeightFixture.Height`, Version `height-fixture-v1`. Keine großen absoluten Koordinaten als Float/Double.
- `ClimateBiomeGenerator`: reproduzierbare symbolische Klimazellen; IDs 1/2 sind **keine nativen Biome-IDs**. Der native Prototyp benutzt ausdrücklich die zur Laufzeit aufgelöste native `pine_forest`-ID.
- `GlobalFeaturePlanner`: zusammenhängende reservierte Rasterkorridore aus globalem Seed/Koordinaten. Das sind Planungsflags, keine fertig generierten Straßen, Flüsse oder Städte. Erweiterungen müssen stabile globale Makrozellen/Anker und deterministische Nachbarschaftsverträge verwenden, statt unabhängige Regions-Zufallsfolgen zu verbinden.
- `TerrainPlanGenerator : IWorldGenerator`: drei 513×513-Ebenen einschließlich Geisterkante bei 512er-Regionen: Höhe, symbolisches Biom, Featureflags. Beide Nachbarn sampeln dieselben globalen Randpunkte.
- `RegionGenerationScheduler : IWorldGenerationService, IRegionGenerationScheduler`: begrenzte priorisierte Aufnahme vor dem **bestehenden `WorldManager`**. Keine zweite Umsetzung von Datenbank-, Regions- oder Leasebesitz.
- `TimedGenerationPersistence`: instrumentierender Wrapper um das vorhandene `IWorldPersistenceProvider`. Eine weitere `IGenerationPersistence`-Datenbank wäre derzeit unnötig. Die bestehende SQLite-Transaktions-/Integritäts-/Versionierungsimplementierung wird wiederverwendet.
- `InfiniteWorld.Terrain.Experiment/TerrainMod`: konkreter nativer Chunk-Befüllungsadapter; kein erfundenes Spiel-Registrierungsinterface. Siehe NATIVE_TERRAIN_INTEGRATION.md.

## Determinismus und Format

Ein Plan ist `WorldRegion` mit Weltseed, Regionskoordinate und zusammengesetzter Generatorversion `terrain-plan-v1/height-fixture-v1/climate-cells-v1/reserved-grid-v1`. Die vorhandene SQLite-Weltkopfprüfung verhindert unbemerkte Seed-/Generatorwechsel.

Payload: Bytes 0–3 ASCII `IWT1`, 4–5 RegionSize UInt16 Little Endian, 6–7 reserviert null; ab Byte 8 drei Byte-Ebenen mit jeweils `(RegionSize+1)²` Samples, Reihenfolge Höhe/Biom/Flags, Index `z*edge+x`. RegionSize maximal 512, Payload maximal 789515 Bytes (unter dem vorhandenen 1-MiB-Limit). Native Blockänderungen werden **nicht** in diesen Plan kopiert. Pläne und bestehende Lifecycle-Fixtures brauchen getrennte SQLite-Welt-/Generatoridentitäten und dürfen nicht in dieselbe Datenbank gemischt werden.

Generierung ist unabhängig von Job-Reihenfolge und enthält keine zustandsbehaftete globale Randominstanz. An nicht vollständig darstellbaren Int64-Randregionen wird checked-Overflow ausgelöst; keine wraparound-Koordinaten. Große globale Positionen werden nicht unkontrolliert zu Unity-Transforms.

## Scheduling und Ressourcen

Standardwerte: zwei Worker, 16 verschiedene angenommene Regionen, 64 wartende Aufrufer; alle konfigurierbar im Konstruktor. Warteschlangenbudget und WorldManager-Residentbudget sind getrennte Grenzen. Die Queue wählt die kleinste Priorität, bei Gleichstand Aufnahmefolge. `PriorityFor` benutzt überlaufsichere globale Regionsdistanz und eine kleine Bewegungsrichtungspräferenz. Das ist noch keine vollständige Spieler-Streaming-Policy oder Fairnessgarantie bei fortlaufendem Nachschub hoher Priorität.

Mehrere Anforderungen einer Region teilen einen Vorbereitungsvorgang, erhalten aber **eigene Leases**. Der vorhandene WorldManager dedupliziert zusätzlich alle Zugriffe, prüft Seeds/Versionen und begrenzt parallele Vorbereitungen/residente Regionen. Aufrufer müssen `ReleaseAsync(lease)` verwenden; erst ohne andere Besitzer kann entladen werden. `DrainAsync()` sperrt neue Aufnahme und wartet angenommene Arbeiten ab; Besitzer müssen ihre erhaltenen Leases anschließend freigeben, bevor sie den Store schließen. Kein Abbruch eines Workers mitten in nativen Unity-Operationen.

Rechenarbeit/SQLite laufen außerhalb von Unity. Der Scheduler erzeugt selbst keine nativen Chunks und behauptet keine automatische Kopplung zwischen Plan-Queue und nativem ChunkManager. Der normale NativeRegionTracker bleibt unverändert. Der native Prototyp wird durch originale Chunkanforderungen bedarfsgerecht aufgerufen, jedoch nur in einem festen Experimentrechteck. Diese beiden Pfade sind bewusst noch nicht als unbegrenztes Produktionsstreaming verbunden.

## Nächste Integrationsschritte

1. Native Rendering-/Collider-/Multiplayerabnahme des endlichen Adapters.
2. Einheitliche Height-/Density-/Normalabfragen aller nativen Verbraucher und ein sicherer Initialisierungspunkt für einen vollständigen nativen `ITerrainGenerator`-Wrapper.
3. Plan-Queue mit Spielerinteressen und nativen Anforderungen verbinden, ohne Unityzugriffe auf IWE-Workern.
4. Native Speicherhoheit erhalten: ein gespeicherter Chunk mit Spieleränderungen hat Vorrang vor erneuter Basisterrain-Generierung.
5. Biome, Wasser, überregionale Straßen-/POI-Planung sowie Clientkarte/Distant Terrain konsistent ersetzen oder erweitern.
6. Erst danach echte Außenkoordinaten/Weltgrenzen und Floating Origin behandeln. Ein Bounds-Patch allein bleibt ausgeschlossen.

Messwerte `logicalTerrainMs`, `generationQueueMs` und `generationPersistMs` beschreiben ausschließlich die **logische Planpipeline**. `nativeTerrainMs` misst nur den nativen Befüllungsadapter, nicht Netzwerk, Collider, Meshing oder vollständige Chunkbereitstellung. Nicht beobachtete Tick-/Allokationswerte bleiben nicht verfügbar.
