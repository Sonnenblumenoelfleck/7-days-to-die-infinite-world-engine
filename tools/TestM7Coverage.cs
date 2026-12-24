using System;using System.Collections.Generic;using System.Reflection;using InfiniteWorld.Generation;
class TestM7Coverage
{
 static int Main(string[] args){try{var a=Assembly.LoadFrom(args[0]);a.GetType("InfiniteWorld.Terrain.Experiment.ProceduralDistantRenderer",true);
 // Native ownership of ground is decided in LodMesher/LodStreamer and covered by tools/test-lod.sh (masks, streaming).
 var nativeAssembly=Assembly.Load("Assembly-CSharp");var registry=nativeAssembly.GetType("BiomeDefinition",true).GetField("nameToId");var prior=registry.GetValue(null);try{registry.SetValue(null,new Dictionary<string,byte>{{"pine_forest",3},{"desert",5},{"snow",1},{"wasteland",8},{"burnt_forest",9}});var mapping=a.GetType("InfiniteWorld.Terrain.Experiment.NativeTerrainRendering",true).GetMethod("BiomeIdFor");foreach(AdvancedBiome biome in Enum.GetValues(typeof(AdvancedBiome))){byte actual=(byte)mapping.Invoke(null,new object[]{biome});if(actual!=(biome==AdvancedBiome.Forest?3:biome==AdvancedBiome.Desert?5:biome==AdvancedBiome.Snow?1:biome==AdvancedBiome.Burnt?9:8))throw new Exception("Native diagnostic biome mapping "+biome);}}finally{registry.SetValue(null,prior);}
 Console.WriteLine("PASS all five native diagnostic biome mappings including Burnt");
 return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
