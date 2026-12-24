using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Generated LOD tiles on disk, one bounded directory per world. A file only
 /// counts if world, profile, generator and format are the ones it was written
 /// for; anything else, and any damage, is recomputed. Player changes are never
 /// written here, so a cached tile cannot bring back a felled tree.
 /// </summary>
 public sealed class LodTileStore
 {
  private const uint Magic=0x5431454c;private const int Header=4+32+8+8+4+4+4;private const string Extension=".lod10";
  private sealed class Entry{public long Bytes;public long Used;}
  private readonly string root;private readonly byte[] identity;private readonly long capacity;private readonly object gate=new object();private readonly Dictionary<ProceduralTile,Entry> entries=new Dictionary<ProceduralTile,Entry>();private long bytes,clock,hits,misses,rejected,failures,evictions;
  public long Hits{get{return Interlocked.Read(ref hits);}}public long Misses{get{return Interlocked.Read(ref misses);}}public long Rejected{get{return Interlocked.Read(ref rejected);}}public long WriteFailures{get{return Interlocked.Read(ref failures);}}public long Evictions{get{return Interlocked.Read(ref evictions);}}
  public long Bytes{get{lock(gate)return bytes;}}public int Count{get{lock(gate)return entries.Count;}}
  public static string Identity(string world,string profile,string generator){return "world="+world+"\nprofile="+profile+"\ngenerator="+generator+"\ntile="+LodTileBuilder.Version;}
  public LodTileStore(string root,string identity,long capacityBytes)
  {
   if(string.IsNullOrEmpty(root)||string.IsNullOrEmpty(identity)||capacityBytes<65536)throw new ArgumentException("LOD store identity/budget");this.root=root;capacity=capacityBytes;using(var sha=SHA256.Create())this.identity=sha.ComputeHash(Encoding.UTF8.GetBytes(identity));Directory.CreateDirectory(root);
   foreach(var f in new DirectoryInfo(root).GetFiles("*"+Extension).OrderBy(f=>f.LastWriteTimeUtc)){ProceduralTile key;if(!Parse(f.Name,out key))continue;entries[key]=new Entry{Bytes=f.Length,Used=++clock};bytes+=f.Length;}
   // Leftovers of a process that ended while writing.
   foreach(var f in new DirectoryInfo(root).GetFiles("*"+Extension+".*.tmp"))if(f.LastWriteTimeUtc<DateTime.UtcNow.AddHours(-1))Quiet(()=>f.Delete());Trim();
  }
  private string PathFor(ProceduralTile t){return Path.Combine(root,t.X+"_"+t.Z+"_"+t.Level+Extension);}
  private static bool Parse(string name,out ProceduralTile key){key=default(ProceduralTile);var p=name.Substring(0,name.Length-Extension.Length).Split('_');long x,z;int l;if(p.Length!=3||!long.TryParse(p[0],out x)||!long.TryParse(p[1],out z)||!int.TryParse(p[2],out l)||l<0||l>7)return false;key=new ProceduralTile(x,z,l);return true;}
  private static bool Quiet(Action action){try{action();return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
  public bool MayHave(ProceduralTile key){lock(gate)return entries.ContainsKey(key);}
  /// <summary>Null if there is no usable tile of this resolution.</summary>
  public LodTile Read(ProceduralTile key,int cells,int treeShare)
  {
   try
   {
    // Under the lock, so that a file is never replaced or evicted while it is read.
    byte[] file;lock(gate){Entry entry;if(!entries.TryGetValue(key,out entry)){Interlocked.Increment(ref misses);return null;}entry.Used=++clock;file=File.ReadAllBytes(PathFor(key));}bool other;var tile=Decode(file,key,cells,treeShare,out other);if(tile==null){Interlocked.Increment(ref misses);if(!other)Drop(key);return null;}Interlocked.Increment(ref hits);Quiet(()=>File.SetLastWriteTimeUtc(PathFor(key),DateTime.UtcNow));return tile;
   }
   catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}catch(ArgumentException){}catch(OverflowException){}
   Interlocked.Increment(ref rejected);Interlocked.Increment(ref misses);Drop(key);return null;
  }
  public bool Write(LodTile tile)
  {
   if(tile.Stage!=LodTileStage.Complete)throw new ArgumentException("Only complete generated tiles are stored");foreach(float h in tile.Heights)if(!(h>=0&&h<256)){Interlocked.Increment(ref failures);return false;}byte[] data=Encode(tile);if(data.Length>capacity)return false;string path=PathFor(tile.Key),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   bool done=Quiet(()=>{using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(data,0,data.Length);lock(gate){if(File.Exists(path))File.Delete(path);File.Move(temp,path);Entry old;if(entries.TryGetValue(tile.Key,out old))bytes-=old.Bytes;entries[tile.Key]=new Entry{Bytes=data.Length,Used=++clock};bytes+=data.Length;}});
   if(!done){Interlocked.Increment(ref failures);Quiet(()=>File.Delete(temp));return false;}Trim();return true;
  }
  private void Drop(ProceduralTile key){lock(gate){Entry e;if(!entries.TryGetValue(key,out e))return;entries.Remove(key);bytes-=e.Bytes;Quiet(()=>File.Delete(PathFor(key)));}}
  // Oldest use first, down to 7/8, so that not every write has to look again.
  private void Trim(){lock(gate){if(bytes<=capacity)return;foreach(var p in entries.OrderBy(p=>p.Value.Used).ToArray()){if(bytes<=capacity/8*7)break;entries.Remove(p.Key);bytes-=p.Value.Bytes;Interlocked.Increment(ref evictions);Quiet(()=>File.Delete(PathFor(p.Key)));}}}

  private byte[] Encode(LodTile tile)
  {
   byte[] body;using(var ms=new MemoryStream()){using(var z=new DeflateStream(ms,CompressionMode.Compress,true))using(var buffer=new BufferedStream(z,65536))using(var w=new BinaryWriter(buffer))
   {
    // Height differences to the plane through three neighbours, low bytes first.
    int n=tile.Cells+3;var low=new byte[n*n];var high=new byte[n*n];for(int i=0;i<n*n;i++){int x=i%n;int guess=x>0&&i>=n?Q(tile.Heights[i-1])+Q(tile.Heights[i-n])-Q(tile.Heights[i-n-1]):x>0?Q(tile.Heights[i-1]):i>=n?Q(tile.Heights[i-n]):0;int d=(short)(Q(tile.Heights[i])-guess);d=(d<<1)^(d>>31);low[i]=(byte)d;high[i]=(byte)(d>>8);}w.Write(high);w.Write(low);w.Write(tile.Materials);w.Write(tile.Paving!=null);if(tile.Paving!=null){w.Write(tile.Paving);w.Write(tile.PavingMaterial);}
    w.Write(tile.Water.Reaches.Length);foreach(var r in tile.Water.Reaches){w.Write(r.X0);w.Write(r.Z0);w.Write(r.X1);w.Write(r.Z1);w.Write(r.Y0);w.Write(r.Y1);w.Write(r.Half0);w.Write(r.Half1);}w.Write(tile.Water.LakeVertices.Length);foreach(float v in tile.Water.LakeVertices)w.Write(v);w.Write(tile.Water.LakeIndices.Length);foreach(int v in tile.Water.LakeIndices)w.Write(v);
    w.Write(tile.Forest.Share);w.Write(tile.Forest.Count);foreach(ushort v in tile.Forest.X)w.Write(v);foreach(ushort v in tile.Forest.Z)w.Write(v);w.Write(tile.Forest.Species);
    w.Write(tile.Structures.Sites.Length);foreach(var s in tile.Structures.Sites){w.Write(s.X);w.Write(s.Z);w.Write((short)s.Y);w.Write((ushort)s.Prefab);}w.Write(tile.Structures.Decks.Length);foreach(var d in tile.Structures.Decks){w.Write(d.X0);w.Write(d.Z0);w.Write(d.Y0);w.Write(d.X1);w.Write(d.Z1);w.Write(d.Y1);}
   }body=ms.ToArray();}
   using(var ms=new MemoryStream(Header+body.Length+32))using(var w=new BinaryWriter(ms)){w.Write(Magic);w.Write(identity);w.Write(tile.Key.X);w.Write(tile.Key.Z);w.Write(tile.Key.Level);w.Write(tile.Cells);w.Write(tile.Forest.Share);w.Write(body);w.Flush();byte[] hash;using(var sha=SHA256.Create())hash=sha.ComputeHash(ms.GetBuffer(),0,(int)ms.Length);w.Write(hash);w.Flush();return ms.ToArray();}
  }
  private static int Q(float height){return (int)(height*256+.5f);}
  // Null: intact, but for another resolution (other=true) or another generator (other=false).
  private LodTile Decode(byte[] file,ProceduralTile key,int cells,int treeShare,out bool other)
  {
   other=false;if(file.Length<Header+33)throw new InvalidDataException("LOD tile size");using(var sha=SHA256.Create()){var hash=sha.ComputeHash(file,0,file.Length-32);for(int i=0;i<32;i++)if(hash[i]!=file[file.Length-32+i])throw new InvalidDataException("LOD tile checksum");}
   using(var r=new BinaryReader(new MemoryStream(file,0,file.Length-32))){if(r.ReadUInt32()!=Magic)return null;var id=r.ReadBytes(32);for(int i=0;i<32;i++)if(id[i]!=identity[i])return null;if(r.ReadInt64()!=key.X||r.ReadInt64()!=key.Z||r.ReadInt32()!=key.Level)throw new InvalidDataException("LOD tile address");int n=r.ReadInt32(),share=r.ReadInt32();if(n!=cells||share!=treeShare){other=true;return null;}}
   using(var r=new BinaryReader(new BufferedStream(new DeflateStream(new MemoryStream(file,Header,file.Length-Header-32),CompressionMode.Decompress),65536)))
   {
    int n=cells+3;var high=Bytes_(r,n*n);var low=Bytes_(r,n*n);var q=new int[n*n];var heights=new float[n*n];for(int i=0;i<q.Length;i++){int d=low[i]|high[i]<<8;d=(d>>1)^-(d&1);int x=i%n;int guess=x>0&&i>=n?q[i-1]+q[i-n]-q[i-n-1]:x>0?q[i-1]:i>=n?q[i-n]:0;q[i]=(guess+d)&65535;heights[i]=q[i]/256f;}
    int m=(cells+1)*(cells+1);var materials=Bytes_(r,m);foreach(byte b in materials)if(b>=AdvancedWorldGenerator.BlockNames.Length)throw new InvalidDataException("LOD tile material");byte[] paving=null,surface=null;if(r.ReadBoolean()){paving=Bytes_(r,m);surface=Bytes_(r,m);foreach(byte b in surface)if(b>=AdvancedWorldGenerator.BlockNames.Length)throw new InvalidDataException("LOD tile paving");}
    var reaches=new LodWater.Reach[Count_(r,1<<20)];for(int i=0;i<reaches.Length;i++)reaches[i]=new LodWater.Reach{X0=r.ReadSingle(),Z0=r.ReadSingle(),X1=r.ReadSingle(),Z1=r.ReadSingle(),Y0=r.ReadSingle(),Y1=r.ReadSingle(),Half0=r.ReadSingle(),Half1=r.ReadSingle()};var vertices=new float[Count_(r,1<<22)];for(int i=0;i<vertices.Length;i++)vertices[i]=r.ReadSingle();var indices=new int[Count_(r,1<<22)];for(int i=0;i<indices.Length;i++)indices[i]=r.ReadInt32();
    int treeLevel=r.ReadInt32(),count=Count_(r,1<<22);var tx=new ushort[count];var tz=new ushort[count];for(int i=0;i<count;i++)tx[i]=r.ReadUInt16();for(int i=0;i<count;i++)tz[i]=r.ReadUInt16();var species=Bytes_(r,count);
    var sites=new LodStructures.Site[Count_(r,1<<18)];for(int i=0;i<sites.Length;i++)sites[i]=new LodStructures.Site{X=r.ReadInt32(),Z=r.ReadInt32(),Y=r.ReadInt16(),Prefab=r.ReadUInt16()};var decks=new LodStructures.Deck[Count_(r,1<<18)];for(int i=0;i<decks.Length;i++)decks[i]=new LodStructures.Deck{X0=r.ReadSingle(),Z0=r.ReadSingle(),Y0=r.ReadSingle(),X1=r.ReadSingle(),Z1=r.ReadSingle(),Y1=r.ReadSingle()};
    return new LodTile(key,LodTileStage.Complete,cells,heights,materials,paving,surface,new LodWater(reaches,vertices,indices),new LodForest(treeLevel,tx,tz,species),new LodStructures(sites,decks));
   }
  }
  private static byte[] Bytes_(BinaryReader r,int count){var b=r.ReadBytes(count);if(b.Length!=count)throw new InvalidDataException("LOD tile truncated");return b;}
  private static int Count_(BinaryReader r,int limit){int n=r.ReadInt32();if(n<0||n>limit)throw new InvalidDataException("LOD tile count");return n;}
 }
 /// <summary>Generated tiles in memory, bounded by bytes. Thread safe.</summary>
 public sealed class LodTileMemory
 {
  private readonly long capacity;private readonly object gate=new object();private readonly Dictionary<ProceduralTile,LinkedListNode<LodTile>> map=new Dictionary<ProceduralTile,LinkedListNode<LodTile>>();private readonly LinkedList<LodTile> order=new LinkedList<LodTile>();private long bytes;public long Hits,Misses;
  public LodTileMemory(long capacityBytes){if(capacityBytes<1)throw new ArgumentOutOfRangeException("capacityBytes");capacity=capacityBytes;}
  public long Bytes{get{lock(gate)return bytes;}}public int Count{get{lock(gate)return map.Count;}}
  public LodTile Get(ProceduralTile key,int cells,int treeShare){lock(gate){LinkedListNode<LodTile> n;if(!map.TryGetValue(key,out n)||n.Value.Cells!=cells||n.Value.Forest.Share!=treeShare){Misses++;return null;}Hits++;order.Remove(n);order.AddFirst(n);return n.Value;}}
  public void Put(LodTile tile){if(tile.Stage!=LodTileStage.Complete)return;lock(gate){LinkedListNode<LodTile> n;if(map.TryGetValue(tile.Key,out n)){bytes-=n.Value.Bytes;order.Remove(n);}map[tile.Key]=order.AddFirst(tile);bytes+=tile.Bytes;while(bytes>capacity&&order.Count>1){var last=order.Last.Value;order.RemoveLast();map.Remove(last.Key);bytes-=last.Bytes;}}}
  public void Clear(){lock(gate){map.Clear();order.Clear();bytes=0;}}
 }
}
