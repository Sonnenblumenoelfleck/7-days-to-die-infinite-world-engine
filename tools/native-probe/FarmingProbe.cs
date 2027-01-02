// Development only, see ProbeRunner.cs. Farming and greenhouses with real blocks, plants, chunks and the real power network.
// Time is shortened: the clock of the game and the world time are moved on together. Without a player the game neither runs scheduled blocks nor
// power, so this probe calls these two functions of the game itself. Reported as "drivenByProbe".
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static BlockValue Named(string n){var b=Block.GetBlockByName(n,false);Require(b!=null,"no block "+n);return b.ToBlockValue();}
/// <summary>A planted block of any stage, also the ripe one, which is no longer a growing plant for the game.</summary>
 private static bool Planted(Vector3i p){string n=NameAt(p);return n.StartsWith("planted",StringComparison.Ordinal)||n.StartsWith("IWE_planted",StringComparison.Ordinal);}
 private static string NameAt(Vector3i p){return World.GetBlock(p).Block.GetBlockName();}
 private static void Put(Vector3i at,BlockValue v){World.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(at),v,v.isair?MarchingCubes.DensityAir:v.Block.shape.IsTerrain()?MarchingCubes.DensityTerrain:MarchingCubes.DensityAir)});}
 private double farmMs;private int farmTicks;
 private void Pump()
 {
  var t=Stopwatch.StartNew();var wbt=World.GetWBT();var random=World.GetGameRandom();int before,rounds=0;do{before=Overdue();if(before==0)break;wbt.tickScheduled(random);farmTicks++;}while(Overdue()<before&&++rounds<400);farmMs+=t.Elapsed.TotalMilliseconds;
  for(int i=0;i<PowerManager.Instance.PowerSources.Count;i++)PowerManager.Instance.PowerSources[i].Update();
 }
 private static int Overdue(){var l=World.GetWBT().scheduledTicksSorted;ulong now=GameTimer.Instance.ticks;int n=0;for(;n<l.Count&&n<101;n++)if(((WorldBlockTickerEntry)l.GetKey(n)).scheduledTime>now)break;return n;}
 /// <summary>Moves on by ticks of the game, in steps the seasons accept as running time. 72,000 ticks are one day.</summary>
 private IEnumerator Pass(double days,int step=3000,double wait=.03)
 {
  long left=(long)(days*72000);while(left>0){int n=(int)Math.Min(step,left);left-=n;GameTimer.Instance.ticks+=(ulong)n;World.SetTime(World.worldTime+(ulong)(n/3));Seasons.Server.Advance(World.worldTime);for(int i=0;i<12;i++)Seasons.Farm.Update(GameTimer.Instance.ticks,World.worldTime);Pump();yield return wait;}
 }
 /// <summary>Goes to a day of a season, if needed into the next year.</summary>
 private IEnumerator Until(Season want,double day=.5)
 {
  double target=((int)want*.25)*28+day;double now=Seasons.Server.Record.Progress*28,go=target-now;if(go<0)go+=28;yield return Pass(go,30000,.01);Require(Seasons.Server.Record.Season==want&&Seasons.Server.Record.CycleDays==28,"not in "+want+" but "+Seasons.Server.Record.Season);
 }
 private static bool Here(SeasonBiome want,int x,int z){var d=World.ChunkCache.ChunkProvider.GetBiomeProvider().GetBiomeAt(x,z);SeasonBiome b;return d!=null&&NativeWeather.Biome(d.m_BiomeType,out b)&&b==want;}
 /// <summary>skip: leaves out the nearest places, so that what one probe keeps for the next start is not built over by another.</summary>
 private static bool Find(SeasonBiome want,out Vector3i at,int skip=0)
 {
  var passed=new HashSet<string>();for(int r=0;r<=12288;r+=192)for(int k=-r;k<=r;k+=192)foreach(var p in new[]{new Vector3i(k,0,-r),new Vector3i(k,0,r),new Vector3i(-r,0,k),new Vector3i(r,0,k)}){int x=p.x+8,z=p.z+8;if(new[]{0,40,-40}.All(a=>Here(want,x+a,z)&&Here(want,x,z+a))){if(!Source.Hydrology.Sample(x,z).Wet&&!Source.Hydrology.Sample(x+8,z+8).Wet){if(!passed.Add(x+","+z)||passed.Count<=skip)continue;at=new Vector3i(x,0,z);return true;}}}at=default(Vector3i);return false;
 }
 /// <summary>Farm plots on stone down to the ground, above everything that stands here, because the game lets floating blocks fall. Returns the height of the plants.</summary>
 private IEnumerator Ground(Vector3i c,int radius)
 {
  int y=0;for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++)y=Math.Max(y,World.GetHeight(c.x+x,c.z+z));y+=2;var plot=Named("farmPlotBlockPlayer");var stone=Named("cobblestoneShapes:cube");
  for(int z=-radius;z<=radius;z++){var list=new List<BlockChangeInfo>();for(int x=-radius;x<=radius;x++){int low=World.GetTerrainHeight(c.x+x,c.z+z)+1;for(int h=low;h<=y;h++)list.Add(new BlockChangeInfo(new BlockValueRef(new Vector3i(c.x+x,h,c.z+z)),h==y?plot:stone,MarchingCubes.DensityAir));}World.SetBlocksRPC(list);yield return .01;}fieldY=y+1;
 }
 private int fieldY;
 private static void House(Vector3i floor,int inner,int height,BlockValue wall,BlockValue roof)
 {
  var list=new List<BlockChangeInfo>();int r=inner/2+1;for(int y=0;y<=height;y++)for(int z=-r;z<=r;z++)for(int x=-r;x<=r;x++){bool side=Math.Abs(x)==r||Math.Abs(z)==r,top=y==height;if(side||top)list.Add(new BlockChangeInfo(new BlockValueRef(floor+new Vector3i(x,y,z)),top?roof:wall,MarchingCubes.DensityAir));}World.SetBlocksRPC(list);
 }
 private static FarmAnswer Look(Vector3i p){var a=Seasons.AskFarm(p.x,p.y,p.z);Require(a.HasValue,"no answer for "+p);return a.Value;}
 private static string Say(FarmAnswer a){return string.Format(CultureInfo.InvariantCulture,"{0:F2}/{1}/{2:F1}C out{3:F1}C {4} grown{5:F2} damage{6:F2}",a.Growth.Factor,a.Growth.Cause,a.Inside,a.Outside,a.Room,a.Grown,a.Damage);}
 private static void Rules(FarmRules r){Seasons.Farm.Configure(r,Seasons.Farm.Rules.Revision);}
 private string FarmMemory{get{return Path.Combine(root,"native-farming-probe.txt");}}
 /// <summary>Seasons and rules on, spring.</summary>
 private IEnumerator FarmReady()
 {
  Require(NativeFarming.Installed,"farming not connected");var season=Seasons.Server;Require(season!=null&&Seasons.Farm!=null,"no farming module");data["drivenByProbe"]="scheduled blocks, power sources, clock";data["plantsAtStart"]=Seasons.Farm.Plants;
  foreach(string n in new[]{"IWE_greenhouseHeater","IWE_greenhouseCooler","IWE_greenhouseFan"}){var b=Named(n).Block;Require(b is BlockPowered&&b.GetLocalizedBlockName()!=n,"device "+n+" "+b.GetType().Name+" "+b.GetLocalizedBlockName());Require(CraftingManager.GetRecipe(n)!=null,"no recipe for "+n);}
  if(!season.Active||season.Record.CycleDays!=28)season.Configure(true,28,season.Record.Revision,World.worldTime);if(!Seasons.Farm.Rules.Enabled||Seasons.Farm.Rules.Water&&!File.Exists(WaterMemory))Rules(new FarmRules(true));Require(Seasons.Farm.Active,"farming not active");
  // Weather that another probe has left running would act on this one, unless it waits for its own check after the restart.
  if(Extreme!=null&&!File.Exists(ExtremeMemory))foreach(var k in ExtremeType.Kinds){if(Extreme.Record.Rules[(int)k]!=null&&Extreme.Record.Rules[(int)k].Enabled)Extreme.Configure(k,Usual(k),Extreme.Record.Revision);if(Extreme.Record.Running.Any(e=>e.Kind==k))Extreme.EndNow(k);}yield return Until(Season.Spring,2);
 }
 private void FarmResult(){data["surveys"]=Seasons.Farm.Surveys;data["looks"]=Seasons.Farm.Looks;data["stages"]=Seasons.Farm.Stages;data["fault"]=Seasons.Farm.Problem??"none";Require(!Seasons.Farm.Faulted,"farming switched itself off: "+Seasons.Farm.Problem);}
 /// <summary>The same plants in every biome, in spring.</summary>
 private IEnumerator FarmBiomes()
 {
  yield return FarmReady();
  string shown="";
  foreach(SeasonBiome biome in new[]{SeasonBiome.Forest,SeasonBiome.Desert,SeasonBiome.Burnt,SeasonBiome.Wasteland,SeasonBiome.Snow})
  {
   Vector3i c;if(!Find(biome,out c)){shown+=biome+":not in reach; ";Require(biome!=SeasonBiome.Forest&&biome!=SeasonBiome.Snow,"no "+biome);continue;}yield return Go(c.x,c.z,3);yield return Light(new Vector3(c.x,60,c.z),1);yield return Ground(c,5);int y=fieldY;yield return 1.0;yield return Light(new Vector3(c.x,60,c.z),1);
   var names=new[]{"plantedCorn1","plantedMushroom1","IWE_plantedCactus1","plantedAloe1","plantedYucca1","plantedPotato1"};var places=names.Select((n,i)=>new Vector3i(c.x-3+i%3*3,y,c.z+i/3*3)).ToArray();for(int i=0;i<6;i++)Put(places[i],Named(names[i]));yield return .2;for(int i=0;i<6;i++)Require(NameAt(places[i])==names[i],names[i]+" not planted in "+biome+": "+NameAt(places[i]));
   int known=Seasons.Farm.Plants;Require(known>=6,"plants not under the rules: "+known);yield return Pass(.5);string before=string.Join(" ",places.Select(p=>Say(Look(p))).ToArray());yield return Pass(3.5);
   string result=string.Join(",",places.Select(p=>NameAt(p)).ToArray());shown+=biome+":"+result+" ["+before+"]; ";data["biomes"]=shown;
   Func<int,bool> grew=i=>NameAt(places[i])!=names[i],there=i=>Planted(places[i]);for(int i=0;i<6;i++)Require(there(i),"plant removed in "+biome+": "+NameAt(places[i]));
   Require(grew(0)==(biome==SeasonBiome.Forest),"corn in "+biome+": "+NameAt(places[0]));Require(grew(1)==(biome==SeasonBiome.Forest||biome==SeasonBiome.Burnt||biome==SeasonBiome.Wasteland),"mushroom in "+biome+": "+NameAt(places[1]));if(biome!=SeasonBiome.Forest){for(int i=2;i<4;i++)Require(grew(i)==(biome==SeasonBiome.Desert),names[i]+" in "+biome+": "+NameAt(places[i]));for(int i=4;i<6;i++)Require(!grew(i),names[i]+" in "+biome+": "+NameAt(places[i]));}
   if(Seasons.Server.Record.Season!=Season.Spring)yield return Until(Season.Spring,1);
  }
  FarmResult();
 }
 private Vector3i plant,heater,generator;
 /// <summary>Snow country: without power no growth, with power growth, with a hole none, closed again growth.</summary>
 private IEnumerator FarmHouse()
 {
  if(File.Exists(FarmMemory+".house")){yield return HouseAfterRestart();yield break;}
  yield return FarmReady();Vector3i c;Require(Find(SeasonBiome.Snow,out c,1),"no snow country");yield return Go(c.x,c.z,3);yield return Light(new Vector3(c.x,60,c.z),1);yield return Ground(c,6);int y=fieldY;yield return .5;var wall=Named("cobblestoneShapes:cube");var glass=Named("glassBulletproofBlock");House(new Vector3i(c.x,y,c.z),5,4,wall,glass);
  plant=new Vector3i(c.x,y,c.z);heater=new Vector3i(c.x+2,y,c.z+2);generator=new Vector3i(c.x+5,y,c.z+5);Put(plant,Named("plantedPotato1"));Put(heater,Named("IWE_greenhouseHeater"));Put(generator,Named("generatorbank"));yield return .5;yield return Light(new Vector3(c.x,60,c.z),1);
  data["lightInHouse"]=(int)World.ChunkCache.GetLight(plant+Vector3i.up,Chunk.LIGHT_TYPE.SUN);yield return Pass(.5);var cold=Look(plant);data["houseNoPower"]=Say(cold);Require(cold.Room==RoomState.Closed,"house not closed: "+cold.Room+" open at "+(cold.Opening.HasValue?(cold.Opening.Value.X-c.x)+","+(cold.Opening.Value.Y-y)+","+(cold.Opening.Value.Z-c.z):"-")+" cells "+cold.Cells);Require(cold.Power.Heaters==1&&cold.Power.HeatersOn==0,"heater not found or already running: "+cold.Power.Heaters+"/"+cold.Power.HeatersOn);Require(cold.Growth.Cause==GrowthCause.NoPower||cold.Growth.Cause==GrowthCause.Cold,"cause without power "+cold.Growth.Cause);yield return Pass(2);Require(NameAt(plant)=="plantedPotato1","grew without power");
  Power(true);yield return Pass(.5);var warm=Look(plant);data["housePowered"]=Say(warm)+" cells "+warm.Cells+" heaters "+warm.Power.HeatersOn+"/"+warm.Power.Heaters;Require(warm.Power.HeatersOn==1,"heater has no power");Require(warm.Inside>cold.Inside+5&&warm.Growth.Factor>.3,"house stays cold: "+Say(warm));yield return Pass(2.5);data["afterPower"]=NameAt(plant);Require(NameAt(plant)!="plantedPotato1"&&Planted(plant),"no growth in the heated house: "+NameAt(plant)+" "+Say(Look(plant)));
  // Most of one wall gone: the heat leaves, the plant stays.
  Put(plant,BlockValue.Air);yield return .1;Put(plant,Named("plantedPotato1"));yield return Pass(.1);
  for(int dy=0;dy<4;dy++)for(int dz=-2;dz<=2;dz++)Put(new Vector3i(c.x-3,y+dy,c.z+dz),BlockValue.Air);Look(plant);yield return Pass(.15);Look(plant);yield return Pass(.03);var open=Look(plant);data["houseOpen"]=Say(open);Require(open.Room==RoomState.Open||open.Room==RoomState.Leaking,"hole not noticed: "+open.Room);Require(open.Growth.Factor<warm.Growth.Factor,"hole without effect: "+Say(open));string stage=NameAt(plant);
  for(int dy=0;dy<4;dy++)for(int dz=-2;dz<=2;dz++)Put(new Vector3i(c.x-3,y+dy,c.z+dz),wall);Look(plant);yield return Pass(.1);Look(plant);yield return Pass(.4);var again=Look(plant);data["houseClosedAgain"]=Say(again);Require(again.Room==RoomState.Closed&&again.Growth.Factor>.3,"not warm again: "+Say(again));
  Power(false);yield return Pass(.6);var off=Look(plant);data["houseOff"]=Say(off);Require(off.Power.HeatersOn==0&&off.Inside<again.Inside-3,"still warm without power: "+Say(off));Power(true);yield return Pass(.2);File.WriteAllText(FarmMemory+".house",string.Join(",",new[]{plant,heater,generator}.SelectMany(p=>new[]{p.x,p.y,p.z}).Select(v=>v.ToString(CultureInfo.InvariantCulture)).ToArray())+"\n"+NameAt(plant)+"\n"+Seasons.Farm.Rules.Revision+"\n"+Seasons.Server.Record.CycleDays);FarmResult();
 }
 private void Power(bool on)
 {
  var g=PowerManager.Instance.GetPowerItemByWorldPos(generator) as PowerGenerator;var h=PowerManager.Instance.GetPowerItemByWorldPos(heater);
  // In the game this happens when a player draws the wire.
  if(h==null){var te=new NetPackageWireActions().GetPoweredTileEntity(World,heater);Require(te!=null,"heater has no electric part");te.CreatePowerItemForTileEntity((ushort)World.GetBlock(heater).type);te.SetModified();te.PowerItem.AddTileEntity(te);h=PowerManager.Instance.GetPowerItemByWorldPos(heater);}Require(g!=null&&h!=null,"power items missing: "+(g!=null)+" "+(h!=null));if(on){if(h.Parent!=g)PowerManager.Instance.SetParent(h,g);g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(i=>new ItemStack(ItemClass.GetItem("smallEngine"),1)).ToArray());g.RefreshPowerStats();g.CurrentFuel=g.MaxFuel;}g.IsOn=on;
  // The network moves on once per call; two calls carry a change to the heater.
  for(int i=0;i<4;i++)g.Update();data["generator"]="on="+g.IsOn+" output="+g.MaxOutput+" power="+g.CurrentPower+" fuel="+g.CurrentFuel;
 }
 private IEnumerator FarmYear()
 {
  yield return FarmReady();Vector3i c;Require(Find(SeasonBiome.Forest,out c),"no forest");yield return Go(c.x,c.z,3);yield return Light(new Vector3(c.x,60,c.z),1);yield return Ground(c,5);int y=fieldY;yield return .5;var corn=new Vector3i(c.x-3,y,c.z+3);Put(corn,Named("plantedCorn1"));yield return .2;data["light"]=(int)World.ChunkCache.GetLight(corn+Vector3i.up,Chunk.LIGHT_TYPE.SUN);yield return Pass(2,6000);data["year2"]=NameAt(corn)+" "+Say(Look(corn))+" light "+(int)World.ChunkCache.GetLight(corn+Vector3i.up,Chunk.LIGHT_TYPE.SUN)+" scheduled "+World.GetWBT().GetCount();yield return Until(Season.Summer,2);data["yearSummer"]=NameAt(corn)+" "+Say(Look(corn));yield return Until(Season.Autumn,6.3);string inAutumn=NameAt(corn);Put(corn,BlockValue.Air);yield return .1;/* A potato lives through an ordinary winter in the open; corn beside it does not, see docs/SEASONS_FARMING.md. */Put(corn,Named("plantedPotato1"));var tender=corn+new Vector3i(2,0,0);Put(tender,BlockValue.Air);yield return .1;Put(tender,Named("plantedCorn1"));yield return .1;yield return Until(Season.Winter,1);string start=NameAt(corn);var a=Look(corn);yield return Pass(5,6000);
  data["winter"]="sown in summer: "+inAutumn+", in winter "+start+" > "+NameAt(corn)+" "+Say(a)+" damage "+Look(corn).Damage.ToString("F2",CultureInfo.InvariantCulture);Require(NameAt(corn)==start&&start=="plantedPotato1","winter growth");Require(a.Growth.Factor==0&&(a.Growth.Cause==GrowthCause.Winter||a.Growth.Cause==GrowthCause.Frost),"cause in winter "+a.Growth.Cause);
  string spring="";foreach(int day in new[]{2,4,5,6}){yield return Until(Season.Spring,day);var p=Seasons.Farm.Ledger.FirstOrDefault(q=>q.X==corn.x&&q.Y==corn.y&&q.Z==corn.z);spring+=day+": "+NameAt(corn)+" "+Say(Look(corn))+(p==null?" unknown":" last "+p.Last.Cause+" behind "+(GameTimer.Instance.ticks-p.Tick))+"; ";data["springAfter"]=spring;}data["cornInSpring"]=NameAt(tender)+" "+Say(Look(tender));Require(NameAt(tender)=="plantedCorn1"&&Look(tender).Growth.Cause==GrowthCause.Dead,"corn after a winter in the open: "+data["cornInSpring"]);Require(NameAt(corn)!="plantedPotato1"&&Planted(corn),"no growth after winter: "+NameAt(corn)+" "+Say(Look(corn)));
  // Rules off: the schedule of the game. On again: back under the rules.
  Put(corn,BlockValue.Air);yield return .1;Put(corn,Named("plantedCorn1"));yield return Until(Season.Winter,.5);Put(corn,BlockValue.Air);yield return .1;Put(corn,Named("plantedCorn1"));yield return Pass(.5);Rules(new FarmRules(false));yield return Pass(1.5);data["winterRulesOff"]=NameAt(corn);Require(NameAt(corn)!="plantedCorn1","vanilla growth did not come back");string off=NameAt(corn);Rules(new FarmRules(true));yield return Pass(2);Require(NameAt(corn)==off,"grew in winter after switching on again: "+NameAt(corn));
  FarmResult();
 }
 /// <summary>Many plants in one place: what one server tick costs with them.</summary>
 private IEnumerator FarmMany()
 {
  if(File.Exists(FarmMemory+".field")){yield return FieldAfterRestart();yield break;}
  yield return FarmReady();Vector3i c;Require(Find(SeasonBiome.Forest,out c,1),"no forest");yield return Go(c.x,c.z,3);const int r=22;yield return Ground(c,r);int y=fieldY-1;var potato=Named("plantedPotato1");int n=0;
  var plantMs=Stopwatch.StartNew();plantMs.Stop();for(int z=-r;z<=r;z++){var l=new List<BlockChangeInfo>();for(int x=-r;x<=r;x++){l.Add(new BlockChangeInfo(new BlockValueRef(new Vector3i(c.x+x,y+1,c.z+z)),potato,MarchingCubes.DensityAir));n++;}plantMs.Start();World.SetBlocksRPC(l);plantMs.Stop();yield return .01;}
  yield return Light(new Vector3(c.x,60,c.z),2);long looks=Seasons.Farm.Looks;farmMs=0;farmTicks=0;int plants=Seasons.Farm.Plants;yield return Pass(1,300,.005);double with=farmMs;long did=Seasons.Farm.Looks-looks;yield return Pass(3.5,3000,.005);int grown=0,lost=0;for(int z=-r;z<=r;z++)for(int x=-r;x<=r;x++){var at=new Vector3i(c.x+x,y+1,c.z+z);if(!Planted(at))lost++;else if(NameAt(at)!="plantedPotato1")grown++;}
  data["field"]=string.Format(CultureInfo.InvariantCulture,"{0} plants sown in {1:F0} ms, {2} known, one day {3} looks {4:F0} ms = {5:F1} us each, {6} grown, {7} lost",n,plantMs.Elapsed.TotalMilliseconds,plants,did,with,did==0?0:with*1000/did,grown,lost);Require(lost==0,lost+" plants lost");Require(grown>n*.9,"only "+grown+" of "+n+" grown");
  File.WriteAllText(FarmMemory+".field",c.x+","+(y+1)+","+c.z+"\n"+Seasons.Farm.Plants);FarmResult();
 }
private IEnumerator HouseAfterRestart()
 {
  var l=File.ReadAllLines(FarmMemory+".house");var v=l[0].Split(',').Select(s=>int.Parse(s,CultureInfo.InvariantCulture)).ToArray();plant=new Vector3i(v[0],v[1],v[2]);heater=new Vector3i(v[3],v[4],v[5]);generator=new Vector3i(v[6],v[7],v[8]);var f=Seasons.Farm;Require(f.Active&&f.Rules.Revision>=long.Parse(l[2])&&f.Rules.ForestOnly&&f.Rules.WinterRest,"rules lost by the restart");Require(Seasons.Server.Record.CycleDays==int.Parse(l[3]),"year length lost");data["plantsAtStart"]=f.Plants;
  yield return Go(plant.x,plant.z,3);yield return Light(new Vector3(plant.x,60,plant.z),1);Require(Planted(plant),"plant lost: "+NameAt(plant));Require(NameAt(heater)=="IWE_greenhouseHeater","heater lost: "+NameAt(heater));data["plant"]=l[1]+" > "+NameAt(plant);var h=PowerManager.Instance.GetPowerItemByWorldPos(heater);Require(h!=null&&h.Parent!=null,"wire lost");
  // Days of other probes ripened it in the warm house; a ripe plant no longer grows, so the house gets a new one.
  if(NameAt(plant)!=l[1]){Require(NameAt(plant).StartsWith("plantedPotato"),"other plant: "+NameAt(plant));Put(plant,BlockValue.Air);yield return .1;Put(plant,Named("plantedPotato1"));yield return .2;}
  yield return Pass(.5);var a=Look(plant);data["house"]=Say(a)+" heaters "+a.Power.HeatersOn+"/"+a.Power.Heaters;Require(a.Room==RoomState.Closed&&a.Power.Heaters==1,"house not recognised after the restart: "+Say(a));
  // Different lengths of the year while plants grow.
  foreach(int days in new[]{8,112,28}){Seasons.Server.Configure(true,days,Seasons.Server.Record.Revision,World.worldTime);yield return Pass(.3);Require(Seasons.Server.Record.CycleDays==days&&f.Active&&!f.Faulted,"year of "+days+" days");}FarmResult();
 }
 private IEnumerator FieldAfterRestart()
 {
  var l=File.ReadAllLines(FarmMemory+".field");Require(Math.Abs(Seasons.Farm.Plants-int.Parse(l[1]))<50,"progress lost: "+Seasons.Farm.Plants+" instead of "+l[1]);data["plants"]=l[1]+" > "+Seasons.Farm.Plants;
  var q=l[0].Split(',').Select(s=>int.Parse(s,CultureInfo.InvariantCulture)).ToArray();yield return Go(q[0],q[2],3);int kept=0;for(int z=-22;z<=22;z++)for(int x=-22;x<=22;x++)if(Planted(new Vector3i(q[0]+x,q[1],q[2]+z)))kept++;data["fieldKept"]=kept;Require(kept==45*45,"field lost plants: "+kept);FarmResult();
 }
}
