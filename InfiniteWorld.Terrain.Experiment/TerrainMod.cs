using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using HarmonyLib;
using InfiniteWorld.Bridge;
using InfiniteWorld.Generation;

namespace InfiniteWorld.Terrain.Experiment
{
    // Optional package: never shipped in normal Server/Client packages.
    public sealed class TerrainMod : IModApi
    {
        private static volatile bool ready;
        private static BlockValue stone,dirt;
        private static byte biome;
        private static long seed;
        private static ChunkProviderGenerateWorld activeProvider;
        private bool requested,verified;
        private DateTime requestAt;
        public void InitMod(Mod mod)
        {
            if(Environment.GetEnvironmentVariable("IWE_NATIVE_TERRAIN")!="height-v1")return;
            if(!RuntimeGuard.FirstStart(typeof(TerrainMod),mod))return;RuntimeGuard.Verify(mod,true,typeof(TerrainMod).Assembly);
            string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
            if(string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-test-environment"))||!File.Exists(Path.Combine(root,".iwe-terrain-experiment")))throw new InvalidOperationException("Marked isolated terrain environment required.");
            if(!File.ReadAllText(Path.Combine(root,".iwe-terrain-experiment")).StartsWith("height-fixture-v1;",StringComparison.Ordinal))throw new InvalidOperationException("Experiment algorithm profile mismatch.");
            if(Path.GetFullPath(GameIO.GetUserGameDataDir())!=Path.GetFullPath(Path.Combine(root,"userdata")))throw new InvalidOperationException("Experiment userdata isolation mismatch.");
            if(GamePrefs.GetString(EnumGamePrefs.GameWorld)!="IWE_TerrainLab"||GamePrefs.GetString(EnumGamePrefs.GameName)!="IWE_TerrainLab")throw new InvalidOperationException("Experiment refuses any other world/save.");
            var target=typeof(ChunkProviderGenerateWorld).GetMethod("generateTerrain",new[]{typeof(World),typeof(Chunk),typeof(GameRandom)});
            RuntimeGuard.RequirePatchTarget(target);
            new Harmony("iwe.terrain.experiment").Patch(target,prefix:new HarmonyMethod(typeof(TerrainMod).GetMethod("Prefix",BindingFlags.Public|BindingFlags.Static)));
            ModEvents.GameStartDone.RegisterHandler(Start);
            ModEvents.UnityUpdate.RegisterHandler(Update);
            ModEvents.WorldShuttingDown.RegisterHandler(Stop);
            RuntimeGuard.WorldPrepared=true;GameLog.Info("TERRAIN_EXPERIMENT_ARMED patch=ChunkProviderGenerateWorld.generateTerrain(World,Chunk,GameRandom) bounds=0..1023,0..511");
        }
        private void Start(ref ModEvents.SGameStartDoneData data)
        {
            if(GamePrefs.GetString(EnumGamePrefs.GameWorld)!="IWE_TerrainLab"||GamePrefs.GetString(EnumGamePrefs.GameName)!="IWE_TerrainLab")return;
            activeProvider=GameManager.Instance.World.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;
            if(activeProvider==null)throw new InvalidOperationException("Expected native world provider.");
            stone=Block.GetBlockValue("terrStone",false);dirt=Block.GetBlockValue("terrDirt",false);
            if(stone.isair||dirt.isair||!BiomeDefinition.nameToId.TryGetValue("pine_forest",out biome))throw new InvalidOperationException("Native blocks/biome are unavailable.");
            seed=GameManager.Instance.World.Seed;ready=true;
            GameLog.Info("TERRAIN_EXPERIMENT_READY algorithm=height-fixture-v1 seed="+seed+" native=true playableUnverified=true");
        }
        public static bool Prefix(ChunkProviderGenerateWorld __instance,World __0,Chunk __1,GameRandom __2)
        {
            if(!ready||!object.ReferenceEquals(__instance,activeProvider)||__instance.bClientMode||__1.X<0||__1.X>=64||__1.Z<0||__1.Z>=32)return true;
            var timer=Stopwatch.StartNew();Fill(__1);timer.Stop();
            GameLog.Info("TERRAIN_NATIVE_METRIC nativeTerrainMs="+timer.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" nativeChunksProduced=1 chunk="+__1.X+","+__1.Z+" source=experimental-density-fill");
            return false;
        }
        private static void Fill(Chunk chunk)
        {
            for(int z=0;z<16;z++)for(int x=0;x<16;x++)
            {
                byte h=BoundaryHeightFixture.Height((long)chunk.X*16+x,(long)chunk.Z*16+z,seed);
                chunk.SetBiomeId(x,z,biome);chunk.SetHeight(x,z,h);chunk.SetTerrainHeight(x,z,h);
                for(int y=0;y<256;y++)
                {bool solid=y<=h;chunk.SetBlockRaw(x,y,z,solid?(y==h?dirt:stone):BlockValue.Air);chunk.SetDensity(x,y,z,solid?MarchingCubes.DensityTerrain:MarchingCubes.DensityAir);}
            }
            chunk.isModified=true;
        }
        private void Update(ref ModEvents.SUnityUpdateData data)
        {
            if(!ready||verified||Environment.GetEnvironmentVariable("IWE_TERRAIN_PROBE")!="1")return;
            var world=GameManager.Instance.World;var provider=world.ChunkCache.ChunkProvider as ChunkProviderGenerateWorld;
            if(provider==null)throw new InvalidOperationException("Expected native RAW-derived provider.");
            if(!requested){for(int z=-1;z<=1;z++)for(int x=30;x<=33;x++)provider.RequestChunk(x,z);requested=true;requestAt=DateTime.UtcNow;return;}
            var a=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(31,0));var b=world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(32,0));
            if(a==null||b==null){if((DateTime.UtcNow-requestAt).TotalSeconds>6)throw new TimeoutException("Native chunk request not fulfilled.");return;}
            if(a.GetBlock(2,40,1).type!=stone.type||b.GetBlock(1,10,1).type!=stone.type||a.GetTerrainHeight(1,1)!=BoundaryHeightFixture.Height(497,1,seed)||b.GetTerrainHeight(1,1)!=BoundaryHeightFixture.Height(513,1,seed))throw new InvalidOperationException("Native voxel/terrain-height verification failed.");
            if(a.NeedsDecoration||b.NeedsDecoration){if((DateTime.UtcNow-requestAt).TotalSeconds>8)throw new TimeoutException("Native decoration did not complete; persistence must not be claimed.");return;}
            bool restored=a.GetBlock(1,40,1).isair;
            if(!restored&&a.GetBlock(1,40,1).type!=stone.type)throw new InvalidOperationException("Generated native block mismatch.");
            a.SetBlockRaw(1,40,1,BlockValue.Air);a.SetDensity(1,40,1,MarchingCubes.DensityAir);a.isModified=true;
            var save=Stopwatch.StartNew();provider.SaveAll();save.Stop();GameLog.Info("TERRAIN_SAVE_METRIC nativeSaveRequestMs="+save.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));verified=true;
            GameLog.Info("TERRAIN_NATIVE_PROBE chunks=2 voxelVerified=true marker="+(restored?"restored":"created")+" nativeSaveRequested=true renderingTested=false collisionTested=false");
        }
        private void Stop(ref ModEvents.SWorldShuttingDownData data){ready=false;}
    }
}
