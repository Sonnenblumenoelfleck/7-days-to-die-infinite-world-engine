// Headless contracts of the distant landscape: geometry, seams, masks, water, trees,
// saved changes and cache. Drawing itself still needs the real client and a GPU.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class LodRenderingTests
{
 static int checks;static readonly List<string> failures=new List<string>();static void Check(bool ok,string m){checks++;if(!ok&&failures.Count<40)failures.Add(m);}
 static readonly CancellationToken none=CancellationToken.None;
 static AdvancedWorldGenerator World(string shape,long seed,bool bare=true){var o=new WorldgenOptions(bare?"cityDensity:0,villageFrequency:0,ruralDensity:0,wildernessDensity:0,roadConnectivity:0":"");var t=new CoherentTerrainProvider(new CoherentProfile(seed,-512,-512,512,512,shape,24,o));return new AdvancedWorldGenerator(t,true,o["cityDensity"],o.Regional());}
 static double Error(ProceduralTile k){return LodMesher.ErrorFor(k,1.5,1080,60);}
 static LodMeshOptions Options(ProceduralTile k){return new LodMeshOptions{Error=Error(k)};}
 // Flat area seen from above; skirts are vertical and do not count.
 static double Area(LodMesh m,Action<double,double,double,double,double,double> triangle=null){double sum=0;for(int i=0;i<m.Indices.Length;i+=3){int a=m.Indices[i]*3,b=m.Indices[i+1]*3,c=m.Indices[i+2]*3;var p=m.Positions;double area=((double)(p[b+2]-p[a+2])*(p[c]-p[a])-(double)(p[b]-p[a])*(p[c+2]-p[a+2]))/2;if(area!=0&&triangle!=null)triangle(p[a],p[a+2],p[b],p[b+2],p[c],p[c+2]);if(area<0)return double.NaN;sum+=area;}return sum;}
 // Drawn height at the lattice points: every surface triangle is rasterised once.
 static float[] Surface(LodTile t,LodMesh m,out int covered)
 {
  int n=t.Cells,step=t.Step,w=n+1;var h=new float[w*w];for(int i=0;i<h.Length;i++)h[i]=float.NaN;var p=m.Positions;for(int i=0;i<m.Indices.Length;i+=3){int a=m.Indices[i]*3,b=m.Indices[i+1]*3,c=m.Indices[i+2]*3;double ax=(p[a]-.5)/step,az=(p[a+2]-.5)/step,bx=(p[b]-.5)/step,bz=(p[b+2]-.5)/step,cx=(p[c]-.5)/step,cz=(p[c+2]-.5)/step,d=(bz-az)*(cx-ax)-(bx-ax)*(cz-az);if(d==0)continue;for(int z=(int)Math.Min(az,Math.Min(bz,cz));z<=Math.Max(az,Math.Max(bz,cz));z++)for(int x=(int)Math.Min(ax,Math.Min(bx,cx));x<=Math.Max(ax,Math.Max(bx,cx));x++){double u=((bz-z)*(cx-x)-(bx-x)*(cz-z))/d,v=((cz-z)*(ax-x)-(cx-x)*(az-z))/d,s=1-u-v;if(u<-1e-9||v<-1e-9||s<-1e-9)continue;h[z*w+x]=(float)(u*p[a+1]+v*p[b+1]+s*p[c+1]);}}
  covered=h.Count(v=>!float.IsNaN(v));return h;
 }
 static void Finite(LodMesh m,string name){Check(m.Positions.Length==m.Normals.Length&&m.Uv.Length*3==m.Positions.Length*2&&m.Indices.Length%3==0,name+" array sizes");Check(m.Positions.Concat(m.Normals).Concat(m.Uv).All(v=>!float.IsNaN(v)&&!float.IsInfinity(v)),name+" finite");Check(m.Indices.All(i=>i>=0&&i<m.Vertices),name+" index range");for(int i=0;i<m.Normals.Length;i+=3){double l=m.Normals[i]*m.Normals[i]+m.Normals[i+1]*m.Normals[i+1]+m.Normals[i+2]*m.Normals[i+2];if(Math.Abs(l-1)>.01){Check(false,name+" normal length "+l);break;}}}
 static void Geometry(string shape,long seed)
 {
  var g=World(shape,seed);var errors=new List<string>();long lattice=0,drawn=0;
  for(int level=0;level<8;level++)for(int s=0;s<3;s++)
  {
   ulong q=AdvancedWorldGenerator.Hash(level,s,seed,5);var k=new ProceduralTile((long)(q%40)-20,(long)((q>>8)%40)-20,level);var t=LodTileBuilder.Build(g,k,LodTileStage.Landscape,128,1,none);var o=Options(k);var m=LodMesher.Build(t,o,none);string name=shape+" L"+level;Finite(m.Terrain,name+" terrain");Finite(m.Water,name+" water");Finite(m.Trees,name+" trees");Finite(m.Solids,name+" crowns");
   Check(Math.Abs(Area(m.Terrain)-(double)k.Size*k.Size)<1,name+" ground covers its tile exactly once");int covered;var h=Surface(t,m.Terrain,out covered);Check(covered==h.Length,name+" hole in ground "+(h.Length-covered));double worst=0;for(int z=0;z<=t.Cells;z++)for(int x=0;x<=t.Cells;x++)worst=Math.Max(worst,Math.Abs(h[z*(t.Cells+1)+x]-1-t.At(x,z)));Check(worst<=o.Error*2+.01,name+" height error "+worst+" > "+o.Error);lattice+=2L*t.Cells*t.Cells;drawn+=m.Terrain.Triangles;
   for(int i=0;i<m.Water.Vertices;i++){float x=m.Water.Positions[i*3],z=m.Water.Positions[i*3+2];double reach=60+o.Error;if(x<-reach||z<-reach||x>k.Size+reach||z>k.Size+reach){Check(false,name+" water far outside of the tile");break;}}double water=Area(m.Water);Check(!double.IsNaN(water),name+" water faces down");
   errors.Add("L"+level+":"+worst.ToString("0.0"));
   var again=LodMesher.Build(LodTileBuilder.Build(g,k,LodTileStage.Landscape,128,1,none),o,none);Check(again.Terrain.Positions.SequenceEqual(m.Terrain.Positions)&&again.Terrain.Indices.SequenceEqual(m.Terrain.Indices)&&again.Solids.Positions.SequenceEqual(m.Solids.Positions),name+" repeatable");
  }
  Console.WriteLine("geometry "+shape+" seed="+seed+" heightError "+string.Join(" ",errors.ToArray())+" triangles="+drawn+" of "+lattice);
 }
 // Border profile of a drawn tile: top edge height and lower skirt edge along one side.
 static void Border(LodTile t,LodMesh m,int side,double[] at,out double[] top,out double[] bottom)
 {
  int n=t.Key.Size;var edge=new SortedDictionary<double,double[]>();for(int i=0;i<m.Vertices;i++){double x=m.Positions[i*3]-.5,z=m.Positions[i*3+2]-.5,y=m.Positions[i*3+1];if((side==0?x!=0:side==1?x!=n:side==2?z!=0:z!=n))continue;double c=side<2?z:x;double[] v;if(!edge.TryGetValue(c,out v))edge[c]=v=new[]{y,y};v[0]=Math.Max(v[0],y);v[1]=Math.Min(v[1],y);}
  var keys=edge.Keys.ToArray();top=new double[at.Length];bottom=new double[at.Length];for(int i=0;i<at.Length;i++){int j=Array.BinarySearch(keys,at[i]);if(j<0)j=~j;if(j==0)j=1;if(j>=keys.Length)j=keys.Length-1;double f=(at[i]-keys[j-1])/(keys[j]-keys[j-1]);top[i]=edge[keys[j-1]][0]*(1-f)+edge[keys[j]][0]*f;bottom[i]=edge[keys[j-1]][1]*(1-f)+edge[keys[j]][1]*f;}
 }
 static void Seams(string shape,long seed)
 {
  var g=World(shape,seed);double widest=0;int pairs=0;var plan=LodPlanner.Plan(3000,-7000,4096,256);var built=new Dictionary<ProceduralTile,LodTile>();var meshes=new Dictionary<ProceduralTile,LodMesh>();var gate=new object();
  Parallel.ForEach(plan,k=>{int cells=k.Level<2?64:128;var t=LodTileBuilder.Build(g,k,LodTileStage.Landscape,cells,-1,none);var m=LodMesher.Build(t,Options(k),none).Terrain;lock(gate){built[k]=t;meshes[k]=m;}});
  foreach(var a in plan)foreach(var b in plan)for(int side=1;side<4;side+=2)
  {
   // b lies at the high x or high z side of a.
   if(side==1?(a.OriginX+a.Size!=b.OriginX||a.OriginZ>=b.OriginZ+b.Size||b.OriginZ>=a.OriginZ+a.Size):(a.OriginZ+a.Size!=b.OriginZ||a.OriginX>=b.OriginX+b.Size||b.OriginX>=a.OriginX+a.Size))continue;pairs++;long oa=side==1?a.OriginZ:a.OriginX,ob=side==1?b.OriginZ:b.OriginX,from=Math.Max(oa,ob),to=Math.Min(oa+a.Size,ob+b.Size);var at=Enumerable.Range(0,(int)(to-from)+1).Select(i=>(double)(from+i)).ToArray();double[] ta,da,tb,db;Border(built[a],meshes[a],side,at.Select(v=>v-oa).ToArray(),out ta,out da);Border(built[b],meshes[b],side-1,at.Select(v=>v-ob).ToArray(),out tb,out db);
   for(int i=0;i<at.Length;i++){widest=Math.Max(widest,Math.Abs(ta[i]-tb[i]));Check(da[i]<=tb[i]+.01&&db[i]<=ta[i]+.01,shape+" open seam "+a.Level+"/"+b.Level+" at "+at[i]+" tops "+ta[i].ToString("0.00")+","+tb[i].ToString("0.00")+" skirts "+da[i].ToString("0.00")+","+db[i].ToString("0.00"));}
  }
  // A skirt has to be visible from outside of its tile, also for the back-face cull of the shaders.
  foreach(var k in plan){var m=meshes[k];var p=m.Positions;int wrong=0,skirts=0;for(int i=0;i<m.Indices.Length;i+=3){int a=m.Indices[i]*3,b=m.Indices[i+1]*3,c=m.Indices[i+2]*3;double ux=p[b]-p[a],uy=p[b+1]-p[a+1],uz=p[b+2]-p[a+2],vx=p[c]-p[a],vy=p[c+1]-p[a+1],vz=p[c+2]-p[a+2],nx=uy*vz-uz*vy,ny=uz*vx-ux*vz,nz=ux*vy-uy*vx;if(ny!=0)continue;skirts++;double mx=p[a]-.5-k.Size/2.0,mz=p[a+2]-.5-k.Size/2.0;double side=p[a]==p[b]&&p[a]==p[c]?nx*mx:nz*mz;if(side<=0)wrong++;}Check(skirts>0&&wrong==0,shape+" skirt faces inwards "+wrong+"/"+skirts);}
  Console.WriteLine("seams "+shape+" pairs="+pairs+" widestStep="+widest.ToString("0.00"));Check(pairs>50,"seam pairs");
 }
 static void Masks(string shape,long seed)
 {
  var g=World(shape,seed);foreach(var k in new[]{new ProceduralTile(1,2,1),new ProceduralTile(-1,0,3),new ProceduralTile(0,-1,4)})
  {
   var t=LodTileBuilder.Build(g,k,LodTileStage.Landscape,128,1,none);long cx=k.OriginX/16,cz=k.OriginZ/16;int side=k.Size/16;var hidden=new HashSet<ChunkCoordinate>();for(int i=0;i<side*2;i++){ulong h=AdvancedWorldGenerator.Hash(i,9,seed,1);hidden.Add(new ChunkCoordinate(cx+(long)(h%(ulong)side),cz+(long)((h>>16)%(ulong)side)));}for(int i=2;i<6;i++)for(int j=2;j<6;j++)hidden.Add(new ChunkCoordinate(cx+i,cz+j));
   var o=Options(k);o.AnyTerrainHidden=o.AnyTreesHidden=o.AnyWaterHidden=true;o.TerrainHidden=o.TreesHidden=o.WaterHidden=hidden.Contains;var m=LodMesher.Build(t,o,none);int inside=0;Func<double,double,bool> masked=(x,z)=>hidden.Contains(new ChunkCoordinate(CoordinateConverter.FloorDivide((long)Math.Floor(k.OriginX+x-.5),16),CoordinateConverter.FloorDivide((long)Math.Floor(k.OriginZ+z-.5),16)));
   double area=Area(m.Terrain,(ax,az,bx,bz,qx,qz)=>{if(masked((ax+bx+qx)/3,(az+bz+qz)/3))inside++;});Check(inside==0,"ground inside of a hidden chunk L"+k.Level+" "+inside);Check(Math.Abs(area-((double)k.Size*k.Size-hidden.Count*256.0))<1,"mask cuts exactly the hidden chunks L"+k.Level+" "+area);
   int wet=0;Area(m.Water,(ax,az,bx,bz,qx,qz)=>{if(masked((ax+bx+qx)/3,(az+bz+qz)/3))wet++;});Check(wet==0,"water inside of a hidden chunk "+wet);var free=LodMesher.Build(t,Options(k),none);int kept=0;for(int i=0;i<t.Forest.Count;i++)if(!hidden.Contains(new ChunkCoordinate(CoordinateConverter.FloorDivide(k.OriginX+t.Forest.X[i],16),CoordinateConverter.FloorDivide(k.OriginZ+t.Forest.Z[i],16))))kept++;Check(free.Solids.Triangles==0||Math.Abs(m.Solids.Triangles/(double)free.Solids.Triangles-kept/(double)t.Forest.Count)<.12,"trees of hidden chunks");
   o.TerrainHidden=c=>true;Check(LodMesher.Build(t,o,none).Terrain.Indices.Length==0,"fully hidden tile is empty");
  }
  Switching(shape,seed);
  // Circular coverage: the whole plan, cut at the circle, without overlap, equally far in every direction.
  foreach(int radius in new[]{1024,4096,8192,16384})foreach(var at in new[]{new long[]{0,0},new long[]{-70013,1234567},new long[]{2000000000000,-3000000000001}})
  {
   var q=LodDisc.Around(at[0],at[1],radius);var plan=LodPlanner.Plan(at[0],at[1],radius,256);Check(LodPlanner.Plan(at[0],at[1],radius,128).Length<=128,"small budget "+radius);Check(q.Reach<=radius*1.07,"circle extent "+radius);
   for(int i=0;i<72;i++){double a=i*Math.PI/36,dx=Math.Sin(a),dz=Math.Cos(a);for(int d=0;d<=radius;d+=61){long x=at[0]+(long)Math.Round(dx*d),z=at[1]+(long)Math.Round(dz*d);if(!q.Contains(x,z)){Check(false,"circle does not reach "+radius+" at "+i*5);break;}int n=0;foreach(var k in plan)if(x>=k.OriginX&&z>=k.OriginZ&&x<k.OriginX+k.Size&&z<k.OriginZ+k.Size)n++;if(n!=1){Check(false,"plan has "+n+" tiles at "+d+" of "+radius);break;}}}
   double sum=0;foreach(var k in plan){int cells=Math.Min(128,k.Size);var t=new LodTile(k,LodTileStage.Landscape,cells,new float[(cells+3)*(cells+3)],new byte[(cells+1)*(cells+1)],null,null,null,null);var o=Options(k);o.Disc=q;bool outside=false;sum+=Area(LodMesher.Build(t,o,none).Terrain,(ax,az,bx,bz,cx,cz)=>{if(!q.Contains(k.OriginX+(long)Math.Min(ax,Math.Min(bx,cx)),k.OriginZ+(long)Math.Min(az,Math.Min(bz,cz)))&&!q.Contains(k.OriginX+(long)Math.Max(ax,Math.Max(bx,cx)),k.OriginZ+(long)Math.Max(az,Math.Max(bz,cz)))&&Math.Max(Math.Abs(ax-cx),Math.Abs(az-cz))>radius*.3)outside=true;});Check(!outside,"large ground piece across the rim "+radius);}
   double full=Math.PI*q.Reach*(double)q.Reach;Check(sum>=full&&sum<full*1.12,"ground of the circle "+radius+" "+(sum/full).ToString("0.000"));
  }
 }
 // Showing and hiding chunks of a finished mesh gives exactly the ground, water, trees and buildings that a new mesh would have.
 // What a worker packs for the graphics card says the same as the lists of numbers, and choosing chunks from it gives the same triangles.
 static void Packed(LodTileMeshes m,int grid,bool[] hidden,int level)
 {
  byte[] picked=null;int kind=0;foreach(var mesh in new[]{m.Terrain,m.Water,m.Trees,m.Solids})
  {
   bool ground=kind==0,water=kind++==1;var u=LodUpload.Pack(mesh,water);if(mesh.Indices.Length==0){Check(u==null,"nothing to hand over for an empty mesh");continue;}
   Check(u.Vertices==mesh.Vertices&&u.IndexCount==mesh.Indices.Length&&u.IndexSize==(mesh.Vertices>65535?4:2)&&u.Data.Length==u.Vertices*u.Stride,"size of a packed mesh L"+level);
   bool same=true;for(int i=0;i<u.Vertices&&same;i++){int at=i*u.Stride,uv=water?40:24;for(int c=0;c<3;c++){float v=mesh.Positions[i*3+c];same&=BitConverter.ToSingle(u.Data,at+c*4)==v&&BitConverter.ToSingle(u.Data,at+12+c*4)==mesh.Normals[i*3+c]&&v>=u.Low[c]&&v<=u.High[c];}for(int c=0;c<2;c++)same&=BitConverter.ToSingle(u.Data,at+uv+c*4)==mesh.Uv[i*2+c];if(water)same&=BitConverter.ToSingle(u.Data,at+24)==1&&BitConverter.ToSingle(u.Data,at+36)==-1;}
   Check(same,"packed vertices L"+level);Func<byte[],int,int> index=(b,i)=>u.IndexSize==4?BitConverter.ToInt32(b,i*4):BitConverter.ToUInt16(b,i*2);for(int i=0;i<u.IndexCount&&same;i++)same&=index(u.Indices,i)==mesh.Indices[i];Check(same,"packed triangles L"+level);
   foreach(var mask in new[]{new bool[grid*grid],hidden,Enumerable.Repeat(true,grid*grid).ToArray()}){var want=ground?LodSwitch.Ground(mesh,grid,mask):LodSwitch.Other(mesh,mask);int n=LodSwitch.Copy(mesh.Parts,grid,mask,ground,u,ref picked);same=n==want.Length;for(int i=0;i<n&&same;i++)same&=index(picked,i)==want[i];Check(same,"chosen chunks of a packed mesh L"+level+" "+kind);}
  }
 }
 static void Switching(string shape,long seed)
 {
  var g=World(shape,seed,false);Func<int,LodMass> mass=i=>{var d=VanillaPrefabCatalog.Entries[i];return LodMass.Read(d.Width,d.Height,d.Depth,(x,y,z)=>x>1&&z>1&&x<d.Width-2&&z<d.Depth-2&&y<Math.Min(d.Height,9)?"brickWall":null);};int buildings=0;
  foreach(var k in new[]{new ProceduralTile(1,2,1),new ProceduralTile(-1,0,3),new ProceduralTile(-3,5,0)}.Concat(Towns(g,shape)))
  {
   var t=LodTileBuilder.Build(g,k,LodTileStage.Complete,Math.Min(128,k.Size),1,none);int grid=k.Size/16;var o=Options(k);o.MassOf=mass;var one=LodMesher.Build(t,o,none);o.Switchable=true;var m=LodMesher.Build(t,o,none);Check(m.Grid==grid&&m.Terrain.Parts.Length==grid*grid*LodSwitch.GroundParts+1,"parts of a tile");
   var hidden=new bool[grid*grid];Func<LodMesh,int[],LodMesh> pick=(from,index)=>new LodMesh(from.Positions,from.Normals,from.Uv,index);double all=(double)k.Size*k.Size;Check(Math.Abs(Area(pick(m.Terrain,LodSwitch.Ground(m.Terrain,grid,hidden)))-all)<1,"all chunks shown L"+k.Level);
   Check(Math.Abs(Area(pick(m.Water,LodSwitch.Other(m.Water,hidden)))-Area(one.Water))<1+Area(one.Water)*.002,"water of all chunks L"+k.Level);Check(m.Trees.Triangles==one.Trees.Triangles,"trees of all chunks");if(t.Structures.Sites.Length>0){buildings++;// Cutting at chunk borders may add triangles, but the surface has to stay exactly the same.
    double cutArea=Surface3(m.Solids),oneArea=Surface3(one.Solids);Check(Math.Abs(cutArea-oneArea)<=oneArea*1e-4+.01,"buildings of all chunks have the same surface L"+k.Level+" "+cutArea.ToString("0.0")+"/"+oneArea.ToString("0.0"));
    int crossed=0;for(int i=0;i<m.Solids.Parts.Length-1;i++)if(m.Solids.Parts[i+1]>m.Solids.Parts[i])crossed++;Check(m.Solids.Triangles>=one.Solids.Triangles&&m.Solids.Triangles<=one.Solids.Triangles*Math.Max(1,crossed),"triangles of cut buildings "+m.Solids.Triangles+"/"+one.Solids.Triangles+" in "+crossed+" chunks");}
   int count=0;for(int i=0;i<hidden.Length;i++)if((AdvancedWorldGenerator.Hash(i,3,seed,5)&3)==0||i%grid<3&&i/grid<3){hidden[i]=true;count++;}int wrong=0;Action<double,double,double,double,double,double> look=(ax,az,bx,bz,cx,cz)=>{int x=(int)Math.Floor(((ax+bx+cx)/3-.5)/16),z=(int)Math.Floor(((az+bz+cz)/3-.5)/16);if(x>=0&&z>=0&&x<grid&&z<grid&&hidden[z*grid+x])wrong++;};
   var ground=pick(m.Terrain,LodSwitch.Ground(m.Terrain,grid,hidden));Check(Math.Abs(Area(ground,look)-(all-count*256.0))<1&&wrong==0,"hidden chunks leave no ground L"+k.Level+" "+wrong);Area(pick(m.Water,LodSwitch.Other(m.Water,hidden)),look);Check(wrong==0,"hidden chunks leave no water L"+k.Level);
   // Every edge of the visible ground beside a hidden chunk has its skirt: the open border is closed downwards.
   var cut=LodMesher.Build(t,new LodMeshOptions{Error=o.Error,AnyTerrainHidden=true,TerrainHidden=c=>{long x=c.X-k.OriginX/16,z=c.Z-k.OriginZ/16;return x>=0&&z>=0&&x<grid&&z<grid&&hidden[z*grid+x];}},none).Terrain;Func<LodMesh,double> skirts=v=>{double sum=0;for(int i=0;i<v.Indices.Length;i+=3){int a=v.Indices[i]*3,b=v.Indices[i+1]*3,c=v.Indices[i+2]*3;var p=v.Positions;double ux=p[b]-p[a],uy=p[b+1]-p[a+1],uz=p[b+2]-p[a+2],vx=p[c]-p[a],vy=p[c+1]-p[a+1],vz=p[c+2]-p[a+2];if(Math.Abs(uz*vx-ux*vz)<1e-3)sum+=Math.Sqrt(Math.Pow(uy*vz-uz*vy,2)+Math.Pow(ux*vy-uy*vx,2))/2;}return sum;};Check(Math.Abs(skirts(ground)-skirts(cut))<skirts(cut)*.01+1,"skirts beside hidden chunks L"+k.Level+" "+skirts(ground).ToString("0")+"/"+skirts(cut).ToString("0"));
   Packed(m,grid,hidden,k.Level);
   for(int i=0;i<hidden.Length;i++)hidden[i]=true;Check(LodSwitch.Ground(m.Terrain,grid,hidden).Length==0&&LodSwitch.Other(m.Solids,hidden).Length==0&&LodSwitch.Other(m.Trees,hidden).Length==0,"nothing left when all chunks are loaded");
   if(k.Level==1){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<200;i++){LodSwitch.Ground(m.Terrain,grid,new bool[grid*grid]);LodSwitch.Other(m.Trees,new bool[grid*grid]);LodSwitch.Other(m.Water,new bool[grid*grid]);LodSwitch.Other(m.Solids,new bool[grid*grid]);}Console.WriteLine("switching one 256 m tile takes "+(w.Elapsed.TotalMilliseconds/200).ToString("0.000")+" ms, triangles sorted="+m.Terrain.Triangles+" plain="+one.Terrain.Triangles);}
  }
  Check(shape!="natural-v1"||buildings>0,"no tile with buildings");
  var meter=new LodGapMeter();var at=new ChunkCoordinate(1,1);meter.Gone(at,true,0);meter.Gone(at,false,1);meter.Check(c=>false,c=>true,1.2);meter.Check(c=>true,c=>true,1.5);Check(meter.Removed==2&&meter.Gaps==1&&meter.Open==0&&Math.Abs(meter.Longest-.5)<1e-9,"gap meter "+meter.Status);
 }
 static double Surface3(LodMesh m){double sum=0;var p=m.Positions;for(int i=0;i<m.Indices.Length;i+=3){int a=m.Indices[i]*3,b=m.Indices[i+1]*3,c=m.Indices[i+2]*3;double ux=p[b]-p[a],uy=p[b+1]-p[a+1],uz=p[b+2]-p[a+2],vx=p[c]-p[a],vy=p[c+1]-p[a+1],vz=p[c+2]-p[a+2];sum+=Math.Sqrt(Math.Pow(uy*vz-uz*vy,2)+Math.Pow(uz*vx-ux*vz,2)+Math.Pow(ux*vy-uy*vx,2))/2;}return sum;}
 static IEnumerable<ProceduralTile> Towns(AdvancedWorldGenerator g,string shape)
 {
  if(shape!="natural-v1")yield break;for(int r=0;r<8;r++)for(int z=-r;z<=r;z++)for(int x=-r;x<=r;x++){if(Math.Max(Math.Abs(x),Math.Abs(z))!=r)continue;var p=g.Settlements.Plan(x,z);if(!p.Accepted)continue;yield return new ProceduralTile(CoordinateConverter.FloorDivide(p.X,256),CoordinateConverter.FloorDivide(p.Z,256),1);yield break;}
 }
 // What the camera has to allow so that a chosen distance is really seen.
 static void Visibility()
 {
  foreach(int radius in new[]{1024,2048,4096,8192,16384})
  {
   Check(LodVisibility.FarClip(LodVisibility.GameFarClip,radius)>=radius,"far plane cuts "+radius);
   // Straight ahead is the critical direction: a far plane limits depth.
   foreach(double angle in new[]{0d,15,30,45})Check(LodVisibility.AtAngle(LodVisibility.FarClip(LodVisibility.GameFarClip,radius),angle)>=radius,"far plane at "+angle+" "+radius);
   foreach(double fog in new[]{.05,.07,.1,.13}){double d=LodVisibility.Density(fog),clear=LodVisibility.Adapted(d,0,radius);Check(clear<=d&&LodVisibility.Effective(radius,clear)==radius,"clear air closes the view "+radius+" "+fog);Check(LodVisibility.Transmission(clear,radius)>=.099,"nothing left of the light at "+radius);Check(LodVisibility.Adapted(d,.2,radius)==d,"weather fog was thinned");Check(LodVisibility.Effective(radius,d)<=LodVisibility.FarClip(LodVisibility.GameFarClip,radius)+1,"far plane nearer than the view");}
  }
  double before=0;foreach(int radius in new[]{4096,8192,16384}){double now=LodVisibility.Effective(radius,LodVisibility.Adapted(LodVisibility.Density(.1),0,radius));Check(now>before*1.9,"a larger setting shows more "+radius);before=now;}
  // The old limit: the same 2,800 for every setting, and 45 % more at the side of a wide picture.
  Check(Math.Abs(LodVisibility.AtAngle(2800,46)/2800-1.44)<.01,"depth against distance");Check(LodVisibility.Effective(16384,LodVisibility.Density(.3))<700,"thick fog ends the view");Directions();
 }
 // One place, seen in the middle of the picture and at its side: turning the camera must not decide whether it is shown.
 // Position fixed, view turned in steps up to 50 degrees. Apart are: place inside the picture (frustum), depth in front of
 // the far plane, tile released by distance, light left by the haze. IWE_VISIBILITY_LOG names a file for every single row.
 static void Directions()
 {
  const long px=123456789,pz=-987654321;const double eyeY=70,upright=75,aspect=16/9.0;double tanY=Math.Tan(upright*Math.PI/360),tanX=tanY*aspect;string path=Environment.GetEnvironmentVariable("IWE_VISIBILITY_LOG");var log=new System.Text.StringBuilder("chosen,farClip,cameraYaw,angle,worldX,worldY,worldZ,distance,distanceOnGround,depth,tile,level,tileInFrustum,placeInFrustum,beforeFarPlane,tileReleased,insideChosen,lightByDepth,lightByDistance,shown\n");int rows=0,revealed=0;
  foreach(int radius in new[]{4096,8192,16384})
  {
   double density=LodVisibility.Adapted(LodVisibility.Density(.1),0,radius),far=LodVisibility.FarClip(LodVisibility.GameFarClip,radius);var plan=LodPlanner.Plan(px,pz,radius,256);var disc=LodDisc.Around(px,pz,radius);
   // Nothing that is drawn may lie behind the far plane, whichever way the camera looks.
   Check(far>=disc.Reach+Math.Sqrt(Math.Pow(px-disc.X,2)+Math.Pow(pz-disc.Z,2)),"far plane inside the covered circle "+radius);
   for(int bearing=0;bearing<360;bearing+=45)foreach(double share in new[]{.5,.9,.99,.999,1.001,1.01,1.03})foreach(double height in new[]{0d,150})
   {
    // The world position belongs to the bearing alone; only the camera turns.
    double b=(bearing+7)*Math.PI/180,ground=Math.Sqrt(Math.Pow(share*radius,2)-Math.Pow(height+10-eyeY,2)),dx=Math.Sin(b)*ground,dz=Math.Cos(b)*ground,dy=height+10-eyeY,distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);long wx=px+(long)Math.Floor(dx),wz=pz+(long)Math.Floor(dz);var tile=plan.FirstOrDefault(t=>wx>=t.OriginX&&wx<t.OriginX+t.Size&&wz>=t.OriginZ&&wz<t.OriginZ+t.Size);bool covered=tile.Size>0&&plan.Contains(tile)&&wx>=tile.OriginX&&wx<tile.OriginX+tile.Size;
    Check(covered||share>1,"no land planned at "+share+" of "+radius);double nx=Math.Max(0,Math.Max(tile.OriginX-px,px-tile.OriginX-tile.Size)),nz=Math.Max(0,Math.Max(tile.OriginZ-pz,pz-tile.OriginZ-tile.Size));bool released=covered&&Math.Sqrt(nx*nx+nz*nz)<=LodVisibility.Effective(radius,density);bool first=true,shownFirst=false;double lightFirst=0,depthFirst=0;
    foreach(double angle in new[]{0d,10,20,30,40,50,-50})
    {
     double yaw=b-angle*Math.PI/180;Func<double,double,double> depthOf=(x,z)=>x*Math.Sin(yaw)+z*Math.Cos(yaw),sideOf=(x,z)=>x*Math.Cos(yaw)-z*Math.Sin(yaw);double depth=depthOf(dx,dz);bool inPicture=depth>.05&&Math.Abs(sideOf(dx,dz))<=depth*tanX&&Math.Abs(dy)<=depth*tanY;
     // The box of the tile, as the renderer asks Unity: outside if all its corners are behind one plane.
     bool boxed=false;if(covered){var outside=new[]{true,true,true,true,true};for(int c=0;c<8;c++){double cx=tile.OriginX-px-16+(c&1)*(tile.Size+32),cz=tile.OriginZ-pz-16+(c>>1&1)*(tile.Size+32),cy=(c>>2)*296-20-eyeY,d=depthOf(cx,cz),s=sideOf(cx,cz);outside[0]&=s>d*tanX;outside[1]&=-s>d*tanX;outside[2]&=cy>d*tanY;outside[3]&=-cy>d*tanY;outside[4]&=d<0||d>far;}boxed=!outside.Any(v=>v);}
     double old=LodVisibility.LightByDepth(density,distance,Math.Acos(Math.Min(1,depth/distance))*180/Math.PI),now=LodVisibility.Light(density,distance,radius);bool shown=inPicture&&released&&depth<=far&&now>0;
     Check(inPicture,"the place has to be inside the picture at "+angle);Check(!covered||boxed,"tile of a visible place was culled at "+angle);Check(depth<=far,"far plane cuts at "+angle+" degrees "+share+" of "+radius);
     Check(share<1?shown:!shown,"shown at "+angle+" degrees, "+share+" of "+radius+": "+shown);if(share>1&&old>.1)revealed++;
     if(first){first=false;shownFirst=shown;lightFirst=now;depthFirst=old;}else{Check(shown==shownFirst&&now==lightFirst,"direction decides at "+angle+" degrees "+share+" of "+radius);if(Math.Abs(angle)==50&&share==1.03)Check(old>depthFirst*1.5,"the old fog has to show the fault");}
     rows++;log.Append(string.Join(",",new object[]{radius,far.ToString("F0"),(yaw*180/Math.PI).ToString("F1"),angle,wx,(height+10).ToString("F0"),wz,distance.ToString("F1"),ground.ToString("F1"),depth.ToString("F1"),tile.X+":"+tile.Z,tile.Level,boxed,inPicture,depth<=far,released,distance<=radius,old.ToString("F4"),now.ToString("F4"),shown}.Select(v=>Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture)).ToArray())).Append('\n');
    }
   }
  }
  Check(revealed>0,"the old fog has to reveal land behind the chosen distance");if(path!=null)File.WriteAllText(path,log.ToString());Console.WriteLine("VISIBILITY rows="+rows+" revealedByOldFog="+revealed+" revealedNow=0");
 }
 static void Rivers(string shape,long seed)
 {
  // Every river that is a pixel wide or more has to appear at every level.
  var g=World(shape,seed);int reaches=0,lakes=0;for(int level=2;level<8;level++){int size=128<<level;for(int s=0;s<2;s++){var k=new ProceduralTile(CoordinateConverter.FloorDivide(s*37000,size),CoordinateConverter.FloorDivide(-s*21000,size),level);var t=LodTileBuilder.Build(g,k,LodTileStage.Landscape,128,-1,none);var o=Options(k);var m=LodMesher.Build(t,o,none);var spots=new HashSet<long>();for(int i=0;i<m.Water.Vertices;i++)spots.Add((long)Math.Floor(m.Water.Positions[i*3]/64)*100003+(long)Math.Floor(m.Water.Positions[i*3+2]/64));
    foreach(var r in t.Water.Reaches){reaches++;double x=(r.X0+r.X1)/2,z=(r.Z0+r.Z1)/2;bool near=false;for(int dz=-1;dz<=1&&!near;dz++)for(int dx=-1;dx<=1&&!near;dx++)near=spots.Contains((long)Math.Floor(x/64+dx)*100003+(long)Math.Floor(z/64+dz));Check(near,"river missing at level "+level);}
    for(int cz=0;cz*4096<Math.Max(4096,k.Size);cz++)for(int cx=0;cx*4096<Math.Max(4096,k.Size);cx++){var p=g.Hydrology.Plan(CoordinateConverter.FloorDivide(k.OriginX,4096)+cx,CoordinateConverter.FloorDivide(k.OriginZ,4096)+cz);if(p.Lake==null||p.Lake.Radius<20)continue;long lx=p.LakeX-k.OriginX,lz=p.LakeZ-k.OriginZ;if(lx<0||lz<0||lx>=k.Size||lz>=k.Size||!g.Hydrology.Sample(p.LakeX,p.LakeZ).Wet)continue;lakes++;bool found=false;for(int i=0;i<m.Water.Indices.Length&&!found;i+=3){var v=m.Water.Positions;int a=m.Water.Indices[i]*3,b=m.Water.Indices[i+1]*3,c=m.Water.Indices[i+2]*3;double d1=(v[b]-v[a])*(lz-v[a+2])-(v[b+2]-v[a+2])*(lx-v[a]),d2=(v[c]-v[b])*(lz-v[b+2])-(v[c+2]-v[b+2])*(lx-v[b]),d3=(v[a]-v[c])*(lz-v[c+2])-(v[a+2]-v[c+2])*(lx-v[c]);found=d1>=-1&&d2>=-1&&d3>=-1||d1<=1&&d2<=1&&d3<=1;}Check(found,"lake missing at level "+level);}
    // Far water rests on the simplified ground, otherwise it would be buried.
    if(t.Step>4)for(int i=0;i<m.Water.Vertices;i+=2){if(i+1>=m.Water.Vertices)break;if(m.Water.Positions[i*3+1]<LodTile.Height(t.Heights,t.Cells,t.Step,m.Water.Positions[i*3]-.5,m.Water.Positions[i*3+2]-.5)+1){Check(false,"water below the drawn ground at level "+level);break;}}
   }}Console.WriteLine("rivers "+shape+" reaches="+reaches+" lakes="+lakes);Check(reaches+lakes>10,"rivers tested "+shape);
 }
 static void Forests(string shape,long seed)
 {
  // The densest of some places: a forest is what has to stay visible.
  var g=World(shape,seed);long[] at=Enumerable.Range(0,24).Select(i=>new long[]{(i%6)*6144-16384,(i/6)*6144-8192}).OrderByDescending(p=>LodForest.Collect(g,new ProceduralTile(p[0]/2048,p[1]/2048,4),false,0,none).Count).First();var levels=new List<string>();HashSet<long> finer=null;double full=0;
  var near=new HashSet<long>();foreach(var p in new IweDecorationPlanner(g).Plan(at[0],at[1],256,256,DecorationLayer.Canopy))if(LodSpecies.Find(p.BlockName)>=0)near.Add(p.X*1000003+p.Z);
  for(int level=1;level<8;level++){int size=128<<level;var k=new ProceduralTile(CoordinateConverter.FloorDivide(at[0],size),CoordinateConverter.FloorDivide(at[1],size),level);var t=LodTileBuilder.Build(g,k,LodTileStage.Complete,64,1,none);var set=new HashSet<long>();int inside=0;double cover=0;for(int i=0;i<t.Forest.Count;i++){long x=k.OriginX+t.Forest.X[i],z=k.OriginZ+t.Forest.Z[i];if(x<at[0]||z<at[1]||x>=at[0]+2048||z>=at[1]+2048)continue;inside++;set.Add(x*1000003+z);double w=LodSpecies.All[t.Forest.Species[i]].Width*(1<<t.Forest.Share);cover+=w*w;}
   if(level==1)Check(set.SetEquals(near),shape+" distant trees stand where the native ones do "+set.Count+"/"+near.Count);if(level==4){full=cover;}if(level>4){Check(set.IsSubsetOf(finer),"coarser trees are a subset L"+level);if(full>200000)Check(cover>full*.55&&cover<full*1.6,"forest cover changes at L"+level+" "+cover/full);}if(level>=4)finer=set;levels.Add("L"+level+":"+inside);
   Check(t.Forest.Count<9000,"tree budget L"+level+" "+t.Forest.Count);}
  Console.WriteLine("forests "+shape+" "+string.Join(" ",levels.ToArray()));
 }
 static LodChunkEdit Edit(float height){return new LodChunkEdit{Heights=Enumerable.Repeat(height,256).ToArray(),TreeX=new byte[0],TreeZ=new byte[0],TreeSpecies=new byte[0]};}
 static void Edits(string shape,long seed)
 {
  var g=World(shape,seed);var k=new ProceduralTile(16,-16,2);var t=LodTileBuilder.Build(g,k,LodTileStage.Complete,128,1,none);var by=Enumerable.Range(0,t.Forest.Count).GroupBy(i=>new ChunkCoordinate(CoordinateConverter.FloorDivide(k.OriginX+t.Forest.X[i],16),CoordinateConverter.FloorDivide(k.OriginZ+t.Forest.Z[i],16))).OrderByDescending(q=>q.Count()).First();var cut=by.Key;double lx=cut.X*16-k.OriginX,lz=cut.Z*16-k.OriginZ;Func<LodMesh,int> trees=m=>{/* The third corner of every face is the axis of the tree. */var n=new HashSet<double>();for(int i=2;i<m.Vertices;i+=3)if(m.Positions[i*3]>=lx&&m.Positions[i*3]<lx+16.5&&m.Positions[i*3+2]>=lz&&m.Positions[i*3+2]<lz+16.5)n.Add(m.Positions[i*3]*100003.0+m.Positions[i*3+2]);return n.Count;};
  var o=Options(k);Check(trees(LodMesher.Build(t,o,none).Solids)==by.Count(),"trees of the chunk are drawn");o.Edits=new Dictionary<ChunkCoordinate,LodChunkEdit>{{cut,Edit(200)}};var m2=LodMesher.Build(t,o,none);Check(trees(m2.Solids)==0,"felled trees stay gone");int cover;var h=Surface(t,m2.Terrain,out cover);int cx=(int)(lx/4)+1,cz=(int)(lz/4)+1;Check(Math.Abs(h[cz*129+cx]-201)<.6,"changed ground is drawn "+h[cz*129+cx]);
  o.Edits[cut]=new LodChunkEdit();Check(trees(LodMesher.Build(t,o,none).Solids)==0,"unknown state shows no invented trees");var planted=Edit(200);planted.TreeX=new byte[]{5};planted.TreeZ=new byte[]{6};planted.TreeSpecies=new byte[]{0};o.Edits[cut]=planted;Check(trees(LodMesher.Build(t,o,none).Solids)==1,"planted tree is drawn");
  var pond=Edit(60);pond.Water=Enumerable.Repeat(62f,256).ToArray();o.Edits[cut]=pond;Check(Math.Abs(Area(LodMesher.Build(t,o,none).Water)-Area(LodMesher.Build(t,Options(k),none).Water))>=200,"saved water is drawn");
  // Ground textures: every point adds up to one, roads are blended in.
  var control=LodMesher.Build(LodTileBuilder.Build(World(shape,seed,false),new ProceduralTile(0,0,4),LodTileStage.Complete,64,-1,none),Options(k),none);var sums=new int[control.MapSize*control.MapSize];foreach(var c in control.Controls)for(int i=0;i<c.Pixels.Length;i++)sums[i/4]+=c.Pixels[i];Check(sums.All(v=>v==255),"texture weights");
  string file=Path.Combine(Path.GetTempPath(),"iwe-ledger-"+Guid.NewGuid().ToString("N"));try{var ledger=new LodEditLedger(file,"w");ledger.Remember(cut,7);ledger.Remember(cut,5);ledger.Remember(new ChunkCoordinate(1L<<40,-9),3);Check(ledger.Save(),"ledger saved");var back=new LodEditLedger(file,"w");Check(back.Count==2&&back.Touching(k)[cut]==7&&back.Touching(k).Count==1,"known changes survive a rejoin");Check(new LodEditLedger(file,"other").Count==0,"foreign ledger ignored");var raw=File.ReadAllBytes(file);raw[9]^=1;File.WriteAllBytes(file,raw);var bad=new LodEditLedger(file,"w");Check(bad.Count==0&&bad.Rejected,"damaged ledger ignored");}finally{File.Delete(file);}
  Check(t.At(cx,cz)<200,"cached tile is not touched by changes");
 }
 static void Store(string shape,long seed)
 {
  var g=World(shape,seed);string root=Path.Combine(Path.GetTempPath(),"iwe-lod-test-"+Guid.NewGuid().ToString("N"));try
  {
   var tiles=Enumerable.Range(0,6).Select(i=>LodTileBuilder.Build(g,new ProceduralTile(i-3,i*2-5,i+1),LodTileStage.Complete,64,1,none)).ToArray();var store=new LodTileStore(root,LodTileStore.Identity("w","p","g"),1<<26);foreach(var t in tiles)Check(store.Write(t),"write");
   var later=new LodTileStore(root,LodTileStore.Identity("w","p","g"),1<<26);foreach(var t in tiles){var r=later.Read(t.Key,64,t.Forest.Share);Check(r!=null&&r.Heights.SequenceEqual(t.Heights)&&r.Materials.SequenceEqual(t.Materials)&&r.Forest.X.SequenceEqual(t.Forest.X)&&r.Forest.Species.SequenceEqual(t.Forest.Species)&&r.Water.Reaches.SequenceEqual(t.Water.Reaches)&&r.Water.LakeVertices.SequenceEqual(t.Water.LakeVertices),"stored tile equals the computed one");}
   Check(later.Hits==6&&later.Misses==0,"rejoin hits "+later.Hits);Check(later.Read(tiles[0].Key,128,tiles[0].Forest.Share)==null&&later.MayHave(tiles[0].Key),"other resolution misses without deleting");
   foreach(string id in new[]{LodTileStore.Identity("other","p","g"),LodTileStore.Identity("w","q","g"),LodTileStore.Identity("w","p","h")}){string copy=root+"-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(copy);try{foreach(var f in Directory.GetFiles(root))File.Copy(f,Path.Combine(copy,Path.GetFileName(f)));var foreign=new LodTileStore(copy,id,1<<26);Check(foreign.Read(tiles[1].Key,64,tiles[1].Forest.Share)==null&&!foreign.MayHave(tiles[1].Key),"foreign tile is rejected and removed");}finally{Directory.Delete(copy,true);}}
   var file=Directory.GetFiles(root,"*_1.lod10")[0];var bytes=File.ReadAllBytes(file);bytes[bytes.Length/2]^=1;File.WriteAllBytes(file,bytes);Check(later.Read(tiles[0].Key,64,tiles[0].Forest.Share)==null&&later.Rejected==1&&!File.Exists(file),"damaged tile is recomputed");file=Directory.GetFiles(root,"*_2.lod10")[0];File.WriteAllBytes(file,new byte[10]);Check(later.Read(tiles[1].Key,64,tiles[1].Forest.Share)==null,"truncated tile is recomputed");
   var small=new LodTileStore(root,LodTileStore.Identity("w","p","g"),65536);for(int i=0;i<40;i++)small.Write(new LodTile(new ProceduralTile(i,0,2),LodTileStage.Complete,64,tiles[2].Heights,tiles[2].Materials,null,null,null,null));Check(small.Bytes<=65536&&small.Evictions>0&&Directory.GetFiles(root).Sum(f=>new FileInfo(f).Length)==small.Bytes,"store stays inside its budget "+small.Bytes);
   int broken=0;Parallel.For(0,200,i=>{var t=tiles[2+i%3];if(i%5==0)small.Write(t);var r=small.Read(t.Key,64,t.Forest.Share);if(r!=null&&!r.Heights.SequenceEqual(t.Heights))Interlocked.Increment(ref broken);});Check(broken==0&&small.Rejected==0,"concurrent access "+broken+"/"+small.Rejected);
   var memory=new LodTileMemory(tiles[2].Bytes*2+10);foreach(var t in tiles)memory.Put(t);Check(memory.Bytes<=tiles[2].Bytes*2+10||memory.Count==1,"memory budget");
   bool refused=false;try{store.Write(LodTileBuilder.Build(g,new ProceduralTile(0,0,1),LodTileStage.Landscape,32,1,none));}catch(ArgumentException){refused=true;}Check(refused,"previews are never stored");Console.WriteLine("store "+shape+" bytesPerTile="+store.Bytes/6);
  }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
 static void Cities(string shape,long seed)
 {
  // Roads and streets stay continuous at every distance, and the plan is a town.
  var g=World(shape,seed,false);var kinds=new HashSet<SettlementKind>();int missing=0,towns=0;for(int r=0;r<6;r++)for(int cz=-r;cz<=r;cz++)for(int cx=-r;cx<=r;cx++){if(Math.Max(Math.Abs(cx),Math.Abs(cz))!=r)continue;var p=g.Settlements.Plan(cx,cz);if(!p.Accepted||kinds.Contains(p.Kind)&&towns>12)continue;towns++;kinds.Add(p.Kind);missing+=p.Layout==null?0:p.Layout.MissingStreets;string name=p.Kind+" "+cx+","+cz;
   foreach(var a in p.Lots){Check(Math.Abs(a.X-p.X)<=p.HalfSize&&Math.Abs(a.Z-p.Z)<=p.HalfSize,name+" lot outside");foreach(var b in p.Lots)if(!object.ReferenceEquals(a,b)&&a.X-a.Width/2<b.X+(b.Width+1)/2&&b.X-b.Width/2<a.X+(a.Width+1)/2&&a.Z-a.Depth/2<b.Z+(b.Depth+1)/2&&b.Z-b.Depth/2<a.Z+(a.Depth+1)/2){Check(false,name+" lots overlap");break;}
    // Rotation 0..3 faces -z, -x, +z, +x: a street has to run along that side.
    long fx=a.X+(a.Rotation==1?-a.Width/2:a.Rotation==3?a.Width/2:0),fz=a.Z+(a.Rotation==0?-a.Depth/2:a.Rotation==2?a.Depth/2:0);bool served=false;for(int d=0;d<=16&&!served;d++)served=g.Settlements.Sample(fx+(a.Rotation==1?-d:a.Rotation==3?d:0),fz+(a.Rotation==0?-d:a.Rotation==2?d:0)).Road;Check(served,name+" lot without a street rotation "+a.Rotation);
    foreach(var s in p.Streets){int w=s.Width/2;if(a.X+a.Width/2>s.X0-w&&a.X-a.Width/2<s.X1+w&&a.Z+a.Depth/2>s.Z0-w&&a.Z-a.Depth/2<s.Z1+w){Check(false,name+" street through a lot");break;}}}
   var parent=Enumerable.Range(0,p.Streets.Length).ToArray();Func<int,int> find=null;find=i=>parent[i]==i?i:find(parent[i]);for(int i=0;i<parent.Length;i++)for(int j=0;j<i;j++){var a=p.Streets[i];var b=p.Streets[j];if(a.X0<=b.X1&&b.X0<=a.X1&&a.Z0<=b.Z1&&b.Z0<=a.Z1)parent[find(i)]=find(j);}Check(Enumerable.Range(0,parent.Length).All(i=>find(i)==find(0)),name+" streets are not connected");
   if(p.Kind>=SettlementKind.MediumTown){var zones=p.Lots.GroupBy(l=>l.Zone).ToDictionary(q=>q.Key,q=>q.Average(l=>Math.Sqrt((double)(l.X-p.X)*(l.X-p.X)+(double)(l.Z-p.Z)*(l.Z-p.Z))));Check(zones.ContainsKey(SettlementZone.Downtown)&&zones.ContainsKey(SettlementZone.Industrial)&&zones.Count>=5,name+" zones "+zones.Count);if(zones.ContainsKey(SettlementZone.Downtown)&&zones.ContainsKey(SettlementZone.LowDensityResidential))Check(zones[SettlementZone.Downtown]<zones[SettlementZone.LowDensityResidential]*.6,name+" downtown is central");}
   var again=World(shape,seed,false).Settlements.Plan(cx,cz);Check(again.Lots.Length==p.Lots.Length&&again.Lots.Zip(p.Lots,(a,b)=>a.X==b.X&&a.Z==b.Z&&a.Zone==b.Zone&&a.Occupied==b.Occupied&&a.GroundY==b.GroundY).All(v=>v),name+" repeatable");}
  Console.WriteLine("cities seed="+seed+" towns="+towns+" kinds="+kinds.Count+" missingCrossStreets="+missing);Check(towns>4&&missing>4,"towns tested, some cross streets missing");
 }
 // What made distant towns blue: one glass block on top of a column coloured the whole wall, and coarser steps spread it over the building.
 static void Tones()
 {
  int brick=LodTone.Pack(140,72,55),wood=LodTone.Pack(120,92,60),glass=LodTone.Pack(92,108,120),roof=LodTone.Pack(70,62,60);var texels=LodTone.Texels();for(int i=0;i<65536;i+=13){int a,b,c;LodTone.Unpack((ushort)i,out a,out b,out c);Check(LodTone.At(LodTone.U((ushort)i),LodTone.V((ushort)i))==i&&texels[i*3]==a&&texels[i*3+1]==b&&texels[i*3+2]==c&&(i==LodTone.Open||LodTone.Pack(a,b,c)==i),"tone "+i);}
  // 24 x 16 x 24: brick with a wooden west side, windows in two storeys, dark roof with a glass railing on every edge column.
  Func<int,int,int,int,int> house=(x,y,z,side)=>{bool wall=x==0||z==0||x==23||z==23;if(!wall)return y==14?roof:-1;if(y==15)return glass;if((y==4||y==9)&&(x+z)%4==0)return glass;return x==0?wood:brick;};
  var full=LodMass.Read(24,16,24,house);ushort tone;Check(full.Wall(23,3,12,LodMass.East,out tone)&&tone==brick&&full.Wall(0,3,12,LodMass.West,out tone)&&tone==wood&&full.Wall(23,15,12,LodMass.East,out tone)&&tone==glass&&full.Roof[12*24+12]==roof,"every wall block keeps its own colour");
  foreach(int scale in new[]{1,2,4,8}){var m=full;while(m.Scale<scale)m=m.Half();double[] east=Mean(m,LodMass.East),west=Mean(m,LodMass.West);
   // Averages of the facade itself: seven eighths brick, the rest windows and railing. Never the colour of the railing.
   Check(Near(east,Expect(full,LodMass.East),9),"east wall at scale "+scale+" "+Text(east));Check(Near(west,Expect(full,LodMass.West),9),"west wall at scale "+scale+" "+Text(west));Check(east[0]>east[2]+45,"brick stays red at scale "+scale+" "+Text(east));
   var back=LodMass.Load(m.Save());Check(back.Top.SequenceEqual(m.Top)&&back.Roof.SequenceEqual(m.Roof),"saved building at scale "+scale);}
  Console.WriteLine("tones east "+Text(Mean(full,LodMass.East))+" coarse "+Text(Mean(full.Half().Half().Half(),LodMass.East)));
 }
 static double[] Mean(LodMass m,int side){double[] sum=new double[3];int n=0;for(int z=0;z<m.Depth;z++)for(int x=0;x<m.Width;x++)for(int y=0;y<m.Height(x,z);y++){bool outer=side==LodMass.East?m.Height(x+1,z)==0:m.Height(x-1,z)==0;ushort t;if(!outer||!m.Wall(x,y,z,side,out t)||t==LodTone.Open)continue;int r,g,b;LodTone.Unpack(t,out r,out g,out b);sum[0]+=r;sum[1]+=g;sum[2]+=b;n++;}return sum.Select(v=>v/Math.Max(1,n)).ToArray();}
 static double[] Expect(LodMass full,int side){return Mean(full,side);}
 static bool Near(double[] a,double[] b,double d){return a.Zip(b,(x,y)=>Math.Abs(x-y)).Max()<=d;}static string Text(double[] v){return string.Join("/",v.Select(c=>c.ToString("0")).ToArray());}
 // Pictures of trees: made here, because those of the game stay in the game.
 static LodImpostorSource Picture(double wide,double high,byte red)
 {
  const int n=128;var px=new byte[n*n*4];for(int y=0;y<n;y++)for(int x=0;x<n;x++){int i=(y*n+x)*4;double u=(x+.5)/n*2-1,v=(y+.5)/n;bool trunk=Math.Abs(u)<.06&&v<.4,crown=v>.3&&Math.Abs(u)<(1-v)*1.2&&(x*7+y*13)%5!=0;px[i]=trunk?(byte)90:red;px[i+1]=trunk?(byte)60:(byte)110;px[i+2]=40;px[i+3]=trunk||crown?(byte)255:(byte)0;}
  // Eight views around the trunk, two triangles each, as in the models of the game.
  var p=new List<float>();var uv=new List<float>();for(int view=0;view<8;view++){double a=view*Math.PI/8,dx=Math.Cos(a)*wide/2,dz=Math.Sin(a)*wide/2;foreach(var c in new[]{new[]{-1,0},new[]{1,0},new[]{1,1},new[]{-1,0},new[]{1,1},new[]{-1,1}}){p.Add((float)(dx*c[0]));p.Add((float)(high*c[1]));p.Add((float)(dz*c[0]));uv.Add((c[0]+1)/2f);uv.Add(c[1]);}}
  return new LodImpostorSource(n,n,px,p.ToArray(),uv.ToArray());
 }
 static void Impostors(string shape,long seed)
 {
  // Every third species has no picture and keeps its simple crown.
  var models=LodSpecies.All.Select((k,i)=>i%3==2?-1:i%2).ToArray();var scales=models.Select((m,i)=>1f+i%4*.1f).ToArray();var sheet=LodImpostorSheet.Build(new[]{Picture(8,20,60),Picture(10,12,130)},models,scales,none);Check(sheet!=null&&sheet.Models==2&&sheet.Mips.Length==LodImpostorSheet.MipCount,"sheet");for(int i=0;i<models.Length;i++)Check((sheet.Of(i)!=null)==(models[i]>=0),"species "+i+" picture");Check(sheet.Of(-1)==null&&sheet.Of(999)==null,"unknown species");sheet.TwoSided=true;
  for(int level=0;level<sheet.Mips.Length;level++)Check(sheet.Mips[level].Length==(LodImpostorSheet.Size>>level)*(LodImpostorSheet.Size>>level)*4,"mip size "+level);
  // Coverage: a tree must not get thinner with distance. Colour: no dark fringe around the leaves.
  var v=sheet.Of(0).First;var cover=new List<double>();for(int level=0;level<5;level++){int size=LodImpostorSheet.Size>>level,x0=(int)Math.Round(v.U0*size),x1=(int)Math.Round(v.U1*size),y0=(int)Math.Round(Math.Min(v.V0,v.V1)*size),y1=(int)Math.Round(Math.Max(v.V0,v.V1)*size),solid=0,all=0;double green=0;if(x1<x0){int q=x0;x0=x1;x1=q;}for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){int at=(y*size+x)*4;all++;if(sheet.Mips[level][at+3]<LodImpostorSheet.Cutoff*255)continue;solid++;green+=sheet.Mips[level][at+1];}cover.Add(solid/(double)Math.Max(1,all));Check(solid>0&&green/solid>55&&green/solid<135,"leaf colour at mip "+level+" "+green/Math.Max(1,solid));}Check(cover.All(c=>Math.Abs(c-cover[0])<cover[0]*.25+.03),"coverage over the mips "+string.Join(" ",cover.Select(c=>c.ToString("0.00")).ToArray()));
  var g=World(shape,seed);LodTile t=null;foreach(int level in new[]{1,4,6})
  {
   for(int i=0;i<24&&(t==null||t.Key.Level!=level||t.Forest.Count<20);i++)t=LodTileBuilder.Build(g,new ProceduralTile(i%6-3,i/6-2,level),LodTileStage.Complete,64,1,none);var o=Options(t.Key);var plain=LodMesher.Build(t,o,none);o.Impostors=sheet;var m=LodMesher.Build(t,o,none);Finite(m.Trees,"pictures L"+level);Finite(m.Solids,"crowns beside pictures L"+level);
   Check(plain.Trees.Triangles==0&&plain.Solids.Triangles>0,"without pictures: simple crowns");int known=0;for(int i=0;i<t.Forest.Count;i++)if(models[t.Forest.Species[i]]>=0)known++;Check(known==0||m.Trees.Triangles>0,"pictures are drawn L"+level);Check(m.Solids.Triangles<plain.Solids.Triangles||known==0,"no crown and picture at one place L"+level);Check(m.Trees.Triangles<=known*8,"budget per tree L"+level+" "+m.Trees.Triangles+"/"+known);
   Check(m.Trees.Uv.All(q=>q>=0&&q<=1),"pictures stay on the sheet");Check(m.Terrain.Positions.SequenceEqual(plain.Terrain.Positions),"ground is not touched by trees");
   if(level==1)for(int i=0,n=0;i<t.Forest.Count&&n<20;i++){var kind=sheet.Of(t.Forest.Species[i]);if(kind==null)continue;n++;float x=t.Forest.X[i]+.5f,z=t.Forest.Z[i]+.5f,best=9999,top=-9999,ground=9999;for(int q=0;q<m.Trees.Vertices;q++){float dx=m.Trees.Positions[q*3]-x,dz=m.Trees.Positions[q*3+2]-z,d=dx*dx+dz*dz;best=Math.Min(best,d);if(d<144){top=Math.Max(top,m.Trees.Positions[q*3+1]);ground=Math.Min(ground,m.Trees.Positions[q*3+1]);}}Check(best<144&&top-ground>5,"tree of kind "+t.Forest.Species[i]+" stands at its place");}
   var hidden=Options(t.Key);hidden.Impostors=sheet;hidden.AnyTreesHidden=true;hidden.TreesHidden=c=>true;Check(LodMesher.Build(t,hidden,none).Trees.Triangles==0,"handed over to the models of the game: no picture remains");
  }
  // Repainting one model for a season: same picture, same sheet; another picture changes only the places of this model.
  var untouched=sheet.Mips.Select(m=>(byte[])m.Clone()).ToArray();var again=sheet.Repaint(0,Picture(8,20,60),none);Check(again!=null&&again.Count>0&&sheet.Mips.Zip(untouched,(a,b)=>a.SequenceEqual(b)).All(q=>q),"the same picture gives the same sheet");
  var brown=Picture(8,20,60);for(int i=0;i<brown.Rgba.Length;i+=4){brown.Rgba[i]=200;if(i%64==0)brown.Rgba[i+3]=0;}var parts=sheet.Repaint(0,brown,none);long differ=0,inside=0;for(int level=0;level<sheet.Mips.Length;level++){int size=LodImpostorSheet.Size>>level;var mask=new bool[size*size];foreach(var part in parts.Where(q=>q.Level==level))for(int y=0;y<part.Height;y++)for(int x=0;x<part.Width;x++){int at=(part.Y+y)*size+part.X+x;mask[at]=true;for(int c=0;c<4;c++)if(part.Rgba[(y*part.Width+x)*4+c]!=sheet.Mips[level][at*4+c])differ=-1000000;}for(int i=0;i<size*size;i++)if(sheet.Mips[level][i*4]!=untouched[level][i*4]){differ++;if(mask[i])inside++;}}
  Check(differ>1000&&differ==inside,"only the places of the model change: "+inside+"/"+differ);Check(sheet.Repaint(0,Picture(16,20,60),none)==null&&sheet.Repaint(99,brown,none)==null,"a picture of another shape is refused");sheet.Repaint(0,Picture(8,20,60),none);Check(sheet.Mips.Zip(untouched,(a,b)=>a.SequenceEqual(b)).All(q=>q),"back to the original");
  Console.WriteLine("impostors coverage "+string.Join(" ",cover.Select(c=>c.ToString("0.00")).ToArray()));
 }
 // Roofs, ramps and porches keep their form, and a plane stays one plane however many blocks it has.
 static void Slopes()
 {
  int white=LodTone.Pack(200,200,200),U=LodMass.Unit;Func<double,int> h=v=>(int)Math.Round(v*U);
  // Gable roof over 24 x 16 walls of 4 blocks: rises one block per block for eight blocks, then falls.
  Func<int,int,int,int,int> gable=(x,y,z,side)=>{bool wall=x==0||z==0||x==23||z==15;int rise=z<8?z:15-z;return y<4?(wall?white:-1):y==4+rise?white:-1;};Func<int,int,int,int> form=(x,y,z)=>y<4?LodMass.Cube:z<8?LodMass.Form(0,0,U,U):LodMass.Form(U,U,0,0);
  var mass=LodMass.Read(24,16,16,gable,form);Check(mass.Sloped&&mass.Corner(5,0,0)==4*U&&mass.Corner(5,0,2)==5*U&&mass.Corner(5,7,2)==12*U&&mass.Corner(5,8,0)==12*U,"gable corners");
  foreach(int cell in new[]{1,2,4,8}){var m=mass;while(m.Scale<cell)m=m.Half();for(int z=0;z<m.Depth;z++)for(int x=0;x<m.Width;x++)for(int k=0;k<4;k++){double at=z*cell+(k>>1)*cell,want=4+(at<=8?at:16-at);Check(Math.Abs(m.Corner(x,z,k)*cell/(double)U-want)<=.51*cell/4+.13,"roof height at scale "+cell+" z="+at+" "+m.Corner(x,z,k)*cell/(double)U+"/"+want);}
   var probe=LodStructureProbe.Draw(mass,cell);Check(probe.Triangles<=(cell==1?80:48),"gable triangles at scale "+cell+" "+probe.Triangles);Check(probe.Inward==0,"gable faces inwards at scale "+cell+" "+probe.Inward);double roof=probe.UpArea,slope=24*16*Math.Sqrt(2);Check(Math.Abs(roof-slope)<slope*.04,"roof area at scale "+cell+" "+roof.ToString("0")+"/"+slope.ToString("0"));}
  var back=LodMass.Load(mass.Save());Check(back.Sloped&&back.Corner(5,7,2)==12*U,"saved slope");
  // A staircase of slabs is no longer a row of full cubes; a mast carries no roof.
  var stairs=LodMass.Read(8,8,2,(x,y,z,side)=>y==x/2?white:-1,(x,y,z)=>x%2==0?LodMass.Form(h(.5),h(.5),h(.5),h(.5)):LodMass.Cube);Check(stairs.Corner(0,0,0)==h(.5)&&stairs.Corner(1,0,0)==U&&stairs.Corner(2,0,0)==U+h(.5),"steps of half a block");
  var mast=LodMass.Read(3,9,3,(x,y,z,side)=>y<3||x==1&&z==1?white:-1,(x,y,z)=>y<3?LodMass.Cube:LodMass.Pole);Check(mast.Top[4]==3&&mast.Top[0]==3,"mast is no tower");
  // Porch: roof over the whole footprint, the wall below stands three blocks back; posts at the corners.
  var porch=LodMass.Read(12,5,12,(x,y,z,side)=>y==4?white:z>=3&&(x==0||x==11||z==3||z==11)?white:z==0&&(x==0||x==11)?white:-1);ushort tone;int deep;Check(porch.Wall(5,1,0,LodMass.South,out tone,out deep)&&deep==3,"porch wall stands back "+deep);Check(porch.Wall(5,4,0,LodMass.South,out tone,out deep)&&deep==0,"edge of the porch roof");var open=LodStructureProbe.Draw(porch,1);Check(open.Inward==0,"porch faces inwards "+open.Inward);Check(open.DownArea>10*3-1,"ceiling of the porch "+open.DownArea);
 }
 // Shadows of hills, trees and buildings point away from the sun, end where they should, and match across tiles.
 static void Shade(string shape,long seed)
 {
  Func<long,long,Func<double,double,double>,LodForest,LodStructures,LodTile> make=(tx,tz,height,wood,built)=>{var key=new ProceduralTile(tx,tz,0);const int n=64;var heights=new float[(n+3)*(n+3)];for(int z=-1;z<=n+1;z++)for(int x=-1;x<=n+1;x++)heights[(z+1)*(n+3)+x+1]=(float)height(key.OriginX+x*2,key.OriginZ+z*2);return new LodTile(key,LodTileStage.Complete,n,heights,new byte[(n+1)*(n+1)],null,null,null,wood,built);};
  Func<LodTile,byte[],double,double,int> at=(t,s,x,z)=>s==null?255:s[(int)Math.Round((z-t.Key.OriginZ)/2)*65+(int)Math.Round((x-t.Key.OriginX)/2)];
  // Sun in the west, 30 degrees high: shadows go east, 1.73 blocks per block of height.
  var sun=new LodSun(-Math.Cos(Math.PI/6),.5,0,1);var night=new LodSun(0,-.4,1,0);
  Func<double,double,double> ridge=(x,z)=>60+40*Math.Max(0,1-Math.Abs(x-100)/20);var a=make(0,0,ridge,null,null);var b=make(1,0,ridge,null,null);var shade=new LodShade(sun,true,new[]{a,b});var sa=shade.Compute(a,none);var sb=shade.Compute(b,none);
  Check(at(a,sa,60,60)>245,"land before the ridge is lit");Check(at(a,sa,120,60)<150,"land behind the ridge is dark "+at(a,sa,120,60));Check(sb!=null&&at(b,sb,130,60)<150,"shadow reaches into the next tile");Check(sb!=null&&at(b,sb,190,60)>250,"shadow ends");// The last row looks into tiles that do not exist in this scene.
  for(int z=0;z<128;z+=8)Check(Math.Abs(at(a,sa,128,z)-at(b,sb,128,z))<=2,"no seam in the shadow");
  Check(new LodShade(night,true,new[]{a}).Compute(make(0,0,(x,z)=>60,null,null),none)==null,"flat land at night is even");Check(new LodShade(sun,false,new[]{a,b}).Sun.Near(sun)&&!sun.Near(night),"sun comparison");
  int species=Array.FindIndex(LodSpecies.All,k=>k.Height>8&&k.Width>5);var kind=LodSpecies.All[species];var forest=new LodForest(0,new[]{(ushort)40},new[]{(ushort)60},new[]{(byte)species});var flat=make(0,0,(x,z)=>60,forest,null);var ts=new LodShade(sun,true,new[]{flat}).Compute(flat,none);double middle=40+Math.Min(48,kind.Height*.55*Math.Sqrt(3));Check(at(flat,ts,Math.Round(middle/2)*2,60)<190,"tree shadow "+at(flat,ts,Math.Round(middle/2)*2,60));Check(at(flat,ts,20,60)>250,"no tree shadow towards the sun");Check(new LodShade(sun,false,new[]{flat}).Compute(flat,none)==null,"terrain only leaves trees out");Check(new LodShade(sun,true,new[]{flat},null,c=>true).Compute(flat,none)==null,"changed chunks keep no old shadow");
  int prefab=0;while(VanillaPrefabCatalog.Entries[prefab].Width>30)prefab++;var house=LodMass.Read(20,10,20,(x,y,z)=>"brickWall");var site=make(0,0,(x,z)=>60,null,new LodStructures(new[]{new LodStructures.Site{X=30,Z=50,Y=61,Prefab=prefab}},new LodStructures.Deck[0]));var hs=new LodShade(sun,true,new[]{site},i=>house).Compute(site,none);Check(at(site,hs,60,60)<150,"building shadow "+at(site,hs,60,60));Check(at(site,hs,76,60)>250&&at(site,hs,24,60)>250&&at(site,hs,60,80)>250,"building shadow is as long as the building is high");
  var pixels=new byte[]{200,55,0,0};var half=LodShade.Apply(pixels,new byte[]{128});Check(half[0]==100&&half[1]==28,"weights with shade");
  // Real land: cost, and every tile answers the same twice.
  var g=World(shape,seed,false);var k0=new ProceduralTile(1,2,2);var tile=LodTileBuilder.Build(g,k0,LodTileStage.Complete,128,1,none);var use=new LodShade(sun,true,new[]{tile},i=>house);var first=use.Compute(tile,none);var clock=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<5;i++)Check((first??new byte[0]).SequenceEqual(use.Compute(tile,none)??new byte[0]),"same shade twice");Console.WriteLine("shading a tile of 128 cells takes "+(clock.Elapsed.TotalMilliseconds/5).ToString("0.0")+" ms trees="+tile.Forest.Count);Check(clock.Elapsed.TotalMilliseconds<2000,"shade budget");
 }
 static void Structures(string shape,long seed)
 {
  // Real catalog footprints with a stand-in for the blocks, which only the game has.
  var g=World(shape,seed,false);SettlementPlan town=null;for(int r=0;r<6&&town==null;r++)for(int z=-r;z<=r&&town==null;z++)for(int x=-r;x<=r&&town==null;x++){var p=g.Settlements.Plan(x,z);if(p.Accepted&&p.Kind>=SettlementKind.SmallTown)town=p;}
  Func<int,LodMass> mass=i=>{var p=VanillaPrefabCatalog.Entries[i];return LodMass.Read(p.Width,p.Height,p.Depth,(x,y,z)=>x>2&&z>2&&x<p.Width-3&&z<p.Depth-3&&y<Math.Min(p.Height,x<p.Width/2?6:12)?(y>4?"roofShingle":"brickWall"):null);};
  var small=LodMass.Read(4,9,4,(x,y,z)=>x==1&&z==2&&y<7?"steelBeam":null);Check(small.Top[2*4+1]==7&&small.Top[0]==0&&small.Roof[9]==LodMass.Tone(LodMass.Shade.Metal),"mass columns");
  foreach(int level in new[]{1,3,5}){int size=128<<level;var k=new ProceduralTile(CoordinateConverter.FloorDivide(town.X,size),CoordinateConverter.FloorDivide(town.Z,size),level);var t=LodTileBuilder.Build(g,k,LodTileStage.Complete,64,-1,none);var lots=town.Lots.Where(l=>l.Occupied&&l.X>=k.OriginX&&l.Z>=k.OriginZ&&l.X<k.OriginX+size&&l.Z<k.OriginZ+size).ToArray();foreach(var l in lots){var d=VanillaPrefabCatalog.Choose(l,seed);Check(t.Structures.Sites.Any(s=>k.OriginX+s.X==l.X-d.Width/2&&k.OriginZ+s.Z==l.Z-d.Depth/2&&object.ReferenceEquals(VanillaPrefabCatalog.Entries[s.Prefab],d)&&s.Y==l.GroundY+d.YOffset+1),"planned building is in the tile L"+level);}Check(lots.Length>0,"town has buildings");
   var o=Options(k);var bare=LodMesher.Build(t,o,none).Solids;o.MassOf=mass;var m=LodMesher.Build(t,o,none);Finite(m.Solids,"structures");Check(m.Solids.Triangles>bare.Triangles,"buildings are drawn L"+level);Check(m.Solids.Triangles-bare.Triangles<t.Structures.Sites.Length*260,"building triangle budget L"+level+" "+(m.Solids.Triangles-bare.Triangles)+"/"+t.Structures.Sites.Length);
   int wrong=0;var p=m.Solids.Positions;var q=m.Solids.Normals;for(int i=0;i<m.Solids.Indices.Length;i+=3){int a=m.Solids.Indices[i]*3,b=m.Solids.Indices[i+1]*3,c=m.Solids.Indices[i+2]*3;double ux=p[b]-p[a],uy=p[b+1]-p[a+1],uz=p[b+2]-p[a+2],vx=p[c]-p[a],vy=p[c+1]-p[a+1],vz=p[c+2]-p[a+2];if((uy*vz-uz*vy)*(q[a]+q[b]+q[c])+(uz*vx-ux*vz)*(q[a+1]+q[b+1]+q[c+1])+(ux*vy-uy*vx)*(q[a+2]+q[b+2]+q[c+2])<0)wrong++;}Check(wrong==0,"structure faces inwards "+wrong);
   if(level==3){var hidden=new HashSet<ChunkCoordinate>();foreach(var s in t.Structures.Sites){var d=VanillaPrefabCatalog.Entries[s.Prefab];for(int z=-16;z<d.Depth+32;z+=16)for(int x=-16;x<d.Width+32;x+=16)hidden.Add(new ChunkCoordinate(CoordinateConverter.FloorDivide(k.OriginX+s.X+x,16),CoordinateConverter.FloorDivide(k.OriginZ+s.Z+z,16)));}o.AnyBuildingsHidden=true;o.BuildingsHidden=hidden.Contains;Check(LodMesher.Build(t,o,none).Solids.Triangles<=bare.Triangles,"hidden buildings are not drawn");o.AnyBuildingsHidden=false;o.Edits=hidden.ToDictionary(c=>c,c=>Edit(60));Check(LodMesher.Build(t,o,none).Solids.Triangles<=bare.Triangles,"demolished buildings stay gone");}
  }
  // Bridges connect with the road on both banks.
  int decks=0,steps=0;for(int z=-4;z<4;z++)for(int x=-4;x<4;x++){var k=new ProceduralTile(x,z,5);foreach(var road in g.RegionalRoads.Touching(k.OriginX,k.OriginZ,k.OriginX+4095,k.OriginZ+4095))if(road.BridgeDeck!=null)for(int i=1;i<road.X.Length;i++)if(road.BridgeDeck[i]&&road.BridgeDeck[i-1]){decks++;if(Math.Abs(road.Y[i]-road.Y[i-1])>.01)steps++;}}Console.WriteLine("structures "+town.Kind+" lots="+town.Lots.Length+" bridgePieces="+decks);// Seed 414141 has no bridge here in balanced-v2, in the released generator neither. Every other world must show some.
  Check(steps==0&&(decks>0||shape=="balanced-v2"&&seed==414141),"level bridge decks "+decks+"/"+steps);
 }
 // The scheduler as the client drives it, without Unity: walk, turn, teleport, native chunks, edits, rejoin.
 static void Streaming(string shape,long seed)
 {
  var g=World(shape,seed);string root=Path.Combine(Path.GetTempPath(),"iwe-lod-test-"+Guid.NewGuid().ToString("N"));try{var set=LodGraphicsSettings.Preset("Performance");set.Radius=1024;var clock=System.Diagnostics.Stopwatch.StartNew();var edited=new HashSet<ChunkCoordinate>();bool pending=false;var gate=new object();
   Func<ProceduralTile,LodEditSet> edits=k=>{lock(gate){var d=new Dictionary<ChunkCoordinate,LodChunkEdit>();foreach(var c in edited)if(LodStreamingPolicy.Touches(k,c))d[c]=pending?new LodChunkEdit():Edit(150);return new LodEditSet(d,!pending||d.Count==0,d.Count*2+(pending?1:0));}};
   var s=new LodStreamer(g,new LodTileStore(root,"w",1<<28),set,edits);var gpu=new Dictionary<ProceduralTile,LodTileMeshes>();double longest=0;int frames=0;var steps=new List<double>();
   Action<long,long> frame=(x,z)=>{var w=System.Diagnostics.Stopwatch.StartNew();s.Update(x,z,clock.Elapsed.TotalSeconds,4,1080,60);foreach(var k in s.DrainRemoved())gpu.Remove(k);ProceduralTile key;LodTileMeshes m;for(int i=0;i<4&&s.TryUpload(out key,out m);i++){gpu[key]=m;s.Uploaded(key);}if(frames++>30){double ms=w.Elapsed.TotalMilliseconds;steps.Add(ms);longest=Math.Max(longest,ms);}
    var shown=s.Shown.ToArray();Check(shown.All(gpu.ContainsKey),"shown tile without mesh");for(int i=0;i<shown.Length;i++)for(int j=0;j<i;j++)if(LodStreamingPolicy.Overlaps(shown[i],shown[j])){Check(false,"two tiles over the same ground");return;}Check(s.Tiles<=600&&s.Jobs<=5,"bounded tiles/jobs "+s.Tiles+"/"+s.Jobs);Thread.Sleep(4);};
   Func<long,long,int,bool> settle=(x,z,ms)=>{var w=System.Diagnostics.Stopwatch.StartNew();while(w.ElapsedMilliseconds<ms){frame(x,z);if(s.Settled)return true;}return false;};// Points of the circle, in steps of 32 blocks, that lie on a shown tile.
   Func<long> full=()=>{long n=0;var d=s.Disc;for(long pz=d.Z-d.Reach;pz<=d.Z+d.Reach;pz+=32)for(long px=d.X-d.Reach;px<=d.X+d.Reach;px+=32)if(d.Contains(px,pz))n++;return n;};Func<long> area=()=>{long n=0;var d=s.Disc;var keys=s.Shown.ToArray();for(long pz=d.Z-d.Reach;pz<=d.Z+d.Reach;pz+=32)for(long px=d.X-d.Reach;px<=d.X+d.Reach;px+=32)if(d.Contains(px,pz)&&keys.Any(k=>px>=k.OriginX&&pz>=k.OriginZ&&px<k.OriginX+k.Size&&pz<k.OriginZ+k.Size))n++;return n;};
   Check(settle(0,0,30000)&&area()==full(),"first view completes "+s.Stats.LastFailure);double first=clock.Elapsed.TotalMilliseconds;long built=s.Stats.Completed;
   // Walking must never open a hole in what was covered before.
   // Every 64 m cell that was on screen and is still in range has to stay on screen.
   Func<HashSet<ChunkCoordinate>> covered=()=>{var cells=new HashSet<ChunkCoordinate>();foreach(var k in s.Shown)for(long cz=k.OriginZ/64;cz<(k.OriginZ+k.Size)/64;cz++)for(long cx=k.OriginX/64;cx<(k.OriginX+k.Size)/64;cx++)cells.Add(new ChunkCoordinate(cx,cz));return cells;};var seen=covered();
   int holes=0,kept=0;for(int i=1;i<=60;i++){long x=i*12;frame(x,0);var now=covered();foreach(var c in seen)if((c.X*64+32-x)*(c.X*64+32-x)+(c.Z*64+32)*(c.Z*64+32)<960*960){kept++;if(!now.Contains(c))holes++;}seen=now;}Check(kept>20000,"walk covers ground "+kept);Check(holes==0,"holes while walking "+holes);Check(settle(720,0,30000)&&area()==full(),"walk settles");
   // Native chunks around the player, then an edit that is still on its way, then known.
   var native=new HashSet<ChunkCoordinate>();for(int z=-4;z<=4;z++)for(int x=-4;x<=4;x++)native.Add(new ChunkCoordinate(45+x,z));double whole=s.Shown.Sum(k=>Area(gpu[k].Terrain));s.SetMasks(new LodMasks(native,native,native,native));long meshed=s.Stats.Meshed;Check(settle(720,0,20000),"mask settles");Check(s.Stats.Meshed-meshed<30,"mask touches only near tiles "+(s.Stats.Meshed-meshed));double ground=s.Shown.Sum(k=>Area(gpu[k].Terrain));Check(Math.Abs(whole-ground-native.Count*256.0)<4,"native chunks are cut out exactly "+(whole-ground));
   // The same with sorted tiles: a chunk comes and goes without any new mesh.
   s.SwitchReach=400;Check(settle(720,0,20000),"sorted tiles arrive");Check(s.Shown.Where(k=>LodQualitySettings.Distance(k,720,0)<=300).All(k=>gpu[k].Grid==k.Size/16),"near tiles are sorted");meshed=s.Stats.Meshed;for(int i=0;i<30;i++){var other=new HashSet<ChunkCoordinate>(native);other.Remove(new ChunkCoordinate(45+i%5,i%3));Check(s.SetMasks(new LodMasks(other,other,other,other)).Count>0,"mask change is reported");frame(720,0);}s.SetMasks(new LodMasks(native,native,native,native));Check(settle(720,0,20000)&&s.Stats.Meshed==meshed,"changing chunks builds no mesh "+(s.Stats.Meshed-meshed));
   lock(gate){edited.Add(new ChunkCoordinate(60,5));pending=true;}s.Changed(new ChunkCoordinate(60,5));long before=s.Stats.Meshed;for(int i=0;i<400;i++)frame(720,0);Check(!s.Settled&&s.Stats.EditRetries>1,"pending edit is retried");Check(s.Stats.Meshed-before<=8,"waiting for an answer does not rebuild meshes "+(s.Stats.Meshed-before));lock(gate)pending=false;Check(settle(720,0,20000),"edit arrives");Check(s.Shown.Any(k=>k.OriginX<=964&&k.OriginX+k.Size>964&&k.OriginZ<=84&&k.OriginZ+k.Size>84&&Enumerable.Range(0,gpu[k].Terrain.Vertices).Any(i=>Math.Abs(gpu[k].Terrain.Positions[i*3+1]-151)<1.5)),"edit is visible");
   // Teleports: useless work is cancelled at once and everything old is freed.
   for(int i=0;i<12;i++){long far=(i%2==0?1:-1)*(1L<<(22+i*2));frame(far,-far);frame(far+40,-far);}Check(s.Stats.Cancelled>=2,"teleport cancels "+s.Stats.Cancelled);Check(settle(3000000000000,-2000000000000,40000)&&area()==full(),"far teleport settles "+s.Stats.LastFailure);Check(s.Tiles==s.Planned&&gpu.Count==s.Planned,"old tiles are freed "+gpu.Count+"/"+s.Planned);long failed=s.Stats.Failed;Check(failed==0,"failures "+s.Stats.LastFailure);
   Check(settle(720,0,20000),"return settles");var stats=s.Stats;s.Dispose();
   // Rejoin: the same place comes from disk and nothing is generated again.
   var again=new LodStreamer(g,new LodTileStore(root,"w",1<<28),set,edits);s=again;gpu.Clear();clock.Restart();Check(settle(720,0,20000)&&again.Stats.Previews==0&&again.Stats.DiskHits==again.Planned,"rejoin comes from disk "+again.Stats.DiskHits+"/"+again.Planned+" previews="+again.Stats.Previews);double rejoin=clock.Elapsed.TotalMilliseconds;s.Dispose();
   Console.WriteLine("streaming firstView="+first.ToString("0")+"ms built="+built+" rejoin="+rejoin.ToString("0")+"ms cancelled="+stats.Cancelled+" replans="+stats.Replans+" longestMainThreadStep="+longest.ToString("0.0")+"ms p99="+steps.OrderBy(v=>v).ElementAt(steps.Count*99/100).ToString("0.00")+"ms over2ms="+steps.Count(v=>v>2)+"/"+steps.Count+" peakJobs="+stats.PeakJobs);Check(rejoin<first,"rejoin is faster");
  }finally{Thread.Sleep(100);if(Directory.Exists(root))Directory.Delete(root,true);}
 }
 /// <summary>
 /// A player who drives, stops, turns round and jumps while the game loads and drops its chunks at the speed measured in the real server.
 /// The chunks are a model, the tiles, meshes and their timing are real. Every dropped chunk must have its distant form at once.
 /// </summary>
 static void Driving(string shape,long seed)
 {
  var g=World(shape,seed);var set=LodGraphicsSettings.Preset("Balanced");set.Radius=1024;const int R=8;var s=new LodStreamer(g,null,set);var gpu=new Dictionary<ProceduralTile,LodTileMeshes>();var cut=new Dictionary<ProceduralTile,HashSet<ChunkCoordinate>>();
  var loaded=new HashSet<ChunkCoordinate>();var masked=new HashSet<ChunkCoordinate>();var meter=new LodGapMeter();var look=new LodLookAhead();var clock=System.Diagnostics.Stopwatch.StartNew();double last=0,nextMask=0,budget=0;int workers=3,frame=0;Func<ChunkCoordinate,bool> refuse=c=>false;double px=0,pz=0;
  Func<ChunkCoordinate,bool> covered=c=>{if(loaded.Contains(c))return true;for(int level=0;level<8;level++){var k=new ProceduralTile(CoordinateConverter.FloorDivide(c.X,8<<level),CoordinateConverter.FloorDivide(c.Z,8<<level),level);LodTileMeshes m;if(gpu.TryGetValue(k,out m)&&s.IsShown(k))return m.Grid>0||!cut[k].Contains(c);}return false;};
  Func<ChunkCoordinate,bool> wanted=c=>s.Disc.Contains(c.X*16+8,c.Z*16+8);
  Action step=()=>{double now=clock.Elapsed.TotalSeconds,dt=now-last;last=now;long x=(long)Math.Floor(px),z=(long)Math.Floor(pz),cx=CoordinateConverter.FloorDivide(x,16),cz=CoordinateConverter.FloorDivide(z,16);
   var gone=loaded.Where(c=>Math.Max(Math.Abs(c.X-cx),Math.Abs(c.Z-cz))>R).ToArray();foreach(var c in gone)loaded.Remove(c);foreach(var c in gone)if(wanted(c))meter.Gone(c,covered(c),now);
   budget=Math.Min(8,budget+dt*45);for(int r=0;r<=R&&budget>=1;r++)for(long dz=-r;dz<=r&&budget>=1;dz++)for(long dx=-r;dx<=r&&budget>=1;dx++){if(Math.Max(Math.Abs(dx),Math.Abs(dz))!=r)continue;var c=new ChunkCoordinate(cx+dx,cz+dz);if(loaded.Contains(c)||refuse(c))continue;loaded.Add(c);budget--;}
   look.Update(px,pz,now,set.Transition);s.Ahead(look.X,look.Z);s.SwitchReach=look.SwitchReach(R);if(now>=nextMask){nextMask=now+.25;masked=new HashSet<ChunkCoordinate>(loaded);s.SetMasks(new LodMasks(masked,masked,masked,masked));}
   s.Update(x,z,now,workers,1080,60);foreach(var k in s.DrainRemoved()){gpu.Remove(k);cut.Remove(k);}ProceduralTile key;LodTileMeshes mesh;for(int i=0;i<set.Uploads&&s.TryUpload(out key,out mesh);i++){gpu[key]=mesh;cut[key]=masked;s.Uploaded(key);}meter.Check(covered,wanted,now);
   if(++frame%20==0){int open=0;for(long dz=-20;dz<=20;dz++)for(long dx=-20;dx<=20;dx++)if(!covered(new ChunkCoordinate(cx+dx,cz+dz)))open++;emptyNow=open;emptyMost=Math.Max(emptyMost,open);}Thread.Sleep(5);};
  Action<double> stand=seconds=>{double end=clock.Elapsed.TotalSeconds+seconds;while(clock.Elapsed.TotalSeconds<end)step();};
  Action<double,double,double> drive=(vx,vz,seconds)=>{double end=clock.Elapsed.TotalSeconds+seconds,at=clock.Elapsed.TotalSeconds;while(at<end){double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.1,now-at);at=now;px+=vx*dt;pz+=vz*dt;step();}};
  Func<int,bool> settle=ms=>{var w=System.Diagnostics.Stopwatch.StartNew();while(w.ElapsedMilliseconds<ms){step();if(s.Settled)return true;}return false;};
  Action<string,int> report=(name,allowed)=>{Console.WriteLine("driving "+name+" "+meter.Status+" emptyChunksMost="+emptyMost+" speed="+look.Speed.ToString("0"));Check(meter.Gaps<=allowed,name+": ground vanished "+meter.Status);Check(emptyMost==0,name+": empty ground beside the player "+emptyMost);meter.Clear();meter=new LodGapMeter();emptyMost=0;};
  Check(settle(40000),"start settles "+s.Stats.LastFailure);stand(1);meter=new LodGapMeter();emptyMost=0;
  drive(16,0,5);report("16 m/s",0);drive(30,6,5);report("30 m/s",0);drive(60,0,5);report("60 m/s",0);stand(1);report("hard stop",0);drive(-60,0,4);report("turn round at 60 m/s",0);
  for(int i=0;i<12;i++)drive(i%2==0?40:-40,0,.4);report("back and forth",0);
  // The game stops delivering chunks: the distant form simply stays.
  refuse=c=>c.X%3==0;drive(30,30,4);report("chunks that never arrive",0);refuse=c=>false;
  // No worker at all: nothing new can be made, but nothing that is there may go.
  workers=0;drive(30,0,3);report("no distant work possible",0);workers=3;Check(settle(40000),"recovers");
  // After a jump nothing is there yet. That is the only case with a wait, and it has to end.
  px+=200000;pz-=90000;loaded.Clear();masked=new HashSet<ChunkCoordinate>();look.Reset();meter=new LodGapMeter();double jump=clock.Elapsed.TotalSeconds,seen=0;step();while(seen==0&&clock.Elapsed.TotalSeconds-jump<40){for(int i=0;i<20;i++)step();if(emptyNow==0)seen=clock.Elapsed.TotalSeconds-jump;}Check(seen>0,"ground after a jump");Console.WriteLine("driving jump groundEverywhereAfter="+seen.ToString("0.0")+"s");Check(settle(40000),"jump settles");emptyMost=0;meter=new LodGapMeter();drive(30,0,3);report("after a jump",0);
  Check(s.Stats.Failed==0,"failures "+s.Stats.LastFailure);s.Dispose();
 }
 // The first level behind the loaded chunks: which chunks, which tree models, which blocks of a house.
 static void Ring(string shape,long seed)
 {
  var player=new ChunkCoordinate(-41,1007);
  for(int near=0;near<4;near++)foreach(int loaded in new[]{4,8,12,20,32})
  {
   var s=new LodGraphicsSettings{NearDetail=near};var native=new HashSet<ChunkCoordinate>();for(int z=-loaded;z<=loaded;z++)for(int x=-loaded;x<=loaded;x++)native.Add(new ChunkCoordinate(player.X+x,player.Z+z));
   var ring=NearRing.Select(player,loaded,s,native,null);var set=new HashSet<ChunkCoordinate>(ring);string at=NearRing.Names[near]+" loaded="+loaded;Check(set.Count==ring.Count,"chunk twice "+at);int open=ring.Count(c=>!native.Contains(c)),side=2*(loaded+NearRing.Width(s))+1,whole=side*side-native.Count;Check(open==Math.Min(whole,Math.Max(NearRing.Chunks(s),8*(loaded+1))),"ring size "+open+"/"+whole+" "+at);
   for(int i=-loaded-1;i<=loaded+1;i++)foreach(var c in new[]{new ChunkCoordinate(player.X+i,player.Z+loaded+1),new ChunkCoordinate(player.X+i,player.Z-loaded-1),new ChunkCoordinate(player.X+loaded+1,player.Z+i),new ChunkCoordinate(player.X-loaded-1,player.Z+i)})Check(set.Contains(c),"hole right behind the loaded chunks "+at);
   Check(ring.All(c=>NearRing.Away(c,player)<=loaded+NearRing.Width(s)),"chunk outside "+at);Check(ring.Zip(ring.Skip(1),(a,b)=>NearRing.Away(a,player)<=NearRing.Away(b,player)).All(v=>v),"order "+at);
   // Loaded chunks never take a place from the ring, and a hole in the loaded area is filled at once.
   var hole=new ChunkCoordinate(player.X+1,player.Z);native.Remove(hole);Check(NearRing.Select(player,loaded,s,native,null).Contains(hole),"missing loaded chunk "+at);native.Add(hole);
   // On foot or by car: what the game removes behind the player was prepared one step before.
   var before=set;for(int step=1;step<=6;step++){var here=new ChunkCoordinate(player.X+step,player.Z);var now=new HashSet<ChunkCoordinate>();for(int z=-loaded;z<=loaded;z++)for(int x=-loaded;x<=loaded;x++)now.Add(new ChunkCoordinate(here.X+x,here.Z+z));foreach(var c in native)if(!now.Contains(c))Check(before.Contains(c),"removed chunk was not prepared "+at);native=now;before=new HashSet<ChunkCoordinate>(NearRing.Select(here,loaded,s,native,before));}
   // To and fro over one border: nothing is dropped and built again.
   if(whole+8*(loaded+NearRing.Width(s)+1)<NearRing.Chunks(s)){var a=new HashSet<ChunkCoordinate>(NearRing.Select(player,loaded,s,native,before));var b=new HashSet<ChunkCoordinate>(NearRing.Select(new ChunkCoordinate(player.X+1,player.Z),loaded,s,native,a));Check(NearRing.Select(player,loaded,s,native,b).Where(c=>a.Contains(c)&&!native.Contains(c)).Count()==a.Count(c=>!native.Contains(c)),"border "+at);}
  }
  var costs=Enumerable.Range(0,100).Select(i=>new long[]{900,300,100}).ToList();foreach(long budget in new long[]{0,5000,10000,20000,40000,100000}){var l=NearRing.TreeLevels(costs,0,budget);long used=0;for(int i=0;i<100;i++)if(l[i]>=0)used+=costs[i][l[i]];Check(used<=budget,"tree budget "+used+"/"+budget);Check(l.Zip(l.Skip(1),(a,b)=>b<0||a>=0&&a<=b).All(v=>v),"finer trees behind coarser ones");if(budget>=10000)Check(l.All(v=>v>=0),"a chunk without solid trees although level 2 fits");if(budget>=90000)Check(l.All(v=>v==0),"finest level");}
  Check(NearRing.TreeLevels(costs,1,1000000).All(v=>v==1),"finest tree of the setting");
  // A house of 10 x 8 x 10 with a room, an inner wall, an open door, a canopy in front of it and a cellar.
  Func<int,int,int,bool> solid=(x,y,z)=>y<4&&!(x>8&&x<12&&z>8&&z<12&&y>0&&y<3)||x>=5&&x<15&&z>=5&&z<15&&y>=4&&y<12&&(x==5||x==14||z==5||z==14||y==11||y==7||x==10&&z<14)||y==9&&z<5&&z>2&&x>3&&x<16;
  Func<bool,BuildingHull> hull=door=>new BuildingHull(20,24,20,(x,y,z)=>!solid(x,y,z)||door&&z==5&&x==7&&y>=4&&y<7);var closed=hull(false);Check(closed.Visible(5,8,9)&&closed.Visible(14,5,5)&&closed.Visible(9,11,9)&&closed.Visible(8,9,4),"outer wall, corner, roof, canopy");Check(closed.Visible(8,5,5),"wall under the canopy");Check(!closed.Visible(10,9,9)&&!closed.Visible(7,7,8)&&!closed.Visible(10,1,8),"inner wall, floor and cellar are left out");var opened=hull(true);Check(opened.Visible(10,5,9)&&opened.Visible(7,7,8)&&!opened.Visible(12,7,9),"an open door shows its room only");
  var round=LodGraphicsSettings.Parse(new LodGraphicsSettings{NearDetail=3}.Canonical);Check(round.NearDetail==3&&LodGraphicsSettings.Parse("IWE-LOD-1\nprofile=Ultra\n").NearDetail==3&&LodGraphicsSettings.Parse("IWE-LOD-1\nprofile=Custom\n").NearDetail==1,"setting");bool refused=false;try{new LodGraphicsSettings{NearDetail=4}.Validate();}catch(Exception){refused=true;}Check(refused,"unknown setting");
  // How many trees a wooded ring has, for the triangle budgets.
  var g=World(shape,seed);var planner=new IweDecorationPlanner(g);int most=0;long all=0;int chunks=0;for(int az=-3;az<=3;az++)for(int ax=-3;ax<=3;ax++){int n=planner.Plan(ax*1536,az*1536,128,128,DecorationLayer.Canopy).Length;most=Math.Max(most,n);all+=n;chunks+=64;}Console.WriteLine("ring treesPerChunk="+((double)all/chunks).ToString("0.00")+" densest="+(most/64.0).ToString("0.00"));
 }
 static int emptyNow,emptyMost;
 static int Main(string[] a)
 {
  long seed=long.Parse(a[1]);string shape=a.Length>2?a[2]:"natural-v1";switch(a[0]){case "geometry":Geometry(shape,seed);break;case "seams":Seams(shape,seed);break;case "masks":Masks(shape,seed);Visibility();break;case "shade":Shade(shape,seed);Slopes();break;case "rivers":Rivers(shape,seed);break;case "forests":Forests(shape,seed);break;case "edits":Edits(shape,seed);break;case "store":Store(shape,seed);break;case "structures":Tones();Structures(shape,seed);break;case "impostors":Impostors(shape,seed);break;case "streaming":Streaming(shape,seed);break;case "driving":Driving(shape,seed);break;case "cities":Cities(shape,seed);break;case "ring":Ring(shape,seed);break;default:return 2;}
  foreach(var f in failures)Console.WriteLine("  FAIL "+f);Console.WriteLine((failures.Count==0?"PASS ":"FAIL ")+a[0]+" "+shape+" "+seed+" checks="+checks);return failures.Count==0?0:1;
 }
}
/// <summary>Counts and areas of one drawn building.</summary>
 internal sealed class LodStructureProbe
 {
  private sealed class Sink:LodStructureMesh.ISink{public readonly List<float> P=new List<float>(),N=new List<float>();public readonly List<int> I=new List<int>();public int Part{set{}}public int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v){P.Add(x);P.Add(y);P.Add(z);N.Add(nx);N.Add(ny);N.Add(nz);return P.Count/3-1;}public void Triangle(int a,int b,int c){I.Add(a);I.Add(b);I.Add(c);}}
  public int Triangles,Inward;public double UpArea,DownArea;
  public static LodStructureProbe Draw(LodMass mass,int cell)
  {
   var s=new Sink();LodStructureMesh.Mass(s,mass,0,0,0,-100,cell,null);var r=new LodStructureProbe{Triangles=s.I.Count/3};for(int i=0;i<s.I.Count;i+=3){int a=s.I[i]*3,b=s.I[i+1]*3,c=s.I[i+2]*3;double ux=s.P[b]-s.P[a],uy=s.P[b+1]-s.P[a+1],uz=s.P[b+2]-s.P[a+2],vx=s.P[c]-s.P[a],vy=s.P[c+1]-s.P[a+1],vz=s.P[c+2]-s.P[a+2],x=uy*vz-uz*vy,y=uz*vx-ux*vz,z=ux*vy-uy*vx,area=Math.Sqrt(x*x+y*y+z*z)/2;if(x*s.N[a]+y*s.N[a+1]+z*s.N[a+2]<-1e-6)r.Inward++;if(area>0&&y/(2*area)>.05)r.UpArea+=area;if(area>0&&y/(2*area)<-.05)r.DownArea+=area;}return r;
  }
 }
