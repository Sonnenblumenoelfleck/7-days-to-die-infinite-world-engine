using System;
using System.Linq;
using System.Threading.Tasks;
using InfiniteWorld.Generation;

static class DecorationPlanningTests
{
 static int checks;
 static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
 static string Signature(PlannedDecoration[] plan){return string.Join("|",plan.OrderBy(p=>p.Id).Select(p=>p.Id+"/"+p.BlockName+"/"+p.X+"/"+p.Y+"/"+p.Z).ToArray());}
 public static int Run()
 {
  var generator=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141)));
  var planner=new IweDecorationPlanner(generator);int total=0;var seen=new bool[4];var canopy=new bool[4];
  foreach(long origin in new[]{-8200L,-2072,-24,2024,8184,1L<<40})foreach(DecorationLayer layer in Enum.GetValues(typeof(DecorationLayer))){
   var all=planner.Plan(origin,origin,96,96,layer);
   // Deliberately partition through placement cells, in reverse generation order.
   var parts=planner.Plan(origin+37,origin+51,59,45,layer)
    .Concat(planner.Plan(origin,origin+51,37,45,layer))
    .Concat(planner.Plan(origin+37,origin,59,51,layer))
    .Concat(planner.Plan(origin,origin,37,51,layer)).ToArray();
   Check(Signature(all)==Signature(parts),"decoration query boundary/order");
   Check(all.Select(p=>p.Id).Distinct().Count()==all.Length,"unique global anchor identity");
   string expected=Signature(all);
   Parallel.For(0,4,i=>{if(Signature(planner.Plan(origin,origin,96,96,layer))!=expected)throw new Exception("parallel decoration determinism");});checks++;
   for(int i=0;i<all.Length;i++){
    var a=all[i];total++;seen[(int)a.Biome]=true;if(layer==DecorationLayer.Canopy)canopy[(int)a.Biome]=true;
    Check(a.X>=origin&&a.X<origin+96&&a.Z>=origin&&a.Z<origin+96,"half-open anchor ownership");
    var column=generator.Column(a.X,a.Z);
    Check(a.Y==column.Height+1&&a.Biome==column.Biome,"decoration authoritative terrain support");
    for(int j=0;j<i;j++){decimal dx=(decimal)a.X-all[j].X,dz=(decimal)a.Z-all[j].Z;int spacing=layer==DecorationLayer.Canopy?12:2;Check(dx*dx+dz*dz>=spacing*spacing,"cross-cell hard-core spacing");}
   }
  }
  // Deterministically search distant regions for each biome, including cacti.
  for(int z=-8192;z<=8192&&(!seen.All(v=>v)||!canopy.All(v=>v));z+=512)for(int x=-8192;x<=8192;x+=512)
  {foreach(var item in planner.Plan(x,z,96,96,DecorationLayer.Ground))seen[(int)item.Biome]=true;
   foreach(var item in planner.Plan(x,z,96,96,DecorationLayer.Canopy))canopy[(int)item.Biome]=true;}
  Check(canopy.All(v=>v),"distant canopy/cactus anchors in all biomes");
  Check(total>100&&seen.All(v=>v),"global vegetation planning/all biomes");
  Console.WriteLine("PASS M8B anchor planning: "+checks+" checks; nativePlacementTested=false");
  return checks;
 }
}
