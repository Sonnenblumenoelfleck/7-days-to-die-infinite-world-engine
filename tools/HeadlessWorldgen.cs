// CPU-only world generation diagnostics. Links the real planners; there are no
// game, Unity or GPU stubs, so nothing here is evidence of native integration.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.IO.Compression;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;

static class Image
{
 static readonly uint[] table=Enumerable.Range(0,256).Select(n=>{uint c=(uint)n;for(int i=0;i<8;i++)c=(c&1)!=0?0xedb88320^(c>>1):c>>1;return c;}).ToArray();
 static void Chunk(Stream s,string name,byte[] data){var body=Encoding.ASCII.GetBytes(name).Concat(data).ToArray();uint crc=0xffffffff;foreach(byte b in body)crc=table[(crc^b)&255]^(crc>>8);U32(s,(uint)data.Length);s.Write(body,0,body.Length);U32(s,~crc);}
 static void U32(Stream s,uint n){s.WriteByte((byte)(n>>24));s.WriteByte((byte)(n>>16));s.WriteByte((byte)(n>>8));s.WriteByte((byte)n);}
 public static void Write(string path,int w,int h,byte[] rgb)
 {
  var zip=new MemoryStream();zip.WriteByte(0x78);zip.WriteByte(0x9c);uint a=1,b=0;
  using(var deflate=new DeflateStream(zip,CompressionMode.Compress,true))for(int y=0;y<h;y++){deflate.WriteByte(0);b=(b+a)%65521;for(int i=y*w*3;i<(y+1)*w*3;i++){a=(a+rgb[i])%65521;b=(b+a)%65521;}deflate.Write(rgb,y*w*3,w*3);}
  U32(zip,(b<<16)|a);using(var f=File.Create(path)){f.Write(new byte[]{137,80,78,71,13,10,26,10},0,8);var header=new MemoryStream();U32(header,(uint)w);U32(header,(uint)h);header.Write(new byte[]{8,2,0,0,0},0,5);Chunk(f,"IHDR",header.ToArray());Chunk(f,"IDAT",zip.ToArray());Chunk(f,"IEND",new byte[0]);}
 }
}

// One sampled window. Row 0 is north (highest Z), as on the in-game map.
sealed class Window
{
 public readonly AdvancedWorldGenerator World;public readonly long X,Z;public readonly int N,Step;
 public readonly float[] Height,Water,Slope;public readonly bool[] Wet;public readonly byte[] Biome;public readonly float[] Trees;public double SampleMs;
 public Window(AdvancedWorldGenerator world,long centerX,long centerZ,int size,int n,bool water)
 {
  World=world;N=n;Step=size/n;if(Step<1||size%n!=0)throw new ArgumentException("Size must be a multiple of resolution.");X=centerX-size/2;Z=centerZ-size/2;Height=new float[n*n];Water=new float[n*n];Slope=new float[n*n];Wet=new bool[n*n];Biome=new byte[n*n];Trees=new float[n*n];
  var watch=Stopwatch.StartNew();Parallel.For(0,n,iz=>{for(int ix=0;ix<n;ix++){int i=iz*n+ix;long x=X+ix*(long)Step,z=Z+iz*(long)Step;double h=world.Terrain.Sample(x,z).Height;if(water&&world.Hydrology!=null){var s=world.Hydrology.Sample(x,z);h+=s.Weight*(s.BedHeight-h);Wet[i]=s.Wet;Water[i]=(float)s.WaterHeight;}Height[i]=(float)h;Biome[i]=(byte)world.Biome(x,z);}});SampleMs=watch.Elapsed.TotalMilliseconds;
  for(int z=0;z<n;z++)for(int x=0;x<n;x++){double dx=Gx(x,z),dz=Gz(x,z);Slope[z*n+x]=(float)Math.Sqrt(dx*dx+dz*dz);}
 }
 public double At(int x,int z){return Height[Math.Max(0,Math.Min(N-1,z))*N+Math.Max(0,Math.Min(N-1,x))];}
 public double Gx(int x,int z){int a=Math.Max(0,x-1),b=Math.Min(N-1,x+1);return(At(b,z)-At(a,z))/((b-a)*Step);}
 public double Gz(int x,int z){int a=Math.Max(0,z-1),b=Math.Min(N-1,z+1);return(At(x,b)-At(x,a))/((b-a)*Step);}
 // Anchor counts per 16m chunk from the real decoration planner.
 public void PlanTrees(int stride)
 {
  var planner=new IweDecorationPlanner(World);int size=N*Step;Parallel.For(0,(size+stride-1)/stride,iz=>{for(int ix=0;ix<(size+stride-1)/stride;ix++){int count=planner.Plan(X+ix*stride,Z+iz*stride,16,16,DecorationLayer.Canopy).Length;for(int z=iz*stride/Step;z<Math.Min(N,((iz+1)*stride+Step-1)/Step);z++)for(int x=ix*stride/Step;x<Math.Min(N,((ix+1)*stride+Step-1)/Step);x++)Trees[z*N+x]=count;}});
 }
}

static class Maps
{
 static readonly double[][] ramp={new double[]{30,40,96,64},new double[]{60,92,148,78},new double[]{85,170,186,104},new double[]{115,204,178,110},new double[]{145,156,118,82},new double[]{180,142,134,130},new double[]{215,250,250,252}};
 static readonly byte[][] biomes={new byte[]{74,128,60},new byte[]{226,198,120},new byte[]{236,242,248},new byte[]{134,110,92},new byte[]{70,58,60}};
 public static double[] HeightColor(double h){if(h<=ramp[0][0])return ramp[0].Skip(1).ToArray();for(int i=1;i<ramp.Length;i++)if(h<=ramp[i][0]){double t=(h-ramp[i-1][0])/(ramp[i][0]-ramp[i-1][0]);return Enumerable.Range(1,3).Select(k=>ramp[i-1][k]+(ramp[i][k]-ramp[i-1][k])*t).ToArray();}return ramp[ramp.Length-1].Skip(1).ToArray();}
 static double Light(Window w,int x,int z){double dx=w.Gx(x,z)*1.6,dz=w.Gz(x,z)*1.6;return Math.Max(.25,(.55*dx-.55*dz+.63)/Math.Sqrt(1+dx*dx+dz*dz)/.63);}
 public static byte[] Render(Window w,Func<int,int,double[]> color){var rgb=new byte[w.N*w.N*3];Parallel.For(0,w.N,z=>{for(int x=0;x<w.N;x++){var c=color(x,z);int o=((w.N-1-z)*w.N+x)*3;for(int k=0;k<3;k++)rgb[o+k]=(byte)Math.Max(0,Math.Min(255,c[k]));}});return rgb;}
 public static Dictionary<string,byte[]> All(Window w,bool trees)
 {
  var maps=new Dictionary<string,byte[]>();Func<double,double[]> gray=v=>new[]{v,v,v};
  maps["heightmap"]=Render(w,(x,z)=>gray(w.At(x,z)));
  maps["relief"]=Render(w,(x,z)=>{if(w.Wet[z*w.N+x])return new double[]{42,98,168};double l=Light(w,x,z);return HeightColor(w.At(x,z)).Select(v=>v*l).ToArray();});
  maps["slope"]=Render(w,(x,z)=>{double s=w.Slope[z*w.N+x];return s>1?new double[]{200,30,30}:s>.6?new double[]{235,140,40}:gray(255-s*300);});
  maps["curvature"]=Render(w,(x,z)=>{double c=(w.At(x-1,z)+w.At(x+1,z)+w.At(x,z-1)+w.At(x,z+1)-4*w.At(x,z))/(w.Step*(double)w.Step)*w.Step*160;return c>0?new[]{235-c*8,235-c*4,245}:new[]{245,235+c*4,235+c*8};});
  maps["biomes"]=Render(w,(x,z)=>{int i=z*w.N+x;if(w.Wet[i])return new double[]{42,98,168};double l=.45+.55*Light(w,x,z);return biomes[w.Biome[i]].Select(v=>v*l).ToArray();});
  if(trees)maps["vegetation"]=Render(w,(x,z)=>{int i=z*w.N+x;if(w.Wet[i])return new double[]{42,98,168};double l=.5+.5*Light(w,x,z),t=Math.Min(1,w.Trees[i]/2.5);return new[]{(214-190*t)*l,(204-110*t)*l,(170-140*t)*l};});
  return maps;
 }
 // Orthographic painter's-algorithm view from the south; plain CPU rasterisation.
 public static byte[] Perspective(Window w,int width,int height)
 {
  var rgb=new byte[width*height*3];for(int y=0;y<height;y++)for(int x=0;x<width;x++){double t=y/(double)height;int o=(y*width+x)*3;rgb[o]=(byte)(150+70*t);rgb[o+1]=(byte)(182+45*t);rgb[o+2]=(byte)(214+20*t);}
  double exaggeration=1.3*width/(w.N*w.Step);Parallel.For(0,width,px=>{double fx=px*(w.N-1)/(double)(width-1);int x=(int)fx,floor=height;for(int z=0;z<w.N;z++){double h=w.At(x,z)*(1-(fx-x))+w.At(x+1,z)*(fx-x);bool wet=w.Wet[z*w.N+x];if(wet)h=w.Water[z*w.N+x];int y=(int)(height-1-z*(height*.62/w.N)-(h-30)*exaggeration);if(y>=floor)continue;double l=wet?1:Light(w,x,z);double[] c=wet?new double[]{52,108,176}:w.Slope[z*w.N+x]>.85?new double[]{120,114,108}:biomes[w.Biome[z*w.N+x]].Select(v=>(double)v).ToArray();double haze=.42*z/w.N;for(int row=Math.Max(0,y);row<floor;row++){int o=(row*width+px)*3;rgb[o]=(byte)Math.Min(255,c[0]*l*(1-haze)+190*haze);rgb[o+1]=(byte)Math.Min(255,c[1]*l*(1-haze)+205*haze);rgb[o+2]=(byte)Math.Min(255,c[2]*l*(1-haze)+222*haze);}floor=Math.Max(0,y);}});return rgb;
 }
 public static byte[] Profile(Window w,int width,int height)
 {
  var rgb=Enumerable.Repeat((byte)250,width*height*3).ToArray();Action<int,int,int,int,int> dot=(x,y,r,g,b)=>{if(x<0||y<0||x>=width||y>=height)return;int o=(y*width+x)*3;rgb[o]=(byte)r;rgb[o+1]=(byte)g;rgb[o+2]=(byte)b;};
  for(int panel=0;panel<4;panel++){int baseY=(panel+1)*height/4-4,row=(panel+1)*w.N/5;double scale=(height/4-10)/200.0;for(int level=50;level<=200;level+=50)for(int x=0;x<width;x+=3)dot(x,baseY-(int)((level-30)*scale),205,205,205);
   for(int x=0;x<width;x++){int i=row*w.N+x*w.N/width;int y=baseY-(int)((w.Height[i]-30)*scale);for(int k=y;k<=baseY;k++)dot(x,k,126,132,112);if(w.Wet[i])for(int k=baseY-(int)((w.Water[i]-30)*scale);k<y;k++)dot(x,k,42,98,168);dot(x,y,30,30,30);}}
  return rgb;
 }
 public static byte[] SideBySide(byte[] a,byte[] b,int w,int h){int gap=8,total=w*2+gap;var r=Enumerable.Repeat((byte)255,total*h*3).ToArray();for(int y=0;y<h;y++){Buffer.BlockCopy(a,y*w*3,r,y*total*3,w*3);Buffer.BlockCopy(b,y*w*3,r,(y*total+w+gap)*3,w*3);}return r;}
}

// Descriptive metrics. Only contract violations are failures; aesthetic
// measures are reported for comparison and never turned into target values.
static class Metrics
{
 public static SortedDictionary<string,double> Measure(Window w)
 {
  int n=w.N,count=n*n;var m=new SortedDictionary<string,double>(StringComparer.Ordinal);var slopes=(float[])w.Slope.Clone();Array.Sort(slopes);var sorted=(float[])w.Height.Clone();Array.Sort(sorted);
  m["height_min"]=sorted[0];m["height_p10"]=sorted[count/10];m["height_median"]=sorted[count/2];m["height_p90"]=sorted[count*9/10];m["height_max"]=sorted[count-1];m["slope_median"]=slopes[count/2];m["slope_p95"]=slopes[count*95/100];m["slope_p999"]=slopes[(int)(count*.999)];
  m["clamped_share"]=w.Height.Count(h=>h<=32.001f||h>=223.999f)/(double)count;
  // D8 drainage on the sampled surface: share of land whose downhill path ends
  // in an interior pit instead of at water or the window edge.
  var order=Enumerable.Range(0,count).ToArray();Array.Sort((float[])w.Height.Clone(),order);var root=new int[count];int pits=0,trapped=0;
  foreach(int i in order){int x=i%n,z=i/n;if(x==0||z==0||x==n-1||z==n-1||w.Wet[i]){root[i]=0;continue;}int best=-1;double drop=0;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){int j=i+dz*n+dx;double d=(w.Height[i]-w.Height[j])/((dx!=0&&dz!=0)?1.41421356:1);if(d>drop){drop=d;best=j;}}if(best<0){root[i]=1;pits++;}else root[i]=root[best];if(root[i]==1)trapped++;}
  double km2=count*(double)w.Step*w.Step/1e6;m["pits_per_km2"]=pits/km2;m["undrained_share"]=trapped/(double)count;
  // Gradient directions near the coordinate axes; an isotropic field gives 1.
  int axis=0,steep=0;for(int z=1;z<n-1;z++)for(int x=1;x<n-1;x++){if(w.Slope[z*n+x]<slopes[count/2])continue;steep++;double a=Math.Abs(w.Gx(x,z)),b=Math.Abs(w.Gz(x,z));if(Math.Min(a,b)<Math.Max(a,b)*.1989)axis++;}m["axis_alignment"]=axis/(double)steep/.25;
  double threshold=w.World.Terrain.Profile.Shape=="highlands-v2"?150:122;var high=w.Height.Select(h=>h>threshold).ToArray();var areas=Components(high,n);m["highland_share"]=high.Count(v=>v)/(double)count;m["massif_mean_km2"]=areas.Count==0?0:areas.Sum(a=>(double)a*a)/areas.Sum(a=>(double)a)*w.Step*w.Step/1e6;
  int small=0,edges=0,clash=0,total=0;for(int b=0;b<5;b++){var mask=w.Biome.Select(v=>v==b).ToArray();foreach(int a in Components(mask,n)){total++;if(a*(double)w.Step*w.Step<40000)small++;}m["biome_"+((AdvancedBiome)b).ToString().ToLowerInvariant()]=mask.Count(v=>v)/(double)count;}
  for(int z=0;z<n-1;z++)for(int x=0;x<n-1;x++){int i=z*n+x;foreach(int j in new[]{i+1,i+n})if(w.Biome[i]!=w.Biome[j]){edges++;int a=Math.Min(w.Biome[i],w.Biome[j]),b=Math.Max(w.Biome[i],w.Biome[j]);if(a==1&&b==2)clash++;}}m["biome_patches_per_km2"]=total/km2;m["biome_patches_under_4ha"]=total==0?0:small/(double)total;m["snow_desert_border_share"]=edges==0?0:clash/(double)edges;
  m["water_share"]=w.Wet.Count(v=>v)/(double)count;return m;
 }
 public static List<int> Components(bool[] mask,int n){var seen=new bool[mask.Length];var result=new List<int>();var stack=new Stack<int>();for(int s=0;s<mask.Length;s++){if(!mask[s]||seen[s])continue;seen[s]=true;stack.Push(s);int area=0;while(stack.Count>0){int i=stack.Pop(),x=i%n,z=i/n;area++;if(x>0)Push(i-1,mask,seen,stack);if(x<n-1)Push(i+1,mask,seen,stack);if(z>0)Push(i-n,mask,seen,stack);if(z<n-1)Push(i+n,mask,seen,stack);}result.Add(area);}return result;}
 static void Push(int i,bool[] mask,bool[] seen,Stack<int> stack){if(mask[i]&&!seen[i]){seen[i]=true;stack.Push(i);}}

 public static SortedDictionary<string,double> Rivers(AdvancedWorldGenerator world,long cx,long cz,int radius)
 {
  var m=new SortedDictionary<string,double>(StringComparer.Ordinal);var terrain=world.Terrain;double length=0,position=0,cut=0,maxCut=0,axis=0;int samples=0,sources=0,rivers=0,lakes=0,confluences=0,leaks=0,banks=0;double steep=0;
  for(long z=cz-radius;z<=cz+radius;z++)for(long x=cx-radius;x<=cx+radius;x++){var plan=world.Hydrology.Plan(x,z);if(plan.Lake!=null)lakes++;if(plan.Reaches.Count==0)continue;rivers++;sources+=plan.Reaches.Max(r=>r.SourceCount);confluences+=plan.Reaches.GroupBy(r=>r.X1+":"+r.Z1).Count(g=>g.Count()>1);
   foreach(var r in plan.Reaches){double dx=r.X1-r.X0,dz=r.Z1-r.Z0,l=Math.Sqrt(dx*dx+dz*dz);if(l<1)continue;length+=l;double ax=Math.Abs(dx),az=Math.Abs(dz);if(Math.Min(ax,az)<.035*Math.Max(ax,az)||Math.Abs(ax-az)<.035*Math.Max(ax,az))axis+=l;long mx=(r.X0+r.X1)/2,mz=(r.Z0+r.Z1)/2;double ground=terrain.Sample(mx,mz).Height,ring=0;for(int k=0;k<8;k++)ring+=terrain.Sample(mx+(long)(180*Math.Cos(k*Math.PI/4)),mz+(long)(180*Math.Sin(k*Math.PI/4))).Height;position+=ring/8-ground;double depth=ground-(r.Water0+r.Water1)/2;cut+=depth;maxCut=Math.Max(maxCut,depth);samples++;
    // Walk outward across both banks on the final carved surface.
    foreach(int side in new[]{-1,1}){double previous=double.NaN;bool wasWet=true;double level=0;for(int d=0;d<=(int)r.Width+48;d++){long px=mx+(long)Math.Round(-dz/l*d*side),pz=mz+(long)Math.Round(dx/l*d*side);var s=world.Hydrology.Sample(px,pz);double raw=terrain.Sample(px,pz).Height,h=raw+s.Weight*(s.BedHeight-raw);if(s.Wet)level=s.WaterHeight;else if(wasWet){banks++;if(h<level-.75)leaks++;}if(!double.IsNaN(previous)&&!s.Wet)steep=Math.Max(steep,Math.Abs(h-previous));wasWet=s.Wet;previous=h;}}}}
  double land=(2*radius+1)*(2*radius+1)*16.777216;m["river_km_per_100km2"]=length/1000/land*100;m["river_catchments"]=rivers;m["river_headwaters_per_network"]=rivers==0?0:sources/(double)rivers;m["river_confluences"]=confluences;m["lakes"]=lakes;m["river_valley_depth_180m"]=samples==0?0:position/samples;m["river_cut_mean"]=samples==0?0:cut/samples;m["river_cut_max"]=maxCut;m["river_axis_or_diagonal_share"]=length==0?0:axis/length;m["river_bank_leak_share"]=banks==0?0:leaks/(double)banks;m["river_bank_max_step"]=steep;return m;
 }
 public static SortedDictionary<string,double> Vegetation(AdvancedWorldGenerator world,long x0,long z0,int size)
 {
  var m=new SortedDictionary<string,double>(StringComparer.Ordinal);var planner=new IweDecorationPlanner(world);var watch=Stopwatch.StartNew();var all=new List<PlannedDecoration>();var ground=0;double chunks=0;var bag=new object();
  Parallel.For(0,size/16,iz=>{for(int ix=0;ix<size/16;ix++){var t=planner.Plan(x0+ix*16,z0+iz*16,16,16,DecorationLayer.Canopy);var g=planner.Plan(x0+ix*16,z0+iz*16,16,16,DecorationLayer.Ground).Length;lock(bag){all.AddRange(t);ground+=g;chunks++;}}});
  m["chunk_vegetation_ms_wall"]=watch.Elapsed.TotalMilliseconds/chunks;double ha=size*(double)size/10000;m["trees_per_ha"]=all.Count/ha;m["ground_cover_per_100m2"]=ground/(ha*100);if(all.Count<10)return m;
  var cells=new Dictionary<long,int>();int q=size/64;foreach(var t in all){long k=(t.X-x0)/64*q+(t.Z-z0)/64;int c;cells.TryGetValue(k,out c);cells[k]=c+1;}double mean=all.Count/(double)(q*q),variance=0;for(int i=0;i<q*q;i++){int c;cells.TryGetValue(i,out c);variance+=(c-mean)*(c-mean);}m["tree_clumping_64m_variance_ratio"]=variance/(q*q)/mean;m["tree_free_64m_share"]=(q*q-cells.Count)/(double)(q*q);
  var hs=all.Select(t=>{double dx=(world.Terrain.Sample(t.X+4,t.Z).Height-world.Terrain.Sample(t.X-4,t.Z).Height)/8,dz=(world.Terrain.Sample(t.X,t.Z+4).Height-world.Terrain.Sample(t.X,t.Z-4).Height)/8;return Math.Sqrt(dx*dx+dz*dz);}).ToArray();m["trees_on_slope_over_0.8"]=hs.Count(v=>v>.8)/(double)all.Count;m["trees_wet"]=all.Count(t=>world.Hydrology!=null&&world.Hydrology.Sample(t.X,t.Z).Wet);m["tree_height_p95"]=all.Select(t=>t.Y).OrderBy(v=>v).ElementAt(all.Count*95/100);m["tree_types"]=all.Select(t=>t.BlockName).Distinct().Count();return m;
 }
}

static class HeadlessWorldgen
{
 static readonly CultureInfo inv=CultureInfo.InvariantCulture;static readonly Dictionary<string,string> opt=new Dictionary<string,string>();
 static string O(string key,string fallback){string v;return opt.TryGetValue(key,out v)?v:fallback;}static int I(string key,int fallback){return int.Parse(O(key,fallback.ToString(inv)),inv);}static long L(string key,long fallback){return long.Parse(O(key,fallback.ToString(inv)),inv);}
 static readonly long[][] sites={new long[]{0,0},new long[]{10000,5000},new long[]{50000,0},new long[]{-50000,-50000},new long[]{100000,100000}};
 public static AdvancedWorldGenerator World(string shape,long seed,string options){var o=new WorldgenOptions(options);var p=new CoherentProfile(seed,-512,-512,512,512,shape,24,o);return new AdvancedWorldGenerator(new CoherentTerrainProvider(p),true,o["cityDensity"],o.Regional());}
 static string Json(IEnumerable<KeyValuePair<string,double>> m){return "{"+string.Join(",",m.Select(p=>"\""+p.Key+"\":"+(double.IsNaN(p.Value)?"null":p.Value.ToString("0.######",inv))).ToArray())+"}";}
 static string Meta(AdvancedWorldGenerator w,long x,long z,int size,int n){return "\"seed\":"+w.Terrain.Profile.Seed+",\"x\":"+x+",\"z\":"+z+",\"size\":"+size+",\"resolution\":"+n+",\"shape\":\""+w.Terrain.Profile.Shape+"\",\"profile\":\""+w.Terrain.Profile.Fingerprint+"\",\"world\":\""+AdvancedWorldProfile.Fingerprint(w.Terrain.Profile,true,w.CityDensity,w.Settings)+"\",\"build\":\""+BuildIdentity.Id+"\",\"options\":\""+w.Terrain.Profile.Options.Canonical+"\"";}
 static IEnumerable<long[]> Sites(){return opt.ContainsKey("x")||opt.ContainsKey("z")?new[]{new[]{L("x",0),L("z",0)}}:(IEnumerable<long[]>)sites;}
 static void Render(string dir)
 {
  int size=I("size",8192),n=I("resolution",512);bool trees=O("vegetation","1")=="1";var shapes=O("shape","balanced-v2").Split(',');var seeds=O("seeds","414141").Split(',').Select(v=>long.Parse(v,inv));
  foreach(long seed in seeds)foreach(var site in Sites()){var maps=new List<Dictionary<string,byte[]>>();foreach(string shape in shapes){var world=World(shape,seed,O("options",""));var w=new Window(world,site[0],site[1],size,n,true);if(trees)w.PlanTrees(Math.Max(16,w.Step));var m=Maps.All(w,trees);m["view3d"]=Maps.Perspective(w,n,n);m["profile"]=Maps.Profile(w,n,n);maps.Add(m);string folder=Path.Combine(dir,"seed"+seed+"_x"+site[0]+"_z"+site[1]);Directory.CreateDirectory(folder);
    foreach(var p in m)Image.Write(Path.Combine(folder,shape+"-"+p.Key+".png"),n,n,p.Value);File.WriteAllText(Path.Combine(folder,shape+".json"),"{"+Meta(world,site[0],site[1],size,n)+",\"sampleMs\":"+w.SampleMs.ToString("0.0",inv)+",\"metrics\":"+Json(Metrics.Measure(w))+"}\n");
    if(maps.Count==2)foreach(string key in m.Keys)Image.Write(Path.Combine(folder,"compare-"+key+".png"),n*2+8,n,Maps.SideBySide(maps[0][key],maps[1][key],n,n));Console.WriteLine("RENDERED "+folder+" "+shape);}}
 }
 static void Measure(string dir)
 {
  int size=I("size",12288),n=I("resolution",768);var output=new StringBuilder("[");bool first=true;
  foreach(string shape in O("shape","balanced-v2").Split(','))foreach(long seed in O("seeds","414141,7,20261116").Split(',').Select(v=>long.Parse(v,inv))){var world=World(shape,seed,O("options",""));foreach(var site in Sites()){long cx=CoordinateConverter.FloorDivide(site[0],4096),cz=CoordinateConverter.FloorDivide(site[1],4096);var all=Metrics.Measure(new Window(world,site[0],site[1],size,n,false));all.Remove("water_share");foreach(var p in Metrics.Rivers(world,cx,cz,1))all[p.Key]=p.Value;// Without infrastructure: isolates ecology from slow regional road planning.
    foreach(var p in Metrics.Vegetation(new AdvancedWorldGenerator(world.Terrain),site[0],site[1],1024))all[p.Key]=p.Value;
    int accepted=0;for(long z=cz-2;z<=cz+2;z++)for(long x=cx-2;x<=cx+2;x++)if(world.Settlements.Plan(x,z).Accepted)accepted++;all["settlements_accepted_share"]=accepted/25.0;output.Append(first?"\n":",\n").Append("{"+Meta(world,site[0],site[1],size,n)+",\"metrics\":"+Json(all)+"}");first=false;}Console.WriteLine("MEASURED "+shape+" seed="+seed);}
  Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"metrics.json"),output.Append("\n]\n").ToString());
 }
 // Playability: open ground, connected road network, reachable settlements and POIs.
 static void Play(string dir)
 {
  var rows=new List<string>();int radius=I("radius",1);foreach(string shape in O("shape","balanced-v2").Split(','))foreach(long seed in O("seeds","414141").Split(',').Select(v=>long.Parse(v,inv))){long bx=CoordinateConverter.FloorDivide(L("x",0),4096),bz=CoordinateConverter.FloorDivide(L("z",0),4096);var world=World(shape,seed,O("options",""));var m=new SortedDictionary<string,double>(StringComparer.Ordinal);
   const int n=512,step=24;var open=new bool[n*n];int wet=0,gentle=0;Parallel.For(0,n,z=>{for(int x=0;x<n;x++){long px=bx*4096+2048+(x-n/2)*step,pz=bz*4096+2048+(z-n/2)*step;Func<long,long,double> h=(a,b)=>{double v=world.Terrain.Sample(a,b).Height;var w=world.Hydrology.Sample(a,b);return v+w.Weight*(w.BedHeight-v);};double gx=(h(px+4,pz)-h(px-4,pz))/8,gz=(h(px,pz+4)-h(px,pz-4))/8,s=Math.Sqrt(gx*gx+gz*gz);bool water=world.Hydrology.Sample(px,pz).Wet;open[z*n+x]=s<.55&&!water;if(water)System.Threading.Interlocked.Increment(ref wet);if(s<.25)System.Threading.Interlocked.Increment(ref gentle);}});
   var areas=Metrics.Components(open,n);double free=open.Count(v=>v);m["drivable_share"]=free/(n*n);m["drivable_connected_share"]=areas.Max()/free;m["gentle_share"]=gentle/(double)(n*n);m["water_share"]=wet/(double)(n*n);
   int routed=0,edges=0,settled=0,bridges=0,pois=0,access=0,cells=0;double detour=0,length=0,cut=0,grade=0;var why=new List<string>();var biomes=new HashSet<string>();var watch=Stopwatch.StartNew();for(long z=bz-radius;z<=bz+radius;z++)for(long x=bx-radius;x<=bx+radius;x++){cells++;if(world.Settlements.Plan(x,z).Accepted)settled++;foreach(bool north in new[]{false,true}){if(north&&!world.RegionalRoads.HasNorthEdge(x,z))continue;edges++;var r=world.RegionalRoads.Edge(x,z,north);if(r.X.Length<2){why.Add(r.Rejection.Split(' ')[0]);continue;}routed++;double l=0;for(int i=1;i<r.X.Length;i++)l+=Math.Sqrt(Math.Pow(r.X[i]-r.X[i-1],2)+Math.Pow(r.Z[i]-r.Z[i-1],2));length+=l;detour+=l/Math.Max(1,Math.Sqrt(Math.Pow(r.X[0]-r.X[r.X.Length-1],2)+Math.Pow(r.Z[0]-r.Z[r.Z.Length-1],2)));cut+=r.MaximumEarthwork;grade=Math.Max(grade,r.MaximumGrade);for(int i=1;i<r.X.Length;i++)if(r.BridgeDeck!=null&&r.BridgeDeck.Length>i&&r.BridgeDeck[i]&&!r.BridgeDeck[i-1])bridges++;}}
   m["settlements_share"]=settled/(double)cells;m["roads_routed_share"]=routed/(double)edges;m["road_km"]=length/1000;m["road_detour"]=routed==0?0:detour/routed;m["road_earthwork_mean_max"]=routed==0?0:cut/routed;m["road_grade_max"]=grade;m["bridges"]=bridges;
   if(O("pois","1")=="1"){foreach(var p in world.RuralPois.Plan(bx,bz)){pois++;if(p.HasAccess)access++;biomes.Add(p.Lot.Biome.ToString());}m["rural_pois_cell"]=pois;m["rural_pois_with_road"]=access;}m["planning_s"]=watch.Elapsed.TotalSeconds;
   rows.Add("{\"seed\":"+seed+",\"shape\":\""+shape+"\",\"metrics\":"+Json(m)+"}");Console.WriteLine(shape+" "+seed+" "+string.Join(" ",m.Select(p=>p.Key+"="+p.Value.ToString("0.###",inv)).ToArray())+" "+string.Join(",",why.ToArray()));}
  Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"play.json"),"["+string.Join(",\n",rows.ToArray())+"]\n");
 }
 static void Bench(string dir)
 {
  var rows=new List<string>();foreach(string shape in O("shape","balanced-v2").Split(',')){
   GC.Collect();long before=GC.GetTotalMemory(true);var world=World(shape,414141,O("options",""));var m=new SortedDictionary<string,double>(StringComparer.Ordinal);var watch=new Stopwatch();Func<Action,double> time=a=>{watch.Restart();a();return watch.Elapsed.TotalMilliseconds;};double sink=0;
   Action<long,long> chunk=(x,z)=>{for(int dz=0;dz<16;dz++)for(int dx=0;dx<16;dx++)sink+=world.Terrain.Sample(x*16+dx,z*16+dz).Height;};
   chunk(9000,9000);m["terrain_cold_first_chunk_ms"]=time(()=>chunk(40,40));m["terrain_warm_chunk_ms"]=time(()=>{for(int i=0;i<400;i++)chunk(40+i%20,40+i/20);})/400;
   m["terrain_teleport_mean_ms"]=time(()=>{for(int i=0;i<20;i++)chunk(3000+i*700,-9000-i*900);})/20;var single=Enumerable.Range(0,20).Select(i=>time(()=>chunk(-4000-i*700,5000+i*900))).ToArray();m["terrain_teleport_max_ms"]=single.Max();
   m["hydrology_plan_mean_ms"]=time(()=>{for(int i=0;i<12;i++)world.Hydrology.Plan(50+i,-20);})/12;m["hydrology_warm_sample_us"]=time(()=>{for(int z=0;z<200;z++)for(int x=0;x<200;x++)sink+=world.Hydrology.Sample(50*4096+x*10,-20*4096+z*10).Weight;})/40;
   m["terrain_lod_16km_ms"]=time(()=>Parallel.For(0,257,z=>{double s=0;for(int x=0;x<257;x++)s+=world.Terrain.Sample(600000+x*128,z*128).Height;lock(world)sink+=s;}));m["terrain_lod_16km_again_ms"]=time(()=>Parallel.For(0,257,z=>{double s=0;for(int x=0;x<257;x++)s+=world.Terrain.Sample(600000+x*128,z*128).Height;lock(world)sink+=s;}));
   if(O("roads","0")=="1"){int ok=0,edges=0;m["road_edge_mean_ms"]=time(()=>{for(int cx=0;cx<4;cx++)for(int cz=0;cz<2;cz++)foreach(bool north in new[]{false,true}){edges++;if(world.RegionalRoads.Edge(cx,cz,north).X.Length>1)ok++;}})/16;m["road_edges_routed_share"]=ok/(double)edges;var planner=new IweDecorationPlanner(world);long sx=2048/16,sz=2048/16;Action<long,long> full=(x,z)=>{for(int dz=0;dz<16;dz++)for(int dx=0;dx<16;dx++)sink+=world.Column(x*16+dx,z*16+dz).Height;sink+=planner.Plan(x*16,z*16,16,16,DecorationLayer.Canopy).Length+planner.Plan(x*16,z*16,16,16,DecorationLayer.Ground).Length;};m["full_chunk_first_ms"]=time(()=>full(sx,sz));m["full_chunk_warm_ms"]=time(()=>{for(int i=0;i<64;i++)full(sx+i%8,sz+i/8);})/64;}
   GC.Collect();m["retained_mb"]=(GC.GetTotalMemory(true)-before)/1048576.0;GC.KeepAlive(world);rows.Add("{\"shape\":\""+shape+"\",\"processors\":"+Environment.ProcessorCount+",\"metrics\":"+Json(m)+"}");foreach(var p in m)Console.WriteLine(shape+" "+p.Key+" = "+p.Value.ToString("0.###",inv));if(double.IsNaN(sink))throw new Exception();}
  Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"benchmark.json"),"["+string.Join(",\n",rows.ToArray())+"]\n");
 }
 static int Main(string[] args)
 {
  if(args.Length<2||args.Length%2!=0){Console.Error.WriteLine("usage: render|measure|play|bench OUTPUT [--shape A[,B]] [--seeds N,..] [--x N --z N] [--size N] [--resolution N] [--options k:v,..] [--vegetation 0|1] [--roads 0|1]");return 2;}
  for(int i=2;i<args.Length;i+=2){if(!args[i].StartsWith("--"))throw new ArgumentException(args[i]);opt[args[i].Substring(2)]=args[i+1];}
  switch(args[0]){case "render":Render(args[1]);break;case "measure":Measure(args[1]);break;case "bench":Bench(args[1]);break;case "play":Play(args[1]);break;default:Console.Error.WriteLine("Unknown command "+args[0]);return 2;}return 0;
 }
}
