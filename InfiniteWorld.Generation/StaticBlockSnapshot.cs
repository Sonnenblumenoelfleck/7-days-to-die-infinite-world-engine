using System;using System.IO;using System.Threading;using System.IO.Compression;using System.Security.Cryptography;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Static voxel values only: no entities, AI, physics, loot or tile-entity instances.
 public struct StaticVoxel : IEquatable<StaticVoxel>
 {
  public ushort WaterMass;public uint Raw;public int Damage;public sbyte Density;public long Textures;
  public bool Equals(StaticVoxel v){return WaterMass==v.WaterMass&&Raw==v.Raw&&Damage==v.Damage&&Density==v.Density&&Textures==v.Textures;}
  public override bool Equals(object other){return other is StaticVoxel&&Equals((StaticVoxel)other);}public override int GetHashCode(){unchecked{return (((((int)Raw*397)^Damage)*397^Density)*397^Textures.GetHashCode())*397^WaterMass;}}
 }
 /// <summary>
 /// Blocks of one chunk. A chunk has few different voxels, so it keeps each of them once and one short number per place; the empty space above the
 /// highest place is not stored at all. Immutable: the given array is copied and may be used again.
 /// </summary>
 public sealed class StaticBlockSnapshot
 {
  public const int Volume=65536;public readonly ChunkCoordinate Chunk;public readonly byte[] Biomes;public readonly string Source;public readonly long Revision;
  private readonly StaticVoxel[] palette;private readonly ushort[] cells;private readonly int top;private string hash;
  public StaticBlockSnapshot(ChunkCoordinate chunk,StaticVoxel[] blocks,byte[] biomes,long revision,string source)
  {
   if(blocks==null||blocks.Length!=Volume||biomes==null||biomes.Length!=256||revision<0)throw new ArgumentException("Static snapshot dimensions/revision");Chunk=chunk;Biomes=biomes;Revision=revision;Source=source;
   // Entry 0 is the voxel of the highest layer. Everything above "top" equals it in all columns.
   var above=blocks[255];int high=0;for(int c=0;c<Volume;c+=256){int y=255;while(y>=high&&blocks[c+y].Equals(above))y--;if(y>=high)high=y+1;}
   top=high;cells=new ushort[256*high];var list=kinds??(kinds=new System.Collections.Generic.List<StaticVoxel>(256));list.Clear();list.Add(above);var known=numbers??(numbers=new System.Collections.Generic.Dictionary<StaticVoxel,int>(256));known.Clear();known.Add(above,0);var last=above;int kind=0,at=0;
   for(int c=0;c<Volume;c+=256)for(int y=0;y<high;y++){int i=c+y;if(!blocks[i].Equals(last)){last=blocks[i];if(!known.TryGetValue(last,out kind)){kind=list.Count;known.Add(last,kind);list.Add(last);}}cells[at++]=(ushort)kind;}
   palette=list.ToArray();
  }
  private StaticBlockSnapshot(ChunkCoordinate chunk,StaticVoxel[] palette,ushort[] cells,int top,byte[] biomes,long revision,string source){Chunk=chunk;this.palette=palette;this.cells=cells;this.top=top;Biomes=biomes;Revision=revision;Source=source;}
  /// <summary>The same blocks under another revision and source; nothing is copied.</summary>
  public StaticBlockSnapshot As(long revision,string source){if(revision<0)throw new ArgumentOutOfRangeException("revision");return new StaticBlockSnapshot(Chunk,palette,cells,top,Biomes,revision,source){hash=hash};}
  public static int Index(int x,int y,int z){if(x<0||x>=16||z<0||z>=16||y<0||y>=256)throw new ArgumentOutOfRangeException("block position");return (z*16+x)*256+y;}
  public StaticVoxel At(int x,int y,int z){return palette[Kind(x,y,z)];}
  /// <summary>Number of the voxel in the list of different ones.</summary>
  public int Kind(int x,int y,int z){if(((x|z)&~15)!=0||(y&~255)!=0)throw new ArgumentOutOfRangeException("block position");return y<top?cells[(z*16+x)*top+y]:0;}
  public int Kinds{get{return palette.Length;}}public StaticVoxel Voxel(int kind){return palette[kind];}
  /// <summary>Layers that are stored; above them every voxel is number 0.</summary>
  public int Top{get{return top;}}
  /// <summary>The numbers, column by column (z*16+x), each from the bottom to Top. Not to be changed.</summary>
  public ushort[] Cells{get{return cells;}}
  /// <summary>All voxels in the order of Index. Makes a new array; for tools and tests.</summary>
  public StaticVoxel[] Blocks{get{var all=new StaticVoxel[Volume];for(int c=0;c<256;c++)for(int y=0;y<256;y++)all[c*256+y]=palette[y<top?cells[c*top+y]:0];return all;}}
  /// <summary>Bytes in memory.</summary>
  public long Bytes{get{return palette.Length*32L+cells.Length*2L+512;}}
  private int Run(int i,int most){int kind=(i&255)<top?cells[(i>>8)*top+(i&255)]:0,end=i+1;while(end<Volume&&end-i<most&&((end&255)<top?cells[(end>>8)*top+(end&255)]:0)==kind)end++;return end-i;}
  // The form for the network. Its bytes are part of the contract between client and server.
  public byte[] Encode(string identity){using(var output=new MemoryStream()){using(var zip=new GZipStream(output,CompressionMode.Compress,true))using(var w=new BinaryWriter(zip)){w.Write("IWE-STATIC-BLOCKS-2");w.Write(identity);w.Write(Chunk.X);w.Write(Chunk.Z);w.Write(Revision);w.Write(Source);w.Write(Biomes);for(int i=0;i<Volume;){int run=Run(i,65535);var v=palette[(i&255)<top?cells[(i>>8)*top+(i&255)]:0];w.Write((ushort)run);w.Write(v.Raw);w.Write(v.Damage);w.Write(v.Density);w.Write(v.Textures);w.Write(v.WaterMass);i+=run;}}return output.ToArray();}}
  private static string Text(BinaryReader r,int max){int length=0,shift=0;while(true){byte b=r.ReadByte();if(shift>21)throw new InvalidDataException("Snapshot string length");length|=(b&127)<<shift;if(length>max)throw new InvalidDataException("Snapshot string budget");if((b&128)==0)break;shift+=7;}var bytes=r.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();return new System.Text.UTF8Encoding(false,true).GetString(bytes);}
  public static StaticBlockSnapshot Decode(byte[] bytes,string identity){if(bytes==null||bytes.Length>2*1024*1024)throw new InvalidDataException("Snapshot byte budget");using(var input=new MemoryStream(bytes))using(var zip=new GZipStream(input,CompressionMode.Decompress))using(var r=new BinaryReader(zip)){if(Text(r,64)!="IWE-STATIC-BLOCKS-2"||Text(r,512)!=identity)throw new InvalidDataException("Static snapshot identity");var chunk=new ChunkCoordinate(r.ReadInt64(),r.ReadInt64());long revision=r.ReadInt64();string source=Text(r,128);var biomes=r.ReadBytes(256);var blocks=Scratch();int at=0;while(at<Volume){int count=r.ReadUInt16();if(count==0||count>Volume-at)throw new InvalidDataException("Static snapshot run length");var v=new StaticVoxel{Raw=r.ReadUInt32(),Damage=r.ReadInt32(),Density=r.ReadSByte(),Textures=r.ReadInt64(),WaterMass=r.ReadUInt16()};for(int i=0;i<count;i++)blocks[at++]=v;}if(r.Read()!=-1)throw new InvalidDataException("Static snapshot trailing data");return new StaticBlockSnapshot(chunk,blocks,biomes,revision,source);}}
  [ThreadStatic]private static System.Collections.Generic.List<StaticVoxel> kinds;[ThreadStatic]private static System.Collections.Generic.Dictionary<StaticVoxel,int> numbers;
  [ThreadStatic]private static StaticVoxel[] scratch;
  /// <summary>One work array per thread with old contents. Valid until the next call on the same thread.</summary>
  public static StaticVoxel[] Scratch(){return scratch??(scratch=new StaticVoxel[Volume]);}
  /// <summary>Equal for equal biomes and blocks, whatever the revision and source.</summary>
  public string ContentHash(){if(hash!=null)return hash;var all=new byte[8+256+palette.Length*VoxelBytes+cells.Length*2];int at=0;Put(all,ref at,top,4);Put(all,ref at,palette.Length,4);Buffer.BlockCopy(Biomes,0,all,at,256);at+=256;foreach(var v in palette)Put(all,ref at,v);Buffer.BlockCopy(cells,0,all,at,cells.Length*2);using(var h=SHA256.Create())return hash=BitConverter.ToString(h.ComputeHash(all)).Replace("-","").ToLowerInvariant();}
  private const int VoxelBytes=19,Magic=0x33425749;// "IWB3"
  private static void Put(byte[] to,ref int at,long value,int bytes){for(int i=0;i<bytes;i++)to[at++]=(byte)(value>>(8*i));}
  private static void Put(byte[] to,ref int at,StaticVoxel v){Put(to,ref at,v.Raw,4);Put(to,ref at,v.Damage,4);Put(to,ref at,v.Density,1);Put(to,ref at,v.Textures,8);Put(to,ref at,v.WaterMass,2);}
  private static long Get(byte[] from,ref int at,int bytes){if(at>from.Length-bytes)throw new EndOfStreamException();long v=0;for(int i=0;i<bytes;i++)v|=(long)from[at++]<<(8*i);return v;}
  /// <summary>The form for the local disk: checksum, then runs of equal voxels per column. Not compressed further, because reading and writing count here.</summary>
  public byte[] Pack(string identity)
  {
   var name=System.Text.Encoding.UTF8.GetBytes(identity);var origin=System.Text.Encoding.UTF8.GetBytes(Source);int runs=0;for(int c=0;c<256;c++)for(int y=0;y<top;y++)if(y==0||cells[c*top+y]!=cells[c*top+y-1])runs++;
   var to=new byte[12+4+name.Length+4+origin.Length+24+256+12+palette.Length*VoxelBytes+runs*3];int at=12;Put(to,ref at,name.Length,4);Buffer.BlockCopy(name,0,to,at,name.Length);at+=name.Length;Put(to,ref at,origin.Length,4);Buffer.BlockCopy(origin,0,to,at,origin.Length);at+=origin.Length;
   Put(to,ref at,Chunk.X,8);Put(to,ref at,Chunk.Z,8);Put(to,ref at,Revision,8);Buffer.BlockCopy(Biomes,0,to,at,256);at+=256;Put(to,ref at,top,4);Put(to,ref at,palette.Length,4);Put(to,ref at,runs,4);foreach(var v in palette)Put(to,ref at,v);
   for(int c=0;c<256;c++)for(int y=0;y<top;){int end=y+1;while(end<top&&cells[c*top+end]==cells[c*top+y])end++;to[at++]=(byte)(end-y-1);Put(to,ref at,cells[c*top+y],2);y=end;}
   int head=0;Put(to,ref head,Magic,4);Put(to,ref head,unchecked((long)FastChecksum.Of(to,12,to.Length-12)),8);return to;
  }
  public static StaticBlockSnapshot Unpack(byte[] from,string identity)
  {
   int at=0;if(from==null||from.Length<12||Get(from,ref at,4)!=Magic||unchecked((ulong)Get(from,ref at,8))!=FastChecksum.Of(from,12,from.Length-12))throw new InvalidDataException("Static snapshot checksum");
   if(Words(from,ref at)!=identity)throw new InvalidDataException("Static snapshot identity");string source=Words(from,ref at);var chunk=new ChunkCoordinate(Get(from,ref at,8),Get(from,ref at,8));long revision=Get(from,ref at,8);if(revision<0||at>from.Length-256)throw new InvalidDataException("Static snapshot header");
   var biomes=new byte[256];Buffer.BlockCopy(from,at,biomes,0,256);at+=256;int top=(int)Get(from,ref at,4),kinds=(int)Get(from,ref at,4),runs=(int)Get(from,ref at,4);if(top<0||top>256||kinds<1||kinds>65536||runs<0||runs>256*top||at+(long)kinds*VoxelBytes+runs*3L!=from.Length)throw new InvalidDataException("Static snapshot dimensions");
   var palette=new StaticVoxel[kinds];for(int i=0;i<kinds;i++)palette[i]=new StaticVoxel{Raw=(uint)Get(from,ref at,4),Damage=(int)Get(from,ref at,4),Density=(sbyte)Get(from,ref at,1),Textures=Get(from,ref at,8),WaterMass=(ushort)Get(from,ref at,2)};
   var cells=new ushort[256*top];int put=0;for(int i=0;i<runs;i++){int length=from[at]+1,kind=from[at+1]|from[at+2]<<8;at+=3;if(kind>=kinds||length>cells.Length-put||length>top-put%top)throw new InvalidDataException("Static snapshot run length");for(int end=put+length;put<end;)cells[put++]=(ushort)kind;}if(put!=cells.Length)throw new InvalidDataException("Static snapshot length");
   return new StaticBlockSnapshot(chunk,palette,cells,top,biomes,revision,source);
  }
  private static string Words(byte[] from,ref int at){int n=(int)Get(from,ref at,4);if(n<0||n>512||at>from.Length-n)throw new InvalidDataException("Static snapshot text");string s=System.Text.Encoding.UTF8.GetString(from,at,n);at+=n;return s;}
 }
 /// <summary>The snapshots used last, limited by their size. The caller locks.</summary>
 public sealed class SnapshotMemory
 {
  private readonly long limit;private readonly System.Collections.Generic.LinkedList<StaticBlockSnapshot> order=new System.Collections.Generic.LinkedList<StaticBlockSnapshot>();private readonly System.Collections.Generic.Dictionary<ChunkCoordinate,System.Collections.Generic.LinkedListNode<StaticBlockSnapshot>> known=new System.Collections.Generic.Dictionary<ChunkCoordinate,System.Collections.Generic.LinkedListNode<StaticBlockSnapshot>>();
  public SnapshotMemory(long limit){this.limit=limit;}public long Bytes{get;private set;}public int Count{get{return known.Count;}}
  public bool TryGetValue(ChunkCoordinate c,out StaticBlockSnapshot s){System.Collections.Generic.LinkedListNode<StaticBlockSnapshot> node;if(!known.TryGetValue(c,out node)){s=null;return false;}if(node!=order.Last){order.Remove(node);order.AddLast(node);}s=node.Value;return true;}
  public void Put(StaticBlockSnapshot s){Remove(s.Chunk);known.Add(s.Chunk,order.AddLast(s));Bytes+=s.Bytes;while(Bytes>limit&&known.Count>1)Remove(order.First.Value.Chunk);}
  public bool Remove(ChunkCoordinate c){System.Collections.Generic.LinkedListNode<StaticBlockSnapshot> node;if(!known.TryGetValue(c,out node))return false;known.Remove(c);order.Remove(node);Bytes-=node.Value.Bytes;return true;}
  public void Clear(){known.Clear();order.Clear();Bytes=0;}
 }
 /// <summary>
 /// Snapshots on the disk. They only repeat what the world or its generator knows. Reading, packing and checking happen outside the lock, so that
 /// several workers do not wait for each other; the lock covers the replacement of a file and the accounts of the folder.
 /// </summary>
 public sealed class StaticSnapshotStore
 {
  private const string Extension=".blocks3",Older=".blocks1";private readonly string root,identity;private readonly long budget;private readonly object gate=new object();public long Hits,Misses,RevisionMismatches,Discarded;
  public StaticSnapshotStore(string root,string world,string profile,long budget=268435456){this.root=root;identity=world+"/"+profile+"/static-blocks-v2";this.budget=budget;if(budget<2097152)throw new ArgumentOutOfRangeException("budget");Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  public string Identity{get{return identity;}}
  private string PathFor(ChunkCoordinate c,string extension){return Path.Combine(root,c.X+"_"+c.Z+extension);}
  /// <summary>Null when there is no usable entry. A damaged one is removed and built again. Files of older builds are still read.</summary>
  public StaticBlockSnapshot Read(ChunkCoordinate c,long? revision=null)
  {
   string p=PathFor(c,Extension);bool older=false;if(!File.Exists(p)){p=PathFor(c,Older);older=true;if(!File.Exists(p)){Interlocked.Increment(ref Misses);return null;}}StaticBlockSnapshot s;
   try{if(new FileInfo(p).Length>2097152)throw new InvalidDataException("Snapshot disk budget");var bytes=File.ReadAllBytes(p);s=older?StaticBlockSnapshot.Decode(bytes,identity):StaticBlockSnapshot.Unpack(bytes,identity);if(!s.Chunk.Equals(c))throw new InvalidDataException("Snapshot coordinate mismatch");}
   catch(FileNotFoundException){Interlocked.Increment(ref Misses);return null;}
   catch(Exception e)when(FaultPolicy.Handleable(e)&&!FaultPolicy.Transient(e)){Interlocked.Increment(ref Discarded);Interlocked.Increment(ref Misses);ServerHealth.Current.CacheFailed();lock(gate){AtomicFile.Discard(p);total=-1;}return null;}
   if(revision.HasValue&&s.Revision!=revision.Value){Interlocked.Increment(ref RevisionMismatches);return null;}Interlocked.Increment(ref Hits);try{File.SetLastWriteTimeUtc(p,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}return s;
  }
  // Size and number are known after the first listing. The directory is listed again only when a limit is exceeded or a file was discarded.
  private long total=-1;private int count;private const int MaximumFiles=8192;public int Listings{get;private set;}
  public void Write(StaticBlockSnapshot snapshot)
  {
   var bytes=snapshot.Pack(identity);if(bytes.Length>2097152)return;string path=PathFor(snapshot.Chunk,Extension),before=PathFor(snapshot.Chunk,Older);
   lock(gate){if(total<0)Count();var old=new FileInfo(path);long size=old.Exists?old.Length:-1;AtomicFile.WriteCache(path,bytes,bytes.Length);total+=bytes.Length-Math.Max(0,size);if(size<0)count++;var past=new FileInfo(before);if(past.Exists){long length=past.Length;if(AtomicFile.Discard(before)){total-=length;count--;}}if(total>budget||count>MaximumFiles)Trim();}
  }
  private FileInfo[] Count(){Listings++;var files=new DirectoryInfo(root).GetFiles("*.blocks?");total=0;foreach(var f in files)total+=f.Length;count=files.Length;return files;}
  // Oldest first, down to nine tenths, so that a full cache is not listed for every further entry.
  private void Trim(){var files=Count();Array.Sort(files,(a,b)=>a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));long limit=budget/10*9;foreach(var f in files){if(total<=limit&&count<=MaximumFiles/10*9)break;long length=f.Length;if(AtomicFile.Discard(f.FullName)){total-=length;count--;}}}
 }
}
