using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
/// <summary>
/// Cost of complete native columns and plants as the server asks for them: a cold
/// start, a full region square and a jump to a new place. Uses only calls that
/// exist since 1.0, so the same file measures older builds of the library.
/// Args: PROFILE SEED CHUNKS THREADS
/// </summary>
static class BenchmarkRegion
{
 static void Main(string[] a)
 {
  string shape=a[0];long seed=long.Parse(a[1]);int side=int.Parse(a[2]),threads=int.Parse(a[3]);var g=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,shape,24,new WorldgenOptions(""))),true);
  long sum=0;Func<long,long,double> chunk=(cx,cz)=>{var w=Stopwatch.StartNew();long h=0;for(int z=0;z<16;z++)for(int x=0;x<16;x++)h+=g.Column(cx*16+x,cz*16+z).Height;var p=new IweDecorationPlanner(g);h+=p.Plan(cx*16,cz*16,16,16,DecorationLayer.Canopy).Length+p.Plan(cx*16,cz*16,16,16,DecorationLayer.Ground).Length;Interlocked.Add(ref sum,h);return w.Elapsed.TotalMilliseconds;};
  Action<string,long> region=(name,at)=>
  {
   double first=chunk(at,at);var times=new double[side*side];int next=-1;var clock=Stopwatch.StartNew();var workers=Enumerable.Range(0,threads).Select(_=>{var t=new Thread(()=>{int i;while((i=Interlocked.Increment(ref next))<times.Length)times[i]=chunk(at+i%side,at+i/side);},16<<20);t.Start();return t;}).ToArray();foreach(var t in workers)t.Join();double all=clock.Elapsed.TotalMilliseconds;Array.Sort(times);
   Console.WriteLine(shape+" seed="+seed+" threads="+threads+" "+name+" firstChunkMs="+first.ToString("0")+" chunks="+times.Length+" regionMs="+all.ToString("0")+" medianMs="+times[times.Length/2].ToString("0.00")+" p95Ms="+times[times.Length*95/100].ToString("0.00")+" p99Ms="+times[times.Length*99/100].ToString("0.00")+" maxMs="+times[times.Length-1].ToString("0"));
  };
  region("start",0);region("teleport",2000);GC.Collect();Console.WriteLine(shape+" seed="+seed+" threads="+threads+" heapMB="+(GC.GetTotalMemory(true)>>20)+" peakRssMB="+(Process.GetCurrentProcess().PeakWorkingSet64>>20)+" checksum="+sum);
 }
}
