# Geprüfte Harmony-Ziele: V3.4.0 b9 / b10

Die tatsächlichen Assemblies aller drei vorhandenen Profile wurden mit Mono.Cecil und unabhängigen PE-/IL-Hashes geprüft. Alle 15 erfassten Signaturen und Tokens stimmen überein. b9-Server und b10-Server haben für diese Ziele identische IL; das separate b10-Clientprofil bleibt erforderlich. Kein Rückschluss auf b9-Clientkompatibilität.

| Signatur | Token (alle drei) | IL b9 Server = b10 Server | IL b10 Server = Client |
|---|---|---|---|
| `System.Void ChunkProviderGenerateWorld::generateTerrain(World,Chunk,GameRandom)` | `0x60056b9` | True | False |
| `System.Void ChunkProviderGenerateWorld::generateTerrain(World,Chunk,GameRandom,Vector3i,Vector3i,System.Boolean,System.Boolean)` | `0x60056ba` | True | True |
| `System.Single ChunkProviderGenerateWorldFromRaw::GetHeight(System.Int32,System.Int32)` | `0x6005700` | True | False |
| `System.Void UnityDistantTerrain::Init(UnityEngine.GameObject,UnityDistantTerrain/Config,System.Int32,UnityEngine.Material,UnityEngine.Material,System.Int32,System.Byte[],ITileArea`1<System.Single[0...,0...]>,TileArea`1<UnityEngine.Color32[]>,TileArea`1<UnityEngine.Color32[]>,TileArea`1<UnityEngine.Color32[]>)` | `0x6005b27` | True | False |
| `System.Void TerrainFromRaw::Init(HeightMap,IBiomeProvider,System.Int32)` | `0x6005fa6` | True | True |
| `System.Void TerrainFromRaw::fillDensityInBlock(Chunk,System.Int32,System.Int32,System.Int32,BlockValue)` | `0x6005fa8` | True | True |
| `System.SByte TerrainFromRaw::GetDensityAt(System.Int32,System.Int32,System.Int32,BiomeDefinition,System.Single)` | `0x6005fa9` | True | True |
| `System.Byte TerrainFromRaw::GetTerrainHeightByteAt(System.Int32,System.Int32)` | `0x6005faa` | True | True |
| `System.Single TerrainFromRaw::GetTerrainHeightAt(System.Int32,System.Int32)` | `0x6005fab` | True | True |
| `System.Void WorldBiomeProviderFromImage::.ctor(System.String,System.String,WorldBiomes,System.Int32)` | `0x6005fcb` | True | True |
| `System.Void WorldBiomeProviderFromImage::Init(System.Int32,System.String,WorldBiomes,System.String,System.String)` | `0x6005fd8` | True | True |
| `BiomeDefinition WorldBiomeProviderFromImage::GetBiomeAt(System.Int32,System.Int32,System.Single&)` | `0x6005fd9` | True | True |
| `BiomeDefinition WorldBiomeProviderFromImage::GetBiomeAt(System.Int32,System.Int32)` | `0x6005fda` | True | True |
| `BiomeDefinition WorldBiomeProviderFromImage::GetBiomeOrSubAt(System.Int32,System.Int32)` | `0x6005fdb` | True | True |
| `BlockValue WorldBiomeProviderFromImage::GetTopmostBlockValue(System.Int32,System.Int32)` | `0x6005fe1` | True | True |
