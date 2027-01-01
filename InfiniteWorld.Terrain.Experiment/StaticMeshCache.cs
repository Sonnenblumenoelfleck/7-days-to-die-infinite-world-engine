#if IWE_TERRAIN_CLIENT
using System;using System.IO;using System.IO.Compression;using System.Linq;using System.Collections.Generic;using System.Security.Cryptography;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Finished meshes of chunks near the player on the disk. Only derived data with a checksum: a damaged or old file is built again, saves are never touched.
 /// Several workers read at once; files are written behind the work, whole and one after another.
 /// </summary>
 internal sealed class StaticMeshCache
 {
  // Part of every name, so meshes of other rules are never found and leave the folder as the oldest files.
  private const string Format="iwe-near-mesh-4/",Extension=".mesh4";private const int Magic=0x344D5749,MaximumFiles=16384,MaximumFile=33554432,Head=16;
  private readonly long maximum;private readonly string root;private readonly object gate=new object();private readonly BackgroundWriter writer=new BackgroundWriter(256);private long total=-1;private int count;public long Hits,Misses;
  public StaticMeshCache(string root,long maximum=536870912){this.root=root;this.maximum=maximum;Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  public static string Hash(string text){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}
  // The number of a block may change with other mods or another version of the game; then all meshes are built again.
  private static string blocks;private static object known;private static readonly object blockGate=new object();
  private static string Blocks(){var list=Block.list;lock(blockGate){if(blocks!=null&&object.ReferenceEquals(known,list))return blocks;string text=Constants.cVersionInformation.LongString+"/"+string.Join(",",list.Select((b,i)=>b==null?"":i+"="+b.GetBlockName()).Where(s=>s!="").ToArray());blocks=Hash(text);known=list;return blocks;}}
  public string Key(string source,int detail){return Hash(Format+Blocks()+"/"+source+"/"+detail);}
  private string PathOf(string key){return Path.Combine(root,key+Extension);}
  public int Waiting{get{return writer.Pending;}}public long Dropped{get{return writer.Dropped;}}public bool Drain(int milliseconds){return writer.Drain(milliseconds);}
  public PackedMesh[] Read(string key,out byte[] biomes)
  {
   biomes=null;string path=PathOf(key);
   try
   {
    var info=new FileInfo(path);if(!info.Exists){Interlocked.Increment(ref Misses);return null;}if(info.Length>MaximumFile||info.Length<Head)throw new InvalidDataException();var meshes=Unpack(File.ReadAllBytes(path),key,out biomes);
    Interlocked.Increment(ref Hits);try{File.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}return meshes;
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){Interlocked.Increment(ref Misses);biomes=null;if(!(e is FileNotFoundException)&&!FaultPolicy.Transient(e))lock(gate){AtomicFile.Discard(path);total=-1;}return null;}
  }
  public void Remove(string key){if(key==null)return;lock(gate){AtomicFile.Discard(PathOf(key));total=-1;}}
  /// <summary>Returns at once. If the disk cannot keep up, the entry is left out and is built again another time.</summary>
  /// <param name="finished">Called once the meshes are no longer needed here, also when the entry is left out. Not if the program ends before.</param>
  public void Write(string key,PackedMesh[] meshes,byte[] biomes,Action finished=null)
  {
   bool taken=writer.Offer(()=>{try{int length;var bytes=Pack(key,meshes,biomes,out length);Store(key,bytes,length);}finally{if(finished!=null)finished();}});if(!taken&&finished!=null)finished();
  }
  // Work arrays of a thread. Ones for unusually large files are not kept.
  [ThreadStatic]private static byte[] work;[ThreadStatic]private static MemoryStream packed;private static byte[] Room(int n){if(work!=null&&work.Length>=n)return work;var a=new byte[Math.Max(65536,n+n/4)];if(a.Length<=8388608)work=a;return a;}
  /// <summary>Number of the format, length, checksum of the packed bytes; then the packed name, biomes and meshes.</summary>
  public static byte[] Pack(string key,PackedMesh[] meshes,byte[] biomes){int length;var all=Pack(key,meshes,biomes,out length);var exact=new byte[length];Buffer.BlockCopy(all,0,exact,0,length);return exact;}
  // The result is valid until the next call on the same thread.
  private static byte[] Pack(string key,PackedMesh[] meshes,byte[] biomes,out int length)
  {
   var name=System.Text.Encoding.ASCII.GetBytes(key);int size=1+name.Length+324+1;foreach(var m in meshes)size+=m.StoredSize;var plain=Room(size);int at=0;plain[at++]=(byte)name.Length;Buffer.BlockCopy(name,0,plain,at,name.Length);at+=name.Length;Buffer.BlockCopy(biomes,0,plain,at,324);at+=324;plain[at++]=(byte)meshes.Length;foreach(var m in meshes)m.Store(plain,ref at);
   var output=packed??new MemoryStream(262144);packed=output.Capacity<=4194304?output:null;output.SetLength(0);output.SetLength(Head);output.Position=Head;using(var zip=new DeflateStream(output,CompressionLevel.Fastest,true))zip.Write(plain,0,at);var bytes=output.GetBuffer();length=(int)output.Length;
   Buffer.BlockCopy(BitConverter.GetBytes(Magic),0,bytes,0,4);Buffer.BlockCopy(BitConverter.GetBytes(at),0,bytes,4,4);Buffer.BlockCopy(BitConverter.GetBytes(FastChecksum.Of(bytes,Head,length-Head)),0,bytes,8,8);return bytes;
  }
  public static PackedMesh[] Unpack(byte[] bytes,string key,out byte[] biomes)
  {
   if(bytes.Length<Head||BitConverter.ToInt32(bytes,0)!=Magic||BitConverter.ToUInt64(bytes,8)!=FastChecksum.Of(bytes,Head,bytes.Length-Head))throw new InvalidDataException("Mesh checksum");int length=BitConverter.ToInt32(bytes,4);if(length<342||length>268435456)throw new InvalidDataException("Mesh length");
   var plain=Room(length);using(var zip=new DeflateStream(new MemoryStream(bytes,Head,bytes.Length-Head),CompressionMode.Decompress)){int got=0,n;while(got<length&&(n=zip.Read(plain,got,length-got))>0)got+=n;if(got!=length)throw new InvalidDataException("Mesh length");}
   int at=0,chars=plain[at++];if(length<chars+326||System.Text.Encoding.ASCII.GetString(plain,at,chars)!=key)throw new InvalidDataException("Mesh name");at+=chars;biomes=new byte[324];Buffer.BlockCopy(plain,at,biomes,0,324);at+=324;int count=plain[at++];if(count>6)throw new InvalidDataException("Mesh groups");
   var meshes=new PackedMesh[count];for(int i=0;i<count;i++)meshes[i]=PackedMesh.Load(plain,ref at);if(at!=length)throw new InvalidDataException("Mesh length");return meshes;
  }
  // A full disk must not cost the view: the meshes are already in memory, and the writer only counts the failure.
  private void Store(string key,byte[] bytes,int length)
  {
   if(length>MaximumFile)return;string path=PathOf(key);
   lock(gate)
   {
    if(total<0)List();var old=new FileInfo(path);long before=old.Exists?old.Length:-1;AtomicFile.WriteCache(path,bytes,length);total+=length-Math.Max(0,before);if(before<0)count++;if(total<=maximum&&count<=MaximumFiles)return;
    foreach(var file in List().OrderBy(f=>f.LastWriteTimeUtc)){if(total<=maximum/4*3&&count<=MaximumFiles/4*3)break;long size=file.Length;if(AtomicFile.Discard(file.FullName)){total-=size;count--;}}
   }
  }
  private FileInfo[] List(){var files=new DirectoryInfo(root).GetFiles("*.mesh*");total=files.Sum(f=>f.Length);count=files.Length;return files;}
 }
}
#endif
