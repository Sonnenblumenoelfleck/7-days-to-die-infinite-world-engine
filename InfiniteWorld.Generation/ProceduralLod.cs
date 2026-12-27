using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public struct ProceduralTile : IEquatable<ProceduralTile>
 {
  public readonly long X,Z; public readonly int Level;
  public ProceduralTile(long x,long z,int level){if(level<0||level>7)throw new ArgumentOutOfRangeException("level");X=x;Z=z;Level=level;}
  public int Size{get{return 128<<Level;}} public long OriginX{get{return checked(X*Size);}} public long OriginZ{get{return checked(Z*Size);}}
  public bool Equals(ProceduralTile t){return X==t.X&&Z==t.Z&&Level==t.Level;}public override bool Equals(object o){return o is ProceduralTile&&Equals((ProceduralTile)o);}public override int GetHashCode(){unchecked{return X.GetHashCode()*397^Z.GetHashCode()*31^Level;}}
 }
 public static class ProceduralLodPlanner
 {
  public static ProceduralTile[] PlanBudgeted(long x,long z,int distance,int budget,CancellationToken token=default(CancellationToken))
  {
   if(budget<128||budget>256)throw new ArgumentOutOfRangeException("budget");
   token.ThrowIfCancellationRequested();var leaves=Plan(x,z,distance,256).ToList();
   while(leaves.Count>budget){token.ThrowIfCancellationRequested();
    var candidates=leaves.Where(t=>t.Level<7).Select(t=>new ProceduralTile(CoordinateConverter.FloorDivide(t.X,2),CoordinateConverter.FloorDivide(t.Z,2),t.Level+1)).Distinct()
     .Select(parent=>new{Parent=parent,Count=leaves.Count(t=>Contains(parent,t))}).Where(p=>p.Count>1)
     .OrderByDescending(p=>Distance(p.Parent,x,z)).ThenBy(p=>p.Parent.Level).ThenBy(p=>p.Parent.X).ThenBy(p=>p.Parent.Z).ToArray();
    if(candidates.Length==0)throw new InvalidOperationException("Cannot coarsen complete LOD plan within budget");
    var chosen=candidates[0].Parent;leaves.RemoveAll(t=>Contains(chosen,t));leaves.Add(chosen);
   }
   return leaves.OrderBy(t=>Distance(t,x,z)).ToArray();
  }
  private static bool Contains(ProceduralTile parent,ProceduralTile tile)
  {return tile.OriginX>=parent.OriginX&&tile.OriginZ>=parent.OriginZ&&(decimal)tile.OriginX+tile.Size<=(decimal)parent.OriginX+parent.Size&&(decimal)tile.OriginZ+tile.Size<=(decimal)parent.OriginZ+parent.Size;}
  public static ProceduralTile[] Plan(long x,long z,int distance,int budget=256)
  {
   if(distance<256||distance>16384||budget<16||budget>1024)throw new ArgumentOutOfRangeException("LOD budget/radius");
   var tiles=new List<ProceduralTile>();int level=0;while((128<<level)<distance)level++;
   int size=128<<level;long cx=CoordinateConverter.FloorDivide(x,size),cz=CoordinateConverter.FloorDivide(z,size);
   for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++)Visit(new ProceduralTile(checked(cx+dx),checked(cz+dz),level),x,z,distance,tiles,budget);
   return tiles.OrderBy(t=>Distance(t,x,z)).ThenBy(t=>t.Level).ThenBy(t=>t.X).ThenBy(t=>t.Z).ToArray();
  }
  private static double Distance(ProceduralTile t,long x,long z){decimal a=t.OriginX,b=t.OriginZ;decimal dx=Math.Max(0,Math.Max(a-x,(decimal)x-(a+t.Size))),dz=Math.Max(0,Math.Max(b-z,(decimal)z-(b+t.Size)));return (double)(Math.Max(dx,dz)*Math.Max(dx,dz));}
  private static void Visit(ProceduralTile t,long x,long z,int radius,List<ProceduralTile> result,int budget)
  {
   checked{long endX=t.OriginX+t.Size,endZ=t.OriginZ+t.Size;if(endX<=t.OriginX||endZ<=t.OriginZ)throw new OverflowException();}
   double d=Distance(t,x,z);if(d>(double)radius*radius)return;
   if(t.Level>0&&d<t.Size*t.Size*.5625){for(int dz=0;dz<2;dz++)for(int dx=0;dx<2;dx++)Visit(new ProceduralTile(checked(t.X*2+dx),checked(t.Z*2+dz),t.Level-1),x,z,radius,result,budget);}
   else{if(result.Count==budget)throw new InvalidOperationException("LOD tile budget insufficient; refusing incomplete plan.");result.Add(t);}
  }
 }
 public sealed class ProceduralLodData
 {
  public HydrologyLodMesh HydrologySurface;public readonly ProceduralTile Tile;public readonly float[] Heights,SlopeX,SlopeZ;public readonly byte[] Biomes,SurfaceMaterials;public const int Cells=16;public readonly int Resolution;public byte[] DetailMaterials{get;private set;}public int MaterialResolution{get;private set;}
  public void SetMaterialMap(int resolution,byte[] materials){if(resolution<16||resolution>512||(resolution&(resolution-1))!=0||materials==null||materials.Length!=resolution*resolution)throw new ArgumentException("Spatial material map");MaterialResolution=resolution;DetailMaterials=materials;}
  private ProceduralLodData(ProceduralTile tile,int n,float[] heights,float[] sx,float[] sz,byte[] biomes,byte[] materials){Tile=tile;Resolution=n;Heights=heights;SlopeX=sx;SlopeZ=sz;Biomes=biomes;SurfaceMaterials=materials;}
  internal static ProceduralLodData Restore(ProceduralTile tile,int n,float[] heights,float[] sx,float[] sz,byte[] biomes,byte[] materials){return new ProceduralLodData(tile,n,heights,sx,sz,biomes,materials);}
  public ProceduralLodData(CoherentTerrainProvider source,ProceduralTile tile,CancellationToken token,Func<long,long,float?> edits=null,Func<long,long,byte> biomeSample=null,int resolution=Cells,Func<long,long,byte> materialSample=null,Func<long,long,float> heightSample=null)
  {
   if(resolution!=16&&resolution!=32&&resolution!=64&&resolution!=128)throw new ArgumentOutOfRangeException("resolution");
   Resolution=resolution;Tile=tile;Heights=new float[(resolution+1)*(resolution+1)];SlopeX=new float[Heights.Length];SlopeZ=new float[Heights.Length];Biomes=new byte[resolution*resolution];SurfaceMaterials=materialSample==null?null:new byte[resolution*resolution];long ox=tile.OriginX,oz=tile.OriginZ;int step=tile.Size/resolution;
   for(int z=0;z<=resolution;z++){token.ThrowIfCancellationRequested();for(int x=0;x<=resolution;x++){long bx=checked(ox+x*step),bz=checked(oz+z*step);int index=z*(resolution+1)+x;Func<long,long,float> h=(px,pz)=>(edits==null?null:edits(px,pz))??(heightSample==null?source.Sample(px,pz).Height:heightSample(px,pz));Heights[index]=h(bx,bz);SlopeX[index]=(h(checked(bx+1),bz)-h(checked(bx-1),bz))*.5f;SlopeZ[index]=(h(bx,checked(bz+1))-h(bx,checked(bz-1)))*.5f;}}
   for(int z=0;z<resolution;z++){token.ThrowIfCancellationRequested();for(int x=0;x<resolution;x++){
    long bx=checked(ox+x*step+step/2),bz=checked(oz+z*step+step/2);
    Biomes[z*resolution+x]=biomeSample==null?(byte)source.Sample(bx,bz).Biome:biomeSample(bx,bz);
    if(materialSample!=null){byte material=materialSample(bx,bz);if(material>=AdvancedWorldGenerator.BlockNames.Length)throw new InvalidOperationException("Invalid LOD surface material");SurfaceMaterials[z*resolution+x]=material;}
   }}
  }
 }
 /// <summary>CPU-only LRU. Derived meshes have no gameplay authority and contain no native block arrays.</summary>
 public sealed class ProceduralLodCache
 {
  private readonly int capacity;private readonly object gate=new object();private readonly Dictionary<ProceduralTile,LinkedListNode<ProceduralLodData>> map=new Dictionary<ProceduralTile,LinkedListNode<ProceduralLodData>>();private readonly LinkedList<ProceduralLodData> lru=new LinkedList<ProceduralLodData>();
  public long Hits{get;private set;}public long Misses{get;private set;}public long Evictions{get;private set;}
  public int Count{get{lock(gate)return map.Count;}}
  public ProceduralLodCache(int capacity){if(capacity<1||capacity>1024)throw new ArgumentOutOfRangeException("capacity");this.capacity=capacity;}
  public bool TryGet(ProceduralTile tile,out ProceduralLodData data){lock(gate){LinkedListNode<ProceduralLodData> n;if(!map.TryGetValue(tile,out n)){Misses++;data=null;return false;}Hits++;lru.Remove(n);lru.AddFirst(n);data=n.Value;return true;}}
  public void Put(ProceduralLodData data){lock(gate){LinkedListNode<ProceduralLodData> old;if(map.TryGetValue(data.Tile,out old)){lru.Remove(old);map.Remove(data.Tile);}map.Add(data.Tile,lru.AddFirst(data));if(map.Count>capacity){map.Remove(lru.Last.Value.Tile);lru.RemoveLast();Evictions++;}}}
  public void Invalidate(ChunkCoordinate chunk){lock(gate){var keys=new List<ProceduralTile>();foreach(var pair in map)if(LodStreamingPolicy.Touches(pair.Key,chunk))keys.Add(pair.Key);foreach(var key in keys){lru.Remove(map[key]);map.Remove(key);}}}
  public void Remove(ProceduralTile tile){lock(gate){LinkedListNode<ProceduralLodData> node;if(map.TryGetValue(tile,out node)){lru.Remove(node);map.Remove(tile);}}}
  public void Clear(){lock(gate){map.Clear();lru.Clear();}}
 }
 /// <summary>Shared CPU-only rules for local edits and progressive presentation.</summary>
 public static class LodStreamingPolicy
 {
  public static ProceduralTile[] Visible(ProceduralTile[] active,ProceduralTile[] pending,Func<ProceduralTile,bool> ready){var selected=new List<ProceduralTile>();foreach(var t in active)if(ready(t))selected.Add(t);foreach(var t in pending??new ProceduralTile[0])if(ready(t)&&!selected.Exists(a=>Overlaps(a,t)))selected.Add(t);return selected.ToArray();}
  public static ProceduralTile[] Prioritize(IEnumerable<ProceduralTile> tiles,Func<ProceduralTile,bool> inView,Func<ProceduralTile,bool> hasMesh,long x,long z)
  {return tiles.Distinct().OrderBy(t=>(hasMesh(t)?2:0)+(inView(t)?0:1)).ThenBy(t=>LodQualitySettings.Distance(t,x,z)).ThenBy(t=>t.Level).ThenBy(t=>t.X).ThenBy(t=>t.Z).ToArray();}
  // Selected leaves are disjoint. Measure their clipped area, including coarse fallbacks.
  public static ProceduralTile[] Uncovered(ProceduralTile[] desired,ProceduralTile[] visible){return desired.Where(t=>{decimal area=0;foreach(var v in visible){decimal x=Math.Max((decimal)t.OriginX,v.OriginX),z=Math.Max((decimal)t.OriginZ,v.OriginZ),right=Math.Min((decimal)t.OriginX+t.Size,(decimal)v.OriginX+v.Size),top=Math.Min((decimal)t.OriginZ+t.Size,(decimal)v.OriginZ+v.Size);if(right>x&&top>z)area+=(right-x)*(top-z);}return area<(decimal)t.Size*t.Size;}).ToArray();}
  // Include shared boundary vertices; an edit may affect both adjacent tiles.
  public static bool Touches(ProceduralTile t,ChunkCoordinate c){return (decimal)c.X*16<=t.OriginX+t.Size&&(decimal)c.X*16+16>=t.OriginX&&(decimal)c.Z*16<=t.OriginZ+t.Size&&(decimal)c.Z*16+16>=t.OriginZ;}
  public static bool Overlaps(ProceduralTile a,ProceduralTile b){return (decimal)a.OriginX<b.OriginX+b.Size&&(decimal)b.OriginX<a.OriginX+a.Size&&(decimal)a.OriginZ<b.OriginZ+b.Size&&(decimal)b.OriginZ<a.OriginZ+a.Size;}
 }

}
