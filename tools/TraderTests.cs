// Trader and quest planning without the game. The trader records are invented fixtures, see tools/trader-fixtures/README.md.
using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class TraderTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;failures++;Console.WriteLine("  FAIL "+what);}
 static void Throws(Action a,string what){try{a();}catch(ArgumentException){checks++;return;}Check(false,what);}
 static string[] records;static TraderSettings Settings(string options="normal;starter=1;quests=1"){return TraderSettings.Parse(options,records);}
 static AdvancedWorldGenerator World(long seed,string shape="natural-v1",TraderSettings traders=null,string options=""){var o=new WorldgenOptions(options);var p=new CoherentProfile(seed,-512,-512,512,512,shape,24,o);return new AdvancedWorldGenerator(new CoherentTerrainProvider(p),true,o["cityDensity"],o.Regional("20,30,25,20,5").With(traders));}
 static string Text(RuralPoiPlan p){return p==null?"-":p.Id+"@"+p.Lot.X+","+p.Lot.GroundY+","+p.Lot.Z+"/"+p.Lot.Building.Name+":"+p.Lot.Building.Rotation+">"+p.EntranceX+","+p.EntranceZ+"<"+p.JunctionX+","+p.JunctionZ;}
 static void Valid(AdvancedWorldGenerator w,TraderSite s,string where,bool region=false)
 {
  var p=s.Place;var lot=p.Lot;var d=lot.Building;where+=" "+Text(p);long x0=lot.X-d.Width/2,z0=lot.Z-d.Depth/2;double low=999,high=-999;
  for(int i=0;i<=8;i++)for(int k=0;k<=8;k++){long x=x0+d.Width*i/8,z=z0+d.Depth*k/8;double h=w.Terrain.Height(x,z);low=Math.Min(low,h);high=Math.Max(high,h);Check(!w.Settlements.Sample(x,z).Reserved&&w.RegionalRoads.Sample(x,z).Weight<=0,"clear of town and road "+where);if(w.Hydrology!=null)Check(!w.Hydrology.Sample(x,z).Wet,"dry "+where);}
  Check(high-low<=(s.Stage==1?10:s.Stage==2?14:20),"flat ground, difference "+(high-low).ToString("F1")+" "+where);Check(Math.Abs(w.Sample(lot.X,lot.Z).HeightByte-lot.GroundY)<=1&&Math.Abs(w.Sample(x0+2,z0+2).HeightByte-lot.GroundY)<=1,"level ground at the floor "+where);
  Check(p.HasAccess&&p.EntranceX>=x0-1&&p.EntranceX<=x0+d.Width&&p.EntranceZ>=z0-1&&p.EntranceZ<=z0+d.Depth,"entrance at the building "+where);double last=double.NaN;int steps=64;
  for(int i=0;i<=steps;i++){long x=p.JunctionX+(p.EntranceX-p.JunctionX)*i/steps,z=p.JunctionZ+(p.EntranceZ-p.JunctionZ)*i/steps;var c=w.Column(x,z);double length=Math.Max(Math.Abs(p.EntranceX-p.JunctionX),Math.Abs(p.EntranceZ-p.JunctionZ));if(!double.IsNaN(last)&&Math.Abs(c.Height-last)>2.5+length/steps*.2)Check(false,"track without a step "+where+" at "+x+","+z);last=c.Height;if(w.Hydrology!=null)Check(!w.Hydrology.Sample(x,z).Wet,"dry track "+where);}
  Check(w.RegionalRoads.Sample(p.JunctionX,p.JunctionZ).Weight>0,"track starts at a main road "+where);Check(CoordinateConverter.FloorDivide(x0,4096)==CoordinateConverter.FloorDivide(x0+d.Width-1,4096)&&CoordinateConverter.FloorDivide(z0,4096)==CoordinateConverter.FloorDivide(z0+d.Depth-1,4096),"inside its cell "+where);
  // Planning a whole region takes seconds, therefore it is compared for one trader of each run only.
  var near=region?w.RuralPois.Nearby(lot.X,lot.Z):w.RuralPois.Touching(lot.X,lot.Z,lot.X-100,lot.Z-100,lot.X+100,lot.Z+100);Check(near.Count(n=>n.Id==p.Id)==1,"listed once "+where);foreach(var other in near.Where(n=>n.Id!=p.Id)){var o=VanillaPrefabCatalog.Choose(other.Lot,w.Terrain.Profile.Seed);if(o==null)continue;Check(Math.Abs(other.Lot.X-lot.X)>=(o.Width+d.Width)/2||Math.Abs(other.Lot.Z-lot.Z)>=(o.Depth+d.Depth)/2,"no overlap with "+other.Id+" "+where);}
  Check(w.RuralPois.Touching(lot.X,lot.Z,lot.X,lot.Z,lot.X,lot.Z).Count(n=>n.Id==p.Id)==1,"same place for a chunk "+where);
 }
 static void Records()
 {
  var s=Settings();Check(s.Prefabs.Length==6&&s.Canonical==TraderSettings.FromProfile("IWE-ADVANCED-1\n"+s.Canonical).Canonical,"profile round trip");Check(TraderSettings.FromProfile("IWE-ADVANCED-1\nseed=1\n")==null,"world without traders");
  Throws(()=>TraderSettings.FromProfile(s.Canonical.Replace("worldgen-v1","worldgen-v9")),"unknown version");Throws(()=>TraderSettings.FromProfile("traderOptions=normal;starter=1;quests=1\n"),"settings without version");Throws(()=>TraderSettings.Parse("normal",records),"options");Throws(()=>TraderSettings.Parse("normal;starter=1;quests=1",new string[0]),"no trader in the game files");Throws(()=>TraderSettings.Parse("normal;starter=1;quests=1",new[]{records[0],records[0]}),"listed twice");
  foreach(string bad in new[]{"a|b","../x|||60|20|60|0|2|-1|level|||","x|||600|20|60|0|2|-1|level|||","x|||60|20|60|0|2|-1|guess|||","x|||60|20|60|0|7|-1|level|||","x|||60|20|60|0|2|-1|level|||1,2,3"})Throws(()=>new TraderPrefab(bad,0),"record "+bad);
  foreach(var p in s.Prefabs)for(int r=0;r<4;r++){var d=p.Rotations[r];var e=PrefabAccess.Entrances(d);Check(e.Length==1&&(e[0].NormalX==-1&&e[0].X==0||e[0].NormalX==1&&e[0].X==d.Width-1||e[0].NormalZ==-1&&e[0].Z==0||e[0].NormalZ==1&&e[0].Z==d.Depth-1),"entrance on the outside "+p.Name+" "+r);Check(e[0].HeightOffset==0&&TraderSettings.Resolve(d.Index,RegionalWorldSettings.Default.With(s))==d&&LodStructures.IndexOf(d)==d.Index&&s.Find(d.Name,r)==d,"level entrance and number");
   if(p.DerivedEntrance){int side=(r+p.North+2)&3;Check(e[0].NormalZ==(side==0?-1:side==2?1:0)&&e[0].NormalX==(side==1?-1:side==3?1:0),"front side "+p.Name+" "+r);}}
  Check(TraderSettings.Resolve(5,null)==VanillaPrefabCatalog.Entries[5]&&TraderSettings.Resolve(VanillaPrefabCatalog.Entries.Length,null)==null,"unknown number");
 }
 static void Contract()
 {
  // Worlds without traders keep profile and landscape; with traders the profile is another one.
  foreach(string shape in new[]{"balanced-v2","natural-v1"}){var plain=World(11,shape);var with=World(11,shape,Settings());Func<AdvancedWorldGenerator,string> text=w=>AdvancedWorldProfile.Canonical(w.Terrain.Profile,true,w.CityDensity,w.Settings);Check(!text(plain).Contains("trader")&&text(with)==text(plain)+Settings().Canonical,"profile "+shape);Check(plain.RuralPois.Traders==null&&AdvancedWorldProfile.HandshakeIdentity(plain.Terrain.Profile,true,65,plain.Settings)!=AdvancedWorldProfile.HandshakeIdentity(with.Terrain.Profile,true,65,with.Settings),"identity "+shape);
   Check(RegionalWorldSettings.FromProfile(text(with)).Traders.Canonical==Settings().Canonical&&RegionalWorldSettings.FromProfile(text(plain)).Traders==null,"read from the stored profile");
   var changed=Settings("many;starter=1;quests=1");Check(AdvancedWorldProfile.Fingerprint(with.Terrain.Profile,true,65,with.Settings)!=AdvancedWorldProfile.Fingerprint(with.Terrain.Profile,true,65,with.Settings.With(changed)),"other options, other world");}
  Throws(()=>new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(1)),true,65,RegionalWorldSettings.Default.With(Settings())),"world without stored options");
 }
 static readonly Dictionary<string,string> golden=new Dictionary<string,string>{{"414141 natural-v1","0c2c19fee3863eb26c55535e"},{"7 natural-v1","1ede421603de91bd279599a7"},{"414141 balanced-v2","8a2f7865edf0251b639c163b"},{"-5 highlands-v2","32169c2d5fa4e80d2ca31f60"}};
 static void Region(long seed,string shape,long cx,long cz,int size)
 {
  var a=World(seed,shape,Settings());var b=World(seed,shape,Settings());var keys=new List<ChunkCoordinate>();for(int z=0;z<size;z++)for(int x=0;x<size;x++)keys.Add(new ChunkCoordinate(cx+x,cz+z));
  // Second world: reversed order and several threads.
  Parallel.ForEach(Enumerable.Reverse(keys),new ParallelOptions{MaxDegreeOfParallelism=3},k=>b.RuralPois.Traders.Site(k.X,k.Z));var sites=keys.Select(k=>a.RuralPois.Traders.Site(k.X,k.Z)).ToArray();for(int i=0;i<keys.Count;i++)Check(Text(sites[i].Place)==Text(b.RuralPois.Traders.Site(keys[i].X,keys[i].Z).Place),"order independent "+keys[i].X+","+keys[i].Z);
  var found=sites.Where(s=>s.Place!=null).ToArray();for(int i=0;i<found.Length;i++)Valid(a,found[i],seed+" "+shape,i==0);for(int i=0;i<found.Length;i++)for(int k=i+1;k<found.Length;k++)Check(Math.Max(Math.Abs(found[i].Place.Lot.X-found[k].Place.Lot.X),Math.Abs(found[i].Place.Lot.Z-found[k].Place.Lot.Z))>=TraderPlanner.Spacing,"distance between traders");
  // Existing worlds rely on it: other places for the same seed need a new trader version, not a new value here.
  string digest=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",sites.Select(s=>s.Rejection+" "+Text(s.Place)))))).Replace("-","").Substring(0,24).ToLowerInvariant(),recorded;recorded=golden.TryGetValue(seed+" "+shape,out recorded)?recorded:"none";Check(digest==recorded,"recorded places of "+TraderSettings.Version+": "+digest+" recorded="+recorded);
  Check(found.Length>0,"traders in the region "+cx+","+cz);Console.WriteLine("  seed="+seed+" "+shape+" cells="+keys.Count+" traders="+found.Length+" atTown="+found.Count(s=>s.TownDistance<=420)+" kinds="+found.Select(s=>s.Prefab.Name).Distinct().Count()+" rejected="+string.Join(",",sites.Where(s=>s.Place==null).GroupBy(s=>s.Rejection).Select(g=>g.Key+":"+g.Count())));
 }
 static void Density()
 {
  var counts=new[]{"few","normal","many"}.Select(d=>{var w=World(414141,"natural-v1",Settings(d+";starter=0;quests=0"));int n=0;for(int z=-2;z<2;z++)for(int x=-2;x<2;x++)if(w.RuralPois.Traders.Site(x,z).Place!=null)n++;return n;}).ToArray();Check(counts[0]<counts[1]&&counts[1]<=counts[2]&&counts[0]>0,"few<normal<=many: "+string.Join(",",counts));Console.WriteLine("  density few,normal,many="+string.Join(",",counts));
 }
 static void Starter(string shape,params long[] seeds)
 {
  foreach(long seed in seeds){var w=World(seed,shape,Settings("few;starter=1;quests=1"));var s=w.RuralPois.Traders.Starter;Check(s!=null,"starter trader "+shape+" "+seed);if(s==null)continue;long distance=Math.Max(Math.Abs(s.Place.Lot.X),Math.Abs(s.Place.Lot.Z));Check(distance<=(TraderPlanner.StarterCells+1)*4096,"near the origin");Valid(w,s,"starter");var cell=w.RuralPois.Traders.Site(CoordinateConverter.FloorDivide(s.Place.Lot.X,4096),CoordinateConverter.FloorDivide(s.Place.Lot.Z,4096));Check(ReferenceEquals(cell,s),"it is the trader of its cell");Console.WriteLine("  "+shape+" seed="+seed+" distance="+distance+" stage="+s.Stage+" "+Text(s.Place));}
 }
 static void Edge()
 {
  int reach=TraderPlanner.Reach;long last=CoordinateConverter.FloorDivide(reach,4096);var w=World(7,"natural-v1",Settings("many;starter=0;quests=1"));int n=0;
  foreach(long c in new[]{last-1,last,last+1,-last-2,-last-1,-last})foreach(long o in new[]{0L,1}){var s=w.RuralPois.Traders.Site(c,o);if(s.Place==null)continue;n++;var l=s.Place.Lot;var d=l.Building;Check(l.X-d.Width/2>=-reach&&l.X+d.Width/2<=reach,"inside the playable range "+Text(s.Place));Valid(w,s,"edge");}
  Check(n>0,"traders close to the limit");foreach(long far in new[]{last+1,-last-2,last*10,long.MaxValue/8192})Check(w.RuralPois.Traders.Site(far,0).Rejection==TraderRejection.OutOfReach,"nothing beyond the limit "+far);
 }
 static void Quests()
 {
  var w=World(414141,"natural-v1",Settings());var starter=w.RuralPois.Traders.Starter;var targets=QuestTargets.Around(w,starter.Place.Lot);var again=QuestTargets.Around(World(414141,"natural-v1",Settings()),starter.Place.Lot);
  Check(targets.Length>0&&targets.Select(t=>t.Lot.Id+t.Prefab.Name).SequenceEqual(again.Select(t=>t.Lot.Id+t.Prefab.Name)),"repeatable list");Check(targets.Select(t=>t.Lot.Id).Distinct().Count()==targets.Length&&targets.GroupBy(t=>t.Prefab.Tier).All(g=>g.Count()<=QuestTargets.PerTier),"no target twice, bounded");
  Check(targets.All(t=>QuestTargets.Kinds(t.Prefab).Length>0&&t.Prefab.Tier>=1&&t.Prefab.Tier<=5&&t.Distance<=QuestTargets.Radius)&&targets.Select(t=>t.Distance).SequenceEqual(targets.Select(t=>t.Distance).OrderBy(d=>d)),"tags, tier, distance and order");Check(targets.All(t=>t.Prefab.Index<0),"a trader is no quest target");
  foreach(var t in targets.Take(40)){bool town=w.Settlements.Plan(CoordinateConverter.FloorDivide(t.Lot.X,4096),CoordinateConverter.FloorDivide(t.Lot.Z,4096)).Lots.Any(l=>l.Id==t.Lot.Id);Check(town||w.RuralPois.Nearby(t.Lot.X,t.Lot.Z).Any(p=>p.Id==t.Lot.Id&&p.HasAccess),"target is a building that will exist, with a road");}
  Console.WriteLine("  targets="+targets.Length+" tiers="+string.Join(",",targets.GroupBy(t=>t.Prefab.Tier).OrderBy(g=>g.Key).Select(g=>g.Key+":"+g.Count()))+" kinds="+string.Join(",",targets.SelectMany(t=>QuestTargets.Kinds(t.Prefab)).GroupBy(k=>k).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.Key+":"+g.Count())));
  var good=targets[0].Prefab;Func<string,int,int,VanillaPrefabDescriptor> with=(tags,tier,sleepers)=>new VanillaPrefabDescriptor("x","",tags,20,10,20,tier,0,2,0,sleepers,"");var lot=new SettlementLot("t",100,100,60,40,40,0,SettlementZone.Residential);
  Check(QuestTargets.Check(lot,null,true)==QuestRejection.NoBuilding&&QuestTargets.Check(lot,with("",2,3),true)==QuestRejection.NoQuestTags&&QuestTargets.Check(lot,with(" , ",2,3),true)==QuestRejection.NoQuestTags&&QuestTargets.Check(lot,with("clear",0,3),true)==QuestRejection.NoTier&&QuestTargets.Check(lot,with("fetch, clear",2,0),true)==QuestRejection.NoSleepers&&QuestTargets.Check(lot,good,false)==QuestRejection.NoRoad&&QuestTargets.Check(lot,with("fetch",1,0),true)==QuestRejection.None,"reasons");
  Check(QuestTargets.Check(new SettlementLot("t",TraderPlanner.Reach,0,60,40,40,0,SettlementZone.Residential),good,true)==QuestRejection.OutOfReach,"coordinates");
 }
 static void Speed()
 {
  // Planning of roads and towns dominates; the trader part is measured against a world without it.
  Func<TraderSettings,double> run=t=>{var w=World(99,"natural-v1",t);var watch=Stopwatch.StartNew();w.RuralPois.Nearby(9,9);return watch.Elapsed.TotalMilliseconds;};run(null);double plain=run(null),with=run(Settings());
  var world=World(99,"natural-v1",Settings());var warm=World(99,"natural-v1");world.RuralPois.Nearby(0,0);warm.RuralPois.Nearby(0,0);Func<AdvancedWorldGenerator,double> sample=w=>{double best=1e9;for(int k=0;k<3;k++){var watch=Stopwatch.StartNew();for(int i=0;i<60000;i++)w.RuralPois.Sample(i%2048,i/30);best=Math.Min(best,watch.Elapsed.TotalMilliseconds);}return best;};double before=sample(warm),after=sample(world);
  var lot=world.RuralPois.Traders.Starter.Place.Lot;QuestTargets.Around(world,lot);var q=Stopwatch.StartNew();QuestTargets.Around(world,lot);Console.WriteLine("  one region cold: without="+plain.ToString("F0")+" ms with="+with.ToString("F0")+" ms; 60000 samples warm: without="+before.ToString("F1")+" with="+after.ToString("F1")+" ms; quest list warm="+q.Elapsed.TotalMilliseconds.ToString("F1")+" ms");
  Check(with<plain*2.5+1500&&after<before*1.6+20,"cost of the trader planning");
 }
 private sealed class FakeAreas:ITraderAreas
 {
  // Counts calls only. It stands for the order of calls, not for the behaviour of the game.
  public readonly HashSet<string> Known=new HashSet<string>(),Places=new HashSet<string>(),Addable=new HashSet<string>();public int Refreshes,Adds,Published;public bool Broken;
  public bool Present(TraderPlace p){return Known.Contains(p.Id);}public void Refresh(){Refreshes++;if(Broken)throw new InvalidOperationException("refresh");Known.UnionWith(Places);}
  public bool Add(TraderPlace p){Adds++;if(!Addable.Contains(p.Id))return false;Check(Known.Add(p.Id),"area added twice");return true;}public void Publish(){Published++;}
 }
 static void Activation()
 {
  var game=new FakeAreas();var faults=new List<string>();var a=new TraderActivation(game,(id,n,e)=>faults.Add(id+":"+n),new RetryPolicy(2,1000,1000,5000,1),4,100);Func<string,TraderPlace> place=id=>new TraderPlace(id,0,0,0,10,10,10);long now=1000;
  game.Places.Add("a");game.Places.Add("b");a.Registered(place("a"));a.Registered(place("b"));Check(a.Waiting==2&&a.Active==0,"not active before the game confirms");a.Pump(now);Check(a.Active==2&&game.Refreshes==1&&game.Adds==0&&game.Published==1,"one refresh for all");
  a.Registered(place("a"));a.Pump(now+=200);Check(a.Active==2&&game.Refreshes==1&&game.Published==1,"second registration changes nothing");
  a.Removed("a");a.Registered(place("a"));a.Pump(now+=200);Check(a.IsActive("a")&&game.Refreshes==1&&game.Adds==0,"return: area is still there");
  game.Addable.Add("c");a.Registered(place("c"));a.Pump(now+=200);Check(a.IsActive("c")&&game.Adds==1,"added when the game did not");
  a.Registered(place("d"));for(int i=0;i<40;i++)a.Pump(now+=500);Check(a.Faulty==1&&!a.IsActive("d")&&faults.Count==2,"faulty and not tried without end: "+faults.Count);Check(!a.Registered(place("e")),"bounded");
  game.Places.Add("d");a.Removed("d");Check(a.Faulty==0,"forgotten");a.Registered(place("d"));a.Pump(now+=500);Check(a.IsActive("d")&&a.Faulty==0,"recovers");
  a.Clear();game.Known.Clear();game.Broken=true;a.Registered(place("a"));a.Pump(now+=500);Check(a.Faulty==1,"a failing call of the game is contained");game.Broken=false;a.Pump(now+=2000);Check(a.IsActive("a")&&a.Faulty==0,"next attempt succeeds");
  var v=new VisitedPlaces(2,16);Func<string,long,VisitedPlaces.Area> area=(id,x)=>new VisitedPlaces.Area{Id=id,X=x,Z=0,Width=20,Depth=20};Func<long,KeyValuePair<long,long>> at=x=>new KeyValuePair<long,long>(x,5);var all=new[]{area("p",0),area("q",100),area("r",200)};var none=new KeyValuePair<long,long>[0];
  Check(v.Update(new[]{at(5),at(6)},all).Length==0&&v.Count==1,"two players in one building");Check(v.Update(new[]{at(50),at(6)},all).Length==0,"one player is still inside");Check(v.Update(new[]{at(30)},all).Length==0,"close by is not left");var left=v.Update(new[]{at(50)},all);Check(left.Length==1&&left[0].Id=="p"&&v.Update(new[]{at(50)},all).Length==0,"reported once");
  v.Update(new[]{at(5),at(105),at(205)},all);Check(v.Count==2,"bounded");Check(v.Update(none,all).Length==2&&v.Count==0,"disconnected players have left");
 }
 static int Main(string[] a)
 {
  records=TraderSettings.ReadCatalogue(File.ReadAllText(a[0]));var sections=new Dictionary<string,Action>{{"records",Records},{"contract",Contract},{"activation",Activation},{"natural",()=>Region(414141,"natural-v1",-2,-2,4)},{"far",()=>Region(7,"natural-v1",40,-61,3)},{"balanced",()=>Region(414141,"balanced-v2",-1,-1,2)},{"highlands",()=>Region(-5,"highlands-v2",0,-1,1)},{"density",Density},{"starter1",()=>Starter("natural-v1",1,7)},{"starter2",()=>Starter("natural-v1",99,-5)},{"starter3",()=>Starter("natural-v1",2147483647)},{"starter4",()=>Starter("balanced-v2",1)},{"starter5",()=>Starter("balanced-v2",7)},{"starter6",()=>Starter("highlands-v2",99)},{"edge",Edge},{"quests",Quests},{"speed",Speed}};
  var clock=Stopwatch.StartNew();sections[a[1]]();Console.WriteLine((failures==0?"PASS":"FAIL")+" traders "+a[1]+" checks="+checks+" failures="+failures+" seconds="+clock.Elapsed.TotalSeconds.ToString("F1"));return failures==0?0:1;
 }
}
