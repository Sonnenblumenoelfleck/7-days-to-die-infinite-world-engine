using System;using System.IO;using System.IO.Compression;using System.Security.Cryptography;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Static voxel values only: no entities, AI, physics, loot or tile-entity instances.
 public struct StaticVoxel : IEquatable<StaticVoxel>
 {
  public ushort WaterMass;public uint Raw;public int Damage;public sbyte Density;public long Textures;
  public bool Equals(StaticVoxel v){return WaterMass==v.WaterMass&&Raw==v.Raw&&Damage==v.Damage&&Density==v.Density&&Textures==v.Textures;}
 }
 public sealed class StaticBlockSnapshot
 {
  public const int Volume=65536;public readonly ChunkCoordinate Chunk;public readonly StaticVoxel[] Blocks;public readonly byte[] Biomes;public readonly string Source;public readonly long Revision;
  public StaticBlockSnapshot(ChunkCoordinate chunk,StaticVoxel[] blocks,byte[] biomes,long revision,string source){if(blocks==null||blocks.Length!=Volume||biomes==null||biomes.Length!=256||revision<0)throw new ArgumentException("Static snapshot dimensions/revision");Chunk=chunk;Blocks=blocks;Biomes=biomes;Revision=revision;Source=source;}
  public static int Index(int x,int y,int z){if(x<0||x>=16||z<0||z>=16||y<0||y>=256)throw new ArgumentOutOfRangeException("block position");return (z*16+x)*256+y;}
  public StaticVoxel At(int x,int y,int z){return Blocks[Index(x,y,z)];}
  public byte[] Encode(string identity){using(var output=new MemoryStream()){using(var zip=new GZipStream(output,CompressionMode.Compress,true))using(var w=new BinaryWriter(zip)){w.Write("IWE-STATIC-BLOCKS-2");w.Write(identity);w.Write(Chunk.X);w.Write(Chunk.Z);w.Write(Revision);w.Write(Source);w.Write(Biomes);for(int i=0;i<Volume;){int end=i+1;while(end<Volume&&end-i<65535&&Blocks[end].Equals(Blocks[i]))end++;var v=Blocks[i];w.Write((ushort)(end-i));w.Write(v.Raw);w.Write(v.Damage);w.Write(v.Density);w.Write(v.Textures);w.Write(v.WaterMass);i=end;}}return output.ToArray();}}
  private static string Text(BinaryReader r,int max){int length=0,shift=0;while(true){byte b=r.ReadByte();if(shift>21)throw new InvalidDataException("Snapshot string length");length|=(b&127)<<shift;if(length>max)throw new InvalidDataException("Snapshot string budget");if((b&128)==0)break;shift+=7;}var bytes=r.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();return new System.Text.UTF8Encoding(false,true).GetString(bytes);}
  public static StaticBlockSnapshot Decode(byte[] bytes,string identity){if(bytes==null||bytes.Length>2*1024*1024)throw new InvalidDataException("Snapshot byte budget");using(var input=new MemoryStream(bytes))using(var zip=new GZipStream(input,CompressionMode.Decompress))using(var r=new BinaryReader(zip)){if(Text(r,64)!="IWE-STATIC-BLOCKS-2"||Text(r,512)!=identity)throw new InvalidDataException("Static snapshot identity");var chunk=new ChunkCoordinate(r.ReadInt64(),r.ReadInt64());long revision=r.ReadInt64();string source=Text(r,128);var biomes=r.ReadBytes(256);var blocks=new StaticVoxel[Volume];int at=0;while(at<Volume){int count=r.ReadUInt16();if(count==0||count>Volume-at)throw new InvalidDataException("Static snapshot run length");var v=new StaticVoxel{Raw=r.ReadUInt32(),Damage=r.ReadInt32(),Density=r.ReadSByte(),Textures=r.ReadInt64(),WaterMass=r.ReadUInt16()};for(int i=0;i<count;i++)blocks[at++]=v;}if(r.Read()!=-1)throw new InvalidDataException("Static snapshot trailing data");return new StaticBlockSnapshot(chunk,blocks,biomes,revision,source);}}
  public string ContentHash(){using(var h=SHA256.Create())using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true)){w.Write(Biomes);foreach(var v in Blocks){w.Write(v.Raw);w.Write(v.Damage);w.Write(v.Density);w.Write(v.Textures);w.Write(v.WaterMass);}}return BitConverter.ToString(h.ComputeHash(ms.ToArray())).Replace("-","").ToLowerInvariant();}}
 }
 public sealed class StaticSnapshotStore
 {
  private readonly string root,identity;private readonly long budget;private readonly object gate=new object();public long Hits,Misses,RevisionMismatches,Discarded;
  public StaticSnapshotStore(string root,string world,string profile,long budget=268435456){this.root=root;identity=world+"/"+profile+"/static-blocks-v2";this.budget=budget;if(budget<2097152)throw new ArgumentOutOfRangeException("budget");Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  public string Identity{get{return identity;}}
  private string PathFor(ChunkCoordinate c){return Path.Combine(root,c.X+"_"+c.Z+".blocks1");}
  /// <summary>Null when there is no usable entry. These files only repeat what the world already stores, so a damaged one is removed and built again.</summary>
  public StaticBlockSnapshot Read(ChunkCoordinate c,long? revision=null){lock(gate){string p=PathFor(c);if(!File.Exists(p)){Misses++;return null;}StaticBlockSnapshot s;
   try{if(new FileInfo(p).Length>2097152)throw new InvalidDataException("Snapshot disk budget");s=StaticBlockSnapshot.Decode(File.ReadAllBytes(p),identity);if(!s.Chunk.Equals(c))throw new InvalidDataException("Snapshot coordinate mismatch");}
   catch(Exception e)when(FaultPolicy.Handleable(e)&&!FaultPolicy.Transient(e)){Discarded++;Misses++;ServerHealth.Current.CacheFailed();AtomicFile.Discard(p);total=-1;return null;}
   if(revision.HasValue&&s.Revision!=revision.Value){RevisionMismatches++;return null;}Hits++;try{File.SetLastWriteTimeUtc(p,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}return s;}}
  // Size and number are known after the first listing. The directory is listed again only when a limit is exceeded or a file was discarded.
  private long total=-1;private int count;private const int MaximumFiles=4096;public int Listings{get;private set;}
  public void Write(StaticBlockSnapshot snapshot){var bytes=snapshot.Encode(identity);lock(gate){string path=PathFor(snapshot.Chunk);if(total<0)Count();var old=new FileInfo(path);long before=old.Exists?old.Length:-1;AtomicFile.Write(path,bytes);total+=bytes.Length-Math.Max(0,before);if(before<0)count++;if(total>budget||count>MaximumFiles)Trim();}}
  private FileInfo[] Count(){Listings++;var files=new DirectoryInfo(root).GetFiles("*.blocks1");total=0;foreach(var f in files)total+=f.Length;count=files.Length;return files;}
  // Oldest first, down to nine tenths, so that a full cache is not listed for every further entry.
  private void Trim(){var files=Count();Array.Sort(files,(a,b)=>a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));long limit=budget/10*9;foreach(var f in files){if(total<=limit&&count<=MaximumFiles/10*9)break;long length=f.Length;if(AtomicFile.Discard(f.FullName)){total-=length;count--;}}}
 }
}
