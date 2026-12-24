// Headless contracts of natural-v1: engine-independent generator code only. Block
// placement in the game, meshes and visuals still need the real client.
using System;using System.Collections.Generic;using System.Linq;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class NaturalWorldgenTests
{
 static int checks;static readonly List<string> failures=new List<string>();static readonly long[] seeds={414141,7,-20261116};
 static readonly long[][] sites={new long[]{0,0},new long[]{10000,5000},new long[]{50000,0},new long[]{-50000,-50000},new long[]{100000,100000}};
 static void Check(bool ok,string message){checks++;if(!ok)failures.Add(message);}
 static CoherentTerrainProvider Terrain(long seed,string options="",string shape="natural-v1"){return new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,shape,24,new WorldgenOptions(options)));}
 static AdvancedWorldGenerator World(long seed,string options=""){var t=Terrain(seed,options);return new AdvancedWorldGenerator(t,true,t.Profile.Options["cityDensity"],t.Profile.Options.Regional());}
 static bool Same(NaturalPoint a,NaturalPoint b){return a.Height==b.Height&&a.SlopeX==b.SlopeX&&a.SlopeZ==b.SlopeZ&&a.Temperature==b.Temperature&&a.Humidity==b.Humidity&&a.Wetness==b.Wetness&&a.Relief==b.Relief&&a.Ruggedness==b.Ruggedness&&a.Blight==b.Blight;}
 static void Land(long seed)
 {
  var t=Terrain(seed);var n=t.Natural;
  // Neighbouring erosion windows must agree bit for bit where they overlap.
  foreach(var o in new[]{new long[]{0,0},new long[]{-50016,49984},new long[]{(1L<<40),-(1L<<40)}})foreach(int shift in new[]{17,64})Check(n.Verify(o[0],o[1],shift),"erosion window differs at "+o[0]+","+o[1]+" shift "+shift);
  // Load order, eviction and threads must not matter.
  var points=new List<long[]>();for(int i=0;i<2500;i++){ulong h=AdvancedWorldGenerator.Hash(i,3,seed,77);var s=sites[i%5];points.Add(new[]{s[0]+(long)(h%9000)-4500,s[1]+(long)((h>>20)%9000)-4500});}
  var first=points.Select(p=>n.Sample(p[0],p[1])).ToArray();var other=Terrain(seed).Natural;int differ=0;Parallel.For(0,points.Count,i=>{int j=points.Count-1-i;if(!Same(first[j],other.Sample(points[j][0],points[j][1])))System.Threading.Interlocked.Increment(ref differ);});Check(differ==0,"order/thread dependent samples: "+differ);
  double step=0,spike=0,slopeError=0,seam=0,inner=0;double low=1000,high=0;int isolated=0,cells=0,clash=0;
  foreach(var s in sites){const int w=160;for(int part=0;part<4;part++){long bx=CoordinateConverter.FloorDivide(s[0]+part*3500,4096)*4096-w/2,bz=CoordinateConverter.FloorDivide(s[1]-part*2900,4096)*4096-w/2;var h=new double[w,w];for(int z=0;z<w;z++)for(int x=0;x<w;x++){var p=n.Sample(bx+x,bz+z);h[x,z]=p.Height;low=Math.Min(low,p.Height);high=Math.Max(high,p.Height);if(double.IsNaN(p.Height+p.Temperature+p.Humidity+p.Wetness+p.SlopeX+p.SlopeZ))failures.Add("NaN sample");}
    for(int z=1;z<w-1;z++)for(int x=1;x<w-1;x++){step=Math.Max(step,Math.Max(Math.Abs(h[x,z]-h[x+1,z]),Math.Abs(h[x,z]-h[x,z+1])));spike=Math.Max(spike,Math.Abs(h[x,z]-(h[x-1,z]+h[x+1,z]+h[x,z-1]+h[x,z+1])/4));double bend=Math.Abs(h[x-1,z]-2*h[x,z]+h[x+1,z]);if(x==w/2||x==w/2-1)seam+=bend/2/(w-2)/20;else if(Math.Abs(x-w/2)<=12)inner+=bend/23/(w-2)/20;}
    for(int z=8;z<w-8;z+=16)for(int x=8;x<w-8;x+=16){var p=n.Sample(bx+x,bz+z);slopeError=Math.Max(slopeError,Math.Abs(p.SlopeX-(h[x+4,z]-h[x-4,z])/8));}}
   const int q=120;var b=new AdvancedBiome[q,q];for(int z=0;z<q;z++)for(int x=0;x<q;x++){long px=s[0]+(x-60)*32,pz=s[1]+(z-60)*32;b[x,z]=n.Biome(px,pz,n.Sample(px,pz),t.Profile.Options);}
   for(int z=1;z<q-1;z++)for(int x=1;x<q-1;x++){cells++;var v=b[x,z];if(b[x-1,z]!=v&&b[x+1,z]!=v&&b[x,z-1]!=v&&b[x,z+1]!=v)isolated++;foreach(var o in new[]{b[x+1,z],b[x,z+1]})if(v==AdvancedBiome.Snow&&o==AdvancedBiome.Desert||o==AdvancedBiome.Snow&&v==AdvancedBiome.Desert)clash++;}}
  Console.WriteLine("land seed="+seed+" height="+low.ToString("0.0")+".."+high.ToString("0.0")+" step="+step.ToString("0.00")+" spike="+spike.ToString("0.00")+" slopeError="+slopeError.ToString("0.00")+" seamBend="+seam.ToString("0.0000")+"/"+inner.ToString("0.0000")+" isolatedBiome="+(isolated/(double)cells).ToString("0.0000")+" snowDesert="+clash);
  Check(low>=32&&high<=224,"height range");Check(step<2.5,"terrain step "+step);Check(spike<1,"terrain spike "+spike);Check(slopeError<.6,"reported slope "+slopeError);Check(seam<inner*1.35+.002,"tile seam visible");Check(isolated<cells*.004,"biome dithering "+isolated);Check(clash<=2,"snow next to desert "+clash);
  // A repeating field would correlate strongly at some multiple of its period.
  foreach(int lag in new[]{4096,8192,16384,65536}){double sa=0,sb=0,aa=0,bb=0,ab=0;const int c=900;for(int i=0;i<c;i++){long x=200000+(i%30)*397,z=-90000+(i/30)*409;double a=n.Sample(x,z).Height,d=n.Sample(x+lag,z).Height;sa+=a;sb+=d;aa+=a*a;bb+=d*d;ab+=a*d;}double r=(ab/c-sa/c*sb/c)/Math.Sqrt((aa/c-sa/c*sa/c)*(bb/c-sb/c*sb/c));Check(Math.Abs(r)<.75,"terrain repeats after "+lag+" r="+r.ToString("0.00"));}
  // Several distant players at congruent positions must not rebuild each other's tiles.
  n.Sample(1<<20,40);long before=n.BuiltTiles;for(int i=0;i<200;i++)n.Sample((1<<20)+(i%4)*65536,40);Check(n.BuiltTiles-before<=8,"tile cache thrashes "+(n.BuiltTiles-before));
  var foreign=Terrain(seed+1).Natural;Check(points.Take(200).Count(p=>Math.Abs(foreign.Sample(p[0],p[1]).Height-n.Sample(p[0],p[1]).Height)<.01)<8,"seed has little effect");
 }
 static void Water(long seed)
 {
  var g=World(seed);var plain=new AdvancedWorldGenerator(g.Terrain,true);var h=plain.Hydrology;int pairs=0,leaks=0,networks=0,lakes=0,rising=0,steepBed=0,loose=0,border=0,dryLake=0,crossing=0;double grade=0,worst=0,bank=0;var examples=new List<string>();
  foreach(var s in sites){long cx=CoordinateConverter.FloorDivide(s[0],4096),cz=CoordinateConverter.FloorDivide(s[1],4096);var p=h.Plan(cx,cz);long ox=cx*4096,oz=cz*4096;
   for(int i=0;i<=4096;i+=16)foreach(var e in new[]{new long[]{ox+i,oz},new long[]{ox,oz+i},new long[]{ox+Math.Min(i,4095),oz+4095},new long[]{ox+4095,oz+Math.Min(i,4095)}}){var here=h.Sample(e[0],e[1]);foreach(var o in new[]{new long[]{-1,0},new long[]{1,0},new long[]{0,-1},new long[]{0,1}}){var there=h.Sample(e[0]+o[0],e[1]+o[1]);double ga=g.Terrain.Sample(e[0],e[1]).Height,gb=g.Terrain.Sample(e[0]+o[0],e[1]+o[1]).Height,cut=here.Weight*(here.BedHeight-ga)-there.Weight*(there.BedHeight-gb);if(Math.Abs(cut)>2.2||here.Wet&&there.Wet&&Math.Abs(here.WaterHeight-there.WaterHeight)>.6)border++;}if(here.Wet)crossing++;}
   // Linked rivers must not depend on which neighbour was visited first.
   var fresh=new AdvancedWorldGenerator(Terrain(seed),true).Hydrology;fresh.Plan(cx+1,cz);fresh.Plan(cx,cz-1);fresh.Plan(cx-1,cz);var again=fresh.Plan(cx,cz);Check(p.Reaches.Count==again.Reaches.Count&&p.Reaches.Zip(again.Reaches,(a,b)=>a.Id==b.Id&&a.X0==b.X0&&a.Z1==b.Z1&&a.Water0==b.Water0).All(v=>v),"hydrology plan not deterministic");
   if(p.Reaches.Count>0)networks++;var starts=new HashSet<string>(p.Reaches.Select(r=>r.X0+":"+r.Z0));foreach(var r in p.Reaches){double l=Math.Sqrt((double)(r.X1-r.X0)*(r.X1-r.X0)+(double)(r.Z1-r.Z0)*(r.Z1-r.Z0));if(r.Water1>r.Water0+1e-9)rising++;grade=Math.Max(grade,(r.Water0-r.Water1)/Math.Max(8,l));if(r.X1>ox&&r.X1<ox+4096&&r.Z1>oz&&r.Z1<oz+4096&&!starts.Contains(r.X1+":"+r.Z1)&&(Math.Abs(r.X1-p.LakeX)>1||Math.Abs(r.Z1-p.LakeZ)>1))loose++;}
   if(p.Lake!=null){lakes++;if(!h.Sample(p.LakeX,p.LakeZ).Wet)dryLake++;}
   // Final block columns around the lake and along rivers: no open water face.
   var windows=new List<long[]>{new[]{p.LakeX-300,p.LakeZ-300,600L}};foreach(var r in p.Reaches.Where((r,i)=>i%9==0))windows.Add(new[]{r.X0-40,r.Z0-40,80L});
   foreach(var win in windows){int m=(int)win[2];var ground=new int[m,m];var level=new double[m,m];for(int z=0;z<m;z++)for(int x=0;x<m;x++){long px=win[0]+x,pz=win[1]+z;var w=h.Sample(px,pz);level[x,z]=w.Wet?w.WaterHeight:double.NaN;double raw=g.Terrain.Sample(px,pz).Height;ground[x,z]=(int)Math.Floor(raw+w.Weight*(w.BedHeight-raw));if(w.Wet&&ground[x,z]>w.WaterHeight)steepBed++;}
    for(int z=1;z<m-1;z++)for(int x=1;x<m-1;x++)if(!double.IsNaN(level[x,z]))foreach(var d in new[]{new[]{1,0},new[]{-1,0},new[]{0,1},new[]{0,-1}}){int nx=x+d[0],nz=z+d[1];if(!double.IsNaN(level[nx,nz])){double drop=Math.Abs(level[x,z]-level[nx,nz]);worst=Math.Max(worst,drop);continue;}pairs++;double open=level[x,z]-(ground[nx,nz]+1);bank=Math.Max(bank,ground[nx,nz]-level[x,z]);if(open>.01){leaks++;if(examples.Count<6)examples.Add((win[0]+nx)+","+(win[1]+nz)+" open="+open.ToString("0.00")+" "+h.Sample(win[0]+x,win[1]+z).ReachId.Split(':').Last()+(m==600?" lake":" river"));}}}}
  Console.WriteLine("water seed="+seed+" networks="+networks+" lakes="+lakes+" maxGrade="+grade.ToString("0.000")+" bankPairs="+pairs+" leaks="+leaks+" borderCrossings="+crossing+" waterStep="+worst.ToString("0.00")+" bankAbove="+bank.ToString("0.0")+" bedAboveWater="+steepBed+" "+string.Join(" | ",examples.ToArray()));
  Check(networks>0,"no rivers in five regions");Check(rising==0,"water flows uphill "+rising);Check(grade<=.035,"river grade "+grade);Check(loose==0,"river ends in the open "+loose);Check(border==0,"hydrology seam at a catchment border "+border);Check(leaks==0,"open water faces "+leaks+"/"+pairs);Check(steepBed==0,"bed above water "+steepBed);Check(worst<=1.5,"water level step "+worst);Check(bank<=6,"river wall "+bank);Check(dryLake==0,"lake without water");
 }
 static List<PlannedDecoration> Trees(IweDecorationPlanner p,long x,long z,int size){var all=new List<PlannedDecoration>();for(int dz=0;dz<size;dz+=64)for(int dx=0;dx<size;dx+=64)all.AddRange(p.Plan(x+dx,z+dz,64,64,DecorationLayer.Canopy));return all;}
 // Rivers and lakes, but no road or settlement network: the ecology contract does
 // not depend on it, and planning it dominates the run time.
 static AdvancedWorldGenerator Bare(long seed,string options=""){return World(seed,"cityDensity:0,villageFrequency:0,ruralDensity:0,wildernessDensity:0,roadConnectivity:0"+(options==""?"":","+options));}
 static void Plants(long seed)
 {
  var g=Bare(seed);var p=new IweDecorationPlanner(g);var again=new IweDecorationPlanner(new AdvancedWorldGenerator(Terrain(seed)));var ecology=new IweDecorationPlanner(new AdvancedWorldGenerator(Terrain(seed)));int total=0,wet=0,steep=0,floating=0,close=0,foreign=0,rock=0;var names=new HashSet<string>(VanillaVegetationCatalog.Entries.Select(e=>e.Biome+":"+e.BlockName));double densest=0;
  foreach(var s in sites){var trees=Trees(p,s[0],s[1],512);total+=trees.Count;densest=Math.Max(densest,trees.GroupBy(t=>CoordinateConverter.FloorDivide(t.X,64)*100000+CoordinateConverter.FloorDivide(t.Z,64)).Select(k=>k.Count()/.4096).DefaultIfEmpty(0).Max());
   foreach(var t in trees){var w=g.Hydrology.Sample(t.X,t.Z);var c=g.Column(t.X,t.Z);var q=g.Terrain.Natural.Sample(t.X,t.Z);if(w.Wet)wet++;if(q.Slope>.8)steep++;if(t.Y!=c.Height+1)floating++;if(!names.Contains(c.Biome+":"+t.BlockName))foreign++;if(c.Surface==GroundMaterial.Stone||c.Surface==GroundMaterial.SandStone)rock++;}
   var sorted=trees.OrderBy(t=>t.X).ToArray();for(int i=0;i<sorted.Length;i++)for(int j=i+1;j<sorted.Length&&sorted[j].X-sorted[i].X<7;j++)if(Math.Abs(sorted[j].Z-sorted[i].Z)<7&&(sorted[j].X-sorted[i].X)*(sorted[j].X-sorted[i].X)+(sorted[j].Z-sorted[i].Z)*(sorted[j].Z-sorted[i].Z)<49)close++;
   foreach(DecorationLayer layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground}){var whole=ecology.Plan(s[0]-40,s[1]-40,80,80,layer).Select(d=>d.Id+d.BlockName+d.Y).OrderBy(v=>v,StringComparer.Ordinal).ToArray();var parts=new List<string>();for(int dz=60;dz>=0;dz-=20)for(int dx=60;dx>=0;dx-=20)parts.AddRange(again.Plan(s[0]-40+dx,s[1]-40+dz,20,20,layer).Select(d=>d.Id+d.BlockName+d.Y));parts.Sort(StringComparer.Ordinal);Check(whole.SequenceEqual(parts),"vegetation depends on load order at "+s[0]+","+s[1]+" "+layer);}}
  Console.WriteLine("plants seed="+seed+" trees="+total+" densestPerHa="+densest.ToString("0")+" wet="+wet+" steep="+steep+" floating="+floating+" close="+close+" onRock="+rock);
  Check(total>200,"too few trees "+total);Check(wet==0&&steep==0&&floating==0&&foreign==0&&rock==0,"unsuitable trees");Check(close==0,"trees overlap "+close);Check(densest<140,"forest too dense "+densest);
  // Options act in the documented direction.
  Func<string,int> count=o=>{var q=new IweDecorationPlanner(new AdvancedWorldGenerator(Terrain(seed,o)));return sites.Sum(s=>Trees(q,s[0],s[1],256).Count);};int normal=count("");Check(count("treeDensity:0")==0,"treeDensity 0");Check(count("treeDensity:50")<normal,"treeDensity 50");
  // The tree line and riparian belts through the habitat model directly.
  var low=new IweDecorationPlanner(new AdvancedWorldGenerator(Terrain(seed,"treeLine:50")));var up=new IweDecorationPlanner(new AdvancedWorldGenerator(Terrain(seed,"treeLine:150")));double sumLow=0,sumHigh=0,near=0,far=0;for(int i=0;i<4000;i++){long x=i%80*150-6000,z=i/80*170;var q=g.Terrain.Natural.Sample(x,z);q.Temperature=.12;sumLow+=low.Describe(x,z,q,AdvancedBiome.Snow,1e5).Canopy;sumHigh+=up.Describe(x,z,q,AdvancedBiome.Snow,1e5).Canopy;q.Temperature=.5;near+=p.Describe(x,z,q,AdvancedBiome.Forest,8).Canopy;far+=p.Describe(x,z,q,AdvancedBiome.Forest,1e5).Canopy;}
  Check(sumHigh>sumLow*1.5,"treeLine has no effect "+sumLow+" "+sumHigh);Check(near>far*1.1,"riparian belt missing "+near+" "+far);
 }
 // Distant river meshes: complete coverage, visible water, and bounded cost even
 // where the natural network is dense.
 static void Lod(long seed)
 {
  var g=World(seed,"riverDensity:100");var h=g.Hydrology;CatchmentPlan best=null;foreach(var s in sites){var p=h.Plan(CoordinateConverter.FloorDivide(s[0],4096),CoordinateConverter.FloorDivide(s[1],4096));if(best==null||p.Reaches.Count>best.Reaches.Count)best=p;}
  Func<long,long,float?> ground=(x,z)=>{var v=g.Terrain.Sample(x,z).Height;var w=h.Sample(x,z);return (float)(v+w.Weight*(w.BedHeight-v));};var mid=best.Reaches[best.Reaches.Count/2];
  foreach(int level in new[]{0,2,4,5}){int size=128<<level;var tile=new ProceduralTile(CoordinateConverter.FloorDivide(mid.X0,size),CoordinateConverter.FloorDivide(mid.Z0,size),level);var data=new ProceduralLodData(g.Terrain,tile,System.Threading.CancellationToken.None,null,null,16);var watch=System.Diagnostics.Stopwatch.StartNew();var m=HydrologyLodMesh.Build(g,data,System.Threading.CancellationToken.None,ground);Check(m!=null&&m.WaterIndices.Length>0,"distant river invisible at "+size);if(m==null)continue;double area=0;foreach(var sub in m.TerrainIndices)for(int i=0;i<sub.Length;i+=3){var a=m.Terrain[sub[i]];var b=m.Terrain[sub[i+1]];var c=m.Terrain[sub[i+2]];area+=((b.Z-a.Z)*(double)(c.X-a.X)-(b.X-a.X)*(double)(c.Z-a.Z))*.5;}
   Console.WriteLine("lod seed="+seed+" size="+size+" reaches="+best.Reaches.Count+" leaves="+m.Leaves+" ms="+watch.ElapsedMilliseconds);Check(Math.Abs(area-(double)size*size)<1,"mesh gap or overlap at "+size);Check(m.Leaves<110000,"leaf budget nearly exhausted "+m.Leaves);}
 }
 static void Compatibility(long seed)
 {
  var g=World(seed);var old=Terrain(seed,"","balanced-v2");string a=AdvancedWorldProfile.Canonical(g.Terrain.Profile,true,65,g.Settings),b=AdvancedWorldProfile.Canonical(old.Profile,true,65,g.Settings);
  Check(a.Contains("implementation="+BuildIdentity.NaturalGenerationId)&&a.Contains("version=natural-terrain-v1"),"natural identity");Check(b.Contains("implementation="+BuildIdentity.AdvancedGenerationId)&&!b.Contains("natural"),"release identity");Check(old.Natural==null&&g.Terrain.Natural!=null,"profile dispatch");
  Check(!new WorldgenOptions("").Canonical.Contains("erosion")&&new WorldgenOptions("erosion:120").Canonical.Contains("erosion:120"),"option canonical form");bool rejected=false;try{Terrain(seed,"erosion:120","balanced-v2");}catch(ArgumentException){rejected=true;}Check(rejected,"release profile accepted a natural option");
  foreach(string o in new[]{"erosion:0","erosion:200","mountainSharpness:0","mountainSharpness:200","heightVariation:200,mountainHeight:200"}){int parsed=0;try{var t=Terrain(seed,o);double max=0;for(int i=0;i<400;i++){double v=t.Sample(3000+i%20*180,-7000+i/20*180).Height;if(double.IsNaN(v)||v<32||v>224)parsed=-1;max=Math.Max(max,v);}Check(parsed==0,"option range "+o);}catch(ArgumentException){/* outside documented limits */Check(o.StartsWith("heightVariation"),"option rejected "+o);}}
  var spawn=IweWorldBootstrapper.FindSpawn(g.Terrain,(x,z)=>g.Hydrology.Sample(x,z).Weight>0);var sw=g.Hydrology.Sample(spawn.X,spawn.Z);Check(!sw.Wet&&sw.Weight==0,"spawn in hydrology");
  foreach(var s in sites)for(int i=0;i<40;i++){var c=g.Terrain.Sample(s[0]+i*91,s[1]-i*67);Check(c.Height>=32&&c.Height<=224,"range");}
  int accepted=0;foreach(var s in sites){long cx=CoordinateConverter.FloorDivide(s[0],4096),cz=CoordinateConverter.FloorDivide(s[1],4096);for(int d=0;d<9;d++)if(g.Settlements.Plan(cx+d%3-1,cz+d/3-1).Accepted)accepted++;}Console.WriteLine("world seed="+seed+" spawn="+spawn.X+","+spawn.Z+" settlements="+accepted+"/45");Check(accepted>=5,"too few settlement sites "+accepted);
  var plants=new IweDecorationPlanner(g);int blocked=0,placed=0;for(int d=0;d<9;d++){var plan=g.Settlements.Plan(d%3-1,d/3-1);if(!plan.Accepted)continue;foreach(DecorationLayer layer in new[]{DecorationLayer.Canopy,DecorationLayer.Ground})foreach(var t in plants.Plan(plan.X-96,plan.Z-96,192,192,layer)){placed++;if(g.Settlements.Sample(t.X,t.Z).Reserved||g.RegionalRoads.Sample(t.X,t.Z).Weight>0||g.Hydrology.Sample(t.X,t.Z).Wet)blocked++;}break;}Console.WriteLine("settlement vegetation="+placed);Check(blocked==0,"vegetation on roads or lots "+blocked);
  int routed=0,edges=0;var rejections=new List<string>();foreach(bool north in new[]{false,true}){var r=g.RegionalRoads.Edge(0,0,north);edges++;if(r.X.Length>1){routed++;for(int i=1;i<r.X.Length;i++)if(!(Math.Abs(r.Y[i]-r.Y[i-1])<4)){failures.Add("road step");break;}}else rejections.Add(r.Rejection);}Console.WriteLine("roads routed="+routed+"/"+edges+" "+string.Join(";",rejections.ToArray()));
 }
 static int Main(string[] args)
 {
  // One section and seed per process; the shell script runs them side by side.
  long seed=seeds[int.Parse(args[1])];switch(args[0]){case "land":Land(seed);break;case "water":Water(seed);break;case "plants":Plants(seed);break;case "lod":Lod(seed);break;case "world":Compatibility(seed);break;default:throw new ArgumentException(args[0]);}
  foreach(string f in failures.Distinct().Take(20))Console.WriteLine("FAIL "+args[0]+" seed="+seed+" "+f);if(failures.Count==0)Console.WriteLine("PASS natural "+args[0]+" seed="+seed+" ("+checks+" checks)");return failures.Count==0?0:1;
 }
}
