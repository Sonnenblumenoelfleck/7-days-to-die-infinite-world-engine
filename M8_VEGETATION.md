# M8B – Native Vegetation: untersucht, zusätzliche Pipeline noch offen

Die b10-Biome enthalten bereits konkrete Dekorationsdefinitionen und native Platzierungsregeln. Beispiele aus der tatsächlich installierten Wüste: `treeCactus01`..`treeCactus06`, `plantShrubDead`, `treeBrownGrassDiagonal`, `resourceRock02`, `rock01`. Diese Namen sind Assetbelege, keine bereits durch M8 bewiesenen Platzierungen.

Verifizierte Wege:

- `ChunkProviderGenerateWorld.tryToDecorate(Chunk)`, Token `0x060056be`.
- `ChunkProviderGenerateWorld.decorate(Chunk)`, `0x060056bf`: aktualisiert Nachbarfreigaben, ruft `IWorldDecorator.DecorateChunkOverlapping` auf, danach `Chunk.OnDecorated` und `OnChunkSyncedAndDecorated`.
- `WorldDecoratorBlocksFromBiome.DecorateChunkOverlapping(World,Chunk,Chunk,Chunk,Chunk,int)`, `0x06005ff2`.
- `decorateSingleBlocks(...)`, `0x06005ff4`, sowie `decorateSingleBlockTryPlaceDeco(World,Chunk,Chunk,Chunk,Chunk,GameRandom,Vector3i,EnumDecoAllowed,BiomeDefinition,BiomeBlockDecoration,Vector3i,float): bool`, `0x06005ff6`.
- Letzterer prüft u.a. `CanDecorateOnSlopes`, `EnumDecoAllowed`, `DecoUtils.CanPlaceDeco` und setzt die Belegung mit `ApplyDecoAllowed` fort. Rohdaten: `artifacts/analysis/m8/decor-water-il.txt`.

M8A lässt diese originale Nachbar-/Dekorationspipeline bestehen und liefert ihr passende Biome und Bodenblöcke. Die native Probe zählt beobachtete Pflanzen-/Baumblöcke lediglich als Diagnose. Daraus folgt weder eine vollständige Vegetationsverteilung noch eine neue, getestete M8B-Implementierung.

Bevor ergänzend platziert wird, müssen Boden-/Hang-/Nachbarfreigaben außerhalb des Bootstraprasters und die Dekorationspersistenz erfasst werden. Native Baum-/Pflanzenmechanik, Mehrblockausdehnung, spätere Straßen-/Gebäude-/Wasserreservierungen und ein persistentes einmaliges Plancommit sind erforderlich. Ungeprüfte Bäume mit SetBlockRaw oder zusätzliche Streuung bei jedem Reload werden nicht eingeführt. M8B bleibt offen.

## Ergebnis der M8A-Nativproben / weiterer b10-Pfad

Vier ferne Probestellen meldeten null gespeicherte `tree*`-/`plant*`-Blöcke, der näher gelegene Wald-Erzstandort 230. Null gespeicherte Blöcke beweist allerdings nicht allein null dargestellte Dekoration: `decorateSingleBlockTryPlaceDeco` kehrt bei `Block.IsDistantDecoration && DecoManager.Instance.IsEnabled` früh zurück und überlässt solche Objekte dem separaten DecoManager.

`DecoManager.decorateChunkRandom(DecoChunk,GameRandom): int`, Token `0x06005e5f`, nutzt native Biom-/Höhenabfragen. Sein Belegungszustand ist ein weiterer Integrationsbereich: `DecoManager.GetDecoOccupiedFromMap(int,int): EnumDecoOccupied`, Token **0x06005e72**, besitzt im FileBackedArrays-Zweig eine endliche `CheckPosition(worldWidth,worldHeight,x,z)`-Prüfung. Bei negativem Index liefert er **EnumDecoOccupied.NoneAllowed (8)**, nicht freien Platz. Der andere Zweig delegiert an `DecoOccupiedMap.Get(int,int)` (0x06005e94), das ebenfalls `CheckPosition` verwendet und außerhalb `NoneAllowed` zurückgibt; `Set(int,int,EnumDecoOccupied)` (0x06005e96) ignoriert solche Positionen. IL unter `artifacts/analysis/m8/deco-manager-il.txt`, `occupied-map-il.txt`.

Deshalb kein pauschales „Free“ für alle Außenpositionen: Das würde echte POI-/Belegungs-/Hangregeln verlieren und verhindert weder doppelte Dekoration noch Koordinatenkollisionen. Der nächste M8B-Schritt ist eine globale, versionierte Belegungs-/Änderungsabbildung für den DecoManager einschließlich seiner Netzwerk-/Speicherwege. Diese konkrete noch endliche Struktur wurde in M8A nicht gepatcht. Vegetation bleibt separat offen.

## Neuer Teilstand auf Thomas-PC

Der neue globale, deterministische Ankerplaner ist in `M8B_VEGETATION.md`
beschrieben. Er beseitigt noch nicht die native DecoManager-Belegungsgrenze,
weil native Platzierung und persistente Commit-/Änderungswege fehlen. Die
oben dokumentierten nativen Einschränkungen bleiben gültig.
