using System;using System.Linq;using InfiniteWorld.Generation;
static class Preview5Tests
{
 public static int Run(){int checks=0;Action<bool,string> check=(v,m)=>{checks++;if(!v)throw new Exception("PP5: "+m);};
  var terrain=new CoherentTerrainProvider(new CoherentProfile(414141));var source=new AdvancedWorldGenerator(terrain,true,100);var other=new AdvancedWorldGenerator(terrain,true,100);
  check(VanillaPrefabCatalog.Entries.Length>=2000,"full mapped catalog/four rotations");foreach(var group in VanillaPrefabCatalog.Entries.GroupBy(p=>p.Name))check(group.Select(p=>p.Rotation).Distinct().Count()==4,"all horizontal orientations audited");
  for(int z=-3;z<=2;z++)for(int x=-3;x<=2;x++)foreach(bool north in new[]{false,true}){
   var p=source.RegionalRoads.Edge(x,z,north);var q=other.RegionalRoads.Edge(x,z,north);var a=source.Settlements.Plan(x,z);var b=source.Settlements.Plan(x+(north?0:1),z+(north?1:0));
   check(p.X[0]==a.X&&p.Z[0]==a.Z&&p.X.Last()==b.X&&p.Z.Last()==b.Z,"canonical graph connects actual nodes");check(p.X.SequenceEqual(q.X)&&p.Z.SequenceEqual(q.Z)&&p.Y.SequenceEqual(q.Y),"route independent of cache/load order");check(p.MaximumGrade<=.091,"planned grade bound");
   for(int i=1;i<p.X.Length;i++){double dx=p.X[i]-p.X[i-1],dz=p.Z[i]-p.Z[i-1],length=Math.Sqrt(dx*dx+dz*dz);check(Math.Abs(source.Sample(p.X[i],p.Z[i]).Height-source.Sample(p.X[i-1],p.Z[i-1]).Height)/Math.Max(1,length)<=.12,"final native/LOD deck respects grade after intersections and city blending");}
   for(int i=1;i<p.X.Length;i+=17){var sample=source.RegionalRoads.Sample(p.X[i],p.Z[i]);check(sample.Asphalt&&sample.Weight==1,"route center has continuous physical reservation");check(source.Column(p.X[i],p.Z[i]).Surface==GroundMaterial.Asphalt,"final native column uses physical asphalt at route center");}
  }
  var actualOrientations=new System.Collections.Generic.HashSet<string>();for(int cz=-3;cz<=3;cz++)for(int cx=-3;cx<=3;cx++)foreach(var lot in source.Settlements.Plan(cx,cz).Lots.Where(l=>l.Occupied)){var prefab=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);actualOrientations.Add(prefab.Name+":"+prefab.Rotation);}check(actualOrientations.Count>100,"actual regional zoning selects diverse original assets");
  var sparse=new RegionalWorldSettings("100,0,0,0",0,0,0,0);var encoded=AdvancedWorldProfile.Canonical(terrain.Profile,true,100,sparse);check(RegionalWorldSettings.FromProfile(encoded).Canonical==sparse.Canonical,"all regional parameters survive persisted profile");check(AdvancedWorldProfile.Fingerprint(terrain.Profile,true,100,sparse)!=AdvancedWorldProfile.Fingerprint(terrain.Profile,true,100),"settings participate in generation fingerprint");var empty=new AdvancedWorldGenerator(terrain,true,100,sparse);for(int cz=-2;cz<=2;cz++)for(int cx=-2;cx<=2;cx++){var city=empty.Settlements.Plan(cx,cz);check(city.Kind==SettlementKind.Hamlet&&city.Lots.All(l=>!l.Occupied),"size distribution and urban density control actual plans");check(!empty.Infrastructure.Segment(cx,cz).HasHut,"wilderness density controls actual rural sites");}
  int[] coordinates={-12000,-10001,-10000,-9999,-8000,0,8000,9999,10000,10001,12000};
  foreach(int x in coordinates)foreach(int z in coordinates){var a=source.Column(x,z);var b=other.Column(x,z);check(a.Height==b.Height&&a.Surface==b.Surface&&a.Biome==b.Biome,"threshold/quadrant data determinism (not pixels)");}
  Console.WriteLine("PASS PP5 mapped catalog/regional graph/threshold data: "+checks+" checks; pixelRenderingTested=false drivingTested=false");return checks;
 }
}
