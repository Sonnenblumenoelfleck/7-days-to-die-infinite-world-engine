using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Disposable derived cache, not block persistence. Only native-delivered column tops may be written.
 public sealed class LodSurfaceStore
 {
  private readonly string root,identity;private readonly object gate=new object();private readonly int capacity;
  private readonly Dictionary<ChunkCoordinate,float[]> cache=new Dictionary<ChunkCoordinate,float[]>();private readonly Queue<ChunkCoordinate> order=new Queue<ChunkCoordinate>();
  private readonly HashSet<ChunkCoordinate> changes=new HashSet<ChunkCoordinate>();
  public ChunkCoordinate[] DrainChanges(){lock(gate){var result=new ChunkCoordinate[changes.Count];changes.CopyTo(result);changes.Clear();return result;}}
  private long revision;public long Revision{get{lock(gate)return revision;}}
  public int Count{get{lock(gate)return cache.Count;}}
  public LodSurfaceStore(string root,string world,string profile,int capacity=128){if(string.IsNullOrEmpty(world)||string.IsNullOrEmpty(profile)||capacity<1||capacity>1024)throw new ArgumentException("Summary identity/capacity");this.root=root;this.capacity=capacity;identity=world+"/"+profile;Directory.CreateDirectory(root);}
  private string PathFor(ChunkCoordinate c){return Path.Combine(root,c.X+"_"+c.Z+".lod1");}
  private void Remember(ChunkCoordinate c,float[] heights){if(cache.ContainsKey(c)){cache[c]=heights;return;}if(cache.Count==capacity)cache.Remove(order.Dequeue());cache.Add(c,heights);order.Enqueue(c);}
  public void Remove(ChunkCoordinate c){lock(gate){if(!File.Exists(PathFor(c)))return;File.Delete(PathFor(c));cache.Clear();order.Clear();changes.Add(c);revision++;}}
  public void Save(ChunkCoordinate c,float[] heights)
  {
   if(heights==null||heights.Length!=256)throw new ArgumentException("Exactly 256 native column tops required.");foreach(float h in heights)if(float.IsNaN(h)||float.IsInfinity(h)||h<0||h>256)throw new ArgumentException("Invalid native column top.");
   lock(gate){byte[] payload;using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,Encoding.UTF8,true)){w.Write("IWE-LOD-SURFACE-1");w.Write(identity);w.Write(c.X);w.Write(c.Z);foreach(float h in heights)w.Write(h);}payload=ms.ToArray();}
    string path=PathFor(c);if(File.Exists(path)){var existing=Height(c.X*16,c.Z*16);float[] old;if(existing.HasValue&&cache.TryGetValue(c,out old)){bool same=true;for(int i=0;i<256;i++)if(old[i]!=heights[i]){same=false;break;}if(same)return;}}
    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(payload,0,payload.Length);using(var sha=SHA256.Create()){var sum=sha.ComputeHash(payload);f.Write(sum,0,sum.Length);}f.Flush(true);}if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);Remember(c,(float[])heights.Clone());changes.Add(c);revision++;}finally{if(File.Exists(temp))File.Delete(temp);}
   }
  }
  // Called by CPU workers only: at most one small 1KB summary file, never a .7rg region or native chunk.
  public float? Height(long x,long z)
  {
   var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,16),CoordinateConverter.FloorDivide(z,16));lock(gate){float[] values;if(!cache.TryGetValue(c,out values)){
    string path=PathFor(c);if(!File.Exists(path))return null;long length=new FileInfo(path).Length;if(length<32||length>4096)throw new InvalidDataException("LOD summary size");byte[] bytes=File.ReadAllBytes(path);if(bytes.Length<32||bytes.Length>4096)throw new InvalidDataException("LOD summary size");
    using(var sha=SHA256.Create()){var sum=sha.ComputeHash(bytes,0,bytes.Length-32);for(int i=0;i<32;i++)if(sum[i]!=bytes[bytes.Length-32+i])throw new InvalidDataException("LOD summary checksum");}
    using(var ms=new MemoryStream(bytes,0,bytes.Length-32))using(var r=new BinaryReader(ms)){if(r.ReadString()!="IWE-LOD-SURFACE-1"||r.ReadString()!=identity||r.ReadInt64()!=c.X||r.ReadInt64()!=c.Z)throw new InvalidDataException("LOD summary identity");values=new float[256];for(int i=0;i<256;i++){values[i]=r.ReadSingle();if(float.IsNaN(values[i])||values[i]<0||values[i]>256)throw new InvalidDataException("LOD summary height");}if(ms.Position!=ms.Length)throw new InvalidDataException("LOD summary trailing data");}Remember(c,values);
   }return values[(int)CoordinateConverter.PositiveRemainder(z,16)*16+(int)CoordinateConverter.PositiveRemainder(x,16)];}
  }
 }
}
