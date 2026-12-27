// Region character, version 1: town types, road classes and landmark places. Planning only, without the game.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Security.Cryptography;using System.Text;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class RegionTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<25)Console.WriteLine("  FAIL "+what);}
 static AdvancedWorldGenerator World(long seed,string options="regionCharacter:1",string shape="natural-v1"){var o=new WorldgenOptions(options);return new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,shape,24,o)),true,o["cityDensity"],o.Regional("20,30,25,20,5"));}
 static string Text(SettlementPlan p){return p.Id+","+p.X+","+p.Z+","+p.Kind+","+p.Character+","+p.Accepted+","+p.Orientation+";"+string.Join(" ",p.Streets.Select(s=>s.X0+":"+s.Z0+":"+s.X1+":"+s.Z1+":"+s.Width+":"+s.Dirt))+";"+string.Join(" ",p.Lots.Select(l=>l.X+":"+l.Z+":"+l.GroundY+":"+l.Zone+":"+l.Occupied+":"+(l.Building==null?"-":l.Building.Name)));}
 static string Digest(string s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)),0,12).Replace("-","").ToLowerInvariant();}
 static void Contract()
 {
  var old=new WorldgenOptions("");var on=new WorldgenOptions("regionCharacter:1");Check(!old.Canonical.Contains("region")&&on.Canonical.Contains("regionCharacter:1")&&on.HasNaturalSettings&&!old.HasNaturalSettings,"written only if on");
  Func<AdvancedWorldGenerator,string> id=w=>AdvancedWorldProfile.Fingerprint(w.Terrain.Profile,true,w.CityDensity,w.Settings);var a=World(5,"");var b=World(5);Check(id(a)!=id(b),"identity of its own");Check(a.Settlements.Plan(0,0).Character==SettlementCharacter.General&&a.RegionalRoads.Edge(0,0,false).Class==RoadClass.Highway,"older worlds have neither types nor classes");
  bool refused=false;try{World(5,"regionCharacter:1","balanced-v2");}catch(ArgumentException){refused=true;}Check(refused,"only for natural-v1");foreach(string bad in new[]{"regionCharacter:2","regionCharacter:-1"}){refused=false;try{new WorldgenOptions(bad);}catch(ArgumentException){refused=true;}Check(refused,"unknown version "+bad);}
  for(int i=0;i<400;i++){long x=i*379-70000,z=i*811-90000;Check(a.Terrain.Height(x,z)==b.Terrain.Height(x,z)&&a.Biome(x,z)==b.Biome(x,z),"landscape itself is the same");}
 }
 static void Towns(long seed,int range)
 {
  var w=World(seed);var count=new Dictionary<SettlementCharacter,int>();int wild=0,accepted=0;var kinds=new Dictionary<SettlementKind,int>();
  for(int cz=-range;cz<range;cz++)for(int cx=-range;cx<range;cx++)
  {
   var p=w.Settlements.Plan(cx,cz);bool empty=RegionalCharacter.Wild(seed,cx,cz);if(empty)wild++;Check(empty==(p.Character==SettlementCharacter.Outpost),"wild region has outposts only "+p.Id);if(!p.Accepted)continue;accepted++;int n;count.TryGetValue(p.Character,out n);count[p.Character]=n+1;kinds.TryGetValue(p.Kind,out n);kinds[p.Kind]=n+1;
   if(p.Character==SettlementCharacter.Outpost)Check(p.Kind==SettlementKind.Hamlet,"outpost is small "+p.Id);if(p.Character==SettlementCharacter.Mountain)Check(p.Kind<=SettlementKind.SmallTown,"mountain place is small "+p.Id);
   Check(CoordinateConverter.FloorDivide(p.X-p.HalfSize-IweSettlementPlanner.BlendWidth,4096)==cx&&CoordinateConverter.FloorDivide(p.X+p.HalfSize+IweSettlementPlanner.BlendWidth,4096)==cx&&CoordinateConverter.FloorDivide(p.Z-p.HalfSize-IweSettlementPlanner.BlendWidth,4096)==cz&&CoordinateConverter.FloorDivide(p.Z+p.HalfSize+IweSettlementPlanner.BlendWidth,4096)==cz,"stays in its cell "+p.Id);
   // Every street can be reached from the main street, no lot lies on a street or on another lot, every used lot has a street next to it.
   var streets=p.Streets;var seen=new bool[streets.Length];var open=new Queue<int>();for(int i=0;i<streets.Length;i++)if(streets[i].Main){seen[i]=true;open.Enqueue(i);}while(open.Count>0){var s=streets[open.Dequeue()];for(int i=0;i<streets.Length;i++)if(!seen[i]&&streets[i].X0<=s.X1+1&&streets[i].X1>=s.X0-1&&streets[i].Z0<=s.Z1+1&&streets[i].Z1>=s.Z0-1){seen[i]=true;open.Enqueue(i);}}Check(seen.All(v=>v)&&streets.Length>0,"streets connected "+p.Id+" "+p.Character);
   foreach(var l in p.Lots)
   {
    foreach(var s in streets)Check(l.X+(l.Width+1)/2<=s.X0-s.Width/2||l.X-l.Width/2>s.X1+s.Width/2||l.Z+(l.Depth+1)/2<=s.Z0-s.Width/2||l.Z-l.Depth/2>s.Z1+s.Width/2,"lot on a street "+l.Id);
    if(l.Occupied)Check(streets.Any(s=>{int m=26;return l.X+l.Width/2+m>=s.X0-s.Width/2&&l.X-l.Width/2-m<=s.X1+s.Width/2&&l.Z+l.Depth/2+m>=s.Z0-s.Width/2&&l.Z-l.Depth/2-m<=s.Z1+s.Width/2;}),"lot without a street "+l.Id+" "+p.Character);
   }
   for(int i=0;i<p.Lots.Length;i++)for(int k=i+1;k<p.Lots.Length;k++){var l=p.Lots[i];var m=p.Lots[k];Check(Math.Abs(l.X-m.X)*2+1>=l.Width+m.Width||Math.Abs(l.Z-m.Z)*2+1>=l.Depth+m.Depth,"lots overlap "+l.Id+" "+m.Id);}
   Func<SettlementZone,double> share=z=>p.Lots.Count(l=>l.Zone==z)/(double)Math.Max(1,p.Lots.Length);
   if(p.Character==SettlementCharacter.Industrial)Check(share(SettlementZone.Industrial)>.2,"industry "+share(SettlementZone.Industrial)+" "+p.Id);if(p.Character==SettlementCharacter.Suburb)Check(share(SettlementZone.Downtown)==0&&share(SettlementZone.Industrial)==0,"suburb without factories "+p.Id);if(p.Character==SettlementCharacter.Farming)Check(share(SettlementZone.Outskirts)>.2,"farm land "+share(SettlementZone.Outskirts)+" "+p.Id);
   if(w.Hydrology!=null)foreach(var l in p.Lots)if(l.Occupied&&w.Hydrology.Sample(l.X,l.Z).Wet)Check(false,"building in water "+l.Id);
  }
  Console.WriteLine("  seed "+seed+" cells="+4*range*range+" wild="+wild+" towns="+accepted+" "+string.Join(" ",count.OrderBy(c=>c.Key).Select(c=>c.Key+"="+c.Value))+" | "+string.Join(" ",kinds.OrderBy(c=>c.Key).Select(c=>c.Key+"="+c.Value)));Check(count.Count>=5,"variety");Check(wild>0&&wild<4*range*range*.4,"wild regions "+wild);
 }
 static void Order()
 {
  // The same cells from different directions, threads and distances give the same plans.
  foreach(long home in new[]{0L,-120,1L<<28,-(1L<<28)}){var cells=Enumerable.Range(0,16).Select(i=>new{X=home+i%4,Z=-home+i/4}).ToArray();var a=World(77);var b=World(77);var one=cells.Select(c=>Text(a.Settlements.Plan(c.X,c.Z))).ToArray();var two=new string[cells.Length];Parallel.For(0,cells.Length,new ParallelOptions{MaxDegreeOfParallelism=3},i=>{int k=cells.Length-1-i;two[k]=Text(b.Settlements.Plan(cells[k].X,cells[k].Z));});Check(one.SequenceEqual(two),"order does not matter at "+home);}
 }
 static void Roads(long seed)
 {
  var w=World(seed);var classes=new Dictionary<RoadClass,int>();int sampled=0;
  for(int cz=-2;cz<2;cz++)for(int cx=-2;cx<2;cx++)foreach(bool north in new[]{false,true})
  {
   if(north&&!w.RegionalRoads.HasNorthEdge(cx,cz))continue;var r=w.RegionalRoads.Edge(cx,cz,north);if(r.X.Length<2)continue;int n;classes.TryGetValue(r.Class,out n);classes[r.Class]=n+1;Check(r.MaximumGrade<=.111,"grade "+r.MaximumGrade+" "+r.Id);
   for(int i=40;i<r.X.Length-40;i+=97){long x=r.X[i],z=r.Z[i];var s=w.RegionalRoads.Sample(x,z);if(s.Id!=r.Id||s.Bridge||w.Settlements.Sample(x,z).Reserved||w.RuralPois.Sample(x,z).Reserved)continue;sampled++;var m=w.Column(x,z).Surface;Check(m==(r.Class==RoadClass.Track?GroundMaterial.Dirt:GroundMaterial.Asphalt),"surface "+m+" on "+r.Class);Check(s.Asphalt!=s.Dirt,"paved or dirt");
    double dx=r.X[i+1]-r.X[i-1],dz=r.Z[i+1]-r.Z[i-1],l=Math.Sqrt(dx*dx+dz*dz);int half=RegionalCharacter.HalfWidth(r.Class);for(int d=1;d<=10;d++){var side=w.RegionalRoads.Sample(x+(long)Math.Round(-dz/l*d),z+(long)Math.Round(dx/l*d));if(side.Id==r.Id&&Math.Abs(side.Distance-half)>.8)Check((side.Asphalt||side.Dirt)==(side.Distance<=half),"width of "+r.Class+" at "+side.Distance);}}
  }
  Console.WriteLine("  roads "+string.Join(" ",classes.Select(c=>c.Key+"="+c.Value))+" sampled="+sampled);Check(sampled>10,"samples");
 }
 static void Marks(long seed)
 {
  var w=World(seed);int marks=0,places=0,access=0;for(int cz=-3;cz<3;cz++)for(int cx=-3;cx<3;cx++)
  {
   var found=RegionalCharacter.Landmarks(w.Terrain,cx*4096L,cz*4096L,cx*4096L+4095,cz*4096L+4095);marks+=found.Count;if(found.Count==0)continue;var plans=w.RuralPois.Plan(cx,cz).Where(p=>p.Id.StartsWith("landmark-v1:")).ToArray();Check(plans.Length<=found.Count&&plans.Select(p=>p.Id).Distinct().Count()==plans.Length,"one place each");places+=plans.Length;
   foreach(var p in plans){if(p.HasAccess)access++;var m=found.Single(f=>f.Id==p.Id);Check(Math.Abs(p.Lot.X-m.X)<=1100&&Math.Abs(p.Lot.Z-m.Z)<=1100,"near the landmark");Check(CoordinateConverter.FloorDivide(p.Lot.X-60,4096)==cx&&CoordinateConverter.FloorDivide(p.Lot.X+60,4096)==cx,"in its cell");Check(!w.Settlements.Sample(p.Lot.X,p.Lot.Z).Reserved&&(w.Hydrology==null||!w.Hydrology.Sample(p.Lot.X,p.Lot.Z).Wet),"dry and free");Check(p.HasAccess||PrefabAccess.AllowsIsolated(p.Lot.Building),"access rule of the game");
    var near=w.RuralPois.Touching(p.Lot.X,p.Lot.Z,p.Lot.X,p.Lot.Z,p.Lot.X,p.Lot.Z);Check(near.Count(q=>q.Id==p.Id)<=1,"once");}
  }
  // The areas divide the world without gap or double count.
  int whole=RegionalCharacter.Landmarks(w.Terrain,-12288,-12288,12287,12287).Count;Check(whole==marks,"no landmark lost at a border "+whole+" "+marks);Console.WriteLine("  landmarks="+marks+" places="+places+" withTrack="+access);Check(places*3>=marks,"landmarks have places");
 }
 static readonly Dictionary<long,string> golden=new Dictionary<long,string>{{414141,"89689db88a28103414523283"},{-5,"4058fc963c92043b9b54ca72"}};
 static void Golden(){foreach(var g in golden){var w=World(g.Key);var s=new StringBuilder();for(int cz=-1;cz<1;cz++)for(int cx=-1;cx<1;cx++){s.Append(Text(w.Settlements.Plan(cx,cz)));foreach(var p in w.RuralPois.Plan(cx,cz))s.Append(p.Id+"@"+p.Lot.X+","+p.Lot.Z+","+p.Lot.GroundY+"/"+p.Lot.Building.Name);s.Append(w.RegionalRoads.Edge(cx,cz,false).Class);}string d=Digest(s.ToString());Check(d==g.Value,"recorded world "+g.Key+" is now "+d);}}
 static void Speed()
 {
  Func<string,double> run=o=>{var w=World(99,o);var c=Stopwatch.StartNew();for(int i=0;i<64;i++)w.Settlements.Plan(i%8-4,i/8-4);return c.Elapsed.TotalMilliseconds/64;};run("");double without=run(""),with=run("regionCharacter:1");Console.WriteLine("  settlement plan "+without.ToString("F1")+" ms, with region types "+with.ToString("F1")+" ms");Check(with<without*3+15,"cost of a plan");
 }
 static int Main(string[] a)
 {
  var sections=new Dictionary<string,Action>{{"contract",Contract},{"towns1",()=>Towns(414141,6)},{"towns2",()=>Towns(-5,6)},{"towns3",()=>Towns(20260101,6)},{"order",Order},{"roads",()=>Roads(414141)},{"roads2",()=>Roads(-5)},{"marks",()=>Marks(414141)},{"marks2",()=>Marks(7)},{"golden",Golden},{"speed",Speed}};
  var clock=Stopwatch.StartNew();sections[a[0]]();Console.WriteLine((failures==0?"PASS":"FAIL")+" region "+a[0]+" checks="+checks+" failures="+failures+" seconds="+clock.Elapsed.TotalSeconds.ToString("F1"));return failures==0?0:1;
 }
}
