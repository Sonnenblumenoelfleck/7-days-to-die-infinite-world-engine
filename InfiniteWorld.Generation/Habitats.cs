using System;using InfiniteWorld.Core;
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
