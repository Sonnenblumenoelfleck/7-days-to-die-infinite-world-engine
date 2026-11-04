using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using InfiniteWorld.Generation;

class BenchmarkLodV2
{
 static void Main()
 {
  var terrain=new CoherentTerrainProvider(new CoherentProfile(414141));var world=new AdvancedWorldGenerator(terrain);
  Console.WriteLine("vertices_per_edge,spacing_m,raw_array_bytes,mean_cpu_ms,iterations,native_chunks");
  foreach(int resolution in new[]{16,32,64,128}){
   Func<ProceduralLodData> build=()=>new ProceduralLodData(terrain,new ProceduralTile(-53,-64,0),CancellationToken.None,null,null,resolution,(x,z)=>(byte)world.Column(x,z).Surface);
   build();var timer=Stopwatch.StartNew();ProceduralLodData data=null;
   for(int i=0;i<3;i++)data=build();timer.Stop();
   int bytes=data.Heights.Length*4+data.Biomes.Length+data.SurfaceMaterials.Length;
   Console.WriteLine((resolution+1)+","+(128/resolution)+","+bytes+","+(timer.Elapsed.TotalMilliseconds/3).ToString("F3",CultureInfo.InvariantCulture)+",3,0");
  }
 }
}
