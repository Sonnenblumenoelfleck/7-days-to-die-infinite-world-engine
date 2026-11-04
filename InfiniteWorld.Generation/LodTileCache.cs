using System;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Bounded LRU of baseline tiles. Native readers have been verified not to mutate these arrays.</summary>
 public sealed class LodTileCache
 {
  private sealed class Entry{public float[,] Values;public LinkedListNode<ChunkCoordinate> Node;}
  private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,Entry> entries=new Dictionary<ChunkCoordinate,Entry>();private readonly LinkedList<ChunkCoordinate> lru=new LinkedList<ChunkCoordinate>();
  private readonly CoherentTerrainProvider source;private readonly Func<long,long,float> height;private readonly int tileSize,resolution,capacity;private readonly float maxHeight;
  private readonly WorldExpansionWindow expansion;private readonly bool global;
  private long hits,misses,evictions;private double lastBuildMs;
  public double LastBuildMilliseconds{get{lock(gate)return lastBuildMs;}}
  public LodTileCache(CoherentTerrainProvider source,int tileSize,int resolution,float maxHeight,int capacity,WorldExpansionWindow expansion=null,bool global=false,Func<long,long,float> height=null)
  {this.height=height;this.expansion=expansion;this.global=global;if(source==null||tileSize<1||resolution<2||resolution>1025||tileSize%(resolution-1)!=0||maxHeight<224||capacity<1||capacity>64)throw new ArgumentException("Invalid LOD tile configuration.");this.source=source;this.tileSize=tileSize;this.resolution=resolution;this.maxHeight=maxHeight;this.capacity=capacity;}
  public int Count{get{lock(gate)return entries.Count;}}public long Hits{get{return Interlocked.Read(ref hits);}}public long Misses{get{return Interlocked.Read(ref misses);}}public long Evictions{get{return Interlocked.Read(ref evictions);}}
  public bool Intersects(long tx,long tz){if(global){decimal gx=(decimal)tx*tileSize,gz=(decimal)tz*tileSize;return gx>=long.MinValue&&gz>=long.MinValue&&gx+tileSize<=long.MaxValue&&gz+tileSize<=long.MaxValue;}if(expansion!=null)return expansion.IntersectsTile(tx,tz,tileSize);decimal x=(decimal)tx*tileSize,z=(decimal)tz*tileSize;var p=source.Profile;return x<p.MaxX&&x+tileSize>p.MinX&&z<p.MaxZ&&z+tileSize>p.MinZ;}
  // Returned array must be treated as read-only; caller owns engine TerrainData copies, not the baseline cache.
  public float[,] Get(long tx,long tz,Func<float[,]> fallback)
  {
   lock(gate)
   {
    var key=new ChunkCoordinate(tx,tz);Entry found;if(entries.TryGetValue(key,out found)){hits++;lru.Remove(found.Node);lru.AddFirst(found.Node);return found.Values;}
    if(!Intersects(tx,tz)){if(global)throw new ArgumentOutOfRangeException("tile", "Tile edge is outside the Int64 block domain.");return fallback();}
    var timer=Stopwatch.StartNew();long ox=checked(tx*tileSize),oz=checked(tz*tileSize);var p=source.Profile;bool inside=global|| (expansion!=null?expansion.ContainsTile(tx,tz,tileSize):ox>=p.MinX&&oz>=p.MinZ&&(decimal)ox+tileSize<=p.MaxX&&(decimal)oz+tileSize<=p.MaxZ);
    float[,] data=inside?new float[resolution,resolution]:(float[,])fallback().Clone();if(data.GetLength(0)!=resolution||data.GetLength(1)!=resolution)throw new InvalidOperationException("Native LOD dimensions do not match config.");int step=tileSize/(resolution-1);
    for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++){long gx=checked(ox+x*step),gz=checked(oz+z*step);if(global||(expansion!=null?expansion.ContainsEdge(gx,gz):p.ContainsEdge(gx,gz)))data[z,x]=(height==null?source.Sample(gx,gz).Height:height(gx,gz))/maxHeight;}
    lastBuildMs=timer.Elapsed.TotalMilliseconds;misses++;if(entries.Count==capacity){var last=lru.Last;entries.Remove(last.Value);lru.RemoveLast();evictions++;}var node=lru.AddFirst(key);entries.Add(key,new Entry{Values=data,Node=node});return data;
   }
  }
  public void Clear(){lock(gate){entries.Clear();lru.Clear();}}
 }
}
