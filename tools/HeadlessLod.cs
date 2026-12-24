// Headless view and cost of the distant landscape. Uses the same tiles and meshes the
// client uploads, drawn by a plain software rasteriser: no Unity, no game assets, no GPU.
// Colours, light and fog are stand-ins, geometry and coverage are real.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class HeadlessLod
{
 static string Arg(string[] a,string name,string fallback){int i=Array.IndexOf(a,"--"+name);return i>=0&&i+1<a.Length?a[i+1]:fallback;}
 static AdvancedWorldGenerator World(long seed,string profile,string options){var o=new WorldgenOptions(options);var t=new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,profile,24,o));return new AdvancedWorldGenerator(t,true,o["cityDensity"],o.Regional());}
 static double Ms(Action a){var w=Stopwatch.StartNew();a();return w.Elapsed.TotalMilliseconds;}
 static long Cell(long v){return CoordinateConverter.FloorDivide(v,4096);}
 static int Cells(LodGraphicsSettings s,ProceduralTile k){return LodTileSettings.Cells(s,k);}
 static int Main(string[] a)
 {
  CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
  if(a.Length==0){Console.Error.WriteLine("render|bench [--seed N] [--profile natural-v1] [--options k:v,..] [--x N] [--z N] [--radius N] [--quality Balanced] [--threads N] [--stage complete|landscape] ; render: [--out f.ppm] [--yaw deg] [--pitch deg] [--up blocks] [--size WxH] [--fov deg] [--levels 1] [--reference 1: same view in full detail, radius <= 2048]");return 2;}
  long seed=long.Parse(Arg(a,"seed","414141")),x=long.Parse(Arg(a,"x","0")),z=long.Parse(Arg(a,"z","0"));var settings=LodGraphicsSettings.Preset(Arg(a,"quality","Balanced"));settings.Radius=int.Parse(Arg(a,"radius",settings.Radius.ToString()));var world=World(seed,Arg(a,"profile","natural-v1"),Arg(a,"options",""));int threads=int.Parse(Arg(a,"threads",Math.Max(1,Environment.ProcessorCount-1).ToString()));var stage=Arg(a,"stage","complete")=="landscape"?LodTileStage.Landscape:LodTileStage.Complete;
  bool reference=Arg(a,"reference","0")=="1";if(reference&&settings.Radius>2048)throw new ArgumentException("reference needs --radius 2048 or less");if(reference)settings.Geometry=3;var plan=LodSquarePlanner.Plan(x,z,settings.Radius,settings.TileBudget);var square=LodSquare.Around(x,z,settings.Radius);if(reference){var all512=new List<ProceduralTile>();for(long tz=CoordinateConverter.FloorDivide(square.MinZ,512);tz<=CoordinateConverter.FloorDivide(square.MaxZ-1,512);tz++)for(long tx=CoordinateConverter.FloorDivide(square.MinX,512);tx<=CoordinateConverter.FloorDivide(square.MaxX-1,512);tx++)all512.Add(new ProceduralTile(tx,tz,2));plan=all512.ToArray();}var tiles=new LodTile[plan.Length];var meshes=new LodTileMeshes[plan.Length];var tileMs=new double[plan.Length];var meshMs=new double[plan.Length];int height=1080;double fov=60;
  long before=GC.GetTotalMemory(true);var all=Stopwatch.StartNew();if(stage==LodTileStage.Complete)world.RegionalRoads.Prepare(Cell(square.MinX)-1,Cell(square.MinZ)-1,Cell(square.MaxX-1),Cell(square.MaxZ-1));double roads=all.Elapsed.TotalMilliseconds;
  Parallel.For(0,plan.Length,new ParallelOptions{MaxDegreeOfParallelism=threads},i=>{var k=plan[i];tileMs[i]=Ms(()=>tiles[i]=LodTileBuilder.Build(world,k,stage,reference?256:Cells(settings,k),settings.Geometry,CancellationToken.None));meshMs[i]=Ms(()=>meshes[i]=LodMesher.Build(tiles[i],new LodMeshOptions{Error=reference?.1:LodMesher.ErrorFor(k,LodTileSettings.Pixels(settings),height,fov),Square=square},CancellationToken.None));});
  double wall=all.Elapsed.TotalMilliseconds;Console.WriteLine("view tiles="+plan.Length+" radius="+settings.Radius+" quality="+settings.Profile+" roads="+roads.ToString("0")+"ms wall="+wall.ToString("0")+"ms threads="+threads+" tileCpu="+tileMs.Sum().ToString("0")+"ms meshCpu="+meshMs.Sum().ToString("0")+"ms");
  foreach(var g in Enumerable.Range(0,plan.Length).GroupBy(i=>plan[i].Level).OrderBy(g=>g.Key))Console.WriteLine("  L"+g.Key+" tiles="+g.Count()+" cells="+tiles[g.First()].Cells+" tile="+g.Average(i=>tileMs[i]).ToString("0.0")+"ms mesh="+g.Average(i=>meshMs[i]).ToString("0.0")+"ms terrainTris="+g.Average(i=>meshes[i].Terrain.Triangles).ToString("0")+" waterTris="+g.Average(i=>meshes[i].Water.Triangles).ToString("0")+" treeTris="+g.Average(i=>meshes[i].Trees.Triangles).ToString("0")+" trees="+g.Average(i=>tiles[i].Forest.Count).ToString("0")+" share=1/"+(1<<2*tiles[g.First()].Forest.Share));
  long vertices=meshes.Sum(m=>(long)m.Terrain.Vertices+m.Water.Vertices+m.Trees.Vertices),triangles=meshes.Sum(m=>(long)m.Terrain.Triangles+m.Water.Triangles+m.Trees.Triangles);Console.WriteLine("total vertices="+vertices+" triangles="+triangles+" terrain="+meshes.Sum(m=>(long)m.Terrain.Triangles)+" water="+meshes.Sum(m=>(long)m.Water.Triangles)+" trees="+meshes.Sum(m=>(long)m.Trees.Triangles)+" meshBytes="+(vertices*32+triangles*12)/1048576+"MB tileBytes="+tiles.Sum(t=>t.Bytes)/1048576+"MB managed="+(GC.GetTotalMemory(true)-before)/1048576+"MB");
  if(a[0]=="bench")
  {
   string root=Path.Combine(Path.GetTempPath(),"iwe-lod-bench-"+Guid.NewGuid().ToString("N"));try{var store=new LodTileStore(root,"bench",1L<<30);double write=Ms(()=>{foreach(var t in tiles)if(t.Stage==LodTileStage.Complete)store.Write(t);});var again=new LodTileStore(root,"bench",1L<<30);double read=Ms(()=>{foreach(var t in tiles)again.Read(t.Key,t.Cells,t.Forest.Share);});Console.WriteLine("store files="+store.Count+" bytes="+store.Bytes/1024+"KB write="+write.ToString("0")+"ms read="+read.ToString("0")+"ms hits="+again.Hits+" misses="+again.Misses);}finally{if(Directory.Exists(root))Directory.Delete(root,true);}return 0;
  }
  var wh=Arg(a,"size","1280x720").Split('x');var image=new SoftwareView(int.Parse(wh[0]),int.Parse(wh[1]),double.Parse(Arg(a,"fov","60")),double.Parse(Arg(a,"yaw","0")),double.Parse(Arg(a,"pitch","-4")),settings.Radius);double eye=world.Column(x,z).Height+double.Parse(Arg(a,"up","60"));bool levels=Arg(a,"levels","0")=="1";
  Parallel.For(0,plan.Length,i=>image.Draw(plan[i],tiles[i],meshes[i],x,eye,z,levels));image.Save(Arg(a,"out","lod.ppm"));return 0;
 }
}
sealed class SoftwareView
{
 readonly int w,h;readonly float[] depth;readonly float[] rgb;readonly double sy,cy,sp,cp,focal,far;readonly object[] rows;static readonly byte[] trees;static readonly int tw,th;static SoftwareView(){trees=LodForestMesh.Palette(out tw,out th);}
 static readonly float[][] ground={new[]{86f,104,52},new[]{112f,88,62},new[]{122f,120,116},new[]{196f,172,124},new[]{176f,146,108},new[]{226f,232,238},new[]{138f,130,118},new[]{104f,96,88},new[]{92f,86,62},new[]{60f,60,60},new[]{110f,90,80},new[]{100f,100,110},new[]{60f,60,60},new[]{170f,170,160},new[]{70f,60,50},new[]{62f,62,66},new[]{70f,62,54}};
 static readonly float[][] tint={new[]{255f,80,80},new[]{255f,170,60},new[]{240f,240,80},new[]{110f,220,90},new[]{80f,210,220},new[]{90f,120,255},new[]{180f,100,240},new[]{240f,110,200}};
 public SoftwareView(int w,int h,double fov,double yaw,double pitch,double far){this.w=w;this.h=h;this.far=far;depth=new float[w*h];rgb=new float[w*h*3];rows=Enumerable.Range(0,h).Select(i=>new object()).ToArray();for(int i=0;i<depth.Length;i++)depth[i]=float.MaxValue;double r=Math.PI/180;sy=Math.Sin(yaw*r);cy=Math.Cos(yaw*r);sp=Math.Sin(pitch*r);cp=Math.Cos(pitch*r);focal=h/2/Math.Tan(fov*r/2);
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){float t=y/(float)h;int i=(y*w+x)*3;rgb[i]=120+70*t;rgb[i+1]=160+50*t;rgb[i+2]=205+20*t;}}
 struct P{public double X,Y,Z;public float R,G,B,U,V;}
 public void Draw(ProceduralTile key,LodTile tile,LodTileMeshes m,double ex,double ey,double ez,bool levels){double ox=key.OriginX-ex,oz=key.OriginZ-ez;Mesh(m.Terrain,ox,-ey,oz,0,tile,m,levels?tint[key.Level]:null);Mesh(m.Water,ox,-ey,oz,1,tile,m,null);Mesh(m.Trees,ox,-ey,oz,2,tile,m,null);}
 void Mesh(LodMesh mesh,double ox,double oy,double oz,int kind,LodTile tile,LodTileMeshes maps,float[] flat)
 {
  var p=new P[mesh.Vertices];for(int i=0;i<p.Length;i++){double x=mesh.Positions[i*3]+ox,y=mesh.Positions[i*3+1]+oy,z=mesh.Positions[i*3+2]+oz,rx=x*cy-z*sy,rz=x*sy+z*cy;p[i].X=rx;p[i].Y=y*cp-rz*sp;p[i].Z=y*sp+rz*cp;p[i].U=mesh.Uv[i*2];p[i].V=mesh.Uv[i*2+1];float light=(float)Math.Max(0,mesh.Normals[i*3]*.45+mesh.Normals[i*3+1]*.75+mesh.Normals[i*3+2]*-.48);p[i].R=.42f+.72f*light;}
  var poly=new List<P>(4);for(int t=0;t<mesh.Indices.Length;t+=3){poly.Clear();var a=p[mesh.Indices[t]];var b=p[mesh.Indices[t+1]];var c=p[mesh.Indices[t+2]];if(a.Z<1&&b.Z<1&&c.Z<1)continue;var q=c;foreach(var n in new[]{a,b,c}){if((q.Z<1)!=(n.Z<1)){float k=(float)((1-q.Z)/(n.Z-q.Z));poly.Add(new P{X=q.X+(n.X-q.X)*k,Y=q.Y+(n.Y-q.Y)*k,Z=1,U=q.U+(n.U-q.U)*k,V=q.V+(n.V-q.V)*k,R=q.R+(n.R-q.R)*k});}if(n.Z>=1)poly.Add(n);q=n;}for(int i=1;i<poly.Count-1;i++)Fill(poly[0],poly[i],poly[i+1],kind,maps,flat);}
 }
 void Fill(P a,P b,P c,int kind,LodTileMeshes maps,float[] flat)
 {
  double ax=w/2+a.X/a.Z*focal,ay=h/2-a.Y/a.Z*focal,bx=w/2+b.X/b.Z*focal,by=h/2-b.Y/b.Z*focal,qx=w/2+c.X/c.Z*focal,qy=h/2-c.Y/c.Z*focal,area=(bx-ax)*(qy-ay)-(by-ay)*(qx-ax);
  // Unity front faces are clockwise on screen; y points down here. Back faces are culled.
  if(area<=1e-9)return;int y0=Math.Max(0,(int)Math.Ceiling(Math.Min(ay,Math.Min(by,qy))-.5)),y1=Math.Min(h-1,(int)Math.Floor(Math.Max(ay,Math.Max(by,qy))-.5)),x0=Math.Max(0,(int)Math.Ceiling(Math.Min(ax,Math.Min(bx,qx))-.5)),x1=Math.Min(w-1,(int)Math.Floor(Math.Max(ax,Math.Max(bx,qx))-.5));
  for(int y=y0;y<=y1;y++)lock(rows[y])for(int x=x0;x<=x1;x++)
  {
   double px=x+.5,py=y+.5,u=((qx-bx)*(py-by)-(qy-by)*(px-bx))/area,v=((ax-qx)*(py-qy)-(ay-qy)*(px-qx))/area,s=1-u-v;if(u<0||v<0||s<0)continue;double iz=u/a.Z+v/b.Z+s/c.Z;float z=(float)(1/iz);int i=y*w+x;if(z>=depth[i])continue;depth[i]=z;double wa=u/a.Z*z,wb=v/b.Z*z,wc=s/c.Z*z;float light=(float)(wa*a.R+wb*b.R+wc*c.R),tu=(float)(wa*a.U+wb*b.U+wc*c.U),tv=(float)(wa*a.V+wb*b.V+wc*c.V),r,g,bl;
   if(kind==1){r=62;g=94;bl=122;}else if(kind==2){int k=(Math.Min(th-1,(int)(tv*th))*tw+Math.Min(tw-1,(int)(tu*tw)))*3;r=trees[k];g=trees[k+1];bl=trees[k+2];}
   else if(flat!=null){r=flat[0];g=flat[1];bl=flat[2];}else{r=g=bl=0;double mx=tu*maps.MapSize-.5,mz=tv*maps.MapSize-.5;int ix=(int)Math.Floor(mx),jz=(int)Math.Floor(mz);for(int k=0;k<4;k++){int cx=Math.Max(0,Math.Min(maps.MapSize-1,ix+(k&1))),cz=Math.Max(0,Math.Min(maps.MapSize-1,jz+(k>>1))),j=cz*maps.MapSize+cx;float f=(float)(((k&1)==0?1-(mx-ix):mx-ix)*((k>>1)==0?1-(mz-jz):mz-jz)),road=maps.Paving==null?0:maps.Paving[j]/255f;var m=ground[maps.Layers[j]];var n=road>0?ground[maps.PavingLayers[j]]:m;r+=f*(m[0]*(1-road)+n[0]*road);g+=f*(m[1]*(1-road)+n[1]*road);bl+=f*(m[2]*(1-road)+n[2]*road);}}
   float fog=(float)Math.Min(.72,Math.Pow(z/far,1.3)*.6);rgb[i*3]=r*light*(1-fog)+178*fog;rgb[i*3+1]=g*light*(1-fog)+198*fog;rgb[i*3+2]=bl*light*(1-fog)+214*fog;
  }
 }
 public void Save(string path){using(var f=File.Create(path)){var head=System.Text.Encoding.ASCII.GetBytes("P6 "+w+" "+h+" 255\n");f.Write(head,0,head.Length);f.Write(rgb.Select(v=>(byte)Math.Max(0,Math.Min(255,v))).ToArray(),0,rgb.Length);}}
}
