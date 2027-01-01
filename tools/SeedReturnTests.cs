// Which seed belongs to which growing block, without the game. The names are those of V3.4; the real blocks are checked by the probe "seeds".
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;
static class SeedReturnTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+what);}}
 static PlantStage S(string name,string next,string drop=null,bool harvest=false,bool placeable=false,string tag=null){return new PlantStage(name,next,drop,harvest,placeable,tag);}
 static string Of(Dictionary<string,string> m,string n){string s;return m.TryGetValue(n,out s)?s:"-";}
 static int Main()
 {
  var list=new List<PlantStage>();foreach(string c in new[]{"Corn","Potato","Coffee","Cotton","Mushroom","Yucca","Aloe","Blueberry","Goldenrod","Chrysanthemum","Hop","Pumpkin","GraceCorn"}){list.Add(S("planted"+c+"1","planted"+c+"2","planted"+c+"1",false,true));list.Add(S("planted"+c+"2","planted"+c+"3HarvestPlayer","planted"+c+"1"));}
  list.AddRange(new[]{S("plantedSnowberry1","plantedSnowberry2","plantedSnowberry1"),S("plantedSnowberry2","plantedSnowberry3Harvest","plantedSnowberry1"),
   S("treePlantedOak1m","treePlantedOak08m","treePlantedOak1m",false,true),S("treePlantedOak08m","treePlantedOak16m","treePlantedOak1m",true,true),
   // The game names the seed of another tree here.
   S("treePlantedWinterPine1m","treePlantedWinterPine6m","treePlantedMountainPine1m",false,true),S("treePlantedWinterPine6m","treePlantedWinterPine13m","treePlantedWinterPine1m",true,true),
   S("mushroomBiome1","mushroomBiome2","plantedMushroom1"),S("mushroomBiome3","mushroomBiome4","plantedMushroom1"),S("plantedtreeGrassSeed1","helper",null,true,true),S("cropsGrowingMaster","cropsHarvestableMaster"),S("end","air","end",false,true)});
  var m=SeedReturn.Map(list);foreach(string c in new[]{"Corn","Potato","Coffee","Cotton","Mushroom","Yucca","Aloe","Blueberry","Goldenrod","Chrysanthemum","Hop","Pumpkin","GraceCorn","Snowberry"})foreach(int n in new[]{1,2})Check(Of(m,"planted"+c+n)=="planted"+c+"1",c+n+" "+Of(m,"planted"+c+n));
  Check(Of(m,"plantedCorn3HarvestPlayer")=="-","ripe plants stay with the game");Check(Of(m,"treePlantedOak1m")=="treePlantedOak1m"&&Of(m,"treePlantedOak08m")=="-","trees with wood stay with the game");Check(Of(m,"treePlantedWinterPine1m")=="treePlantedWinterPine1m","exactly what was planted");
  foreach(string wild in new[]{"mushroomBiome1","mushroomBiome3","plantedtreeGrassSeed1","cropsGrowingMaster","end","stone"})Check(Of(m,wild)=="-","left to the game "+wild);
  // Order of the blocks does not matter; a later plant needs nothing but its stages, or one property.
  var turned=SeedReturn.Map(Enumerable.Reverse(list));Check(turned.Count==m.Count&&m.All(k=>turned[k.Key]==k.Value),"order");
  var own=SeedReturn.Map(new[]{S("IWE_rice1","IWE_rice2","IWE_rice1",false,true),S("IWE_rice2","IWE_rice3","IWE_rice1"),S("IWE_rice3","IWE_riceRipe","IWE_rice1"),S("vine1","vine2",null,false,false,"IWE_vineSeed"),S("vine2","vineRipe"),S("odd1","odd2","odd1",false,true,"none"),S("odd2","odd3","odd1")});
  Check(Of(own,"IWE_rice3")=="IWE_rice1"&&Of(own,"vine1")=="IWE_vineSeed"&&Of(own,"vine2")=="IWE_vineSeed"&&Of(own,"odd1")=="-"&&Of(own,"odd2")=="-","own plants");
  Check(SeedReturn.Map(new[]{S("a","b","a",false,true),S("b","a","a",false,true),S("self","self","self",false,true),S("r","a","r",false,true)}).Count>=2,"rings end");Check(SeedReturn.Map(new PlantStage[0]).Count==0&&SeedReturn.Map(new[]{S(null,"x"),S("x",null),S("","")}).Count==0,"empty");
  Console.WriteLine((failures==0?"PASS":"FAIL")+" seed return checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
