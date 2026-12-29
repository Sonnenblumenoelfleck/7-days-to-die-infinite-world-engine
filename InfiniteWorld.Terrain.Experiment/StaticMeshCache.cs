#if IWE_TERRAIN_CLIENT
using System;using System.IO;using System.IO.Compression;using System.Linq;using System.Collections.Generic;using System.Security.Cryptography;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Finished meshes of chunks near the player on the disk. Only derived data with a checksum: a damaged or old file is built again, saves are never touched.</summary>
 internal sealed class StaticMeshCache
 {
  private const string Format="iwe-near-mesh-1/";private const long MaximumBytes=536870912;private const int MaximumFiles=8192,MaximumFile=33554432;
  private readonly string root;private readonly object gate=new object();private long total=-1;private int count;public long Hits,Misses;
  public StaticMeshCache(string root){this.root=root;Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  public static string Hash(string text){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}
  // The number of a block may change with other mods or another version of the game; then all meshes are built again.
  private static string blocks;private static object known;
  private static string Blocks(){var list=Block.list;if(blocks!=null&&object.ReferenceEquals(known,list))return blocks;string text=Constants.cVersionInformation.LongString+"/"+string.Join(",",list.Select((b,i)=>b==null?"":i+"="+b.GetBlockName()).Where(s=>s!="").ToArray());blocks=Hash(text);known=list;return blocks;}
  public string Key(string source,int detail){return Hash(Format+Blocks()+"/"+source+"/"+detail);}
  private string PathOf(string key){return Path.Combine(root,key+".mesh2");}
  public NearMesh[] Read(string key,out byte[] biomes)
  {
   biomes=null;string path=PathOf(key);byte[] bytes;try{var info=new FileInfo(path);if(!info.Exists){System.Threading.Interlocked.Increment(ref Misses);return null;}if(info.Length>MaximumFile||info.Length<32)throw new InvalidDataException();bytes=File.ReadAllBytes(path);
    using(var sha=SHA256.Create()){var hash=sha.ComputeHash(bytes,32,bytes.Length-32);for(int i=0;i<32;i++)if(hash[i]!=bytes[i])throw new InvalidDataException();}
    using(var input=new MemoryStream(bytes,32,bytes.Length-32))using(var zip=new DeflateStream(input,CompressionMode.Decompress))using(var r=new BinaryReader(new BufferedStream(zip,65536)))
    {
     if(r.ReadString()!=key)throw new InvalidDataException();biomes=r.ReadBytes(324);int n=r.ReadByte();if(biomes.Length!=324||n>6)throw new InvalidDataException();var meshes=new NearMesh[n];for(int i=0;i<n;i++)meshes[i]=NearMesh.Read(r);System.Threading.Interlocked.Increment(ref Hits);try{File.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}return meshes;
    }}
   catch(Exception e)when(FaultPolicy.Handleable(e)){System.Threading.Interlocked.Increment(ref Misses);biomes=null;if(!FaultPolicy.Transient(e))lock(gate){AtomicFile.Discard(path);total=-1;}return null;}
  }
  public void Remove(string key){if(key==null)return;lock(gate){AtomicFile.Discard(PathOf(key));total=-1;}}
  public void Write(string key,NearMesh[] meshes,byte[] biomes)
  {
   byte[] bytes;using(var output=new MemoryStream()){output.Write(new byte[32],0,32);using(var zip=new DeflateStream(output,CompressionLevel.Fastest,true))using(var buffer=new BufferedStream(zip,65536))using(var w=new BinaryWriter(buffer)){w.Write(key);w.Write(biomes);w.Write((byte)meshes.Length);foreach(var m in meshes)m.Write(w);}bytes=output.ToArray();}
   if(bytes.Length>MaximumFile)return;using(var sha=SHA256.Create())sha.ComputeHash(bytes,32,bytes.Length-32).CopyTo(bytes,0);
   // A full disk must not cost the view: the meshes are already in memory.
   try
   {
    lock(gate)
    {
     if(total<0)Count();string path=PathOf(key),part=path+"."+Guid.NewGuid().ToString("N")+".tmp";long before=File.Exists(path)?new FileInfo(path).Length:-1;File.WriteAllBytes(part,bytes);if(before>=0)File.Delete(path);File.Move(part,path);total+=bytes.Length-Math.Max(0,before);if(before<0)count++;if(total<=MaximumBytes&&count<=MaximumFiles)return;
     foreach(var file in Count().OrderBy(f=>f.LastWriteTimeUtc)){if(total<=MaximumBytes*3/4&&count<=MaximumFiles*3/4)break;long size=file.Length;file.Delete();total-=size;count--;}
    }
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.CacheFailed();}
  }
  private FileInfo[] Count(){var files=new DirectoryInfo(root).GetFiles("*.mesh*");total=files.Sum(f=>f.Length);count=files.Length;return files;}
 }
}
#endif
