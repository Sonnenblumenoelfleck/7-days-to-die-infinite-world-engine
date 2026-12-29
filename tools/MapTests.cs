// World map window, round minimap, spawn checks and habitats, without the game. The pictures are drawn on the CPU from the same
// coordinates the renderer gets; they do not replace a look at Vulkan and OpenGL.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Diagnostics;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class MapTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(ok)return;if(failures++<20)Console.WriteLine("  FAIL "+what);}
 // Every block has its own colour, so that any shift, mirroring or mixing of tiles is seen.
 static uint Block(long x,long z){return (uint)AdvancedWorldGenerator.Hash(x,z,7,1)|1;}
 static uint[] Tile(ChunkCoordinate c){var t=new uint[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++)t[z*16+x]=Block(c.X*16+x,c.Z*16+z);return t;}
 static void Window()
 {
  var random=new Random(5);foreach(long start in new[]{0L,-1,30000,-31000,1L<<40})
  {
   var s=new MapSurface<uint>();Check(!s.Covers(start*16,0,300),"not placed");s.Place(start,-start);Action fill=()=>{foreach(var t in s.Order(s.AnchorX,s.AnchorZ,false).ToArray()){ChunkCoordinate c;Check(s.TryChunk((int)t.X,(int)t.Z,out c),"tile");s.Paint((int)t.X,(int)t.Z,Tile(c));}};fill();
   Action<string> compare=w=>{for(int i=0;i<4000;i++){int px=random.Next(2048),pz=random.Next(2048);uint v=s.Pixels[pz*2048+px];long bx=s.TileX*16-1024+px,bz=s.TileZ*16-1024+pz;bool drawn=s.Painted((px>>4)-64,(pz>>4)-64);Check(v==(drawn?Block(bx,bz):0),w+" at "+px+","+pz);}};compare("filled");
   foreach(var move in new[]{new[]{1,0},new[]{-1,0},new[]{0,1},new[]{0,-3},new[]{40,-25},new[]{-127,127},new[]{128,0},new[]{-5,400}}){int kept=s.Place(s.TileX+move[0],s.TileZ+move[1]);Check(kept==Math.Max(0,128-Math.Abs(move[0]))*Math.Max(0,128-Math.Abs(move[1])),"drawn tiles are kept: "+kept);compare("moved "+move[0]+","+move[1]);fill();compare("completed");}
  }
  var w2=new MapSurface<uint>();w2.Place(0,0);long moves=w2.Moves;for(int x=0;x<300;x++)if(!w2.Covers(x,0,600))w2.Place(x/16,0);Check(w2.Moves==moves,"dragging inside the window does not move it");Check(!w2.Covers(600,0,600)&&!w2.Covers(0,-600,600)&&w2.Covers(0,0,1008),"edge of the visible part");
  var order=w2.Order(200,-300,false).ToArray();Check(order.Length==16384&&order[0].X==12&&order[0].Z==-19&&order.Distinct().Count()==16384,"begins at the centre of the view");ChunkCoordinate cc;w2.Place(long.MaxValue/16,0);Check(!w2.TryChunk(64,0,out cc),"outside the window");w2.Place(long.MaxValue,0);Check(!w2.TryChunk(1,0,out cc)&&w2.TryChunk(-1,0,out cc),"no overflow");int tx,tz;w2.Place(-10,20);Check(w2.TryTile(new ChunkCoordinate(-70,83),out tx,out tz)&&tx==-60&&tz==63&&!w2.TryTile(new ChunkCoordinate(54,20),out tx,out tz),"tile of a chunk");
  for(int c=0;c<65536;c+=7){byte r,g,b;MapColor.Decode((ushort)c,out r,out g,out b);if(Math.Abs(r-(c>>10&31)*255/31.0)>.51||Math.Abs(g-(c>>5&31)*255/31.0)>.51||Math.Abs(b-(c&31)*255/31.0)>.51)Check(false,"colour "+c);}checks++;
 }
 static void Settings()
 {
  string folder=Path.Combine(Path.GetTempPath(),"iwe-map-"+Guid.NewGuid().ToString("N")),file=Path.Combine(folder,"client-minimap.ini"),error;Directory.CreateDirectory(folder);
  try
  {
   var s=MinimapSettings.Load(file,out error);Check(!s.Enabled&&error==null,"off by default");s.Enabled=true;s.Size=2;s.Zoom=0;s.Rotate=false;s.Offset=150;s.Symbols=MinimapSymbols.Quests|MinimapSymbols.Party;s.Save(file);var t=MinimapSettings.Load(file,out error);Check(error==null&&t.Canonical==s.Canonical&&t.Enabled&&!t.Rotate&&!t.Shows(MinimapSymbols.Traders)&&t.Shows(MinimapSymbols.Party),"kept over a restart");
   foreach(string bad in new[]{"","x","IWE-MINIMAP-3\n","IWE-MINIMAP-2\nsymbols=128\n","IWE-MINIMAP-1\nsize=9\n","IWE-MINIMAP-1\nenabled=yes\n","IWE-MINIMAP-1\nsymbols=99\n",new string('a',2000)}){File.WriteAllText(file,bad);t=MinimapSettings.Load(file,out error);Check(error!=null&&!t.Enabled&&File.ReadAllText(file)==bad,"damaged file: defaults, file unchanged");}
   File.WriteAllText(file,"IWE-MINIMAP-1\r\nenabled=1\r\nlater=3\r\n");Check(MinimapSettings.Load(file,out error).Enabled&&error==null,"setting of a later version");
   for(int i=0;i<6;i++)for(int k=i+1;k<3;k++)Check(new MinimapSettings{Size=i}.Diameter<new MinimapSettings{Size=k}.Diameter&&new MinimapSettings{Zoom=i}.Range<new MinimapSettings{Zoom=k}.Range,"steps grow");
  }finally{foreach(var f in Directory.GetFiles(folder))File.Delete(f);Directory.Delete(folder);}
 }
 // Switching one kind of symbol off must not touch any other kind, and an older file must not hide what it did not know.
 static void Categories()
 {
  var all=new[]{MinimapSymbols.Quests,MinimapSymbols.Traders,MinimapSymbols.Places,MinimapSymbols.Party,MinimapSymbols.Waypoints,MinimapSymbols.Vehicles,MinimapSymbols.Others};Check(all.Aggregate((a,b)=>a|b)==MinimapSymbols.All&&all.All(a=>all.Count(b=>(a&b)!=0)==1),"kinds are separate");
  var game=new Dictionary<string,MinimapSymbols>{{"waypoint",MinimapSymbols.Waypoints},{"quick_waypoint",MinimapSymbols.Waypoints},{"waypoint_invite",MinimapSymbols.Waypoints},{"quest",MinimapSymbols.Quests},{"rally",MinimapSymbols.Quests},{"treasure",MinimapSymbols.Quests},{"go_to_trader",MinimapSymbols.Quests},{"return_to_trader",MinimapSymbols.Quests},{"trader",MinimapSymbols.Traders},{"party",MinimapSymbols.Party},{"ally",MinimapSymbols.Party},{"minibike",MinimapSymbols.Vehicles},{"4x4",MinimapSymbols.Vehicles},{"gyrocopter",MinimapSymbols.Vehicles},{"supply_drop",MinimapSymbols.Others},{"backpack_distant",MinimapSymbols.Others},{"sleeping_bag",MinimapSymbols.Others},{"land_claim",MinimapSymbols.Others},{"something_new",MinimapSymbols.Others}};
  foreach(var g in game)Check(MinimapCategory.Of(g.Key,false)==g.Value,"kind of "+g.Key);Check(MinimapCategory.Of(null,false)==MinimapSymbols.Others&&MinimapCategory.Of("waypoint",true)==MinimapSymbols.Party,"kind without a name, player");
  var s=new MinimapSettings();Check(s.Shows(MinimapSymbols.Waypoints)&&game.All(g=>s.Shows(g.Value)),"everything is shown by default");s.Symbols&=~MinimapSymbols.Waypoints;var back=MinimapSettings.Parse(s.Canonical);foreach(var g in game)Check(back.Shows(g.Value)==(g.Value!=MinimapSymbols.Waypoints),"without waypoints: "+g.Key);
  var old=MinimapSettings.Parse("IWE-MINIMAP-1\nenabled=1\nsymbols=15\n");Check(old.Enabled&&!old.Shows(MinimapSymbols.Waypoints)&&old.Shows(MinimapSymbols.Vehicles)&&old.Shows(MinimapSymbols.Others)&&old.Shows(MinimapSymbols.Traders),"file of the first version");
 }
 // Pixels as the game computes them, also for the soft edge of the explored area.
 static uint Colour(ushort c,byte a){byte r,g,b;MapColor.Decode(c,out r,out g,out b);return (uint)(a<<24|b<<16|g<<8|r);}
 static byte[][] Masks(){return Enumerable.Range(0,13).Select(m=>Enumerable.Range(0,256).Select(i=>m==4?(byte)255:(byte)((i*7+m*31)%256)).ToArray()).ToArray();}
 static void Composer()
 {
  // The decision tree of XUiC_MapArea.updateMapSection of b10, written down once more for comparison.
  for(int n=0;n<256;n++){int k=n;Func<int,int,bool> has=(x,z)=>{int bit=0;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){if(dx==0&&dz==0)continue;if(dx==x&&dz==z)return (k>>bit&1)!=0;bit++;}return false;};int want=0;if(has(0,1)&&has(0,-1)&&has(-1,0)&&has(1,0))want=!has(-1,1)?9:!has(1,1)?10:!has(1,-1)?11:has(-1,-1)?4:12;else{if(has(0,-1)&&!has(0,1))want+=6;else if(has(0,-1)&&has(0,1))want+=3;if(has(1,0)&&has(-1,0))want++;else if(has(-1,0))want+=2;}Check(MapTileComposer<uint>.Mask((byte)n)==want,"edge mask "+n);}
  var masks=Masks();var c=new MapTileComposer<uint>(Colour,masks);var record=Record(new ChunkCoordinate(3,-9));var px=new uint[256];foreach(byte near in new byte[]{0,255,91,64})foreach(bool fog in new[]{true,false}){c.Draw(record,near,fog,px);int m=fog?MapTileComposer<uint>.Mask(near):4;for(int i=0;i<256;i++)Check(px[i]==Colour(record[i],masks[m][i]),"pixel "+i);}
  ulong stamp=MapTileComposer<uint>.Stamp(record,255);Check(stamp>1&&MapTileComposer<uint>.Stamp((ushort[])record.Clone(),255)==stamp&&MapTileComposer<uint>.Stamp(record,254)!=stamp&&MapTileComposer<uint>.Stamp(null,0)==MapTileComposer<uint>.Unexplored,"stamp");record[200]^=1;Check(MapTileComposer<uint>.Stamp(record,255)!=stamp,"one changed block is noticed");
 }
 // The whole pipeline with real threads: what is drawn is exactly the exploration record, nothing else, whatever happens in between.
 static void Pipeline()
 {
  var composer=new MapTileComposer<uint>(Colour,Masks());var explored=new System.Collections.Concurrent.ConcurrentDictionary<ChunkCoordinate,ushort[]>();long home=-777;for(int z=-70;z<70;z++)for(int x=-70;x<70;x++)if((x*x+z*3)%11!=0){var c=new ChunkCoordinate(home+x,z);explored[c]=Record(c);}
  Func<ChunkCoordinate,ushort[]> record=c=>{ushort[] v;return explored.TryGetValue(c,out v)?v:null;};Func<ChunkCoordinate,byte> near=c=>MapVisualRevision.Neighbors(c.X,c.Z,(x,z)=>explored.ContainsKey(new ChunkCoordinate(x,z)));
  var worker=new MapTileWorker<uint>(a=>System.Threading.ThreadPool.QueueUserWorkItem(o=>a()));var s=new MapSurface<uint>();s.Place(home,0);var upload=new uint[MapSurface<uint>.Size*MapSurface<uint>.Size];var page=new uint[256*256];int frames=0,most=0;double visible=-1,all;long before;
  Func<bool,int> run=drawn=>{var open=new Queue<WorldPosition>(s.Order(home*16,0,drawn));int n=0;while(true){n++;MapTileResult<uint> r;while(worker.TryTake(out r)){int x,z;if(s.TryTile(r.Chunk,out x,out z))s.Paint(x,z,r.Pixels,r.Stamp);worker.Return(r.Pixels);}
    if(!worker.Busy&&worker.Waiting==0&&open.Count>0){var batch=new List<MapTileRequest>();while(batch.Count<1024&&open.Count>0){var t=open.Dequeue();ChunkCoordinate c;if(s.TryChunk((int)t.X,(int)t.Z,out c))batch.Add(new MapTileRequest{Chunk=c,Stamp=s.Stamp((int)t.X,(int)t.Z)});}Check(worker.Begin(batch.ToArray(),record,near,composer,true),"batch starts");}
    int p=0,px,py;while(p<8&&s.TakePage(home*16,0,out px,out py)){s.CopyPage(px,py,page);for(int y=0;y<256;y++)Array.Copy(page,y*256,upload,(py+y)*2048+px,256);p++;}most=Math.Max(most,p);if(visible<0&&s.Complete(home*16,0,336)&&s.Uploaded(home*16,0,336))visible=n;
    if(open.Count==0&&!worker.Busy&&worker.Waiting==0&&s.Dirty==0)return n;/* One step is one picture of the game: what the worker finishes within 16 ms is there in the next. */for(int w=0;w<16&&worker.Busy;w++)System.Threading.Thread.Sleep(1);if(n>20000){Check(false,"pipeline stands still");return n;}}};
  Action<string> compare=w=>{var tile=new uint[256];for(int z=-64;z<64;z++)for(int x=-64;x<64;x++){ChunkCoordinate c;s.TryChunk(x,z,out c);var live=record(c);if(live!=null)composer.Draw(live,near(c),true,tile);for(int i=0;i<256;i+=17){uint v=upload[((z+64)*16+i/16)*2048+(x+64)*16+i%16];if(v!=(live==null?0:tile[i])){Check(false,w+" tile "+x+","+z);return;}}}Check(true,w);};
  var watch=Stopwatch.StartNew();frames=run(false);all=watch.Elapsed.TotalMilliseconds;compare("cold");Check(worker.Failure==null&&most<=8,"upload limit "+most);Check(visible>0&&visible<frames,"what is visible comes first");double average,p95;worker.Times(out average,out p95);before=worker.Drawn;
  watch.Restart();int warmFrames=run(true);double warm=watch.Elapsed.TotalMilliseconds;Check(worker.Drawn==before,"unchanged tiles are not drawn again");compare("warm");
  // Newly explored and changed tiles, neighbours included; nothing else.
  var fresh=new ChunkCoordinate(home,0);ushort[] gone;if(!explored.TryRemove(fresh,out gone))gone=Record(fresh);run(true);compare("record without a chunk");before=worker.Drawn;explored[fresh]=gone;run(true);Check(worker.Drawn-before<=9,"only the new tile and its neighbours "+(worker.Drawn-before));compare("newly explored");
  // Left for another world while a worker is busy.
  var slow=new MapTileWorker<uint>(a=>System.Threading.ThreadPool.QueueUserWorkItem(o=>a()));var hold=new System.Threading.ManualResetEventSlim();slow.Begin(new[]{new MapTileRequest{Chunk=fresh}},c=>{hold.Wait();return record(c);},near,composer,true);Check(!slow.Begin(new[]{new MapTileRequest{Chunk=fresh}},record,near,composer,true),"one batch at a time");slow.Cancel();hold.Set();while(slow.Busy)System.Threading.Thread.Sleep(1);MapTileResult<uint> late;Check(!slow.TryTake(out late),"nothing of the previous world arrives");
  slow.Begin(new[]{new MapTileRequest{Chunk=fresh}},c=>{throw new InvalidOperationException("test");},near,composer,true);while(slow.Busy)System.Threading.Thread.Sleep(1);Check(slow.Failure!=null&&!slow.Begin(new[]{new MapTileRequest{Chunk=fresh}},record,near,composer,true),"failure is reported");slow.Cancel();Check(slow.Failure==null,"next world starts again");
  Console.WriteLine("  map window 16384 tiles: cold "+all.ToString("F0")+" ms in "+frames+" steps (visible after "+visible+"), warm "+warm.ToString("F0")+" ms in "+warmFrames+", tile average "+average.ToString("F1")+" us, P95 "+p95.ToString("F1")+" us, hit rate "+worker.HitRate.ToString("P0"));
 }
 static void Sweep()
 {
  // Reported centres cover the view without gaps, each once, beginning in the middle.
  foreach(long at in new[]{0L,-5000,31000})foreach(int half in new[]{3,11,62})
  {
   var s=new MapRequestSweep();ChunkCoordinate c;var covered=new HashSet<ChunkCoordinate>();int n=0;bool middle=false;while(s.Next(at,-at,half,out c)){if(n++==0)middle=Math.Abs(c.X-at)<=8&&Math.Abs(c.Z+at)<=8;for(int z=-8;z<=8;z++)for(int x=-8;x<=8;x++)Check(covered.Add(new ChunkCoordinate(c.X+x,c.Z+z)),"asked twice");if(n>200)break;}
   Check(middle&&n<=100,"starts in the middle "+n);bool gap=false;for(int z=-half;z<=half;z++)for(int x=-half;x<=half;x++)gap|=!covered.Contains(new ChunkCoordinate(at+x,-at+z));Check(!gap,"view is covered");Check(!s.Next(at+1,-at,Math.Max(1,half-2),out c),"nothing new to ask for");s.Clear();Check(s.Next(at,-at,half,out c),"asks again after opening");
  }
 }
 static void Layout()
 {
  foreach(var size in new[]{new[]{1280,720},new[]{1920,1080},new[]{2560,1440},new[]{3440,1440},new[]{3840,2160},new[]{1280,1024},new[]{1080,1920}})foreach(double scale in new[]{.7,1,1.3})foreach(int step in new[]{0,1,2})
  {
   double unit=size[1]/1080.0*scale;var area=new MapRect(0,0,size[0],size[1]);double d=new MinimapSettings{Size=step}.Diameter*unit;var r=MinimapGeometry.Place(area,d,14*unit,0,null);string w=size[0]+"x"+size[1]+" scale "+scale;
   Check(r.X>=0&&r.Y>=0&&r.X+r.Width<=size[0]&&r.Y+r.Height<=size[1]&&Math.Abs(r.Width-r.Height)<1e-9,"on the screen and round "+w);Check(Math.Abs(r.X+r.Width+14*unit-size[0])<1&&Math.Abs(r.Y+r.Height+14*unit-size[1])<1,"top right "+w);
   var quest=new MapRect(size[0]-320*unit,size[1]-190*unit,310*unit,180*unit);var compass=new MapRect(size[0]*.3,size[1]-50*unit,size[0]*.4,50*unit);var screen=new MapRect(0,0,size[0],size[1]);var below=MinimapGeometry.Place(area,d,14*unit,0,new[]{quest,compass,screen});
   if(size[1]*.5>190*unit+d)Check(!below.Overlaps(quest)&&!below.Overlaps(compass)&&below.Y>=0,"below the quest list "+w);
  }
  var safe=MinimapGeometry.Place(new MapRect(100,40,1720,1000),250,14,0,null);Check(safe.X+safe.Width<=1820&&safe.Y+safe.Height<=1040,"safe area");Check(MinimapGeometry.Place(new MapRect(0,0,1920,1080),250,14,200,null).Y<MinimapGeometry.Place(new MapRect(0,0,1920,1080),250,14,0,null).Y-190,"additional distance");
 }
 static void Turning()
 {
  // Player looks east (90): what lies in the east is at the top of the map.
  var e=MinimapGeometry.Project(50,0,100,90,true);Check(Math.Abs(e.X)<1e-9&&Math.Abs(e.Y-.5)<1e-9,"ahead is up");e=MinimapGeometry.Project(0,50,100,90,true);Check(Math.Abs(e.X+.5)<1e-9&&Math.Abs(e.Y)<1e-9,"north is left when looking east");e=MinimapGeometry.Project(50,0,100,90,false);Check(Math.Abs(e.X-.5)<1e-9&&Math.Abs(e.Y)<1e-9,"north up");
  Check(MinimapGeometry.Arrow(90,false)==90&&MinimapGeometry.Arrow(90,true)==0,"view direction");
  for(int a=0;a<360;a+=15)foreach(bool turn in new[]{true,false})for(int i=0;i<8;i++){double x=Math.Cos(i)*.8,y=Math.Sin(i)*.8;var b=MinimapGeometry.Unproject(x,y,112,a,turn);var p=MinimapGeometry.Project(b.X,b.Y,112,a,turn);Check(Math.Abs(p.X-x)<1e-9&&Math.Abs(p.Y-y)<1e-9,"there and back");}
  var far=new MapPoint(3,4);Check(MinimapGeometry.Symbol(ref far,true)&&Math.Abs(Math.Sqrt(far.X*far.X+far.Y*far.Y)-.93)<1e-9&&Math.Abs(far.X/far.Y-.75)<1e-9,"distant target at the edge");far=new MapPoint(3,4);Check(!MinimapGeometry.Symbol(ref far,false),"distant place hidden");far=new MapPoint(double.NaN,0);Check(!MinimapGeometry.Symbol(ref far,true),"invalid position");
 }
 static ushort Five(long x,long z){return (ushort)(AdvancedWorldGenerator.Hash(x,z,3,9)%32767+1);}
 static ushort[] Record(ChunkCoordinate c){var t=new ushort[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++)t[z*16+x]=Five(c.X*16+x,c.Z*16+z);return t;}
 static void Tiles()
 {
  var explored=new HashSet<ChunkCoordinate>();Func<ChunkCoordinate,ushort[]> db=c=>explored.Contains(c)?Record(c):null;var random=new Random(3);
  foreach(long home in new[]{0L,-200,500000,-523000})
  {
   explored.Clear();for(int z=-20;z<=20;z++)for(int x=-20;x<=20;x++)if((x+z)%7!=0)explored.Add(new ChunkCoordinate(CoordinateConverter.FloorDivide(home,16)+x,CoordinateConverter.FloorDivide(-home,16)+z));var m=new MinimapTiles<int>(c=>c,-1);long px=home,pz=-home;Action settle=()=>{for(int i=0;i<12;i++)m.Update(px,pz,192,db);};settle();
   Action<string> compare=w=>{foreach(int range in new[]{64,192})for(int a=0;a<360;a+=45)for(int i=0;i<200;i++)
   {
    double r=Math.Sqrt(random.NextDouble()),t=random.NextDouble()*6.283,x=r*Math.Cos(t),y=r*Math.Sin(t);var uv=MinimapGeometry.Texture(x,y,m.OffsetX(px+.5),m.OffsetZ(pz+.5),range,a,true,MinimapTiles<int>.Window);Check(uv.X>0&&uv.X<1&&uv.Y>0&&uv.Y<1,"circle stays on the texture");var b=MinimapGeometry.Unproject(x,y,range,a,true);double bx=px+.5+b.X,bz=pz+.5+b.Y;if(Math.Abs(bx-Math.Round(bx))<.01||Math.Abs(bz-Math.Round(bz))<.01)continue;
    long wx=(long)Math.Floor(bx),wz=(long)Math.Floor(bz);int v=m.Pixels[(int)(uv.Y*MinimapTiles<int>.Window)*MinimapTiles<int>.Window+(int)(uv.X*MinimapTiles<int>.Window)];var chunk=IweInfiniteWorld.ChunkAt(new WorldPosition(wx,wz));Check(v==(explored.Contains(chunk)?Five(wx,wz):-1),w+": block "+wx+","+wz);
   }};compare("start "+home);
   long written=m.Written;for(int i=0;i<40;i++)m.Update(px,pz,192,db);Check(m.Written==written,"unchanged tiles are not written again");Check(!m.Update(px,pz,192,db),"no upload without a change");
   for(int i=0;i<40;i++){px+=9;pz-=5;m.Update(px,pz,192,db);}settle();compare("walked");px-=3000;settle();compare("teleport into the unknown");px=home;pz=-home;settle();compare("back");
   explored.Add(new ChunkCoordinate(CoordinateConverter.FloorDivide(px,16)+7,CoordinateConverter.FloorDivide(pz,16)));settle();compare("newly explored");Check(m.Known<=64*64*4,"bounded");m.Clear();Check(m.Pixels.All(v=>v==-1),"other world: nothing left");
  }
  var speed=new MinimapTiles<int>(c=>c,-1);explored.Clear();for(int z=-60;z<60;z++)for(int x=-60;x<60;x++)explored.Add(new ChunkCoordinate(x,z));var records=explored.ToDictionary(c=>c,Record);Func<ChunkCoordinate,ushort[]> quick=c=>{ushort[] v;return records.TryGetValue(c,out v)?v:null;};for(int i=0;i<12;i++)speed.Update(0,0,192,quick);var watch=Stopwatch.StartNew();for(int i=0;i<1000;i++)speed.Update(i/10,0,192,quick);double ms=watch.Elapsed.TotalMilliseconds/1000;Console.WriteLine("  minimap update "+ms.ToString("F3")+" ms, ten times a second");Check(ms<4,"cost of an update");
  var window=new MapSurface<uint>();window.Place(0,0);watch.Restart();for(int i=0;i<20;i++)window.Place(i%2,0);Console.WriteLine("  moving the world map window "+(watch.Elapsed.TotalMilliseconds/20).ToString("F2")+" ms");
 }
 // Comparison picture: real planner, circle and symbols as the HUD draws them. Portable pixmap.
 static void Picture(string folder)
 {
  Directory.CreateDirectory(folder);var o=new WorldgenOptions("");var w=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141,-512,-512,512,512,"natural-v1",24,o)),true,65,o.Regional("20,30,25,20,5"));var town=w.Settlements.Plan(0,0);for(int i=1;!town.Accepted;i++)town=w.Settlements.Plan(i,0);long px=town.X-town.HalfSize/2,pz=town.Z;
  var m=new MinimapTiles<int>(c=>c,-1);Func<ChunkCoordinate,ushort[]> db=c=>{if((c.X+c.Z*3)%23==0)return null;var t=new ushort[256];for(int z=0;z<16;z++)for(int x=0;x<16;x++){long bx=c.X*16+x,bz=c.Z*16+z;var s=w.Column(bx,bz);bool wet=w.Hydrology!=null&&w.Hydrology.Sample(bx,bz).Wet;int light=(int)Math.Max(0,Math.Min(10,(s.Height-40)/6));int r=6+light,g=11+light,b=5+light;if(s.Surface==GroundMaterial.Asphalt){r=g=b=8;}else if(s.Surface==GroundMaterial.Dirt||s.Surface==GroundMaterial.Gravel){r=17;g=14;b=9;}if(wet){r=6;g=12;b=22;}t[z*16+x]=(ushort)(r<<10|g<<5|b);}return t;};for(int i=0;i<12;i++)m.Update(px,pz,192,db);
  foreach(var view in new[]{new{Name="north-up",Turn=false,Range=192},new{Name="turning",Turn=true,Range=192},new{Name="near",Turn=true,Range=64}})
  {
   const int n=330;const double heading=60;var rgb=new byte[n*n*3];int outside=0,inside=0;for(int y=0;y<n;y++)for(int x=0;x<n;x++){double cx=(x+.5)/n*2-1,cy=1-(y+.5)/n*2,r=Math.Sqrt(cx*cx+cy*cy);int at=(y*n+x)*3;if(r>1){rgb[at]=rgb[at+1]=rgb[at+2]=60;outside++;continue;}inside++;var uv=MinimapGeometry.Texture(cx,cy,m.OffsetX(px+.5),m.OffsetZ(pz+.5),view.Range,heading,view.Turn,MinimapTiles<int>.Window);int v=m.Pixels[(int)(uv.Y*MinimapTiles<int>.Window)*MinimapTiles<int>.Window+(int)(uv.X*MinimapTiles<int>.Window)];byte rr=17,gg=20,bb=19;if(v>=0)MapColor.Decode((ushort)v,out rr,out gg,out bb);if(r>.97){rr=120;gg=115;bb=100;}rgb[at]=rr;rgb[at+1]=gg;rgb[at+2]=bb;}
   Check(Math.Abs(inside/(double)(inside+outside)-Math.PI/4)<.005,"area of a circle");double arrow=MinimapGeometry.Arrow(heading,view.Turn)*Math.PI/180;for(int i=0;i<14;i++){int ax=n/2+(int)(Math.Sin(arrow)*i),ay=n/2-(int)(Math.Cos(arrow)*i);for(int k=-1;k<=1;k++){int at=(ay*n+ax+k)*3;rgb[at]=255;rgb[at+1]=240;rgb[at+2]=200;}}
   using(var f=File.Create(Path.Combine(folder,"minimap-"+view.Name+".ppm"))){var head=System.Text.Encoding.ASCII.GetBytes("P6 "+n+" "+n+" 255\n");f.Write(head,0,head.Length);f.Write(rgb,0,rgb.Length);}
  }
 }
 static void Spawns()
 {
  // A place whose plan is not in memory never makes the game thread wait: it is planned by a worker, one at a time.
  {
   var queue=new Queue<Action>();var points=new List<long[]>();var errors=0;bool bad=false;var places=new PlannedPlaces((x,z)=>{if(bad)throw new InvalidOperationException("test");points.Add(new[]{x,z});},e=>errors++,queue.Enqueue,1000);
   Check(!places.Ready(-5,300,0)&&points.Count==0,"unknown place does not plan on the caller");Check(!places.Ready(9000,9000,0)&&queue.Count==1,"one worker at a time");queue.Dequeue()();Check(points.Count==9&&points.All(q=>q[0]>=-256-48&&q[0]<=48&&q[1]>=256-48&&q[1]<=512+48),"the whole cell with its border is planned");
   Check(places.Ready(-256,511,999)&&!places.Ready(0,300,999),"known cell only");queue.Dequeue()();Check(!places.Ready(-5,300,1000),"planned again after the planners may have forgotten it");bad=true;queue.Dequeue()();Check(errors==1&&!places.Ready(-5,300,1001)&&queue.Count==1,"a failure is reported and tried again");
   bad=false;queue.Dequeue()();Check(places.Ready(-5,300,1002),"planned after the failure");
  }
  int reach=TraderPlanner.Reach;Check(SpawnGuard.Check(5,60,5,reach,false)==SpawnVerdict.Fine&&SpawnGuard.Check(-523000,20,1,reach,false)==SpawnVerdict.Fine,"far away and in a cellar");Check(SpawnGuard.Check(5,30,5,reach,true)==SpawnVerdict.Raise&&SpawnGuard.Check(5,-3,5,reach,false)==SpawnVerdict.Raise,"inside the ground");foreach(double bad in new[]{double.NaN,double.PositiveInfinity,600000,-600000})Check(SpawnGuard.Check(bad,60,0,reach,false)==SpawnVerdict.Refuse&&SpawnGuard.Check(0,60,bad,reach,false)==SpawnVerdict.Refuse,"invalid "+bad);
  var o=new WorldgenOptions("");foreach(long home in new[]{0L,-400000}){var w=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(7,-512,-512,512,512,"natural-v1",24,o)),true,65,o.Regional("20,30,25,20,5"));int moved=0;double before=0,after=0;
   for(int i=0;i<150;i++){long x=home+i*37%1500,z=i*91%1500,nx=x,nz=z,ax=x,az=z;bool a=Habitats.Better(w,ref nx,ref nz,(p,q)=>(p+q)%3!=0),b=Habitats.Better(w,ref ax,ref az,(p,q)=>(p+q)%3!=0);Check(a==b&&nx==ax&&nz==az,"repeatable");Check(Math.Abs(nx-x)<=32&&Math.Abs(nz-z)<=32&&(a?(nx+nz)%3!=0:nx==x&&nz==z),"close by and usable");double s=Habitats.Score(w,nx,nz);Check(!a||s>0,"not into water, road or town");before+=Habitats.Score(w,x,z);after+=s;if(a)moved++;}
   Check(after>=before,"better on average");Console.WriteLine("  habitats at "+home+": moved "+moved+" of 150, score "+(before/150).ToString("F2")+" -> "+(after/150).ToString("F2"));}
 }
 static int Main(string[] a)
 {
  var sections=new Dictionary<string,Action>{{"window",Window},{"settings",()=>{Settings();Categories();}},{"layout",Layout},{"turning",Turning},{"tiles",Tiles},{"picture",()=>Picture(a[1])},{"spawns",Spawns},{"pipeline",()=>{Composer();Sweep();Pipeline();}}};var clock=Stopwatch.StartNew();sections[a[0]]();Console.WriteLine((failures==0?"PASS":"FAIL")+" map "+a[0]+" checks="+checks+" failures="+failures+" seconds="+clock.Elapsed.TotalSeconds.ToString("F1"));return failures==0?0:1;
 }
}
