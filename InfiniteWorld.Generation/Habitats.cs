using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// How well a spot suits wild animals. The game decides that, when and which animal appears; IWE only picks the more natural of a few spots close
 /// to the one the game chose. Nothing is simulated away from players, and the result depends on the world and the spot only.
 /// </summary>
 public static class Habitats
 {
  /// <summary>0 = unsuitable (water, building ground, road, cliff), 1 = ideal.</summary>
  public static double Score(AdvancedWorldGenerator world,long x,long z)
  {
   var s=world.Terrain.Sample(x,z);double slope=0;foreach(int d in new[]{-6,6})slope=Math.Max(slope,Math.Max(Math.Abs(world.Terrain.Height(x+d,z)-s.Height),Math.Abs(world.Terrain.Height(x,z+d)-s.Height))/6);
   if(slope>.9||world.Hydrology!=null&&world.Hydrology.Sample(x,z).Wet)return 0;double score=.35+.25*Math.Max(0,Math.Min(1,s.Humidity))-.3*slope;
   if(world.Settlements!=null&&world.Settlements.Sample(x,z).Reserved||world.RegionalRoads!=null&&world.RegionalRoads.Sample(x,z).Weight>0)return 0;
   if(world.Hydrology!=null){bool near=false;foreach(int d in new[]{-48,48})near|=world.Hydrology.Sample(x+d,z).Wet||world.Hydrology.Sample(x,z+d).Wet;if(near)score+=.4;}
   return Math.Max(.05,Math.Min(1,score));
  }
  /// <summary>The best of the original spot and eight others around it. usable: loaded, allowed for spawning and not too close to a player.
  /// False if the original spot stays.</summary>
  public static bool Better(AdvancedWorldGenerator world,ref long x,ref long z,Func<long,long,bool> usable)
  {
   long ox=x,oz=z;double best=Score(world,x,z)+.1;bool moved=false;
   for(int i=0;i<8;i++){double a=i*Math.PI/4;int r=i%2==0?18:32;long cx=ox+(long)Math.Round(Math.Cos(a)*r),cz=oz+(long)Math.Round(Math.Sin(a)*r);if(!usable(cx,cz))continue;double score=Score(world,cx,cz);if(score>best){best=score;x=cx;z=cz;moved=true;}}
   return moved;
  }
 }
 /// <summary>
 /// Whether the plan of a place (settlements, roads, water) is in memory. Planning a new place takes seconds, for example after a restart when the game loads
 /// stored chunks without asking the generator. The game thread asks here first; a worker plans the place, one at a time, and the caller does without it meanwhile.
 /// </summary>
 public sealed class PlannedPlaces
 {
  public const int Cell=256;private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,long> known=new Dictionary<ChunkCoordinate,long>();private readonly Action<Action> run;private readonly Action<long,long> plan;private readonly Action<Exception> failed;private readonly long keepMs;private bool busy;
  /// <summary>keepMs: the planners forget old places, so a place must be planned again after this time.</summary>
  public PlannedPlaces(Action<long,long> plan,Action<Exception> failed,Action<Action> run=null,long keepMs=60000){this.plan=plan;this.failed=failed;this.run=run??(work=>System.Threading.ThreadPool.QueueUserWorkItem(_=>work()));this.keepMs=keepMs;}
  /// <summary>Never waits.</summary>
  public bool Ready(long x,long z,long nowMs)
  {
   var key=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,Cell),CoordinateConverter.FloorDivide(z,Cell));long since;
   lock(gate){if(known.TryGetValue(key,out since)&&nowMs-since<keepMs)return true;if(busy)return false;busy=true;if(known.Count>=256)known.Clear();}
   try{run(()=>{try{for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)plan(key.X*Cell+Cell/2+i*(Cell/2+48),key.Z*Cell+Cell/2+j*(Cell/2+48));lock(gate)known[key]=nowMs;}catch(Exception e)when(FaultPolicy.Handleable(e)){failed(e);}finally{lock(gate)busy=false;}});}
   catch{lock(gate)busy=false;throw;}
   return false;
  }
 }
 public enum SpawnVerdict{Fine,Raise,Refuse}
 /// <summary>Last check of a position before an entity enters the world.</summary>
 public static class SpawnGuard
 {
  /// <summary>solid: the feet are inside terrain. A cellar is not solid, therefore sleepers below the ground stay where they are.</summary>
  public static SpawnVerdict Check(double x,double y,double z,long reach,bool solid)
  {
   if(double.IsNaN(x)||double.IsNaN(y)||double.IsNaN(z)||double.IsInfinity(x)||double.IsInfinity(y)||double.IsInfinity(z)||Math.Abs(x)>reach||Math.Abs(z)>reach)return SpawnVerdict.Refuse;return solid||y<0?SpawnVerdict.Raise:SpawnVerdict.Fine;
  }
 }
}
