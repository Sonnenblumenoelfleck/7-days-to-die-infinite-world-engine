// Seasonal farming and greenhouses without the game: rules, growth over time, rooms, heat, storage, switching, cost. The world here is a small
// model with its own scheduler. What the real blocks, plants and power of the game do is tested by the farming probes on the real server.
using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using InfiniteWorld.Core;
static class FarmingTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<40)Console.WriteLine("  FAIL "+what);}
 static void Throws<T>(Action a,string what)where T:Exception{try{a();}catch(T){checks++;return;}catch(Exception e){Check(false,what+" gave "+e.GetType().Name);return;}Check(false,what);}
 const ulong TicksPerWorld=3,Stage=75600;// 63 minutes at 20 ticks a second; a day of 60 minutes has 72000 ticks.
 static SeasonRecord Year(double progress,int days=28,ulong world=240000000){return new SeasonRecord(true,days,(long)(progress*days*24000)%(days*24000L),world,1);}
 sealed class Model:IFarmWorld
 {
  public readonly Dictionary<PlantSpot,ClimateCell> Cells=new Dictionary<PlantSpot,ClimateCell>();public readonly Dictionary<PlantSpot,bool> On=new Dictionary<PlantSpot,bool>();public SeasonBiome Country=SeasonBiome.Forest;public bool Here=true;public int Ground=60,Reads;public Func<int,int,SeasonBiome> Map;
  public bool Loaded(int x,int z){return Here;}public ClimateCell Cell(int x,int y,int z){Reads++;ClimateCell c;if(Cells.TryGetValue(new PlantSpot(x,y,z),out c))return c;return y<=Ground?new ClimateCell(63,CellHull.Earth):new ClimateCell();}
  public int Top(int x,int z){for(int y=Ground+24;y>Ground;y--)if(Cells.ContainsKey(new PlantSpot(x,y,z)))return y;return Ground;}
  public bool Biome(int x,int z,out SeasonBiome b){b=Map==null?Country:Map(x,z);return true;}public bool Running(RoomDevice d,out bool present){bool on;present=On.TryGetValue(new PlantSpot(d.X,d.Y,d.Z),out on);return on;}
  public void Put(int x,int y,int z,byte blocked,CellHull hull=CellHull.Solid,CellDevice device=CellDevice.None){Cells[new PlantSpot(x,y,z)]=new ClimateCell(blocked,hull,device);if(device!=CellDevice.None)On[new PlantSpot(x,y,z)]=true;}
  public void Device(int x,int y,int z,CellDevice d,bool on=true){Put(x,y,z,0,CellHull.Solid,d);On[new PlantSpot(x,y,z)]=on;}
  /// <summary>Walls around w by d cells of h height above the ground, with a roof of glass.</summary>
  public void House(int x,int z,int w,int d,int h,CellHull roof=CellHull.Glass){for(int a=-1;a<=w;a++)for(int b=-1;b<=d;b++){bool wall=a<0||b<0||a==w||b==d;if(wall)for(int y=1;y<=h;y++)Put(x+a,Ground+y,z+b,63);Put(x+a,Ground+h+1,z+b,63,roof);}}
 }
 sealed class Memory:IFarmStore{public FarmRules Rules;public byte[] Plants;public Exception Fail;public FarmRules LoadRules(out bool r){r=false;if(Fail!=null)throw Fail;return Rules;}public void SaveRules(FarmRules r){if(Fail!=null)throw Fail;Rules=FarmRules.Parse(r.Text);}public PlantLedger LoadPlants(out bool r){r=false;return Plants==null?null:PlantLedger.Read(Plants);}public void SavePlants(byte[] b){if(Fail!=null)throw Fail;Plants=b;}}
 /// <summary>Scheduler and plants as the game runs them: two stages, then ripe. Block 1 and 2 grow, 3 is ripe.</summary>
 sealed class Field
 {
  public readonly FarmController Farm;public readonly Model World;public SeasonRecord Season;public ulong Tick=1000000,Time=240000000;public readonly Dictionary<PlantSpot,int> Plants=new Dictionary<PlantSpot,int>();public PlantKind Kind=PlantKind.Crop;public readonly Dictionary<PlantSpot,ulong> Ripe=new Dictionary<PlantSpot,ulong>();
  private readonly SortedDictionary<ulong,List<PlantSpot>> plan=new SortedDictionary<ulong,List<PlantSpot>>();private readonly Dictionary<PlantSpot,ulong> next=new Dictionary<PlantSpot,ulong>();public long Calls;public Func<PlantSpot,bool> Light=s=>true;public readonly List<string> Reports=new List<string>();
  public Field(Model world,SeasonRecord season,IFarmStore store=null,FarmRules rules=null){World=world;Season=season;if(season!=null)Time=season.WorldTime;Farm=new FarmController(store??new Memory(),()=>Season,(w,e)=>Reports.Add(w));Farm.Start();Farm.Attach(world);if(rules!=null)Farm.Configure(rules,Farm.Rules.Revision);}
  public void At(PlantSpot s,ulong tick){ulong old;List<PlantSpot> l;if(next.TryGetValue(s,out old)&&plan.TryGetValue(old,out l))l.Remove(s);next[s]=tick;if(!plan.TryGetValue(tick,out l))plan[tick]=l=new List<PlantSpot>();l.Add(s);}
  public void Set(PlantSpot s,int block){Plants[s]=block;if(block<3){ulong? d=Farm.Schedule(s.X,s.Y,s.Z,block,Kind,Stage,Tick,Time);At(s,Tick+(d??Stage));}else Ripe[s]=Time;}
  public void Run(double days,bool present=true)
  {
   ulong end=Tick+(ulong)(days*72000);World.Here=present;while(Tick<end)
   {
    Tick+=20;if((Tick/20)%3!=0)Time+=10;if(Season!=null)Season=FarmClimate.At(Season,Time);Farm.Update(Tick,Time);if(!present)continue;
    while(plan.Count>0){var first=plan.First();if(first.Key>Tick)break;plan.Remove(first.Key);foreach(var s in first.Value){int b;if(!Plants.TryGetValue(s,out b)||b>=3)continue;next.Remove(s);Calls++;ulong delay;ulong late=Tick-first.Key>600?Tick-first.Key:0;
      if(!Farm.Due(s.X,s.Y,s.Z,b,Kind,Stage,late,Tick,Time,out delay)){At(s,Tick+delay);continue;}
      if(!Light(s)){At(s,Tick+(Farm.Schedule(s.X,s.Y,s.Z,b,Kind,Stage,Tick,Time)??Stage));Farm.Done(s.X,s.Y,s.Z,b,b);continue;}Set(s,b+1);Farm.Done(s.X,s.Y,s.Z,b+1,b);}}
   }
  }
  public FarmAnswer Ask(PlantSpot s){return Farm.Ask(s.X,s.Y,s.Z,Plants.ContainsKey(s)?Plants[s]:0,Plants.ContainsKey(s)?Kind:PlantKind.Free,Stage,Time);}
 }
 static readonly FarmRules On=new FarmRules(true);static readonly PlantSpot P=new PlantSpot(0,61,0);
 /// <summary>Days until a plant is ripe, or null after limit days.</summary>
 static double? Days(Field f,double limit,PlantSpot? at=null){var s=at??P;f.Set(s,1);ulong start=f.Time;for(double d=0;d<limit;d+=.5){f.Run(.5);if(f.Plants[s]==3)return (f.Ripe[s]-start)/24000.0;}return null;}
 static void Kinds()
 {
  foreach(var n in new[]{"plantedCorn1","plantedPotato2","plantedBlueberry1","plantedCotton1","plantedGraceCorn2","plantedPumpkin1","plantedCoffee1","plantedHop1","plantedGoldenrod1","plantedChrysanthemum2"})Check(FarmClimate.Kind(n)==PlantKind.Crop,n);
  Check(FarmClimate.Kind("plantedMushroom1")==PlantKind.Mushroom&&FarmClimate.Kind("plantedYucca2")==PlantKind.Arid&&FarmClimate.Kind("plantedAloe1")==PlantKind.Arid&&FarmClimate.Kind("plantedSnowberry1")==PlantKind.Cold&&FarmClimate.Kind("treePlantedOak1m")==PlantKind.Tree,"special kinds");
  foreach(var n in new[]{"mushroomBiome1","mushroomRadiated01","plantedtreeGrassSeed1","treeOakLrg01","",null})Check(FarmClimate.Kind(n)==PlantKind.Free,"left to the game: "+n);Check(FarmClimate.Kind("otherMod","mushroom")==PlantKind.Mushroom&&FarmClimate.Kind("plantedCorn1","Free")==PlantKind.Free&&FarmClimate.Kind("plantedCorn1","nonsense")==PlantKind.Crop&&FarmClimate.Kind("plantedCorn1","77")==PlantKind.Crop,"property of other mods");
  foreach(PlantKind k in Enum.GetValues(typeof(PlantKind)))if(k!=PlantKind.Free){double last=FarmClimate.Warmth(k,-40);for(double t=-40;t<70;t+=.05){double v=FarmClimate.Warmth(k,t);Check(v>=0&&v<=1&&Math.Abs(v-last)<.02,"no jump "+k+" "+t);last=v;}}
 }
 static void Climate()
 {
  // Mean and extremes at the height of the land, by season and biome.
  foreach(SeasonBiome b in Enum.GetValues(typeof(SeasonBiome))){string line="  "+b.ToString().PadRight(10);for(int q=0;q<4;q++){double min=99,max=-99;for(int i=0;i<=200;i++){double t=FarmClimate.Outside(Year(0,1000),b,60,0);var s=FarmClimate.At(Year(0,1000,0),(ulong)((q+i/200.0)/4*999.9*24000));t=FarmClimate.Outside(s,b,60,s.WorldTime/24000*24000+13000);min=Math.Min(min,t);max=Math.Max(max,t);}line+="  "+(Season)q+" "+min.ToString("F0")+".."+max.ToString("F0");
    if(b==SeasonBiome.Desert)Check(min>0,"desert day above zero");if(b==SeasonBiome.Snow)Check(max<=2.01,"snow country cold "+max);if(b==SeasonBiome.Forest){if(q==1)Check(min>18&&max<32,"forest summer "+min+" "+max);if(q==3)Check(min<0&&max<8,"forest winter "+min+" "+max);}}Console.WriteLine(line+" °C at 13:00");}
  var now=Year(.5);Check(FarmClimate.At(now,now.WorldTime+28*24000).Position==now.Position&&FarmClimate.At(now,now.WorldTime-28*24000*3).Position==now.Position&&FarmClimate.At(now,now.WorldTime-7*24000).Season==Season.Summer,"earlier and later");
 }
 static void Outdoors()
 {
  // Planted at the start of each season, in each biome. Days of 60 minutes: the game needs 2.1 days.
  foreach(SeasonBiome b in Enum.GetValues(typeof(SeasonBiome)))foreach(PlantKind k in new[]{PlantKind.Crop,PlantKind.Mushroom,PlantKind.Tree,PlantKind.Arid,PlantKind.Cold})
  {
   string line="  "+(b+" "+k).PadRight(20);var v=new double?[4];for(int q=0;q<4;q++){var f=new Field(new Model{Country=b},Year(q/4.0+.02),null,On){Kind=k};v[q]=Days(f,5);line+=" "+(Season)q+"="+(v[q].HasValue?v[q].Value.ToString("F1"):"-");}Console.WriteLine(line);
   if(k==PlantKind.Crop){if(b==SeasonBiome.Forest)Check(v[1]<2.5&&v[2]<4&&!v[3].HasValue&&(v[0]==null||v[0]>3),"crops in the forest");else Check(v.All(d=>!d.HasValue),"no crops outside in "+b);}
   if(k==PlantKind.Mushroom&&(b==SeasonBiome.Burnt||b==SeasonBiome.Wasteland))Check(v[0].HasValue&&v[1].HasValue&&v[2].HasValue,"mushrooms in "+b);if(k==PlantKind.Arid&&b==SeasonBiome.Desert)Check(v[1]<3,"yucca in the desert");
  }
  var loose=new Field(new Model{Country=SeasonBiome.Burnt},Year(.3),null,new FarmRules(true,false));Check(Days(loose,6)<4,"rule: every biome");var winter=new Field(new Model(),Year(.76),null,new FarmRules(true,true,false));Check(winter.Farm.Rules.WinterRest==false,"rule: no winter rest");var fast=new Field(new Model(),Year(.3),null,new FarmRules(true,true,true,true,200));Check(Days(fast,6)<1.3,"rule: speed");
 }
 static void Years()
 {
  // One field over two whole years, sown again when ripe. Nothing may vanish, and growth must stop in every winter for any length of a year.
  foreach(int days in new[]{8,28,56,112})
  {
   var f=new Field(new Model(),Year(0,days),null,On);var spots=Enumerable.Range(0,12).Select(i=>new PlantSpot(i*2,61,0)).ToArray();foreach(var s in spots)f.Set(s,1);var ripe=new int[4];var growing=new int[4];for(int d=0;d<days*2;d++){f.Run(1);int q=(int)f.Season.Season;foreach(var s in spots){if(f.Plants[s]==3){ripe[(int)FarmClimate.At(f.Season,f.Ripe[s]).Season]++;f.Set(s,1);}else growing[q]++;}Check(f.Plants.Count==spots.Length,"no plant vanishes");}
   Console.WriteLine("  year of "+days+" days: harvests per plant and year "+string.Join(" ",ripe.Select((n,i)=>(Season)i+"="+(n/24.0).ToString("F1"))));Check(ripe[1]>0&&ripe[3]==0,"summer yes, winter no ("+days+"): "+string.Join(",",ripe));
  }
  // The season changes while the plant grows: it waits through the winter with its progress and goes on in spring.
  var w=new Field(new Model(),Year(.70),null,On);w.Set(P,1);w.Run(1);double grown=w.Ask(P).Grown;Check(grown>0||w.Plants[P]==2,"started in autumn "+grown);w.Run(3);int stage=w.Plants[P];grown=w.Ask(P).Grown;w.Run(3);var a=w.Ask(P);Check(w.Season.Season==Season.Winter&&w.Plants[P]==stage&&a.Grown==grown&&a.Growth.Factor==0&&(a.Growth.Cause==GrowthCause.Winter||a.Growth.Cause==GrowthCause.Frost),"rests in winter "+a.Growth.Cause);Check(a.Damage>0,"frost leaves damage "+a.Damage);w.Run(11);Check(w.Plants[P]==3&&w.Ask(P).Damage<.5,"ripe in spring");
  var mild=new Field(new Model(),Year(.80),null,new FarmRules(true,true,true,false));mild.Set(P,1);mild.Run(4);Check(mild.Ask(P).Damage==0,"rule: no frost damage");
 }
 static void Away()
 {
  // The chunk is not loaded for a long time. Result must match a field that was always loaded.
  foreach(double start in new[]{.1,.3,.55,.72})foreach(double away in new[]{1.0,4,9,20}){var a=new Field(new Model(),Year(start),null,On);var b=new Field(new Model(),Year(start),null,On);a.Set(P,1);b.Set(P,1);a.Run(.4);b.Run(.4);a.Run(away);b.Run(away,false);a.Run(.1);b.Run(.1);double ga=a.Plants[P]+a.Ask(P).Grown,gb=b.Plants[P]+b.Ask(P).Grown;Check(Math.Abs(ga-gb)<.12,"away "+start+" "+away+": "+ga.ToString("F2")+" "+gb.ToString("F2"));}
  // A clock set by an administrator does not grow plants.
  var c=new Field(new Model(),Year(.3),null,On);c.Set(P,1);c.Run(.3);double before=c.Ask(P).Grown;c.Time+=24000*50;c.Season=new SeasonRecord(true,28,c.Season.Position,c.Time,1);c.Run(.1);Check(c.Ask(P).Grown-before<.2,"world time set forward");c.Time-=24000*40;c.Season=new SeasonRecord(true,28,c.Season.Position,c.Time,1);c.Run(1.5);Check(c.Plants[P]>1,"and back");
 }
 static void Rooms()
 {
  var m=new Model();m.House(0,0,7,7,4);var r=Room.Survey(m,3,61,3);Check(r.State==RoomState.Closed&&r.Cells==196&&r.Glass==49&&r.Sunlit==49&&r.Earth==49&&r.Solid==112,"closed house "+r.State+" cells="+r.Cells+" glass="+r.Glass+" sun="+r.Sunlit+" earth="+r.Earth+" solid="+r.Solid);
  m.Put(3,61,-1,0);m.Put(3,62,-1,0);r=Room.Survey(m,3,61,3);Check(r.State==RoomState.Leaking&&r.Openings==2,"open door "+r.State+" "+r.Openings);m.Put(3,61,-1,63);m.Put(3,62,-1,63);
  m.Put(3,61,-1,63,CellHull.Solid,CellDevice.Door);r=Room.Survey(m,3,61,3);Check(r.State==RoomState.Closed&&r.Devices.Count==1&&!r.Devices[0].Open,"closed door");m.Put(3,61,-1,0,CellHull.Solid,CellDevice.Door);r=Room.Survey(m,3,61,3);Check(r.Openings==1&&r.Devices.Single().Open,"open door is known");m.Put(3,61,-1,63);
  m.Cells.Remove(new PlantSpot(3,65,3));r=Room.Survey(m,1,61,1);Check(!r.Usable&&r.Opening.HasValue&&Math.Abs(r.Opening.Value.X-3)<=1,"hole in the roof "+r.State);m.Put(3,65,3,63,CellHull.Glass);
  for(int z=0;z<7;z++)for(int y=61;y<=64;y++)m.Put(-1,y,z,0);Check(Room.Survey(m,3,61,3).State==RoomState.Open,"missing wall");
  Check(Room.Survey(m,40,61,40).State==RoomState.Open,"open country");var huge=new Model();huge.House(0,0,39,39,6,CellHull.Solid);Check(Room.Survey(huge,5,61,5).State==RoomState.TooLarge,"hall too large");var hall=new Model();hall.House(0,0,60,4,3);Check(Room.Survey(hall,5,61,2).State==RoomState.TooLarge,"corridor too long");
  // Thin plates: closed only on one face. The roof plate lies on the lower or the upper face of its cell.
  foreach(byte side in new byte[]{1,2}){var t=new Model();t.House(0,0,5,5,3);for(int x=-1;x<=5;x++)for(int z=-1;z<=5;z++)t.Put(x,64,z,side,CellHull.Glass);r=Room.Survey(t,2,61,2);if(side==2)Check(r.State==RoomState.Closed&&r.Cells==75&&r.Sunlit==25,"plate below "+r.State+" "+r.Cells+" "+r.Sunlit);else Check(r.Usable||r.Openings>0,"plate above needs its sides closed "+r.State+" "+r.Openings);}
  var two=new Model();two.House(0,0,5,5,3);two.House(6,0,5,5,3);Check(!Room.Survey(two,2,61,2).Contains(8,61,2),"two rooms");two.Put(5,61,2,0);Check(Room.Survey(two,2,61,2).Contains(8,61,2),"joined by a door");
  var far=new Model{Here=false};Check(Room.Survey(far,0,61,0).State==RoomState.Unloaded,"not loaded");
 }
 static Model Green(SeasonBiome b,int heaters,int coolers=0,int fans=0,bool power=true){var m=new Model{Country=b};m.House(0,0,7,7,4);for(int i=0;i<heaters;i++)m.Device(i*6,61,6,CellDevice.Heater,power);for(int i=0;i<coolers;i++)m.Device(i*6,64,6,CellDevice.Cooler,power);for(int i=0;i<fans;i++)m.Device(3+i,64,6,CellDevice.Fan,power);return m;}
 static void Heat()
 {
  var spot=new PlantSpot(3,61,3);Action<string,Model,double,Func<double?,FarmAnswer,bool>> test=(name,m,progress,ok)=>{var f=new Field(m,Year(progress),null,On);var d=Days(f,5,spot);f.Plants[spot]=Math.Min(2,f.Plants[spot]);var a=f.Ask(spot);Console.WriteLine("  "+name.PadRight(38)+" outside "+a.Outside.ToString("F0")+" inside "+a.Inside.ToString("F0")+" ripe "+(d.HasValue?d.Value.ToString("F1")+" d":"no")+" "+a.Growth.Cause);Check(ok(d,a),name);};
  test("forest winter, 1 heater",Green(SeasonBiome.Forest,1),.80,(d,a)=>d<4);test("forest winter, heater without power",Green(SeasonBiome.Forest,1,0,0,false),.84,(d,a)=>d==null&&a.Growth.Cause==GrowthCause.NoPower);test("forest winter, no heater",Green(SeasonBiome.Forest,0),.84,(d,a)=>d==null&&a.Growth.Cause==GrowthCause.NoHeating);
  test("snow winter, 2 heaters",Green(SeasonBiome.Snow,2),.84,(d,a)=>d<4);test("snow winter, 1 heater",Green(SeasonBiome.Snow,1),.84,(d,a)=>d>2.2);test("snow summer, 1 heater",Green(SeasonBiome.Snow,1),.35,(d,a)=>d<3.5);test("burnt forest summer, no device",Green(SeasonBiome.Burnt,0),.35,(d,a)=>d.HasValue);
  test("desert summer, nothing",Green(SeasonBiome.Desert,0),.35,(d,a)=>d==null||d>2.6);test("desert summer, cooler",Green(SeasonBiome.Desert,0,2),.35,(d,a)=>d<2.5);test("desert winter",Green(SeasonBiome.Desert,1),.85,(d,a)=>d<3);test("wasteland winter, 1 heater",Green(SeasonBiome.Wasteland,1),.85,(d,a)=>d<3);
  var open=Green(SeasonBiome.Snow,2);for(int z=0;z<7;z++)for(int y=61;y<=64;y++)open.Put(-1,y,z,0);test("snow, wall missing",open,.3,(d,a)=>d==null&&a.Growth.Cause==GrowthCause.Leaking&&a.Opening.HasValue);
  // One heater cannot warm everything: bigger house, colder; far corner, colder.
  double last=99;foreach(int size in new[]{5,9,15,25}){var m=new Model{Country=SeasonBiome.Snow};m.House(0,0,size,size,4);m.Device(0,61,0,CellDevice.Heater);var r=Room.Survey(m,2,61,2);double free,t=RoomClimate.Settled(r,new RoomPower{Heaters=1,HeatersOn=1},-10,2,out free);Check(t<=last,"larger house is colder "+size+" "+t);last=t;}Check(last<0,"one heater does not warm a hall in the snow "+last);
  {var m=new Model{Country=SeasonBiome.Snow};m.House(0,0,30,6,3);for(int i=0;i<4;i++)m.Device(0,61,i,CellDevice.Heater);var g=new Greenhouse(1,Room.Survey(m,2,61,2),SeasonBiome.Snow);var s=Year(.35);g.Update(s,s.WorldTime,new RoomPower{Heaters=4,HeatersOn=4});double near=g.At(s,s.WorldTime,1,61,1),distant=g.At(s,s.WorldTime,22,61,1);Check(near>distant+4,"far corner is colder "+near+" "+distant);g.Update(s,s.WorldTime,new RoomPower{Heaters=4,HeatersOn=4,Fans=1,FansOn=1});Check(g.At(s,s.WorldTime,22,61,1)>distant,"fans spread the heat");}
  // Power fails and returns while the plant grows; afterwards also while nobody is there.
  var p=Green(SeasonBiome.Snow,2);var q=new Field(p,Year(.84),null,On);q.Set(spot,1);q.Run(.8);double with=q.Plants[spot]+q.Ask(spot).Grown;foreach(var k in p.On.Keys.ToArray())p.On[k]=false;q.Run(1);double without=q.Plants[spot]+q.Ask(spot).Grown;Check(with>1.3&&without-with<.25,"no growth without power "+with+" "+without);Check(q.Ask(spot).Growth.Cause==GrowthCause.NoPower,"and says why");q.Run(.7,false);double away=0;q.Run(.05);away=q.Plants[spot]+q.Ask(spot).Grown;Check(away-without<.05,"time without power while away "+away);foreach(var k in p.On.Keys.ToArray())p.On[k]=true;q.Run(1.5);Check(q.Plants[spot]+q.Ask(spot).Grown>away+.5,"power is back");
  // Blocks change: the wall is broken and repaired.
  var h=Green(SeasonBiome.Snow,2);var c=new Field(h,Year(.3),null,On);c.Set(spot,1);c.Run(.5);Check(c.Ask(spot).Growth.Factor>.9,"grows");for(int z=0;z<7;z++)for(int y=61;y<=64;y++){h.Put(-1,y,z,0);c.Farm.Changed(-1,y,z,0,true);}c.Run(.05);Check(c.Ask(spot).Growth.Factor==0&&c.Ask(spot).Growth.Cause==GrowthCause.Leaking,"broken wall "+c.Ask(spot).Growth.Cause);for(int z=0;z<7;z++)for(int y=61;y<=64;y++){h.Put(-1,y,z,63);c.Farm.Changed(-1,y,z,9,true);}c.Run(.05);Check(c.Ask(spot).Growth.Factor>.5,"repaired");Check(c.Farm.Rooms.Count==1,"one room");
  // A mushroom cellar needs no greenhouse.
  var cellar=new Model{Country=SeasonBiome.Forest};cellar.Ground=60;cellar.Put(0,64,0,63);var mush=new Field(cellar,Year(.84),null,On){Kind=PlantKind.Mushroom};Check(Days(mush,8)!=null,"mushrooms under a roof in winter");
 }
 static void Switching()
 {
  // Off: exactly the schedule of the game. Season off: the same.
  var off=new Field(new Model{Country=SeasonBiome.Snow},Year(.85));Check(Math.Abs(Days(off,4).Value-2.1)<.1&&off.Farm.Plants==0&&off.Farm.Looks==0,"rules off: as the game");var none=new Field(new Model{Country=SeasonBiome.Snow},null,null,On);Check(Math.Abs(Days(none,4).Value-2.1)<.1&&none.Farm.Plants==0,"seasons off: as the game");
  // On while plants of the game stand in winter: they wait, then switched off they go on, 50 times.
  var f=new Field(new Model(),Year(.78));for(int i=0;i<40;i++)f.Set(new PlantSpot(i,61,0),1);f.Run(.5);f.Farm.Configure(On,0);f.Run(3);Check(f.Plants.Values.All(b=>b==1),"switched on in winter: nobody grows");f.Farm.Configure(new FarmRules(false),1);f.Run(2.3);Check(f.Plants.Values.All(b=>b>=2)&&f.Farm.Plants==0,"switched off: the game grows them, ledger empty "+f.Farm.Plants+" "+f.Plants.Values.Min());
  var g=new Field(new Model(),Year(.3));for(int i=0;i<40;i++)g.Set(new PlantSpot(i,61,0),1);for(int i=0;i<50;i++){g.Farm.Configure(new FarmRules(i%2==0),g.Farm.Rules.Revision);g.Run(.05);}g.Run(2);Check(g.Plants.Count==40&&g.Plants.Values.All(b=>b==3),"50 times on and off: all ripe, none lost");
  Throws<InvalidOperationException>(()=>g.Farm.Configure(On,0),"outdated request");Throws<ArgumentOutOfRangeException>(()=>new FarmRules(true,true,true,true,5),"speed");
  var u=new Field(new Model(),Year(.3),null,On);u.Set(P,1);u.Farm.Fault("test",new InvalidOperationException());Check(!u.Farm.Active&&u.Reports.Count==1,"fault");u.Run(2.6);Check(u.Plants[P]==3,"after a fault the game grows the plants");
  var d=new Field(new Model(),Year(.3),null,On){Light=s=>false};d.Set(P,1);d.Run(2);Check(d.Plants[P]==1&&d.Ask(P).Growth.Cause==GrowthCause.Dark,"too dark: rule of the game stays "+d.Ask(P).Growth.Cause);d.Light=s=>true;d.Run(.1);Check(d.Plants[P]==2,"light again");
 }
 static void Storage()
 {
  var l=new PlantLedger();var random=new Random(3);for(int i=0;i<500;i++)l.Put(new Plant{X=random.Next(-9000000,9000000),Y=i%255,Z=-i,Block=random.Next(30000),Grown=random.NextDouble()*75600,Damage=random.NextDouble(),Tick=(ulong)i,World=(ulong)i*7});var b=l.Snapshot();var n=PlantLedger.Read(b);Check(n.Count==500&&n.Plants.All(p=>{var o=l.Find(p.X,p.Y,p.Z);return o!=null&&o.Block==p.Block&&o.Grown==p.Grown&&o.Damage==p.Damage&&o.Tick==p.Tick&&o.World==p.World;}),"round trip");for(int i=0;i<300;i++){var x=(byte[])b.Clone();x[random.Next(x.Length)]^=(byte)(1+random.Next(255));Throws<InvalidDataException>(()=>PlantLedger.Read(x),"damaged byte");}Throws<InvalidDataException>(()=>PlantLedger.Read(new byte[3]),"short");
  string folder=Path.Combine(Path.GetTempPath(),"iwe-farm-"+Guid.NewGuid().ToString("N"));try
  {
   var s=new FarmFiles(folder);bool rec;Check(s.LoadRules(out rec)==null&&s.LoadPlants(out rec)==null,"nothing yet");s.SaveRules(new FarmRules(true,true,true,true,100,1));s.SaveRules(new FarmRules(true,false,true,false,150,2));s.SavePlants(b);s.SavePlants(new PlantLedger().Snapshot());Check(s.LoadRules(out rec).Speed==150&&!rec&&s.LoadPlants(out rec).Count==0,"stored");
   File.WriteAllText(Path.Combine(folder,"farming.txt"),"x");File.WriteAllText(Path.Combine(folder,"farming-plants.bin"),"y");Check(s.LoadRules(out rec).Revision==1&&rec&&s.LoadPlants(out rec).Count==500&&rec,"previous state");s.SaveRules(new FarmRules(false,true,true,true,100,3));Check(File.ReadAllText(Path.Combine(folder,"farming.txt.damaged"))=="x","damaged file kept");
   File.WriteAllText(Path.Combine(folder,"farming.txt"),"x");File.WriteAllText(Path.Combine(folder,"farming.txt.previous"),"x");var c=new FarmController(s,()=>Year(.3),null);c.Start();c.Attach(new Model());Check(c.Faulted&&!c.Active&&c.Problem!=null,"unreadable rules: the game decides");c.Configure(On,0);Check(c.Active,"set again");
  }finally{foreach(var x in Directory.GetFiles(folder))File.Delete(x);Directory.Delete(folder);}
  // Restart in the middle of growth, and a crash that loses the last progress.
  var store=new Memory();var f=new Field(new Model(),Year(.3),store,On);f.Set(P,1);f.Run(.7);store.SavePlants(f.Farm.TakeChanges());Check(f.Farm.TakeChanges()==null,"no changes, nothing to write");double grown=f.Ask(P).Grown;var g=new Field(new Model(),f.Season,store){Tick=f.Tick,Time=f.Time};g.Plants[P]=1;g.At(P,g.Tick+30);g.Run(.02);Check(Math.Abs(g.Ask(P).Grown-grown)<.05,"progress after a restart "+grown+" "+g.Ask(P).Grown);store.Plants=null;var h=new Field(new Model(),f.Season,store){Tick=f.Tick,Time=f.Time};h.Plants[P]=1;h.At(P,h.Tick+30);h.Run(3);Check(h.Plants[P]==3,"lost progress loses no plant");
  store.Fail=new IOException("full");Throws<IOException>(()=>f.Farm.Configure(new FarmRules(false),f.Farm.Rules.Revision),"not stored, not applied");Check(f.Farm.Rules.Enabled,"still as before");
 }
 static void Messages()
 {
  var random=new Random(5);var full=new FarmFrame{X=-5,Y=61,Z=70000,Active=true,Answer=new FarmAnswer{Kind=PlantKind.Arid,Growth=new Growth(.5,12.5,GrowthCause.NoPower),Grown=.25,Damage=.5,Total=.625,Outside=-7,Inside=12.5,Room=RoomState.Leaking,Cells=196,Openings=2,Opening=new PlantSpot(-9,62,70001),Power=new RoomPower{Heaters=3,HeatersOn=1,Coolers=2,CoolersOn=2,Fans=1,Fire=900}}};
  using(var s=new MemoryStream()){full.Write(new BinaryWriter(s));Check(s.Length==FarmFrame.Bytes,"size "+s.Length);var b=s.ToArray();var r=FarmFrame.Read(new BinaryReader(new MemoryStream(b)));var a=r.Answer;Check(!r.Question&&r.Active&&r.X==-5&&r.Z==70000&&a.Kind==PlantKind.Arid&&a.Growth.Cause==GrowthCause.NoPower&&a.Growth.Factor==.5&&a.Grown==.25&&a.Total==.625&&a.Damage==.5&&a.Outside==-7&&a.Inside==12.5&&a.Room==RoomState.Leaking&&a.Opening.Value.X==-9&&a.Opening.Value.Z==70001&&a.Power.Heaters==3&&a.Power.Fire==900,"round trip");
   for(int n=0;n<b.Length;n++)try{FarmFrame.Read(new BinaryReader(new MemoryStream(b,0,n)));Check(false,"cut message "+n);}catch(IOException){checks++;}catch(InvalidDataException){checks++;}for(int i=0;i<3000;i++){var x=(byte[])b.Clone();for(int k=0;k<3;k++)x[random.Next(x.Length)]=(byte)random.Next(256);try{FarmText.Describe(Year(.3),FarmFrame.Read(new BinaryReader(new MemoryStream(x))).Answer);checks++;}catch(IOException){checks++;}catch(InvalidDataException){checks++;}}}
  using(var s=new MemoryStream()){new FarmFrame{Question=true,X=1,Y=2,Z=3}.Write(new BinaryWriter(s));Check(s.Length==13,"question "+s.Length);}foreach(GrowthCause c in Enum.GetValues(typeof(GrowthCause)))Check(FarmText.Reason(c).Length>3,"words for "+c);Console.WriteLine("  "+FarmText.Describe(Year(.8),full.Answer).Replace("\n"," | "));
 }
 static void Foliage()
 {
  // A year in small steps: few changes, no jump between neighbours, and the trees of the game in summer.
  Check(SeasonLook.Of(null).Neutral,"without seasons the trees of the game");int changes=0;var last=SeasonLook.Of(Year(0));double lr,lg,lb;last.Tint(out lr,out lg,out lb);double jump=0;
  for(int i=1;i<=4000;i++){var l=SeasonLook.Of(Year(i%4000/4000.0));if(l.Equals(last))continue;changes++;double r,g,b;l.Tint(out r,out g,out b);jump=Math.Max(jump,Math.Max(Math.Abs(r-lr),Math.Max(Math.Abs(g-lg),Math.Abs(b-lb))));Check(Math.Abs(l.Bare-last.Bare)<=1,"leaves fall step by step "+last+" > "+l);last=l;lr=r;lg=g;lb=b;}
  Check(changes>20&&changes<70,"changes a year "+changes);Check(jump<.25,"largest step of colour "+jump);Check(SeasonLook.Of(Year(.375)).Neutral,"summer");var autumn=SeasonLook.Of(Year(.66));double ar,ag,ab;autumn.Tint(out ar,out ag,out ab);Check(ar>1.9&&ag<.7&&autumn.Bare==0,"autumn is orange "+ar+" "+ag);Check(SeasonLook.Of(Year(.875)).Bare==SeasonLook.BareSteps,"winter is bare");
  // A model of wood and 500 leaves of two triangles each.
  var triangles=new List<int>();var leaf=new List<bool>();var uv=new List<float>();for(int i=0;i<300;i++){int v=leaf.Count;for(int k=0;k<3;k++)leaf.Add(false);triangles.AddRange(new[]{v,v+1,v+2});}for(int i=0;i<500;i++){int v=leaf.Count;for(int k=0;k<4;k++)leaf.Add(true);triangles.AddRange(new[]{v,v+1,v+2,v+2,v+1,v+3});}
  var all=triangles.ToArray();// Left half of the texture is bark, right half leaves with clear gaps.
  var bark=new byte[64*64*4];for(int i=0;i<64*64;i++){bool g=i%64>=32;bark[i*4]=(byte)(g?60:90);bark[i*4+1]=(byte)(g?100:70);bark[i*4+2]=40;bark[i*4+3]=(byte)(g&&i%5==0?0:255);}foreach(bool l in leaf){uv.Add(l?.6f+(uv.Count%7)*.05f:.1f+(uv.Count%5)*.05f);uv.Add((uv.Count%11)*.09f);}var groups=SeasonLook.Groups(all,uv.ToArray(),bark,64,64);Check(groups.Count(g=>g<0)==300&&groups.Where(g=>g>=0).Distinct().Count()==500,"wood and leaves are told apart");HashSet<int> before=null;
  for(int bare=0;bare<=SeasonLook.BareSteps;bare++){var look=new SeasonLook(0,0,bare);var left=look.Thin(all,groups);var kept=new HashSet<int>(Enumerable.Range(0,left.Length/3).Select(i=>left[i*3]));Check(Enumerable.Range(0,300).All(i=>kept.Contains(i*3)),"wood stays");int leaves=(left.Length/3-300);Check(leaves%2==0&&Math.Abs(leaves/1000.0-look.Leaves)<.07,"share of leaves "+bare+": "+leaves);if(before!=null)Check(kept.IsSubsetOf(before),"fallen leaves do not come back");before=kept;}
  var random=new Random(4);const int size=512;var picture=new byte[size*size*4];for(int i=0;i<size*size;i++){bool green=i%size>100;picture[i*4]=(byte)(green?60:90);picture[i*4+1]=(byte)(green?100:70);picture[i*4+2]=40;picture[i*4+3]=(byte)(random.Next(4)==0?0:255);}
  var same=(byte[])picture.Clone();new SeasonLook().Paint(same,size);Check(same.SequenceEqual(picture),"summer changes no pixel");var bareLook=new SeasonLook(0,SeasonLook.ColourSteps,SeasonLook.BareSteps);var p=(byte[])picture.Clone();var t=System.Diagnostics.Stopwatch.StartNew();bareLook.Paint(p,size);double ms=t.Elapsed.TotalMilliseconds;int wood=0,woodLeft=0,green1=0,green2=0;for(int i=0;i<size*size;i++){if(picture[i*4+3]==0){Check(p[i*4+3]==0,"clear pixels stay clear");continue;}if(i%size>100){green1++;if(p[i*4+3]>0)green2++;}else{wood++;if(p[i*4+3]>0)woodLeft++;}}Check(wood==woodLeft&&green2<green1*.08&&green2>0,"picture: "+green2+" of "+green1+" leaves");Console.WriteLine("  "+changes+" changes a year, largest step "+jump.ToString("F2")+", picture "+size+": "+ms.ToString("F1")+" ms");
 }
 /// <summary>Display for a plant: place on the way from seed to ripe, exact at every moment, and it changes nothing.</summary>
 static void Progress()
 {
  var map=PlantCourse.Map(new[]{new CourseStage{Block=1,Next=2,Ticks=Stage,Placeable=true},new CourseStage{Block=2,Next=3,Ticks=Stage},new CourseStage{Block=10,Next=11,Ticks=100,Placeable=true},new CourseStage{Block=11,Next=12,Ticks=300},new CourseStage{Block=20,Next=21,Ticks=50},new CourseStage{Block=30,Next=31,Ticks=5,Placeable=true},new CourseStage{Block=31,Next=30,Ticks=5},new CourseStage{Block=40,Next=41,Ticks=5,Placeable=true},new CourseStage{Block=41,Next=42,Ticks=5},new CourseStage{Block=42,Next=41,Ticks=5},new CourseStage{Block=50,Next=11,Ticks=5}});
  Check(map.Count==6&&map[1].Total(0)==0&&map[1].Total(.5)==.25&&map[2].Total(0)==.5&&map[3].Ripe&&map[3].Total(0)==1&&map[3].Seed==1,"two equal stages");Check(map[11].Before==.25&&Math.Abs(map[11].Total(.5)-.625)<1e-12&&map[12].Ripe&&map[11].Seed==10,"stages count by their time");Check(!map.ContainsKey(20)&&!map.ContainsKey(21)&&!map.ContainsKey(30)&&!map.ContainsKey(41)&&!map.ContainsKey(50),"wild plants and circles have no way");
  Check(map[2].Total(1)<1&&PlantCourse.Percent(map[2].Total(1))==99&&PlantCourse.Percent(1)==100&&PlantCourse.Percent(.2799999999)==28&&PlantCourse.Percent(.279)==27&&PlantCourse.Percent(-1)==0,"100 is ripe only");
  // Spring into the next winter and spring, looked at 200 times a day; the same field without looks must end equal.
  var random=new Random(9);foreach(double begin in new[]{.02,.45,.62,.7})
  {
   var store=new Memory();var f=new Field(new Model(),Year(begin),store,On);var twin=new Field(new Model(),Year(begin),null,On);f.Set(P,1);twin.Set(P,1);double sum=0,last=0,worst=0;int looks=0;bool still=false;double rate=0;
   for(int i=0;i<4000&&f.Plants[P]<3;i++)
   {
    double step=.005*(1+random.Next(4));ulong before=f.Tick;f.Run(step);twin.Run(step);if(f.Plants[P]==3)break;ulong? tick=f.Tick;var a=f.Farm.Ask(P.X,P.Y,P.Z,f.Plants[P],f.Kind,Stage,f.Time,tick);double total=map[f.Plants[P]].Total(a.Grown);looks++;
    // The same sum, done separately: ticks times the factor shown before and after this step.
    sum+=(f.Tick-before)*(rate+a.Growth.Factor)/2/(2.0*Stage);rate=a.Growth.Factor;worst=Math.Max(worst,Math.Abs(sum-total));Check(total>=last-1e-9&&total<1,"never back "+last+" > "+total);if(a.Growth.Factor==0&&total==last)still=true;last=total;Check(a.Tracked,"counted here");if(i==60){store.SavePlants(f.Farm.TakeChanges());var g=new Field(new Model(),f.Season,store){Tick=f.Tick,Time=f.Time};g.Plants[P]=f.Plants[P];var r=g.Farm.Ask(P.X,P.Y,P.Z,g.Plants[P],g.Kind,Stage,g.Time,g.Tick);Check(Math.Abs(r.Grown-a.Grown)<1e-9,"equal after a restart "+a.Grown+" "+r.Grown);}
   }
   Check(f.Plants[P]==3&&twin.Plants[P]==3&&f.Ripe[P]==twin.Ripe[P],"looking changes nothing");Check(last>.97,"last look before ripe "+last);Check(worst<.02,"sum of the factors against the display "+worst);if(begin>.6)Check(still,"stands still in the cold");Console.WriteLine("  planted at "+begin.ToString("F2")+" of the year: "+looks+" looks, last "+PlantCourse.Percent(last)+" %, largest difference to the sum of the factors "+(worst*100).ToString("F2")+" %");
  }
  var off=new Field(new Model(),Year(.3),null,On);off.Set(P,1);off.Run(.5);double had=off.Farm.Ask(P.X,P.Y,P.Z,1,off.Kind,Stage,off.Time,off.Tick).Grown;off.Farm.Configure(new FarmRules(false),off.Farm.Rules.Revision);double? left=off.Farm.Left(P.X,P.Y,P.Z,1,Stage,off.Tick+7560);Check(left.HasValue&&Math.Abs(left.Value-had-.1)<.04,"rules off, rest at the speed of the game "+had+" "+left);Check(off.Farm.Left(5,5,5,1,Stage,9)==null,"unknown plant");
  Func<double,Growth,double,string> say=(t,g,d)=>FarmText.Progress("Kartoffel (Saat)",new FarmAnswer{Total=t,Growth=g,Damage=d});var sun=new Growth(.75,12,GrowthCause.None){Source=LightSource.Sun};
  Check(say(.27,sun,0)=="Kartoffel\nWachstumsfortschritt: 27 %\nWachstumsfaktor: 0,75×","plain: "+say(.27,sun,0));sun=new Growth(0,15,GrowthCause.Night);Check(say(.61,sun,0)=="Kartoffel\nWachstumsfortschritt: 61 %\nWachstumsfaktor: 0,00× (Kein Licht)","night");
  var lamp=new Growth(1.25,18,GrowthCause.None){Source=LightSource.Lamp};Check(say(.61,lamp,0).EndsWith("Wachstumsfaktor: 1,25× (Künstliches Licht)"),"lamp");var ice=new Growth(0,-3,GrowthCause.Frost){Source=LightSource.Sun};Check(say(.61,ice,.01).EndsWith("0,00× (Zu kalt)\nPflanzenstatus: Froststress – Pflanze lebt"),"frost: "+say(.61,ice,.01));
  Check(say(.61,new Growth(0,-9,GrowthCause.Dead),1).EndsWith("(Erfroren)\nPflanzenstatus: erfroren – Pflanze ist tot"),"dead");Check(say(1,sun,0)=="Kartoffel\nWachstumsfortschritt: 100 %\nPflanzenstatus: reif","ripe");Check(FarmText.Plain("Mais")=="Mais"&&FarmText.Plain("(x)")=="(x)"&&FarmText.Plain(null)=="","names");
  foreach(GrowthCause c in Enum.GetValues(typeof(GrowthCause)))Check((FarmText.Brief(new Growth(0,5,c))==null)==(c==GrowthCause.None),"short words for "+c);
  var v=FarmViewSettings.Parse(null);Check(v.Hint&&!v.Progress,"off by default");v=FarmViewSettings.Parse("farmHint=0\n");Check(!v.Hint&&!v.Progress,"file of an older version");v.Progress=true;v=FarmViewSettings.Parse(v.Text().Replace("\n","\r\n"));Check(!v.Hint&&v.Progress,"kept");v=FarmViewSettings.Parse("\0garbage");Check(v.Hint&&!v.Progress,"damaged file");
 }
 static void Cost()
 {
  // 20,000 plants in all biomes and 60 greenhouses from late summer to late autumn, sown again when ripe.
  var m=new Model{Map=(x,z)=>(SeasonBiome)(((z/64)%5+5)%5)};for(int i=0;i<60;i++){m.House(i*12,2000+(i%5)*64,7,7,4);m.Device(i*12,61,2000+(i%5)*64,CellDevice.Heater);}var f=new Field(m,Year(.45,28),null,On);
  for(int i=0;i<18000;i++)f.Set(new PlantSpot(i%150,61,i/150*2),1);for(int i=0;i<60;i++)for(int k=0;k<36;k++)f.Set(new PlantSpot(i*12+k%6,61,2000+(i%5)*64+1+k/6),1);int count=f.Plants.Count;
  var clock=Stopwatch.StartNew();long calls=f.Calls;for(int d=0;d<8;d++){f.Run(1);foreach(var s in f.Plants.Where(p=>p.Value==3).Select(p=>p.Key).ToArray())f.Set(s,1);}double ms=clock.Elapsed.TotalMilliseconds;Console.WriteLine("  "+count+" plants, "+f.Farm.Rooms.Count+" rooms, 8 days: "+(f.Calls-calls)+" looks, "+(ms*1000/(f.Calls-calls)).ToString("F2")+" µs each with the scheduler of the test; surveys "+f.Farm.Surveys+", cells "+f.Farm.SurveyedCells);Check(f.Plants.Count==count,"none lost");Check(f.Farm.Rooms.Count==60,"rooms "+f.Farm.Rooms.Count);
  clock.Restart();var bytes=f.Farm.TakeChanges();Console.WriteLine("  snapshot of "+f.Farm.Plants+" plants: "+clock.Elapsed.TotalMilliseconds.ToString("F1")+" ms, "+bytes.Length/1024+" KB");
  clock.Restart();for(int i=0;i<20000;i++)f.Farm.Update(f.Tick,f.Time);Console.WriteLine("  tick without work, 60 rooms: "+(clock.Elapsed.TotalMilliseconds/20).ToString("F2")+" µs");clock.Restart();for(int i=0;i<20000;i++)f.Farm.Changed(5000+i,61,5,1,true);Console.WriteLine("  changed block far from rooms: "+(clock.Elapsed.TotalMilliseconds/20).ToString("F2")+" µs");
  // The largest single step of a survey.
  var big=new Model();big.House(0,0,30,30,6);double worst=0;for(int n=0;n<20;n++){var s=new RoomSurvey(3,61,3);bool end=false;while(!end){clock.Restart();end=s.Step(big,FarmController.CellsPerStep);if(n>2)worst=Math.Max(worst,clock.Elapsed.TotalMilliseconds);}}Console.WriteLine("  longest step of a survey (500 cells): "+worst.ToString("F2")+" ms");Check(worst<20,"step "+worst);
 }
 sealed class Steady:IPlantClimate{public Func<ulong,double> Degrees;public PlantKind Kind=PlantKind.Crop;public bool Ready{get{return true;}}public ulong Turn(ulong w){return ulong.MaxValue;}public Growth At(ulong w){double t=Degrees(w),f=GrowthFormula.Temperature(Kind,t);return new Growth(f,t,f>0?GrowthCause.None:t<0?GrowthCause.Frost:GrowthCause.Cold);}}
 /// <summary>Cold stops growth, only long or hard frost harms, and only then a plant dies. It is never removed.</summary>
 static void Frost()
 {
  var on=new FarmRules(true);Func<Plant,double,Func<ulong,double>,FrostRule,ulong,Plant> live=(p,hours,t,rule,step)=>{for(ulong w=0;w<(ulong)(hours*1000);w+=step){ulong d;PlantGrowth.Advance(p,1e12,on,new Steady{Degrees=t},p.Tick+step*3,p.World+step,out d,rule);}return p;};
  Func<Plant> fresh=()=>new Plant{World=240006000,Tick=1000000};Func<string,FrostRule> of=n=>FrostRule.Of(n,FarmClimate.Kind(n));
  string[] crops={"plantedCorn1","plantedPotato1","plantedPumpkin2","plantedCoffee1","plantedCotton1","plantedBlueberry2","plantedHop1","plantedGoldenrod1","plantedChrysanthemum1","plantedGraceCorn1","plantedMushroom1","plantedYucca1","plantedAloe1","plantedSnowberry1","treePlantedOak1m"};
  foreach(var n in crops)
  {
   var r=of(n);var kind=FarmClimate.Kind(n);Check(FarmClimate.Warmth(kind,r.Critical)==0||kind==PlantKind.Cold,"no harm while it still grows "+n);
   // A: 20 degrees by day, 5 at night. B: a few hours of light frost. C: weeks of hard frost.
   var a=live(fresh(),72,w=>w%24000>=6000&&w%24000<20000?20:5,r,800);Check(a.Damage==0&&!a.Dead&&a.Grown>0,"A cool nights "+n);
   var b=live(fresh(),24,w=>w%24000>=23000||w%24000<4000?-3:12,r,800);Check(!b.Dead&&b.Damage<.25,"B short frost "+n+" "+b.Damage);
   var c=fresh();double died=-1;for(int h=0;h<2000&&died<0;h++){live(c,1,w=>-22,r,500);if(c.Dead)died=h+1;}double mild=-1;c=fresh();for(int h=0;h<2000&&mild<0;h++){live(c,1,w=>r.Critical-1,r,500);if(c.Dead)mild=h+1;}
   Console.WriteLine("  "+n.PadRight(22)+" harm below "+r.Critical.ToString("F0").PadLeft(3)+" °C, dead after "+mild+" h one degree below, "+(died<0?"never":died+" h")+" at -22 °C");Check(mild>=40&&(died>=12||kind==PlantKind.Cold&&died<0),"never from one night "+n+" "+died);if(died>0){double grown=c.Grown;live(c,96,w=>21,r,500);Check(c.Dead&&c.Grown==grown,"dead stays dead "+n);}
  }
  Check(of("plantedCorn1").Critical>of("plantedBlueberry1").Critical&&FrostRule.Of("plantedCorn1",PlantKind.Crop,"-9,200").Critical==-9&&FrostRule.Of("plantedCorn1",PlantKind.Crop,"-9,200").Hours==200&&FrostRule.Of("plantedCorn1",PlantKind.Crop,"nonsense").Critical==-2&&FrostRule.Of("plantedCorn1",PlantKind.Crop,"-9,0").Critical==-2&&FrostRule.Of("grass",PlantKind.Free)==null,"by property");
  // Stress goes away in the warmth, slower where it is only not harmful; the step of the looks does not matter.
  var s=live(fresh(),12,w=>-8,of("plantedCorn1"),500);double hit=s.Damage;Check(hit>.2&&hit<.6,"a hard night "+hit);var warm=live(new Plant{Damage=hit,World=240000000},6,w=>18,of("plantedCorn1"),500);var cool=live(new Plant{Damage=hit,World=240000000},6,w=>1,of("plantedCorn1"),500);Check(warm.Damage<cool.Damage&&cool.Damage<hit,"recovers "+warm.Damage+" "+cool.Damage);var whole=live(fresh(),12,w=>-8,of("plantedCorn1"),12000);Check(Math.Abs(whole.Damage-hit)<1e-6,"one look or many "+whole.Damage+" "+hit);
  // In a field: late autumn frost nights, growth goes on by day; snow country kills, the block stays; a house with heating protects.
  var f=new Field(new Model(),Year(.68),null,on);f.Set(P,1);f.Run(2);double early=f.Plants[P]+f.Ask(P).Grown;Check(!f.Farm.Ledger.Any(p=>p.Dead)&&f.Plants[P]>=1&&early>1,"autumn field lives "+early);
  var snow=new Field(new Model{Country=SeasonBiome.Snow},Year(.80),null,on);snow.Set(P,1);snow.Run(6);var x=snow.Ask(P);Check(snow.Plants[P]==1&&x.Damage>=1&&x.Growth.Cause==GrowthCause.Dead&&x.Growth.Factor==0,"weeks of hard frost "+x.Damage+" "+x.Growth.Cause);Check(FarmText.Describe(snow.Season,x).Contains("erfroren"),"says so");
  var copy=PlantLedger.Read(snow.Farm.TakeChanges());Check(copy.Plants.Single().Dead,"still dead after a restart");snow.Run(15);Check(snow.Plants[P]==1&&snow.Ask(P).Damage>=1,"stays as it is in summer");
  var freed=new FarmRules(true,true,true,false);snow.Farm.Configure(freed,snow.Farm.Rules.Revision);snow.Run(.2);Check(snow.Ask(P).Damage==0,"an administrator can switch frost off; the plants live again");
  // Files of Seasons 3.0: damage of 1 was not death then.
  {var l=new PlantLedger();l.Put(new Plant{X=1,Y=2,Z=3,Block=4,Grown=5,Damage=1,Tick=6,World=7});var now=l.Snapshot();Check(PlantLedger.Read(now).Plants.Single().Dead,"new file");foreach(byte version in new byte[]{0x31,0x32}){/* rows of 48 bytes, without the stress of drought */var bytes=now.Take(40).Concat(now.Skip(48).Take(16)).Concat(new byte[32]).ToArray();bytes[0]=0x49;bytes[1]=0x57;bytes[2]=0x46;bytes[3]=version;var hash=AtomicFile.Hash(bytes,0,bytes.Length-32);Buffer.BlockCopy(hash,0,bytes,bytes.Length-32,32);var old=PlantLedger.Read(bytes).Plants.Single();Check(version==0x32?old.Dead&&old.Damage==1:!old.Dead&&old.Damage==.9,"no plant dies of the update "+old.Damage);Check(old.Grown==5&&old.Tick==6&&old.World==7&&old.Thirst==0,"old rows");}}
 }
 static int Main(string[] only)
 {
  foreach(var s in new Dictionary<string,Action>{{"kinds",Kinds},{"climate",Climate},{"outdoors",Outdoors},{"years",Years},{"frost",Frost},{"progress",Progress},{"away",Away},{"rooms",Rooms},{"heat",Heat},{"switching",Switching},{"storage",Storage},{"messages",Messages},{"foliage",Foliage},{"cost",Cost}}){if(only.Length>0&&!only.Contains(s.Key))continue;int c=checks,f=failures;var t=Stopwatch.StartNew();s.Value();Console.WriteLine((failures==f?"PASS":"FAIL")+" farming "+s.Key+" checks="+(checks-c)+" "+t.Elapsed.TotalSeconds.ToString("F1")+" s");}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" farming total checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
