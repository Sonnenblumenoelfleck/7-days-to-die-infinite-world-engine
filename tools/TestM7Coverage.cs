using System;using System.Collections.Generic;using System.Reflection;using System.Runtime.Serialization;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class TestM7Coverage
{
 static int Main(string[] args){try{var a=Assembly.LoadFrom(args[0]);var t=a.GetType("InfiniteWorld.Terrain.Experiment.ProceduralDistantRenderer",true);var value=FormatterServices.GetUninitializedObject(t);var ready=new HashSet<ChunkCoordinate>();t.GetField("native",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(value,ready);t.GetField("replacement",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(value,ready);var method=t.GetMethod("Hidden",BindingFlags.Instance|BindingFlags.NonPublic);Func<ProceduralTile,int,int,bool> hidden=(tile,x,z)=>(bool)method.Invoke(value,new object[]{tile,x,z});
 var fine=new ProceduralTile(0,0,0);if(hidden(fine,0,0))throw new Exception("Absent native chunk hid LOD");ready.Add(new ChunkCoordinate(0,0));if(!hidden(fine,0,0)||hidden(fine,2,0))throw new Exception("Fine coverage mismatch");var coarse=new ProceduralTile(0,0,2);if(hidden(coarse,0,0))throw new Exception("Partial coarse coverage hid LOD");ready.Add(new ChunkCoordinate(1,0));ready.Add(new ChunkCoordinate(0,1));ready.Add(new ChunkCoordinate(1,1));if(!hidden(coarse,0,0))throw new Exception("Complete coarse coverage not hidden");ready.Remove(new ChunkCoordinate(1,1));if(hidden(coarse,0,0))throw new Exception("Native unload failed to expose LOD");ready.Add(new ChunkCoordinate(-1,-1));if(!hidden(new ProceduralTile(-1,-1,0),15,15))throw new Exception("Negative floor coverage");
 var adaptive=t.GetMethod("HiddenAtResolution",BindingFlags.Instance|BindingFlags.NonPublic);
 foreach(int resolution in new[]{32,64,128}){
  if(!(bool)adaptive.Invoke(value,new object[]{fine,0,0,resolution}))throw new Exception("V2 ready native coverage");
  if((bool)adaptive.Invoke(value,new object[]{fine,resolution/2,0,resolution}))throw new Exception("V2 absent native coverage");
  if(!(bool)adaptive.Invoke(value,new object[]{new ProceduralTile(-1,-1,0),resolution-1,resolution-1,resolution}))throw new Exception("V2 negative native coverage");
 }
 var nativeAssembly=Assembly.Load("Assembly-CSharp");var registry=nativeAssembly.GetType("BiomeDefinition",true).GetField("nameToId");var prior=registry.GetValue(null);try{registry.SetValue(null,new Dictionary<string,byte>{{"pine_forest",3},{"desert",5},{"snow",1},{"wasteland",8},{"burnt_forest",9}});var mapping=a.GetType("InfiniteWorld.Terrain.Experiment.NativeTerrainRendering",true).GetMethod("BiomeIdFor");foreach(AdvancedBiome biome in Enum.GetValues(typeof(AdvancedBiome))){byte actual=(byte)mapping.Invoke(null,new object[]{biome});if(actual!=(biome==AdvancedBiome.Forest?3:biome==AdvancedBiome.Desert?5:biome==AdvancedBiome.Snow?1:biome==AdvancedBiome.Burnt?9:8))throw new Exception("Native diagnostic biome mapping "+biome);}}finally{registry.SetValue(null,prior);}
 Console.WriteLine("PASS all five native diagnostic biome mappings including Burnt");
 Console.WriteLine("PASS compiled renderer coverage: legacy/V2 absent/partial/ready/unload/negative (no Unity rendering)");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
