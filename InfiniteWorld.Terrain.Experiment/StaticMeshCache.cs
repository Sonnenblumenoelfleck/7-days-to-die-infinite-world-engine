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
  private const string Format="iwe-near-mesh-3/",Extension=".mesh3";private const int Magic=0x334D5749,MaximumFiles=16384,MaximumFile=33554432,Head=16;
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
  public void Write(string key,PackedMesh[] meshes,byte[] biomes){writer.Offer(()=>Store(key,Pack(key,meshes,biomes)));}
  /// <summary>Number of the format, length, checksum of the packed bytes; then the packed name, biomes and meshes.</summary>
  public static byte[] Pack(string key,PackedMesh[] meshes,byte[] biomes)
  {
   var name=System.Text.Encoding.ASCII.GetBytes(key);var plain=new byte[1+name.Length+324+1+meshes.Sum(m=>m.StoredSize)];int at=0;plain[at++]=(byte)name.Length;Buffer.BlockCopy(name,0,plain,at,name.Length);at+=name.Length;Buffer.BlockCopy(biomes,0,plain,at,324);at+=324;plain[at++]=(byte)meshes.Length;foreach(var m in meshes)m.Store(plain,ref at);
   byte[] bytes;using(var output=new MemoryStream(plain.Length/4+Head)){output.Write(new byte[Head],0,Head);using(var zip=new DeflateStream(output,CompressionLevel.Fastest,true))zip.Write(plain,0,at);bytes=output.ToArray();}
   Buffer.BlockCopy(BitConverter.GetBytes(Magic),0,bytes,0,4);Buffer.BlockCopy(BitConverter.GetBytes(at),0,bytes,4,4);Buffer.BlockCopy(BitConverter.GetBytes(FastChecksum.Of(bytes,Head,bytes.Length-Head)),0,bytes,8,8);return bytes;
  }
  public static PackedMesh[] Unpack(byte[] bytes,string key,out byte[] biomes)
  {
   if(bytes.Length<Head||BitConverter.ToInt32(bytes,0)!=Magic||BitConverter.ToUInt64(bytes,8)!=FastChecksum.Of(bytes,Head,bytes.Length-Head))throw new InvalidDataException("Mesh checksum");int length=BitConverter.ToInt32(bytes,4);if(length<326||length>268435456)throw new InvalidDataException("Mesh length");
   var plain=new byte[length];using(var zip=new DeflateStream(new MemoryStream(bytes,Head,bytes.Length-Head),CompressionMode.Decompress)){int got=0,n;while(got<length&&(n=zip.Read(plain,got,length-got))>0)got+=n;if(got!=length)throw new InvalidDataException("Mesh length");}
   int at=0,chars=plain[at++];if(length<chars+326||System.Text.Encoding.ASCII.GetString(plain,at,chars)!=key)throw new InvalidDataException("Mesh name");at+=chars;biomes=new byte[324];Buffer.BlockCopy(plain,at,biomes,0,324);at+=324;int count=plain[at++];if(count>6)throw new InvalidDataException("Mesh groups");
   var meshes=new PackedMesh[count];for(int i=0;i<count;i++)meshes[i]=PackedMesh.Load(plain,ref at);if(at!=length)throw new InvalidDataException("Mesh length");return meshes;
  }
  // A full disk must not cost the view: the meshes are already in memory, and the writer only counts the failure.
  private void Store(string key,byte[] bytes)
  {
   if(bytes.Length>MaximumFile)return;string path=PathOf(key);
   lock(gate)
   {
    if(total<0)List();var old=new FileInfo(path);long before=old.Exists?old.Length:-1;AtomicFile.WriteCache(path,bytes,bytes.Length);total+=bytes.Length-Math.Max(0,before);if(before<0)count++;if(total<=maximum&&count<=MaximumFiles)return;
    foreach(var file in List().OrderBy(f=>f.LastWriteTimeUtc)){if(total<=maximum/4*3&&count<=MaximumFiles/4*3)break;long size=file.Length;if(AtomicFile.Discard(file.FullName)){total-=size;count--;}}
   }
  }
  private FileInfo[] List(){var files=new DirectoryInfo(root).GetFiles("*.mesh*");total=files.Sum(f=>f.Length);count=files.Length;return files;}
 }
}
#endif
