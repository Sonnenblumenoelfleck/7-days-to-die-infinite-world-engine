// Light, heating networks, shared room climate and body temperature without the game. The world is a small model. What real lamps, pipes, power and
// fuel do is tested by the climate probes on the real server.
using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using InfiniteWorld.Core;
static class ClimateTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<40)Console.WriteLine("  FAIL "+what);}static bool Is(double a,double b,double by=1e-9){return Math.Abs(a-b)<=by;}
 static void Throws<T>(Action a,string what)where T:Exception{try{a();}catch(T){checks++;return;}catch(Exception e){Check(false,what+" gave "+e.GetType().Name);return;}Check(false,what);}
 const ulong Stage=75600;static SeasonRecord Year(double progress,ulong world=240013000){return new SeasonRecord(true,28,(long)(progress*28*24000)%(28*24000L),world,1);}
 static PlantSpot P(int x,int y,int z){return new PlantSpot(x,y,z);}
 sealed class Model:IClimateWorld
 {
  public readonly Dictionary<PlantSpot,ClimateCell> Cells=new Dictionary<PlantSpot,ClimateCell>();public readonly Dictionary<PlantSpot,NetPart> Parts=new Dictionary<PlantSpot,NetPart>();public readonly HashSet<PlantSpot> Off=new HashSet<PlantSpot>(),Gone=new HashSet<PlantSpot>();public readonly Dictionary<PlantSpot,Lamp> Bulbs=new Dictionary<PlantSpot,Lamp>();
  public SeasonBiome Country=SeasonBiome.Forest;public int Ground=60,Level=-1,LampScans;public Func<int,int,bool> Here=(x,z)=>true;public double FuelLeft=900;private readonly Dictionary<PlantSpot,int> tops=new Dictionary<PlantSpot,int>();
  public bool Loaded(int x,int z){return Here(x,z);}public ClimateCell Cell(int x,int y,int z){ClimateCell c;if(Cells.TryGetValue(P(x,y,z),out c))return c;return y<=Ground?new ClimateCell(63,CellHull.Earth):new ClimateCell();}
  public int Top(int x,int z){int t;return tops.TryGetValue(P(x,0,z),out t)?t:Ground;}
  public bool Biome(int x,int z,out SeasonBiome b){b=Country;return true;}public bool Running(RoomDevice d,out bool present){var p=P(d.X,d.Y,d.Z);present=Cells.ContainsKey(p)&&Cells[p].Device==d.Kind;return present&&!Off.Contains(p)&&(d.Kind!=CellDevice.Door||Cells[p].Blocked==0);}
  public NetPart Part(int x,int y,int z){NetPart n;return Parts.TryGetValue(P(x,y,z),out n)?n:new NetPart();}
  public IList<Lamp> Lamps(int cx,int cz){LampScans++;if(!Here(cx*16,cz*16))return null;return Bulbs.Values.Where(l=>l.At.X>>4==cx&&l.At.Z>>4==cz).ToList();}public bool Shining(Lamp l,out bool present){present=Bulbs.ContainsKey(l.At);return present&&!Off.Contains(l.At);}
  public int Sky(int x,int y,int z){if(Level>=0)return Level;for(int h=y;h<=Top(x,z);h++){var c=Cell(x,h,z);if((c.Blocked&3)!=0&&c.Hull!=CellHull.Glass)return 0;}return Top(x,z)>=y?13:15;}
  public void Burning(int cx,int cz,List<RoomDevice> found){foreach(var c in stoves)if(c.Key.X>>4==cx&&c.Key.Z>>4==cz&&!Off.Contains(c.Key)&&Cells.ContainsKey(c.Key))found.Add(new RoomDevice{X=c.Key.X,Y=c.Key.Y,Z=c.Key.Z,Kind=c.Value});}private readonly Dictionary<PlantSpot,CellDevice> stoves=new Dictionary<PlantSpot,CellDevice>();
  public double Fuel(RoomDevice d){return FuelLeft;}
  public void Put(int x,int y,int z,byte blocked,CellHull hull=CellHull.Solid,CellDevice device=CellDevice.None){Cells[P(x,y,z)]=new ClimateCell(blocked,hull,device);if(device>=CellDevice.Campfire&&device<=CellDevice.Generator&&device!=CellDevice.Door)stoves[P(x,y,z)]=device;else stoves.Remove(P(x,y,z));var k=P(x,0,z);int t;if(y>Ground&&(!tops.TryGetValue(k,out t)||t<y))tops[k]=y;}
  public void Clear(int x,int y,int z){Cells.Remove(P(x,y,z));Parts.Remove(P(x,y,z));Bulbs.Remove(P(x,y,z));int t=Ground;for(int h=Ground+40;h>Ground&&t==Ground;h--)if(Cells.ContainsKey(P(x,h,z)))t=h;tops[P(x,0,z)]=t;}
  /// <summary>A device or pipe as the game shows it: pipes close their block, devices let air pass.</summary>
  public void Device(int x,int y,int z,CellDevice d,byte ports=63){bool pipe=d==CellDevice.Pipe||d==CellDevice.InsulatedPipe||d==CellDevice.Duct;Put(x,y,z,(byte)(pipe?63:0),pipe?CellHull.Fixture:CellHull.Solid,d);if(HeatNetwork.IsAir(d)||HeatNetwork.IsWater(d)||HeatNetwork.Blower(d))Parts[P(x,y,z)]=new NetPart{Kind=d,Ports=ports};}
  public void Bulb(int x,int y,int z,string type="ceilingLight01_player",byte direction=1){Put(x,y,z,0);Bulbs[P(x,y,z)]=new Lamp{At=P(x,y,z),Type=LampType.Of(type),Direction=direction};}
  public void House(int x,int z,int w,int d,int h,CellHull roof=CellHull.Solid){for(int a=-1;a<=w;a++)for(int b=-1;b<=d;b++){bool wall=a<0||b<0||a==w||b==d;if(wall)for(int y=1;y<=h;y++)Put(x+a,Ground+y,z+b,63);Put(x+a,Ground+h+1,z+b,63,roof);}}
  /// <summary>Pipes along x at one height, each with a port at both ends.</summary>
  public void Line(int x0,int x1,int y,int z,CellDevice kind=CellDevice.Pipe){for(int x=x0;x<=x1;x++)Device(x,y,z,kind,kind==CellDevice.Duct?(byte)63:(byte)(8|32));}
 }
 sealed class Memory:IClimateStore{public ClimateRules R;public byte[] S;public ClimateRules LoadRules(out bool r){r=false;return R;}public void SaveRules(ClimateRules r){R=ClimateRules.Parse(r.Text);}public ClimateState LoadState(out bool r){r=false;return S==null?null:ClimateState.Read(S);}public void SaveState(byte[] b){S=b;}}
 sealed class FarmMemory:IFarmStore{public FarmRules LoadRules(out bool r){r=false;return new FarmRules(true);}public void SaveRules(FarmRules r){}public PlantLedger LoadPlants(out bool r){r=false;return null;}public void SavePlants(byte[] b){}}
 sealed class Site
 {
  public readonly Model World;public readonly ClimateController Climate;public readonly FarmController Farm;public SeasonRecord Season;public ulong Tick=1000000;public readonly Memory Store;public readonly List<string> Reports=new List<string>();public ulong Time{get{return Season.WorldTime;}}
  public Site(Model w,SeasonRecord s,ClimateRules rules=null,Memory store=null){World=w;Season=s;Store=store??new Memory{R=rules??new ClimateRules(true,true,true)};Climate=new ClimateController(Store,()=>Season,(a,e)=>Reports.Add(a));Farm=new FarmController(new FarmMemory(),()=>Season,(a,e)=>Reports.Add(a),Climate);Climate.Start();Farm.Start();Farm.Attach(w);}
  /// <summary>World hours, in steps of two seconds.</summary>
  public void Run(double hours){for(int i=0;i<(int)Math.Ceiling(hours*1000/40*3);i++)Step();}int third;public void Step(){Tick+=40;third++;Season=FarmClimate.At(Season,Season.WorldTime+(ulong)(third%3==0?14:13));for(int i=0;i<1;i++)Farm.Update(Tick,Time);}
  /// <summary>Lets surveys and networks finish without time passing.</summary>
  public void Settle(){for(int i=0;i<200;i++)Farm.Update(Tick+(ulong)i%2,Time);}
  public void At(double hour){ulong day=Season.WorldTime/24000*24000;Season=FarmClimate.At(Season,day+(ulong)(hour*1000));}
  public ClimatePoint See(PlantSpot p){Climate.At(p.X,p.Y,p.Z,Time);Settle();return Climate.At(p.X,p.Y,p.Z,Time);}
  public FarmAnswer Ask(PlantSpot p,PlantKind k=PlantKind.Crop){Farm.Ask(p.X,p.Y,p.Z,1,k,Stage,Time);Settle();return Farm.Ask(p.X,p.Y,p.Z,1,k,Stage,Time);}
  public void Changed(int x,int y,int z){Farm.Changed(x,y,z,0,true);}
 }
 static void Formula()
 {
  foreach(PlantKind k in Enum.GetValues(typeof(PlantKind)))
  {
   if(k==PlantKind.Free){Check(GrowthFormula.Temperature(k,-50)==1,"wild plants");continue;}var best=GrowthFormula.Best(k);double low,high;FarmClimate.Good(k,out low,out high);Check(low<best[0]&&best[1]<high,"best inside good "+k);for(double t=best[0];t<=best[1];t+=.5)Check(GrowthFormula.Temperature(k,t)==1.25,"exactly 1.25 at the optimum "+k+" "+t);
   double last=0;for(double t=-60;t<80;t+=.05){double v=GrowthFormula.Temperature(k,t);Check(v>=0&&v<=1.25&&Math.Abs(v-last)<.03,"continuous "+k+" "+t+" "+v);double w=FarmClimate.Warmth(k,t);Check(w<1?v==w:v>=1,"frost and heat as before "+k+" "+t);last=v;}Check(GrowthFormula.Temperature(k,-30)==0,"too cold "+k);
  }
  Check(Is(GrowthFormula.Temperature(PlantKind.Crop,13),1)&&Is(GrowthFormula.Temperature(PlantKind.Crop,32),1),"1.0 at the edge of the good range");Check(GrowthFormula.Temperature(PlantKind.Crop,8)<.5&&GrowthFormula.Temperature(PlantKind.Crop,38)<.7,"slow in the cold and the heat");
  for(int l=0;l<16;l++)Check(GrowthFormula.Sky(l)==(l>=11?1:l<=4?0:(l-4)/7.0),"sky "+l);for(int m=0;m<24000;m++)Check(GrowthFormula.Day(m/1000.0)==(m>=4000&&m<22000?1:0),"sun by day, none at night "+m);Check(GrowthFormula.NextTurn(1000,4,22)==4000&&GrowthFormula.NextTurn(4000,4,22)==22000&&GrowthFormula.NextTurn(23999,4,22)==28000&&GrowthFormula.NextTurn(240005000,4,22)==240022000,"next dawn or dusk");
 }
 /// <summary>A dark warm room with a plant, without and with lamps.</summary>
 static Site Dark(double target=21,int size=7)
 {
  var m=new Model();m.House(0,0,size,size,5);m.Device(0,61,0,CellDevice.Heater);m.Device(size-1,61,0,CellDevice.Heater);m.Put(size-1,61,size-1,0,CellHull.Solid,CellDevice.Thermostat);var s=new Site(m,Year(.1));// In spring, when it is colder outside than in the room.
  s.Settle();s.Climate.At(3,61,3,s.Time);s.Settle();for(int i=0;i<Math.Abs(target-20);i++)Check(s.Climate.Operate(size-1,61,size-1,target>20?1:-1),"thermostat can be turned");s.Run(6);s.At(13);return s;
 }
 static void Lamps()
 {
  var plant=P(3,61,3);var s=Dark();var a=s.Ask(plant);Check(a.Growth.Factor==0&&a.Growth.Light==0&&a.Growth.Cause==GrowthCause.Dark,"dark room without a lamp "+a.Growth.Factor+" "+a.Growth.Cause);Check(a.Growth.Warm==1.25,"optimal temperature "+a.Inside+" "+a.Growth.Warm);
  s.World.Bulb(3,65,3);s.Changed(3,65,3);a=s.Ask(plant);Check(a.Growth.Light==.25&&a.Growth.Warm==1.25&&a.Growth.Water==1,"lamp gives exactly a quarter "+a.Growth.Light);Check(a.Growth.Factor==.3125,"exactly 31.25 percent: "+a.Growth.Factor);Check(a.Growth.Source==LightSource.Lamp&&a.Lamp.Value.Equals(P(3,65,3))&&a.Growth.Cause==GrowthCause.LampOnly,"names the lamp");Console.WriteLine("  "+FarmText.Describe(s.Season,a).Replace("\n"," | "));
  // Growth over time: in one day of light a stage needs 63 minutes / 0.3125.
  {s.Farm.Schedule(3,61,3,1,PlantKind.Crop,Stage,s.Tick,s.Time);ulong start=s.Tick;double grown=0;for(int h=0;h<48;h++){s.Run(1);ulong delay;if(s.Farm.Due(3,61,3,1,PlantKind.Crop,Stage,0,s.Tick,s.Time,out delay))break;grown=s.Farm.Ledger.Single().Grown;}double share=grown/(s.Tick-start);Check(Is(share,.3125,.006),"day and night 31.25 percent over two days "+share);}
  s.World.Off.Add(P(3,65,3));s.Run(.1);a=s.Ask(plant);Check(a.Growth.Factor==0&&a.Growth.Light==0,"lamp without power "+a.Growth.Light);s.World.Off.Clear();s.Run(.1);
  // Two lamps: the stronger one, no sum.
  s.World.Bulb(4,65,3);s.Changed(4,65,3);Check(s.Ask(plant).Growth.Light==.25,"two lamps do not add up");s.World.Bulb(3,64,4,"IWE_growLight");s.Changed(3,64,4);a=s.Ask(plant);Check(a.Growth.Light==.8&&a.Lamp.Value.Equals(P(3,64,4)),"the strongest counts "+a.Growth.Light);s.World.Off.Add(P(3,64,4));s.Run(.1);Check(s.Ask(plant).Growth.Light==.25,"falls back to the other lamp");
  foreach(var x in new[]{P(4,65,3),P(3,64,4)}){s.World.Clear(x.X,x.Y,x.Z);s.Changed(x.X,x.Y,x.Z);}Check(s.Ask(plant).Growth.Light==.25,"first lamp again");
  // A wall or floor between lamp and plant.
  for(int x=0;x<7;x++)for(int z=0;z<7;z++)s.World.Put(x,63,z,63);for(int x=0;x<7;x++)s.Changed(x,63,3);Check(s.Ask(plant).Growth.Light==0,"closed floor keeps the light away");for(int x=0;x<7;x++)for(int z=0;z<7;z++)s.World.Put(x,63,z,63,CellHull.Glass);s.Changed(3,63,3);Check(s.Ask(plant).Growth.Light==.25,"glass lets it pass");
  // Range of each type, in all directions, in the open at night.
  foreach(var t in LampType.Known)
  {
   if(t.Square)continue;
   var m=new Model();var night=new Site(m,Year(.35));night.At(1);m.Bulb(0,80,0,t.Name);int far=0,down=0,up=0;for(int d=1;d<16;d++){if(night.Ask(P(d,79,0)).Growth.Light>0)far=d;if(night.Ask(P(0,80-d,0)).Growth.Light>0)down=d;if(night.Ask(P(0,80+d,0)).Growth.Light>0)up=d;}Console.WriteLine("  "+t.Name.PadRight(26)+" side "+far+" down "+down+" up "+up+" factor "+t.Factor+(t.Edge<t.Factor?" to "+t.Edge:"")+", "+t.Watts+" W");Check(far==(int)t.Range&&down==(int)t.Down&&up==(int)t.Up,"range of "+t.Name+": "+far+" "+down+" "+up);
   if(t.Name!="IWE_growLight")for(int x=-8;x<=8;x++)for(int z=-8;z<=8;z++)for(int y=-9;y<=2;y++){double l=t.At(x,y,z,1);Check(l==0||l==.25,"ordinary lamp never more than a quarter");}
  }
  Check(LampType.Of("candleWall")==null&&LampType.Of("lightPorchWhite")==null&&LampType.Of("x","5,5,1,0.5").Factor==.5&&LampType.Of("ceilingLight01_player","off")==null&&LampType.Of("x","50,5,1,0.5")==null&&LampType.Of("x","a,b")==null,"only known lamps, others by property");
  var cone=LampType.Of("x","8,8,8,.5,8,.5,45");Check(cone.At(5,0,0,5)==.5&&cone.At(-5,0,0,5)==0&&cone.At(0,-5,0,5)==0&&cone.At(0,-5,0,1)==.5,"direction");
  // A lamp behind the wall of the next chunk, and a change there.
  {var m=new Model();var n=new Site(m,Year(.35));n.At(1);m.Bulb(18,63,3);Check(n.Ask(P(14,61,3)).Growth.Light==.25,"lamp in the next chunk");int scans=m.LampScans;for(int i=0;i<50;i++)n.Ask(P(14,61,3));Check(m.LampScans==scans,"no new search without a change");for(int y=61;y<=65;y++)for(int z=-5;z<12;z++)m.Put(16,y,z,63);n.Changed(16,61,3);Check(n.Ask(P(14,61,3)).Growth.Light==0,"new wall");}
 }
 /// <summary>The four grow lights: exact squares, heights, factors, direction, walls, overlap, and growth over whole days and nights.</summary>
 static void GrowLights()
 {
  var want=new[]{new{N=1,Side=3,F=.5,W=200,G=.625},new{N=2,Side=5,F=.75,W=400,G=.9375},new{N=3,Side=5,F=1.0,W=800,G=1.25},new{N=4,Side=7,F=.75,W=600,G=.9375}};Check(LampType.Known.Count(l=>l.Square)==4,"four classes");
  foreach(var q in want)
  {
   string name="IWE_growLight"+q.N;var t=LampType.Of(name);Check(t.Square&&t.Side==q.Side&&t.Factor==q.F&&t.Watts==q.W,name+" values");int lit=0;
   for(int y=-8;y<=3;y++)for(int x=-9;x<=9;x++)for(int z=-9;z<=9;z++){double l=t.At(x,y,z,1);bool inside=Math.Abs(x)<=q.Side/2&&Math.Abs(z)<=q.Side/2&&y<=-1&&y>=-5;Check(l==(inside?q.F:0),name+" at "+x+" "+y+" "+z+": "+l);if(y==-3&&l>0)lit++;for(int d=0;d<6;d++)if(d!=1)Check(t.At(x,y,z,d)==0,"not hung downwards");}Check(lit==q.Side*q.Side,name+" lights "+lit);
   // The same through the whole controller, in a closed room at night, for every height.
   var s=Dark(21,11);s.At(1);foreach(int h in new[]{62,63,64,65}){s.World.Bulb(5,h,5,name);s.Changed(5,h,5);int n=0;for(int x=0;x<11;x++)for(int z=0;z<11;z++){if((x==0||x==10)&&(z==0||z==10))continue;var a=s.Ask(P(x,61,z));bool inside=Math.Abs(x-5)<=q.Side/2&&Math.Abs(z-5)<=q.Side/2;Check(a.Growth.Light==(inside?q.F:0),name+" from "+h+" at "+x+" "+z+": "+a.Growth.Light);if(a.Growth.Light>0){n++;Check(a.Growth.Source==LightSource.Lamp&&a.Lamp.Value.Equals(P(5,h,5)),"source");if(a.Growth.Warm==1.25)Check(a.Growth.Factor==q.G,name+" at the best temperature "+a.Growth.Factor);}}Check(n==q.Side*q.Side,name+" "+n+" plants from height "+h);s.World.Clear(5,h,5);s.Changed(5,h,5);}
   // Two days and nights below the lamp: night is no loss.
   s=Dark();s.World.Bulb(3,64,3,name);s.Changed(3,64,3);s.Ask(P(3,61,3));const double target=1e9;s.Farm.Schedule(3,61,3,1,PlantKind.Crop,(ulong)target,s.Tick,s.Time);double night=0,day=0,last=0;ulong before=s.Tick,nightTicks=0,dayTicks=0;
   for(int i=0;i<48;i++){double hour=s.Time%24000/1000.0;s.Run(1);ulong delay;s.Farm.Due(3,61,3,1,PlantKind.Crop,(ulong)target,0,s.Tick,s.Time,out delay);double g=s.Farm.Ledger.Single().Grown;if(hour>=22||hour<3){night+=g-last;nightTicks+=s.Tick-before;}else if(hour>=5&&hour<21){day+=g-last;dayTicks+=s.Tick-before;}last=g;before=s.Tick;}
   Console.WriteLine("  "+name+" "+q.Side+"x"+q.Side+" light "+q.F+" "+q.W+" W: day "+(day/dayTicks).ToString("F4")+" night "+(night/nightTicks).ToString("F4"));Check(Is(night/nightTicks,q.G,.02)&&Is(day/dayTicks,q.G,.02),"day and night alike");
   // Power failure in the middle of a night, seen only afterwards.
   s.At(23);double was=s.Farm.Ledger.Single().Grown;ulong d2;s.Farm.Due(3,61,3,1,PlantKind.Crop,(ulong)target,0,s.Tick,s.Time,out d2);was=s.Farm.Ledger.Single().Grown;ulong t0=s.Tick;s.Run(1);ulong t1=s.Tick;s.World.Off.Add(P(3,64,3));s.Run(1);s.Farm.Due(3,61,3,1,PlantKind.Crop,(ulong)target,0,s.Tick,s.Time,out d2);double got=s.Farm.Ledger.Single().Grown-was;Check(Is(got/(t1-t0),q.G,.03),"counts until the moment of the failure "+got/(t1-t0));Check(s.Ask(P(3,61,3)).Growth.Factor==0&&s.Ask(P(3,61,3)).Growth.Cause==GrowthCause.LampOff,"names the lamp without power");
  }
  // Overlap: the strongest counts. Walls: closed floor stops, glass does not.
  {var s=Dark();var p=P(3,61,3);s.World.Bulb(3,64,3,"IWE_growLight3");s.World.Bulb(4,64,3);s.World.Bulb(2,64,3,"IWE_growLight1");s.World.Bulb(3,64,4,"IWE_growLight4");s.Changed(3,64,3);s.At(1);var a=s.Ask(p);Check(a.Growth.Light==1&&a.Growth.Factor==1.25,"strongest of four "+a.Growth.Light);s.World.Off.Add(P(3,64,3));s.Run(.05);Check(s.Ask(p).Growth.Light==.75,"next strongest");s.World.Off.Add(P(3,64,4));s.Run(.05);Check(s.Ask(p).Growth.Light==.5,"then the small one");s.World.Off.Add(P(2,64,3));s.Run(.05);Check(s.Ask(p).Growth.Light==.25,"then the ordinary lamp");s.World.Off.Clear();s.Run(.05);for(int x=0;x<7;x++)for(int z=0;z<7;z++)s.World.Put(x,63,z,63);s.Changed(3,63,3);Check(s.Ask(p).Growth.Light==0,"no light through a closed floor");for(int x=0;x<7;x++)for(int z=0;z<7;z++)s.World.Put(x,63,z,63,CellHull.Glass);s.Changed(3,63,3);Check(s.Ask(p).Growth.Light==1,"light through glass");}
  {var s=Dark();s.World.Bulb(3,64,3,"IWE_growLight3",5);s.Changed(3,64,3);Check(s.Ask(P(3,61,3)).Growth.Light==0,"a lamp on the wall that shines sideways");}
  Check(LampType.Of("x","square,5,4,0.6").Side==5&&LampType.Of("x","square,4,4,0.6")==null&&LampType.Of("x","square,5,40,0.6")==null&&LampType.Of("x","square,5,4,2")==null,"grow light of another mod");Check(LampType.Of("IWE_growLight").Watts==25&&!LampType.Of("IWE_growLight").Square,"old lamp as before");
 }
 /// <summary>A field without a lamp over dawn and dusk with looks at any distance: the sum has to be exactly the daylight.</summary>
 static void DayAndNight()
 {
  foreach(ulong step in new ulong[]{300,800,1000,2400,7300,24000,61000})
  {
   var s=new Site(new Model{Level=15},Year(.35));s.At(0);s.Farm.Schedule(3,61,3,1,PlantKind.Tree,1000000000,s.Tick,s.Time);ulong world=s.Time,start=world;s.World.Country=SeasonBiome.Forest;double warm=0;ulong lightTicks=0;
   while(world<start+96000){ulong next=Math.Min(start+96000,world+step);for(ulong w=world;w<next;w++)if(w%24000>=4000&&w%24000<22000)lightTicks+=3;s.Tick+=(next-world)*3;s.Season=FarmClimate.At(s.Season,next);world=next;ulong d;s.Farm.Due(3,61,3,1,PlantKind.Tree,1000000000,0,s.Tick,s.Time,out d);}
   var p=s.Farm.Ledger.Single();warm=p.Grown/lightTicks;Check(warm>.99&&warm<=1.25,"only daylight counts, step "+step+": "+warm);s.At(23);ulong e;s.Farm.Due(3,61,3,1,PlantKind.Tree,1000000000,0,s.Tick,s.Time,out e);double at=s.Farm.Ledger.Single().Grown;s.Tick+=15000;s.Season=FarmClimate.At(s.Season,s.Time+5000-1);s.Farm.Due(3,61,3,1,PlantKind.Tree,1000000000,0,s.Tick,s.Time,out e);Check(s.Farm.Ledger.Single().Grown==at,"nothing at all in the night "+(s.Farm.Ledger.Single().Grown-at));Check(s.Ask(P(3,61,3),PlantKind.Tree).Growth.Cause==GrowthCause.Night,"names the night");
  }
  // Saved in the night and read again: the same progress, no second counting.
  {var s=new Site(new Model{Level=15},Year(.35));s.At(12);s.Farm.Schedule(3,61,3,1,PlantKind.Tree,1000000000,s.Tick,s.Time);s.Run(12);ulong d;s.Farm.Due(3,61,3,1,PlantKind.Tree,1000000000,0,s.Tick,s.Time,out d);var p=s.Farm.Ledger.Single();var q=PlantLedger.Read(s.Farm.TakeChanges()).Plants.Single();Check(q.Grown==p.Grown&&q.Tick==p.Tick&&q.World==p.World&&q.Damage==p.Damage,"progress of the night survives a restart");}
 }
 static void Sun()
 {
  var spot=P(3,61,3);var m=new Model();m.House(0,0,7,7,4,CellHull.Glass);m.Device(0,61,0,CellDevice.Heater);var s=new Site(m,Year(.35));s.Settle();s.Run(3);s.At(13);var a=s.Ask(spot);Check(a.Growth.Light==1&&a.Growth.Source==LightSource.Sun,"sun through a glass roof "+a.Growth.Light);s.At(1);a=s.Ask(spot);Check(a.Growth.Light==0&&a.Growth.Cause==GrowthCause.Night,"night "+a.Growth.Cause);m.Bulb(3,64,3);s.Changed(3,64,3);a=s.Ask(spot);Check(a.Growth.Light==.25,"lamp at night");s.At(13);a=s.Ask(spot);Check(a.Growth.Light==1&&a.Growth.Source==LightSource.Sun,"sun beats the lamp");s.At(5);a=s.Ask(spot);Check(a.Growth.Light==1&&a.Growth.Source==LightSource.Sun,"after dawn "+a.Growth.Light);s.At(3.9);Check(s.Ask(spot).Growth.Light==.25,"before dawn only the lamp");s.At(21.9);Check(s.Ask(spot).Growth.Light==1,"sun until dusk");s.At(22);Check(s.Ask(spot).Growth.Light==.25,"dusk");
  var open=new Site(new Model(),Year(.35));open.At(13);a=open.Ask(P(3,61,3));Check(a.Growth.Light==1&&a.Growth.Factor>1,"field in summer "+a.Growth.Factor);Check(Is(a.Growth.Factor,a.Growth.Warm),"product");open.At(0);Check(open.Ask(P(3,61,3)).Growth.Factor==0,"no growth at night");Check(open.Ask(P(3,61,3),PlantKind.Mushroom).Growth.Factor>0&&open.Ask(P(3,61,3),PlantKind.Mushroom).Growth.Source==LightSource.NotNeeded,"mushrooms need no light");
  // A whole day outside in summer: about as fast as the game.
  double sum=0;for(int h=0;h<48;h++){open.At(h/2.0);sum+=open.Ask(P(3,61,3)).Growth.Factor/48;}Console.WriteLine("  field in summer, mean of a day: "+(sum*100).ToString("F0")+" % of the speed of the game");Check(sum>.7&&sum<1.1,"balance outside "+sum);
  open.At(13);open.Farm.Water=(x,y,z)=>.5;Check(Is(open.Ask(P(3,61,3)).Growth.Factor,a.Growth.Warm*0+open.Ask(P(3,61,3)).Growth.Warm*.5),"water is part of the product");open.Farm.Water=(x,y,z)=>1;
  // Switched off: the formula has no part in it.
  var off=new Site(new Model(),Year(.35),new ClimateRules());off.At(1);a=off.Ask(P(3,61,3));Check(a.Growth.Source==LightSource.Game&&a.Growth.Factor==1,"switch off: as before "+a.Growth.Factor);
  // Night is no damage, hard frost is, and so is extreme heat.
  var cold=new Site(new Model{Country=SeasonBiome.Snow},Year(.85));cold.At(13);cold.Farm.Schedule(3,61,3,1,PlantKind.Cold,Stage,cold.Tick,cold.Time);
  Check(GrowthFormula.Scorching(PlantKind.Crop)==46,"heat damage starts at "+GrowthFormula.Scorching(PlantKind.Crop));
 }
 /// <summary>Boiler and pump outside the house, pipe through the wall, radiator and thermostat in the room.</summary>
 static Model Heated(SeasonBiome b=SeasonBiome.Snow,CellDevice pipe=CellDevice.InsulatedPipe,int length=4,int radiators=3,int boilers=1)
 {
  var m=new Model{Country=b};m.House(0,0,7,7,4);for(int i=0;i<boilers;i++)m.Device(-length-3-i,61,3,CellDevice.Boiler);m.Device(-length-2,61,3,CellDevice.Pump);m.Line(-length-1,-1,61,3,pipe);for(int i=0;i<radiators;i++)m.Device(i,61,3,CellDevice.Radiator);m.Put(6,62,0,0,CellHull.Solid,CellDevice.Thermostat);return m;
 }
 static NetAnswer Net(Site s,int x=0,int y=61,int z=3){s.Climate.Network(x,y,z);s.Settle();var n=s.Climate.Network(x,y,z);Check(n.HasValue,"network known");return n??new NetAnswer();}
 static void Pipes()
 {
  var inside=P(3,62,5);var s=new Site(Heated(),Year(.85));double cold=s.See(inside).Outside;s.Run(8);var c=s.See(inside);var n=Net(s);Console.WriteLine("  "+ClimateText.Network(n).Replace("\n"," | "));Check(n.Fault==NetFault.None&&n.Parts==10&&n.Sources==1&&n.PumpsOn==1&&n.Ends==3,"network "+n.Fault+" "+n.Parts);Check(c.Inside&&c.Temperature>19&&c.Temperature<21,"room is heated through the pipe "+cold+" > "+c.Temperature);Check(c.Room==RoomState.Closed,"a pipe through the wall leaves no hole");
  // Each interruption stops the heat, and the room cools slowly.
  Action<string,Action<Model,Site>,Action<Model,Site>,NetFault> cut=(name,breaks,mends,fault)=>{breaks(s.World,s);s.Run(.05);var f=Net(s);Check(f.Fault==fault,name+": "+f.Fault);double before=s.See(inside).Temperature;s.Run(.3);double soon=s.See(inside).Temperature;Check(soon>before-6&&soon<before,name+": cools slowly "+before+" "+soon);s.Run(12);double later=s.See(inside).Temperature;Check(later<cold+8,name+": no heat any more "+later);mends(s.World,s);s.Run(10);Check(s.See(inside).Temperature>19,name+": works again "+s.See(inside).Temperature+" "+Net(s).Fault);};
  cut("missing pipe",(m,x)=>{m.Clear(-3,61,3);x.Changed(-3,61,3);},(m,x)=>{m.Device(-3,61,3,CellDevice.InsulatedPipe,40);x.Changed(-3,61,3);},NetFault.OpenEnd);
  cut("damaged pipe",(m,x)=>{var p=m.Parts[P(-3,61,3)];p.Damaged=true;m.Parts[P(-3,61,3)]=p;x.Changed(-3,61,3);},(m,x)=>{var p=m.Parts[P(-3,61,3)];p.Damaged=false;m.Parts[P(-3,61,3)]=p;x.Changed(-3,61,3);},NetFault.Damaged);
  cut("turned pipe",(m,x)=>{m.Device(-3,61,3,CellDevice.InsulatedPipe,4|16);x.Changed(-3,61,3);},(m,x)=>{m.Device(-3,61,3,CellDevice.InsulatedPipe,40);x.Changed(-3,61,3);},NetFault.OpenEnd);
  cut("no power at the boiler",(m,x)=>m.Off.Add(P(-7,61,3)),(m,x)=>m.Off.Clear(),NetFault.SourceOff);cut("no power at the pump",(m,x)=>m.Off.Add(P(-6,61,3)),(m,x)=>m.Off.Clear(),NetFault.PumpOff);
  cut("closed valve",(m,x)=>{m.Device(-3,61,3,CellDevice.Valve);x.Changed(-3,61,3);x.Settle();Check(x.Climate.Operate(-3,61,3,-1),"valve can be closed");},(m,x)=>Check(x.Climate.Operate(-3,61,3,1),"valve can be opened"),NetFault.ValveClosed);
  {var m=Heated();m.Clear(-6,61,3);m.Device(-6,61,3,CellDevice.InsulatedPipe,40);var t=new Site(m,Year(.85));t.See(inside);t.Run(4);Check(Net(t).Fault==NetFault.NoPump&&t.See(inside).Temperature<cold+8,"without a pump "+Net(t).Fault);}
  {var m=Heated();m.Clear(-7,61,3);m.Device(-7,61,3,CellDevice.Radiator);var t=new Site(m,Year(.85));t.See(inside);t.Run(4);Check(Net(t).Fault==NetFault.NoSource&&t.See(inside).Temperature<cold+8,"radiators without a source "+Net(t).Fault);}
  {var m=Heated();for(int i=0;i<3;i++)m.Clear(i,61,3);m.Device(0,61,3,CellDevice.Pipe,8);var t=new Site(m,Year(.85));t.See(inside);Check(Net(t).Fault==NetFault.NoConsumer,"source without radiators "+Net(t).Fault);Check(Net(t).Delivered==0,"no heat without a radiator");}
  // Pipes side by side are not connected, branches and vertical pipes are.
  {var m=new Model();m.Line(0,5,61,0);m.Line(0,5,61,1);var t=HeatNetwork.Follow(m,P(0,61,0),p=>false);Check(t.Parts.Count==6&&t.Open.HasValue,"parallel pipes are two networks "+t.Parts.Count);m=new Model();m.Device(0,61,0,CellDevice.Boiler);m.Device(1,61,0,CellDevice.Pipe,8|1);for(int y=62;y<70;y++)m.Device(1,y,0,CellDevice.Pipe,3);m.Device(1,70,0,CellDevice.Pipe,2|32|4);m.Device(2,70,0,CellDevice.Radiator);m.Device(1,70,1,CellDevice.Pump);t=HeatNetwork.Follow(m,P(2,70,0),p=>false);Check(t.Parts.Count==13&&!t.Open.HasValue&&t.Boilers.Count==1&&t.Pumps.Count==1,"corner, riser and branch "+t.Parts.Count+" "+t.Open);}
  // Two separate circuits; removing one pipe cuts one network into two; a ring holds.
  {var m=Heated();var t=new Site(m,Year(.85));m.Device(-3,80,3,CellDevice.Pump);m.Device(-3,80,4,CellDevice.Radiator);Net(t);Net(t,-3,80,3);Check(t.Climate.Networks.Count==2&&Net(t,-3,80,3).Parts==2,"separate circuits");m.Clear(-3,61,3);t.Changed(-3,61,3);t.Settle();Check(t.Climate.Networks.Count==3&&t.Climate.NetworkAt(0,61,3)!=t.Climate.NetworkAt(-6,61,3),"cut in two "+t.Climate.Networks.Count);m.Device(-3,61,3,CellDevice.InsulatedPipe,40);t.Changed(-3,61,3);t.Settle();Check(t.Climate.Networks.Count==2,"joined again "+t.Climate.Networks.Count);}
  // Parts that are not loaded.
  {var m=Heated();m.Here=(x,z)=>x>=-4;var t=new Site(m,Year(.85));t.See(inside);Check(Net(t).Fault==NetFault.Partial,"not loaded "+Net(t).Fault);m.Here=(x,z)=>true;t.Run(.2);Check(Net(t).Fault==NetFault.None,"loaded later "+Net(t).Fault);m.Here=(x,z)=>x>=-4;t.Changed(-1,61,3);t.Run(.3);Check(Net(t).Fault==NetFault.None,"stays known while a part is unloaded "+Net(t).Fault);}
 }
 static void Power()
 {
  var inside=P(3,62,5);Func<Model,double> warm=m=>{var s=new Site(m,Year(.85));s.See(inside);s.Run(9);s.At(13);s.Run(2);return s.See(inside).Temperature;};
  double one=warm(Heated(radiators:1)),three=warm(Heated(radiators:3));Check(three>one+5,"more radiators heat more "+one+" "+three);double plain=warm(Heated(pipe:CellDevice.Pipe,length:300)),insulated=warm(Heated(pipe:CellDevice.InsulatedPipe,length:300));Check(insulated>plain+2,"long pipes lose heat, insulated less "+plain+" "+insulated);
  // One boiler, many rooms: everybody gets less. Large hall: cold.
  Func<int,int,double> rooms=(count,boilers)=>{var m=new Model{Country=SeasonBiome.Snow};for(int i=0;i<boilers;i++)m.Device(-3-i,61,3,CellDevice.Boiler);m.Device(-2,61,3,CellDevice.Pump);for(int i=0;i<boilers-1;i++)m.Device(-2,62+i,3,CellDevice.Pump);for(int k=0;k<count;k++){m.House(k*8,0,7,7,4);}for(int k=0;k<count;k++){m.Device(k*8-1,61,3,CellDevice.Pipe,40);for(int i=0;i<7;i++)m.Device(k*8+i,61,3,CellDevice.Radiator);}
    var s=new Site(m,Year(.85));for(int k=0;k<count;k++)s.See(P(k*8+3,62,5));s.Run(8);double sum=0;for(int k=0;k<count;k++)sum+=s.See(P(k*8+3,62,5)).Temperature;var n=Net(s,-2,61,3);Check(n.Delivered<=n.Available+1&&n.Available<=boilers*9000,"not more heat than there is "+n.Delivered+" "+n.Available);return sum/count;};
  double r1=rooms(1,1),r6=rooms(6,1),r6b=rooms(6,4);Console.WriteLine("  snow winter, one boiler: 1 room "+r1.ToString("F1")+" °C, 6 rooms "+r6.ToString("F1")+" °C; four boilers, 6 rooms "+r6b.ToString("F1")+" °C");Check(r1>19&&r6<12&&r6b>r6+5,"power is shared "+r1+" "+r6+" "+r6b);
  {var m=new Model{Country=SeasonBiome.Snow};m.House(0,0,38,38,4);m.Device(-3,61,3,CellDevice.Boiler);m.Device(-2,61,3,CellDevice.Pump);m.Device(-1,61,3,CellDevice.Pipe,40);for(int i=0;i<8;i++)m.Device(i,61,3,CellDevice.Radiator);var s=new Site(m,Year(.85));s.See(inside);s.Run(10);var c=s.See(inside);Check(c.Inside&&c.Temperature<10,"one boiler does not heat a hall "+c.Temperature+" volume "+c.Volume);}
  // Open door and window.
  {var s=new Site(Heated(),Year(.85));s.See(inside);s.Run(8);double shut=s.See(inside).Temperature;s.World.Put(3,61,7,0,CellHull.Solid,CellDevice.Door);s.World.Put(3,62,7,0);s.Changed(3,61,7);s.Changed(3,62,7);s.Run(6);var c=s.See(inside);Check(c.Inside&&c.Temperature<shut-.5||c.Loss>100,"open door costs heat "+shut+" "+c.Temperature+" loss "+c.Loss);long walks=s.Climate.Surveys;s.Run(5);Check(s.Climate.Surveys-walks<=1,"no endless survey with an open door "+(s.Climate.Surveys-walks));s.World.Clear(3,65,3);s.Changed(3,65,3);for(int z=0;z<7;z++)for(int y=61;y<=64;y++){s.World.Clear(7,y,z);s.Changed(7,y,z);}s.Run(1);Check(!s.See(inside).Inside,"wall gone: no room");}
  // Outside temperatures and the thermostat.
  {var s=new Site(Heated(SeasonBiome.Forest),Year(.85));s.See(inside);s.Run(6);for(int i=0;i<40;i++)s.Climate.Operate(6,62,0,1);Check(s.Climate.Target(P(6,62,0))==ClimateController.HighestTarget,"upper limit");for(int i=0;i<10;i++)s.Climate.Operate(6,62,0,-1);s.Run(8);Check(Is(s.See(inside).Temperature,25,1.6),"target 25: "+s.See(inside).Temperature);int switches=0;bool last=false;double min=99,max=0;var g=s.Climate.RoomAt(3,62,5);for(int i=0;i<2400;i++){s.Step();if(g.Calling!=last){switches++;last=g.Calling;}min=Math.Min(min,g.Temperature);max=Math.Max(max,g.Temperature);}Check(min>23.4&&max<26.1&&switches>=2&&switches<60,"hysteresis "+min+" "+max+" switched "+switches);Check(!s.Climate.Operate(3,61,3,1),"nothing to operate elsewhere");for(int i=0;i<40;i++)s.Climate.Operate(6,62,0,-1);Check(s.Climate.Target(P(6,62,0))==5,"lower limit");s.Run(10);Check(s.See(inside).Temperature<12,"turned down "+s.See(inside).Temperature);}
  // Switch off: pipes do nothing, and the room is an ordinary greenhouse.
  {var s=new Site(Heated(),Year(.85),new ClimateRules(false,false,true));s.See(inside);s.Run(6);Check(!s.Climate.Network(0,61,3).HasValue&&s.See(inside).Temperature<0,"networks off "+s.See(inside).Temperature);}
 }
 static Model Stove(CellDevice fire,int size=5,int height=3,SeasonBiome b=SeasonBiome.Forest){var m=new Model{Country=b};m.House(0,0,size,size,height);m.Put(1,61,1,0,CellHull.Solid,fire);return m;}
 static void Fires()
 {
  var near=P(2,61,2);Func<Model,double> warm=m=>{var s=new Site(m,Year(.85));s.See(near);s.Run(5);return s.See(near).Temperature-s.See(near).Outside;};double none=warm(Stove(CellDevice.None)),camp=warm(Stove(CellDevice.Campfire)),forge=warm(Stove(CellDevice.Forge)),gen=warm(Stove(CellDevice.Generator)),hall=warm(Stove(CellDevice.Forge,15,6));Console.WriteLine("  small room in winter, degrees above outside: nothing "+none.ToString("F1")+", generator "+gen.ToString("F1")+", campfire "+camp.ToString("F1")+", forge "+forge.ToString("F1")+"; forge in a hall "+hall.ToString("F1"));Check(none<1&&gen>none+1&&camp>gen&&forge>camp+2&&hall<forge/2,"differences between fires");
  var off=Stove(CellDevice.Campfire);off.Off.Add(P(1,61,1));Check(warm(off)<1,"fire that is out");var two=Stove(CellDevice.Campfire);two.Put(3,61,3,0,CellHull.Solid,CellDevice.Campfire);Check(warm(two)>camp*1.5,"two fires");
  // Goes out: a forge stays warm longer than a campfire, then both are cold.
  foreach(var kind in new[]{CellDevice.Campfire,CellDevice.Forge}){var s=new Site(Stove(kind),Year(.85));s.See(near);s.Run(5);s.World.Off.Add(P(1,61,1));s.Run(.5);double left=s.Climate.RoomAt(2,61,2).Power.Fire;Check(kind==CellDevice.Forge?left>700:left<200,"embers "+kind+" "+left);s.Run(5);Check(s.Climate.RoomAt(2,61,2).Power.Fire==0,"cold at last");}
  // A fire heats a circuit without electricity for the source; no fuel, no heat.
  {var m=Heated(SeasonBiome.Forest);m.Clear(-7,61,3);m.Device(-7,61,3,CellDevice.Exchanger);m.Put(-7,61,4,0,CellHull.Solid,CellDevice.Forge);var s=new Site(m,Year(.85));var at=P(3,62,5);s.See(at);s.Run(8);var n=Net(s);Check(n.Fault==NetFault.None&&n.Available>4500&&n.Fuel==900&&s.See(at).Temperature>18,"forge heats the circuit "+n.Fault+" "+n.Available+" "+s.See(at).Temperature);m.Off.Add(P(-7,61,4));s.Run(8);Check(Net(s).Fault==NetFault.SourceOff&&s.See(at).Temperature<12,"no fuel "+Net(s).Fault);m.Off.Clear();m.Device(-7,62,3,CellDevice.Exchanger);m.Device(-8,61,3,CellDevice.Exchanger);m.Put(-8,61,4,0);s.Changed(-7,62,3);s.Changed(-8,61,3);s.Run(1);Check(Net(s).Sources==1,"one fire heats only once "+Net(s).Sources);}
  // Warmth close to a fire: open air, distance, several, walls.
  {var m=new Model();m.Put(0,61,0,0,CellHull.Solid,CellDevice.Campfire);var s=new Site(m,Year(.85));double a=s.Climate.FireNear(1,61,0),b=s.Climate.FireNear(4,61,0),c=s.Climate.FireNear(9,61,0);Check(a==16&&b>0&&b<a&&c==0,"distance "+a+" "+b+" "+c);m.Put(2,61,0,0,CellHull.Solid,CellDevice.Forge);Check(s.Climate.FireNear(1,61,0)==20,"the warmest counts");m.Off.Add(P(0,61,0));m.Off.Add(P(2,61,0));Check(s.Climate.FireNear(1,61,0)==0,"out");}
  {var m=Stove(CellDevice.Campfire);var s=new Site(m,Year(.85));s.See(near);Check(s.Climate.FireNear(2,61,2)>0&&s.Climate.FireNear(1,61,-2)==0,"not through the wall");}
 }
 static void Air()
 {
  // Heater and cooler outside, fan, duct through the wall, outlet inside.
  Func<SeasonBiome,double,CellDevice,CellDevice,Site> build=(b,when,source,second)=>{var m=new Model{Country=b};m.House(0,0,7,7,4);m.Device(-5,62,3,source);if(second!=CellDevice.None)m.Device(-4,62,4,second);m.Device(-4,61,3,CellDevice.Fan);m.Line(-4,-1,62,3,CellDevice.Duct);m.Device(0,62,3,CellDevice.Outlet);m.Device(0,63,3,CellDevice.Outlet);m.Put(6,62,0,0,CellHull.Solid,CellDevice.Thermostat);return new Site(m,Year(when));};var at=P(3,62,5);
  var s1=build(SeasonBiome.Forest,.85,CellDevice.Heater,CellDevice.Heater);s1.See(at);s1.Run(8);var n=Net(s1,-2,62,3);Console.WriteLine("  "+ClimateText.Network(n).Replace("\n"," | "));Check(n.Air&&n.Fault==NetFault.None&&s1.See(at).Temperature>18.5,"warm air "+n.Fault+" "+s1.See(at).Temperature);s1.World.Off.Add(P(-4,61,3));s1.Run(8);Check(Net(s1,-2,62,3).Fault==NetFault.PumpOff&&s1.See(at).Temperature<12,"without the fan "+s1.See(at).Temperature);
  var s2=build(SeasonBiome.Desert,.35,CellDevice.Cooler,CellDevice.Cooler);s2.See(at);s2.Run(8);s2.At(13);s2.Run(3);Check(s2.See(at).Outside>35&&s2.See(at).Temperature<30,"cold air "+s2.See(at).Outside+" "+s2.See(at).Temperature+" "+Net(s2,-2,62,3).Fault);
  // Fresh air: an outlet under the sky. Glass house in the sun.
  {var m=new Model();m.House(0,0,7,7,4,CellHull.Glass);m.Put(6,62,0,0,CellHull.Solid,CellDevice.Thermostat);m.Device(-3,62,3,CellDevice.Outlet);m.Device(-2,61,3,CellDevice.Fan);m.Line(-2,-1,62,3,CellDevice.Duct);m.Device(0,62,3,CellDevice.Outlet);var s=new Site(m,Year(.35));s.See(at);s.At(13);s.Run(1);double hot=s.See(at).Temperature;m.Off.Add(P(-2,61,3));s.At(10);s.Run(4);double without=s.See(at).Temperature;Check(Net(s,-1,62,3).Ends==1&&without>hot+.3,"fresh air cools a glass house "+hot+" "+without);}
  // A heater at a duct does not heat its own room as well.
  {var m=new Model{Country=SeasonBiome.Forest};m.House(0,0,5,5,3);m.House(20,0,5,5,3);m.Device(1,61,1,CellDevice.Heater);m.Line(2,19,61,1,CellDevice.Duct);m.Device(2,62,1,CellDevice.Fan);m.Device(20,61,1,CellDevice.Outlet);m.Device(21,61,1,CellDevice.Outlet);var s=new Site(m,Year(.85));s.See(P(3,61,3));s.See(P(22,61,3));s.Run(6);double here=s.See(P(3,61,3)).Temperature,there=s.See(P(22,61,3)).Temperature;Check(there>here+5,"heat arrives at the outlet "+here+" "+there);}
 }
 static void Bodies()
 {
  Func<Exposure,double,Body,Body> go=(e,minutes,b)=>{b=b??new Body();e.Known=true;double last=b.Core;for(int i=0;i<minutes*30;i++){b.Step(e,2);Check(Math.Abs(b.Core-last)<1.5,"no jump of the body "+last+" "+b.Core);last=b.Core;}return b;};
  var naked=go(new Exposure{Air=0},20,null);Check(naked.Core<50&&naked.Core>32&&naked.Cold==0,"cold without clothes "+naked.Core);var snow=go(new Exposure{Air=-18,Wind=.5},12,null);Check(snow.Core<=32,"freezing in the snow "+snow.Core);double cold=0,heat=0;for(int i=0;i<4;i++)Body.Wears(false,false,true,false,ref cold,ref heat);var dressed=go(new Exposure{Air=-18,Wind=.5,Cold=cold+5},12,null);Check(dressed.Core>snow.Core+15,"clothes help "+dressed.Core);
  var shelter=go(new Exposure{Air=-15,Inside=true,Covered=true,Wind=1,Rain=1},12,null);var open=go(new Exposure{Air=-15,Wind=1,Rain=1},12,null);Check(shelter.Wet==0&&shelter.Core>open.Core+8&&shelter.Core<50,"an unheated house keeps wind and rain away but is cold "+shelter.Core+" "+open.Core);var heated=go(new Exposure{Air=20,Inside=true,Covered=true},10,snow);Check(heated.Core>65,"a heated room warms "+heated.Core);
  // Heating fails: slowly cold.
  double c1=go(new Exposure{Air=-10,Inside=true,Covered=true},1,heated).Core;Check(c1>55,"one minute without heating is no problem "+c1);Check(go(new Exposure{Air=-10,Inside=true,Covered=true},15,heated).Core<36,"but later it is");
  // Long extreme cold: weak after minutes, damage much later, never at once.
  var b1=new Body();double weak=0,harm=0;for(int i=0;i<3600;i++){b1.Step(new Exposure{Air=-25,Wind=1,Known=true},2);if(weak==0&&b1.Cold>=Body.Weak)weak=i*2/60.0;if(harm==0&&b1.Cold>=1)harm=i*2/60.0;}Console.WriteLine("  −25 °C, storm, no clothes: weak after "+weak.ToString("F0")+" min, health falls after "+harm.ToString("F0")+" min");Check(weak>4&&harm>weak+3&&harm<30,"time to react "+weak+" "+harm);go(new Exposure{Air=21,Inside=true,Covered=true},10,b1);Check(b1.Cold==0&&b1.Core>65,"recovers "+b1.Cold+" "+b1.Core);
  var wet=go(new Exposure{Air=5,Rain=1},10,null);Check(wet.Wet>.9&&wet.Core<go(new Exposure{Air=5},10,null).Core-5,"wet is colder "+wet.Core);go(new Exposure{Air=5,Covered=true,Fire=16},8,wet);Check(wet.Wet<.1&&wet.Core>60,"a fire dries and warms "+wet.Wet+" "+wet.Core);Check(go(new Exposure{Air=8,InWater=true},1,null).Wet==1,"water");
  double hc=0,hh=0;for(int i=0;i<4;i++)Body.Wears(false,false,true,false,ref hc,ref hh);var desert=go(new Exposure{Air=42},15,null);var armour=go(new Exposure{Air=42,Heat=hh},15,null);Check(desert.Core>85&&armour.Core>desert.Core+3,"heat, worse in heavy armour "+desert.Core+" "+armour.Core);Check(go(new Exposure{Air=24,Inside=true,Covered=true},10,desert).Core<78,"cool room helps");Check(go(new Exposure{Air=22},60,null).Core==70,"comfortable");var still=new Body{Core=40};still.Step(new Exposure{Air=-40},2);Check(still.Core==40,"unknown surroundings change nothing");still.Step(new Exposure{Air=-40,Known=true},1e6);Check(still.Core>38,"a long absence is no shock "+still.Core);
  for(int p=0;p<4;p++){var s=new Site(new Model(),Year(p/4.0+.1));s.At(13);double day=s.See(P(0,61,0)).Temperature;s.At(2);double night=s.See(P(0,61,0)).Temperature;Console.WriteLine("  forest "+(Season)p+": "+day.ToString("F0")+"/"+night.ToString("F0")+" °C, body without clothes "+Body.Settles(Body.Feels(new Exposure{Air=day},0)).ToString("F0")+"/"+Body.Settles(Body.Feels(new Exposure{Air=night},0)).ToString("F0")+", medium armour "+Body.Settles(Body.Feels(new Exposure{Air=day,Cold=12},0)).ToString("F0")+"/"+Body.Settles(Body.Feels(new Exposure{Air=night,Cold=12},0)).ToString("F0"));}
 }
 static void Places()
 {
  var s=new Site(new Model(),Year(.85),new ClimateRules(false,false,true));var c=s.See(P(0,61,0));Check(c.Known&&!c.Inside&&!c.Covered&&c.Temperature==c.Outside,"open country");var m=s.World;for(int x=-2;x<=2;x++)for(int z=-2;z<=2;z++)m.Put(x,64,z,63);c=s.See(P(0,61,0));Check(!c.Inside&&c.Covered&&c.Temperature==c.Outside,"roof without walls "+c.Covered);
  // A cave: never as cold as outside.
  var cave=new Model{Ground=60};for(int x=0;x<30;x++)for(int y=30;y<33;y++)for(int z=0;z<3;z++)cave.Cells[P(x,y,z)]=new ClimateCell();for(int i=0;i<29;i++)cave.Cells[P(29,33+i,1)]=new ClimateCell();var k=new Site(cave,Year(.85));c=k.See(P(5,31,1));Check(c.Covered&&(c.Underground||c.Inside)&&c.Temperature>c.Outside-1,"cave "+c.Underground+" "+c.Inside+" "+c.Temperature+" outside "+c.Outside);
  // Same answer for plants and players, several rooms at once, no repeated look.
  var h=new Model{Country=SeasonBiome.Snow};for(int i=0;i<20;i++){h.House(i*10,0,7,7,4,CellHull.Glass);h.Device(i*10,61,0,CellDevice.Heater);}var t=new Site(h,Year(.85));for(int i=0;i<20;i++)t.Climate.At(i*10+3,61,3,t.Time);t.Settle();t.Run(4);long surveys=t.Climate.Surveys;Check(surveys==20,"one look per room "+surveys);for(int i=0;i<20;i++){var p=t.Climate.At(i*10+3,61,3,t.Time);var a=t.Farm.Ask(i*10+3,61,3,1,PlantKind.Crop,Stage,t.Time);Check(p.Inside&&Is(p.Temperature,a.Growth.Temperature,1e-6)&&p.RoomId==a.RoomId,"plants and players see the same "+p.Temperature+" "+a.Growth.Temperature);}t.Run(5);Check(t.Climate.Surveys==surveys,"nothing is looked at again");
  Check(!new Site(new Model(),Year(.85),new ClimateRules()).Climate.SurvivalActive,"switches");var none=new Site(new Model(),Year(.85));none.Season=null;none.Farm.Update(1,1);Check(!none.Climate.Active&&!none.Climate.LightActive&&!none.Climate.At(0,61,0,5).Known,"seasons off: everything off");
 }
 static void Storage()
 {
  for(int i=0;i<8;i++){var r=new ClimateRules((i&1)!=0,(i&2)!=0,(i&4)!=0,i);var q=ClimateRules.Parse(r.Text);Check(q.Light==r.Light&&q.Networks==r.Networks&&q.Survival==r.Survival&&q.Revision==i,"rules");}Throws<InvalidDataException>(()=>ClimateRules.Parse(new ClimateRules(true).Text.Replace("light=1","light=0")),"changed by hand");Throws<InvalidDataException>(()=>ClimateRules.Parse(null),"nothing");
  // Restart: thermostat, closed valve, warm room and body stay.
  var at=P(3,62,5);var m=Heated();m.Device(-3,61,3,CellDevice.Valve);var s=new Site(m,Year(.85));s.See(at);for(int i=0;i<3;i++)s.Climate.Operate(6,62,0,1);s.Run(8);s.Climate.Operate(-3,61,3,-1);var b=s.Climate.BodyOf("player");b.Core=41;b.Wet=.5;b.Cold=.25;double before=s.See(at).Temperature;s.Climate.Write(s.Climate.TakeChanges(true));Check(s.Climate.TakeChanges()==null,"nothing new to write");
  var t=new Site(m,s.Season,null,s.Store);t.See(at);Check(t.Climate.Target(P(6,62,0))==23&&t.Climate.Shut(P(-3,61,3)),"thermostat and valve");Check(Is(t.See(at).Temperature,before,1.5),"room stays warm "+before+" "+t.See(at).Temperature);
  // Long steps of the server must not let the thermostat miss its moment.
  {var g=new Greenhouse(900,t.Climate.RoomAt(3,62,5).Room,SeasonBiome.Snow);ulong w=t.Season.WorldTime;double low=99,high=-99,loss=RoomClimate.Loss(g.Room);for(int i=0;i<60;i++){w+=500;g.Update(t.Season,w,new RoomPower{Managed=true,Target=20,Outlets=1,NetHeat=loss*40});if(i>10){low=Math.Min(low,g.Temperature);high=Math.Max(high,g.Temperature);}}Check(low>18.5&&high<21.5,"thermostat with steps of half an hour "+low+" "+high);}
  var c=t.Climate.BodyOf("player");Check(Is(c.Core,41,.01)&&Is(c.Wet,.5,.01)&&Is(c.Cold,.25,.01),"body");Check(Net(t).Fault==NetFault.ValveClosed,"closed after the restart "+Net(t).Fault);
  // A valve that is removed is forgotten.
  m.Clear(-3,61,3);t.Changed(-3,61,3);Check(!t.Climate.Shut(P(-3,61,3)),"removed valve");var bytes=t.Climate.TakeChanges();var random=new Random(5);for(int i=0;i<300;i++){var x=(byte[])bytes.Clone();x[random.Next(x.Length)]^=(byte)(1+random.Next(255));Throws<InvalidDataException>(()=>ClimateState.Read(x),"damaged state");}
  string folder=Path.Combine(Path.GetTempPath(),"iwe-climate-"+Guid.NewGuid().ToString("N"));try{var f=new ClimateFiles(folder);bool rec;Check(f.LoadRules(out rec)==null&&f.LoadState(out rec)==null,"nothing yet");f.SaveRules(new ClimateRules(true,false,false,1));f.SaveRules(new ClimateRules(true,true,false,2));f.SaveState(bytes);f.SaveState(bytes);File.WriteAllText(Path.Combine(folder,"climate.txt"),"x");File.WriteAllText(Path.Combine(folder,"climate-state.bin"),"x");Check(f.LoadRules(out rec).Revision==1&&rec&&f.LoadState(out rec).Targets.Count==1&&rec,"previous state");}finally{foreach(var x in Directory.GetFiles(folder))File.Delete(x);Directory.Delete(folder);}
  Throws<InvalidOperationException>(()=>t.Climate.Configure(new ClimateRules(),99),"outdated request");
 }
 static void Messages()
 {
  var random=new Random(7);using(var s=new MemoryStream()){var f=new ClimateFrame{Kind=1,Active=true,Inside=true,Core=33,Felt=-12,Air=-5,Outside=-15,Wet=.5,Cold=.7};f.Write(new BinaryWriter(s));var b=s.ToArray();var r=ClimateFrame.Read(new BinaryReader(new MemoryStream(b)));Check(r.Active&&r.Inside&&!r.Covered&&r.Core==33&&r.Felt==-12&&r.Outside==-15&&r.Wet==.5,"body message");Console.WriteLine("  "+ClimateText.Describe(r,-.5).Replace("\n"," | "));for(int i=0;i<3000;i++){var x=(byte[])b.Clone();x[random.Next(x.Length)]=(byte)random.Next(256);try{ClimateText.Describe(ClimateFrame.Read(new BinaryReader(new MemoryStream(x,0,random.Next(x.Length+1)))),0);checks++;}catch(IOException){checks++;}catch(InvalidDataException){checks++;}}}
  using(var s=new MemoryStream()){new ClimateFrame{Kind=2,X=1,Y=61,Z=-3,Step=-1}.Write(new BinaryWriter(s));s.Position=0;var r=ClimateFrame.Read(new BinaryReader(s));Check(r.Step==-1&&r.Z==-3&&s.Length==14,"operate message");var x=s.ToArray();x[13]=5;Throws<InvalidDataException>(()=>ClimateFrame.Read(new BinaryReader(new MemoryStream(x))),"step");}
  foreach(NetFault f in Enum.GetValues(typeof(NetFault)))Check(ClimateText.Fault(f).Length>3,"words "+f);
 }
 static void Cost()
 {
  // 20,000 plants, 60 heated greenhouses with lamps, 60 networks, 16 players, changes of blocks and seasons.
  var m=new Model();for(int i=0;i<60;i++){int x=i*16,z=2000+(i%5)*64;m.House(x,z,7,7,4,CellHull.Glass);m.Device(x-5,61,z+3,CellDevice.Boiler);m.Device(x-4,61,z+3,CellDevice.Pump);m.Line(x-3,x-1,61,z+3);for(int k=0;k<7;k++)m.Device(x+k,61,z+3,CellDevice.Radiator);m.Bulb(x+1,64,z+1);m.Bulb(x+5,64,z+5);m.Put(x+6,62,z,0,CellHull.Solid,CellDevice.Thermostat);}
  var s=new Site(m,Year(.55));var plants=new List<PlantSpot>();for(int i=0;i<18000;i++)plants.Add(P(i%150,61,i/150*2));for(int i=0;i<60;i++)for(int k=0;k<36;k++)plants.Add(P(i*16+k%6,62,2000+(i%5)*64+k/6));foreach(var p in plants)s.Farm.Schedule(p.X,p.Y,p.Z,1,PlantKind.Crop,Stage*1000,s.Tick,s.Time);s.Run(1);ulong delay;GC.Collect();long memory=GC.GetTotalMemory(true);
  var clock=Stopwatch.StartNew();double worst=0;long looks=0;var random=new Random(3);var step=new Stopwatch();double ticks=0;int at=0;const int rounds=1200;
  for(int n=0;n<rounds;n++)
  {
   step.Restart();s.Step();for(int i=0;i<plants.Count/60;i++){var p=plants[at++%plants.Count];s.Farm.Due(p.X,p.Y,p.Z,1,PlantKind.Crop,Stage*1000,0,s.Tick,s.Time,out delay);looks++;}for(int i=0;i<16;i++){int h=(i*3+n/100)%60;s.Climate.At(h*16+3,62,2000+(h%5)*64+2,s.Time);s.Climate.FireNear(h*16+3,62,2000+(h%5)*64+2);}
   if(n%10==0){int h=random.Next(60);s.Changed(h*16-2,61,2000+(h%5)*64+3);s.Changed(random.Next(150),75,random.Next(240));}if(n%300==299)s.Season=new SeasonRecord(true,28,(s.Season.Position+168000)%672000,s.Time,s.Season.Revision+1);double ms=step.Elapsed.TotalMilliseconds;ticks+=ms;if(n>100)worst=Math.Max(worst,ms);
  }
  long now=GC.GetTotalMemory(true);Console.WriteLine("  "+plants.Count+" plants, "+s.Climate.Rooms.Count+" rooms, "+s.Climate.Networks.Count+" networks, "+s.Climate.KnownLamps+" lamps, 16 players: "+rounds+" steps of 2 s, "+(ticks/rounds).ToString("F2")+" ms each (336 plants looked at), worst "+worst.ToString("F1")+" ms; "+looks+" looks; light cache "+(100.0*s.Climate.LightHits/Math.Max(1,looks)).ToString("F0")+" % hits, "+s.Climate.LampWalks+" light rays, "+s.Climate.Surveys+" surveys, "+s.Climate.NetworkWalks+" network walks; memory "+(memory>>20)+" > "+(now>>20)+" MB");
  Check(s.Climate.Rooms.Count==60&&s.Climate.Networks.Count==60,"all rooms and networks "+s.Climate.Rooms.Count+" "+s.Climate.Networks.Count);Check(ticks/rounds<15,"cost of a step "+ticks/rounds);Check(s.Farm.Plants==plants.Count,"no plant lost");Check(now-memory<40L<<20,"memory "+(now-memory));
  clock.Restart();for(int i=0;i<20000;i++)s.Changed(5000+i,61,5);Console.WriteLine("  changed block far from everything: "+(clock.Elapsed.TotalMilliseconds/20).ToString("F2")+" µs");clock.Restart();var big=new Model();big.Line(0,1000,61,0);var net=HeatNetwork.Follow(big,P(500,61,0),p=>false);Console.WriteLine("  walk along 1001 pipes: "+clock.Elapsed.TotalMilliseconds.ToString("F2")+" ms");Check(net.Parts.Count==1001&&!net.TooLarge,"long pipe");big.Line(1001,1200,61,0);Check(HeatNetwork.Follow(big,P(500,61,0),p=>false).TooLarge,"too long");
 }
 static int Main(string[] only)
 {
  foreach(var s in new Dictionary<string,Action>{{"formula",Formula},{"lamps",Lamps},{"growlights",GrowLights},{"daynight",DayAndNight},{"sun",Sun},{"pipes",Pipes},{"power",Power},{"fires",Fires},{"air",Air},{"bodies",Bodies},{"places",Places},{"storage",Storage},{"messages",Messages},{"cost",Cost}}){if(only.Length>0&&!only.Contains(s.Key))continue;int c=checks,f=failures;var t=Stopwatch.StartNew();try{s.Value();}catch(Exception e){failures++;Console.WriteLine("  FAIL "+e);}Console.WriteLine((failures==f?"PASS":"FAIL")+" climate "+s.Key+" checks="+(checks-c)+" "+t.Elapsed.TotalSeconds.ToString("F1")+" s");}
  Console.WriteLine((failures==0?"PASS":"FAIL")+" climate total checks="+checks+" failures="+failures);return failures==0?0:1;
 }
}
