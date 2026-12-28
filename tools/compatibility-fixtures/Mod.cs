// TEST FIXTURE. Compiled once against the reference fixture and then used unchanged with every other one.
using System;using System.Collections.Generic;
namespace Fixture
{
 public sealed class Package:FixturePackage{public static int Calls;public override void Process(){Calls++;}}
 public sealed class Entry:IFixtureMod{public int Init(){return Generation.Run();}}
 public static class Generation
 {
  public static int Run(){var c=new FixtureChunk{Z=2};c.SetX(1);int total=0;new FixtureTerrain().Decorate(c,new List<int>{1,2},ref total);return total+c.X;}
  public static float Height(){return new FixtureTerrain().Raw(1,2);}
 }
 public static class WorldAccess{public static int Run(){FixtureWorldBase w=new FixtureWorld();IFixtureArea<int> a=new FixtureArea<int>();return w.GetEntity(2)+w.Count()+a.Config+FixtureProvider.Pick(1,2);}}
 public static class Persistence{public static int Run(){return new FixtureStore().Save(new FixtureChunk()).Length;}public static string Preference(){return FixtureStore.Get(FixturePreference.Name);}}
 public static class Map{public static int Run(){new FixtureMap().Open();return 1;}}
}
