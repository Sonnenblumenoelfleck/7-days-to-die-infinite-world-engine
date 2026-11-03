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
  public ProceduralTile(long x,long z,int level){if(level<0||level>6)throw new ArgumentOutOfRangeException("level");X=x;Z=z;Level=level;}
  public int Size{get{return 128<<Level;}} public long OriginX{get{return checked(X*Size);}} public long OriginZ{get{return checked(Z*Size);}}
  public bool Equals(ProceduralTile t){return X==t.X&&Z==t.Z&&Level==t.Level;}public override bool Equals(object o){return o is ProceduralTile&&Equals((ProceduralTile)o);}public override int GetHashCode(){unchecked{return X.GetHashCode()*397^Z.GetHashCode()*31^Level;}}
 }
 public static class ProceduralLodPlanner
 {
  public static ProceduralTile[] Plan(long x,long z,int distance,int budget=256)
  {
   if(distance<256||distance>8192||budget<16||budget>1024)throw new ArgumentOutOfRangeException("LOD budget/radius");
   var tiles=new List<ProceduralTile>();int level=0;while((128<<level)<distance)level++;
   int size=128<<level;long cx=CoordinateConverter.FloorDivide(x,size),cz=CoordinateConverter.FloorDivide(z,size);
   for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++)Visit(new ProceduralTile(checked(cx+dx),checked(cz+dz),level),x,z,distance,tiles,budget);
   return tiles.OrderBy(t=>Distance(t,x,z)).ThenBy(t=>t.Level).ThenBy(t=>t.X).ThenBy(t=>t.Z).ToArray();
  }
  private static double Distance(ProceduralTile t,long x,long z){decimal a=t.OriginX,b=t.OriginZ;decimal dx=Math.Max(0,Math.Max(a-x,(decimal)x-(a+t.Size))),dz=Math.Max(0,Math.Max(b-z,(decimal)z-(b+t.Size)));return (double)(dx*dx+dz*dz);}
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
  public readonly ProceduralTile Tile;public readonly float[] Heights;public readonly byte[] Biomes;public const int Cells=16;
  public ProceduralLodData(CoherentTerrainProvider source,ProceduralTile tile,CancellationToken token,Func<long,long,float?> edits=null,Func<long,long,byte> biomeSample=null)
  {
   Tile=tile;Heights=new float[289];Biomes=new byte[256];long ox=tile.OriginX,oz=tile.OriginZ;int step=tile.Size/Cells;
   for(int z=0;z<=Cells;z++){token.ThrowIfCancellationRequested();for(int x=0;x<=Cells;x++){long bx=checked(ox+x*step),bz=checked(oz+z*step);Heights[z*17+x]=(edits==null?null:edits(bx,bz))??source.Sample(bx,bz).Height;}}
   for(int z=0;z<Cells;z++)for(int x=0;x<Cells;x++)Biomes[z*Cells+x]=biomeSample==null?(byte)source.Sample(checked(ox+x*step+step/2),checked(oz+z*step+step/2)).Biome:biomeSample(checked(ox+x*step+step/2),checked(oz+z*step+step/2));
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
  public void Clear(){lock(gate){map.Clear();lru.Clear();}}
 }
}
