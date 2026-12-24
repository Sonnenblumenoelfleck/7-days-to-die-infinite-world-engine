using System;using System.Collections.Generic;using System.Linq;using System.Threading;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct HydroLodVertex
 {
  public bool Feature;public float X,Y,Z,NX,NZ,WaterY,Distance;
  public static HydroLodVertex Mix(HydroLodVertex a,HydroLodVertex b,float t){return new HydroLodVertex{Feature=a.Feature||b.Feature,X=a.X+(b.X-a.X)*t,Y=a.Y+(b.Y-a.Y)*t,Z=a.Z+(b.Z-a.Z)*t,NX=a.NX+(b.NX-a.NX)*t,NZ=a.NZ+(b.NZ-a.NZ)*t,WaterY=a.WaterY+(b.WaterY-a.WaterY)*t,Distance=a.Distance+(b.Distance-a.Distance)*t};}
 }
 public sealed class HydrologyLodMesh
 {
  public readonly HydroLodVertex[] Terrain,Water;public readonly int[][] TerrainIndices;public readonly int[] WaterIndices;public readonly int Leaves;
  private HydrologyLodMesh(HydroLodVertex[] terrain,HydroLodVertex[] water,int[][] indices,int[] waterIndices,int leaves){Terrain=terrain;Water=water;TerrainIndices=indices;WaterIndices=waterIndices;Leaves=leaves;}
  private struct Cell{public int X,Z,Size;public Cell(int x,int z,int size){X=x;Z=z;Size=size;}}
  private readonly struct Box{public readonly long X0,Z0,X1,Z1;public Box(long x,long z,long xx,long zz){X0=x;Z0=z;X1=xx;Z1=zz;}public bool Intersects(long x,long z,long size){return (decimal)x+size>=X0&&x<=X1&&(decimal)z+size>=Z0&&z<=Z1;}}
  private sealed class Builder
  {
   internal readonly AdvancedWorldGenerator Source;internal readonly ProceduralLodData Data;internal readonly CancellationToken Token;internal readonly Func<long,long,float?> Edits;internal readonly Func<long,long,HydrologySample> WaterSample;
   private readonly List<Box> banks=new List<Box>();private readonly List<RiverReach> channels=new List<RiverReach>();private readonly Dictionary<long,int> nodes=new Dictionary<long,int>();private readonly List<HydroLodVertex> terrain=new List<HydroLodVertex>(),water=new List<HydroLodVertex>();private readonly List<int>[] triangles;private readonly List<int> waterTriangles=new List<int>();private readonly List<Cell> leaves=new List<Cell>();private readonly Dictionary<int,SortedSet<int>> rows=new Dictionary<int,SortedSet<int>>(),columns=new Dictionary<int,SortedSet<int>>();
   internal Builder(AdvancedWorldGenerator source,ProceduralLodData data,CancellationToken token,Func<long,long,float?> edits,Func<long,long,HydrologySample> sample)
   {
    Source=source;Data=data;Token=token;Edits=edits;WaterSample=sample??source.Hydrology.Sample;triangles=Enumerable.Range(0,data.SurfaceMaterials==null?4:AdvancedWorldGenerator.BlockNames.Length).Select(i=>new List<int>()).ToArray();
    long ax=CoordinateConverter.FloorDivide(data.Tile.OriginX,4096),az=CoordinateConverter.FloorDivide(data.Tile.OriginZ,4096),bx=CoordinateConverter.FloorDivide(checked(data.Tile.OriginX+data.Tile.Size-1),4096),bz=CoordinateConverter.FloorDivide(checked(data.Tile.OriginZ+data.Tile.Size-1),4096);
    for(long z=az;z<=bz;z++)for(long x=ax;x<=bx;x++){var plan=source.Hydrology.Plan(x,z);foreach(var reach in plan.Reaches){banks.Add(new Box(Math.Min(reach.X0,reach.X1)-160,Math.Min(reach.Z0,reach.Z1)-160,Math.Max(reach.X0,reach.X1)+160,Math.Max(reach.Z0,reach.Z1)+160));channels.Add(reach);}if(plan.Lake!=null){var lake=plan.Lake;banks.Add(new Box(lake.MinX,lake.MinZ,lake.MinX+(lake.GridSize-1)*LakePlan.Cell,lake.MinZ+(lake.GridSize-1)*LakePlan.Cell));}}
   }
   private bool Touch(List<Box> boxes,int x,int z,int size){long gx=checked(Data.Tile.OriginX+x),gz=checked(Data.Tile.OriginZ+z);foreach(var b in boxes)if(b.Intersects(gx,gz,size))return true;return false;}
   private bool TouchChannel(RiverReach r,int x,int z,int size,double margin)
   {
    long gx=checked(Data.Tile.OriginX+x),gz=checked(Data.Tile.OriginZ+z);double px=(double)checked(gx-r.X0)+size*.5,pz=(double)checked(gz-r.Z0)+size*.5,dx=(double)checked(r.X1-r.X0),dz=(double)checked(r.Z1-r.Z0),t=Math.Max(0,Math.Min(1,(px*dx+pz*dz)/Math.Max(1,dx*dx+dz*dz))),radius=r.Width+2+size*.707106781186548+margin;double ex=px-t*dx,ez=pz-t*dz;return ex*ex+ez*ez<=radius*radius;
   }
   // A cell lies inside its parent, so it only needs the candidates of its parent.
   private void Split(int x,int z,int size,List<Box> boxes,List<RiverReach> reaches)
   {
    Token.ThrowIfCancellationRequested();if(leaves.Count>131072)throw new InvalidOperationException("Hydrology LOD leaf budget exceeded");long gx=checked(Data.Tile.OriginX+x),gz=checked(Data.Tile.OriginZ+z);var nearBoxes=new List<Box>();foreach(var b in boxes)if(b.Intersects(gx,gz,size))nearBoxes.Add(b);bool touched=nearBoxes.Count>0;int target=16;var nearReaches=new List<RiverReach>();
    if(touched){bool channel=false;foreach(var r in reaches)if(TouchChannel(r,x,z,size,1)){nearReaches.Add(r);channel=channel||TouchChannel(r,x,z,size,0);}if(channel)target=Fine;else{var s=WaterSample(checked(Data.Tile.OriginX+x+size/2),checked(Data.Tile.OriginZ+z+size/2));if(Math.Abs(s.WaterDistance)<size*.8+8)target=Math.Max(4,Fine);else if(s.Wet)target=32;}if(x==0||z==0||x+size==Data.Tile.Size||z+size==Data.Tile.Size)target=2;}
    if(touched&&size>target){int h=size/2;Split(x,z,h,nearBoxes,nearReaches);Split(x+h,z,h,nearBoxes,nearReaches);Split(x,z+h,h,nearBoxes,nearReaches);Split(x+h,z+h,h,nearBoxes,nearReaches);}else leaves.Add(new Cell(x,z,size));
   }
   // Dense natural river networks would exceed the leaf budget on distant tiles;
   // those are seen from at least three quarters of their size away.
   private int Fine{get{return Source.Terrain.Natural==null?2:Math.Max(2,Data.Tile.Size/1024);}}
   private static void AddEdge(Dictionary<int,SortedSet<int>> map,int line,int point){SortedSet<int> points;if(!map.TryGetValue(line,out points)){points=new SortedSet<int>();map.Add(line,points);}points.Add(point);}
   private int Vertex(int x,int z)
   {
    long key=((long)x<<32)|(uint)z;int at;if(nodes.TryGetValue(key,out at))return at;if(terrain.Count>=524288)throw new InvalidOperationException("Hydrology LOD vertex budget exceeded");long gx=checked(Data.Tile.OriginX+x),gz=checked(Data.Tile.OriginZ+z);Func<long,long,float> height=(px,pz)=>(Edits==null?null:Edits(px,pz))??Source.Sample(px,pz).Height;var sample=WaterSample(gx,gz);at=terrain.Count;terrain.Add(new HydroLodVertex{X=x,Y=height(gx,gz)+1,Z=z,NX=-(height(gx+1,gz)-height(gx-1,gz))*.5f,NZ=-(height(gx,gz+1)-height(gx,gz-1))*.5f,WaterY=(float)sample.WaterHeight,Distance=(float)sample.WaterDistance,Feature=sample.Weight>0});nodes.Add(key,at);return at;
   }
   private void WaterTriangle(int a,int b,int c)
   {
    var input=new[]{terrain[a],terrain[b],terrain[c]};var output=new List<HydroLodVertex>(4);var prev=input[2];foreach(var next in input){bool p=prev.Distance>0,q=next.Distance>0;if(p!=q)output.Add(HydroLodVertex.Mix(prev,next,prev.Distance/(prev.Distance-next.Distance)));if(q)output.Add(next);prev=next;}if(output.Count<3)return;int start=water.Count;water.AddRange(output);for(int i=1;i<output.Count-1;i++)waterTriangles.AddRange(new[]{start,start+i,start+i+1});
   }
   internal HydrologyLodMesh Build()
   {
    if(!Touch(banks,0,0,Data.Tile.Size))return null;int step=Data.Tile.Size/Data.Resolution;for(int z=0;z<Data.Tile.Size;z+=step)for(int x=0;x<Data.Tile.Size;x+=step)Split(x,z,step,banks,channels);
    foreach(var c in leaves){AddEdge(rows,c.Z,c.X);AddEdge(rows,c.Z,c.X+c.Size);AddEdge(rows,c.Z+c.Size,c.X);AddEdge(rows,c.Z+c.Size,c.X+c.Size);AddEdge(columns,c.X,c.Z);AddEdge(columns,c.X,c.Z+c.Size);AddEdge(columns,c.X+c.Size,c.Z);AddEdge(columns,c.X+c.Size,c.Z+c.Size);}
    foreach(var cell in leaves){Token.ThrowIfCancellationRequested();var boundary=new List<int>();foreach(int z in columns[cell.X].GetViewBetween(cell.Z,cell.Z+cell.Size-1))boundary.Add(Vertex(cell.X,z));foreach(int x in rows[cell.Z+cell.Size].GetViewBetween(cell.X,cell.X+cell.Size-1))boundary.Add(Vertex(x,cell.Z+cell.Size));foreach(int z in columns[cell.X+cell.Size].GetViewBetween(cell.Z+1,cell.Z+cell.Size).Reverse())boundary.Add(Vertex(cell.X+cell.Size,z));foreach(int x in rows[cell.Z].GetViewBetween(cell.X+1,cell.X+cell.Size).Reverse())boundary.Add(Vertex(x,cell.Z));
     int center=Vertex(cell.X+cell.Size/2,cell.Z+cell.Size/2),n=Data.Resolution,mz=Math.Min(n-1,(cell.Z+cell.Size/2)/step),mx=Math.Min(n-1,(cell.X+cell.Size/2)/step),material=(Data.SurfaceMaterials??Data.Biomes)[mz*n+mx];if(cell.Size==1){for(int i=1;i<boundary.Count-1;i++){triangles[material].AddRange(new[]{boundary[0],boundary[i],boundary[i+1]});WaterTriangle(boundary[0],boundary[i],boundary[i+1]);}continue;}for(int i=0;i<boundary.Count;i++){int a=boundary[i],b=boundary[(i+1)%boundary.Count];triangles[material].AddRange(new[]{center,a,b});WaterTriangle(center,a,b);}}
    return new HydrologyLodMesh(terrain.ToArray(),water.ToArray(),triangles.Select(t=>t.ToArray()).ToArray(),waterTriangles.ToArray(),leaves.Count);
   }
  }
  public static HydrologyLodMesh Build(AdvancedWorldGenerator source,ProceduralLodData data,CancellationToken token,Func<long,long,float?> edits=null,Func<long,long,HydrologySample> water=null){if(source==null||source.Hydrology==null)return null;return new Builder(source,data,token,edits,water).Build();}
 }
}
