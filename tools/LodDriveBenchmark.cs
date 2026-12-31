// What the distant view costs the game's own thread while somebody drives: the real LodStreamer with real tiles, no Unity and no graphics card.
// Every step stands for one picture. Reported are the calls the client makes in it. See tools/benchmark-lod-drive.sh.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class LodDriveBenchmark
{
 static string Arg(string[] a,string name,string fallback){int i=Array.IndexOf(a,"--"+name);return i>=0&&i+1<a.Length?a[i+1]:fallback;}
 static double Since(long t){return (Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency;}
 static string Shape(List<double> v){if(v.Count==0)return "none";v.Sort();Func<double,string> at=p=>v[Math.Min(v.Count-1,(int)Math.Ceiling(v.Count*p)-1)].ToString("F3");return "p50 "+at(.5)+" p95 "+at(.95)+" p99 "+at(.99)+" max "+at(1)+" sum "+v.Sum().ToString("F0");}
 static int Main(string[] a)
 {
  CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
  long seed=long.Parse(Arg(a,"seed","414141"));int radius=int.Parse(Arg(a,"radius","16384")),workers=int.Parse(Arg(a,"workers","4"));double seconds=double.Parse(Arg(a,"seconds","6"));var settings=LodGraphicsSettings.Preset(Arg(a,"quality","Quality"));settings.Radius=radius;string folder=Arg(a,"store","");
  var o=new WorldgenOptions("");var world=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,"natural-v1",24,o)),true,o["cityDensity"],o.Regional());var store=folder==""?null:new LodTileStore(folder,"drive",1L<<30);
  var s=new LodStreamer(world,store,settings);var look=new LodLookAhead();var gpu=new Dictionary<ProceduralTile,LodTileMeshes>();var loaded=new HashSet<ChunkCoordinate>();const int View=10;double px=0,pz=0;var clock=Stopwatch.StartNew();var parts=new Dictionary<string,List<double>>();string[] names={"update","replan","masks","upload","queries","switch","picture"};foreach(var n in names)parts[n]=new List<double>();var masks=LodMasks.None;long replans=0;int most=0;bool measure=false;
  Action step=()=>
  {
   double now=clock.Elapsed.TotalSeconds;long x=(long)Math.Floor(px),z=(long)Math.Floor(pz),cx=CoordinateConverter.FloorDivide(x,16),cz=CoordinateConverter.FloorDivide(z,16);bool changed=loaded.RemoveWhere(c=>Math.Max(Math.Abs(c.X-cx),Math.Abs(c.Z-cz))>View)>0;int budget=3;for(int r=0;r<=View&&budget>0;r++)for(long dz=-r;dz<=r&&budget>0;dz++)for(long dx=-r;dx<=r&&budget>0;dx+=Math.Abs(dz)==r?1:2*r)if(loaded.Add(new ChunkCoordinate(cx+dx,cz+dz))){budget--;changed=true;}
   look.Update(px,pz,now,settings.Transition);s.Ahead(look.X,look.Z);s.SwitchReach=look.SwitchReach(View);double sum=0;var stale=new HashSet<ProceduralTile>();
   if(changed){var set=new HashSet<ChunkCoordinate>(loaded);long t0=Stopwatch.GetTimestamp();var next=new LodMasks(set,set,set,set);var differ=s.SetMasks(next);masks=next;double ms=Since(t0);sum+=ms;if(measure)parts["masks"].Add(ms);foreach(var c in differ)for(int level=0;level<8;level++){var k=new ProceduralTile(CoordinateConverter.FloorDivide(c.X,8<<level),CoordinateConverter.FloorDivide(c.Z,8<<level),level);LodTileMeshes m;if(gpu.TryGetValue(k,out m)&&m.Grid>0)stale.Add(k);}}
   long t=Stopwatch.GetTimestamp();s.Update(x,z,now,workers,1440,65,k=>true);foreach(var k in s.DrainRemoved())gpu.Remove(k);double u=Since(t);sum+=u;if(measure)parts[s.Stats.Replans!=replans?"replan":"update"].Add(u);replans=s.Stats.Replans;
   t=Stopwatch.GetTimestamp();int waiting=s.WaitingUploads,coarse=s.Coarse;coarse+=s.Coarse;double q=Since(t);sum+=q;if(measure){parts["queries"].Add(q);most=Math.Max(most,waiting);}
   t=Stopwatch.GetTimestamp();ProceduralTile key;LodTileMeshes mesh;int n=0;for(;n<settings.Uploads&&s.TryUpload(out key,out mesh);n++){gpu[key]=mesh;s.Uploaded(key);}double up=Since(t);sum+=up;if(measure&&n>0)parts["upload"].Add(up);
   if(stale.Count>0){t=Stopwatch.GetTimestamp();foreach(var k in stale){LodTileMeshes m;if(!gpu.TryGetValue(k,out m))continue;int g=m.Grid;var hidden=new bool[g*g];for(int i=0;i<hidden.Length;i++)hidden[i]=masks.Terrain.Contains(new ChunkCoordinate(k.OriginX/16+i%g,k.OriginZ/16+i/g));LodSwitch.Ground(m.Terrain,g,hidden);LodSwitch.Other(m.Water,hidden);LodSwitch.Other(m.Trees,hidden);LodSwitch.Other(m.Solids,hidden);}double w=Since(t);sum+=w;if(measure)parts["switch"].Add(w);}
   if(measure)parts["picture"].Add(sum);Thread.Sleep(Math.Max(1,16-(int)((clock.Elapsed.TotalSeconds-now)*1000)));
  };
  Action<string> report=name=>{Console.WriteLine("drive "+name+" workers "+workers+" tiles "+s.Tiles+"/"+s.Planned+" coarse "+s.Coarse+" most waiting "+most+" failed "+s.Stats.Failed);foreach(var n in names)Console.WriteLine("  "+n.PadRight(8)+Shape(parts[n]));foreach(var n in names)parts[n].Clear();most=0;};
  Action<double,double> drive=(speed,time)=>{double end=clock.Elapsed.TotalSeconds+time,at=clock.Elapsed.TotalSeconds;while(at<end){double now=clock.Elapsed.TotalSeconds;px+=speed*Math.Min(.1,now-at);at=now;step();}};
  double limit=double.Parse(Arg(a,"settle","25"));measure=true;double ground=-1;while(clock.Elapsed.TotalSeconds<limit&&!(s.Planned>0&&s.Coarse==0&&s.WaitingUploads==0)){step();if(ground<0&&gpu.Count>=s.Planned)ground=clock.Elapsed.TotalSeconds;}Console.WriteLine("start: everything visible after "+ground.ToString("F1")+" s, waited "+clock.Elapsed.TotalSeconds.ToString("F1")+" s");report("start");
  int gc=GC.CollectionCount(0);foreach(double v in new[]{16.0,30,60}){drive(v,seconds);report(v+" m/s");}drive(-60,seconds);report("turned round at 60 m/s");drive(0,2);report("hard stop");Console.WriteLine("collections "+(GC.CollectionCount(0)-gc));
  px+=60000;look.Reset();loaded.Clear();double jump=clock.Elapsed.TotalSeconds;drive(0,seconds);report("jump");s.Dispose();return 0;
 }
}
