# M8E – Siedlungen und originale POIs

`pois=disabled`; die eigenständige Bootstrap-Welt behält vorerst den leeren, selbst erzeugten POI-Katalog. Keine Städte, Händler oder Quest-POIs werden als verfügbar dargestellt.

An der echten b10-Assembly verifiziert:

- `Prefab.CopyIntoRPC(GameManager,Vector3i,bool)`, `0x060043ef`.
- `Prefab.CopyIntoLocal(ChunkCluster,Vector3i,bool,bool,FastTags<TagGroup.Global>)`, `0x060043fa`.
- `Prefab.CopyBlocksIntoChunkNoEntities(World,Chunk,Vector3i,bool,FastTags<TagGroup.Global>)`, `0x06004419`.
- `PrefabInstance.CopyIntoWorld(World,bool,bool,FastTags<TagGroup.Global>)`, `0x06004547`.
- `PrefabInstance.CopyIntoChunk(World,Chunk,bool,FastTags<TagGroup.Global>)`, `0x0600455a`.
- `DynamicPrefabDecorator.DecorateChunk(World,Chunk)` / Überladung mit bool, `0x06004334/35`.

Diese vorhandenen Kopiermethoden beweisen nicht die erfolgreiche Registrierung eines dynamischen Quest-/Trader-/Sleeper-POIs. `CopyBlocksIntoChunkNoEntities` benennt die fehlende Entityseite bereits ausdrücklich. Deshalb keine Gebäude als bloße Blockkopie mit behauptetem vollständigem Gameplay.

Der nächste Planer benötigt persistente globale Parzellen-/POI-IDs, Abstände, Geländeeignung, hydrologische Reservierungen, Straßenanschluss, Rotation/Fundament und versionierte Assetauswahl. Danach müssen Instanzregistrierung, Sleepervolumes, Loot-/TileEntities, Quest-/Traderindizes, Netzwerksynchronisierung und Neustart außerhalb der Bootstrapbounds gemeinsam geprüft werden. Keine vorhandenen Spielerbauten verschieben oder überschreiben.
