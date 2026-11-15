using System;using System.IO;using System.Linq;using System.Text;using System.Security.Cryptography;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Derived CPU surface data only. Never a source of native blocks or world revisions.
 public sealed class LodRefinementStore
 {
  private readonly string root,identity;private readonly int capacity;private readonly object gate=new object();private readonly object[] fileGates=Enumerable.Range(0,32).Select(i=>new object()).ToArray();private readonly Dictionary<string,DateTime> files=new Dictionary<string,DateTime>();
  private object GateFor(ProceduralTile tile){return fileGates[(tile.GetHashCode()&int.MaxValue)%fileGates.Length];}
  public long Hits,Misses,Rejected,WriteFailures;
  public LodRefinementStore(string root,string identity,int capacity=256){if(string.IsNullOrEmpty(identity)||capacity<1||capacity>1024)throw new ArgumentException("Refinement cache identity/budget");this.root=root;this.identity=identity;this.capacity=capacity;Directory.CreateDirectory(root);foreach(var f in new DirectoryInfo(root).EnumerateFiles("*.lod9"))files[f.FullName]=f.LastWriteTimeUtc;}
  public static string RevisionKey(IEnumerable<KeyValuePair<ChunkCoordinate,long>> manifest,string quality)
  {using(var sha=SHA256.Create()){var text=quality+"\n"+string.Join("\n",manifest.OrderBy(p=>p.Key.X).ThenBy(p=>p.Key.Z).Select(p=>p.Key.X+","+p.Key.Z+":"+p.Value).ToArray());return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));}}
  private string PathFor(ProceduralTile t){return Path.Combine(root,t.X+"_"+t.Z+"_"+t.Level+".lod9");}
  public bool MayHave(ProceduralTile tile){lock(gate)return files.ContainsKey(Path.GetFullPath(PathFor(tile)));}
  public ProceduralLodData Read(ProceduralTile tile,string revision)
  {
   lock(GateFor(tile)){try{string path=PathFor(tile);if(!File.Exists(path)){System.Threading.Interlocked.Increment(ref Misses);return null;}var info=new FileInfo(path);if(info.Length<32||info.Length>600000)throw new InvalidDataException("Refinement cache size");var bytes=File.ReadAllBytes(path);using(var sha=SHA256.Create()){var hash=sha.ComputeHash(bytes,0,bytes.Length-32);for(int i=0;i<32;i++)if(hash[i]!=bytes[bytes.Length-32+i])throw new InvalidDataException("Refinement checksum");}
    using(var ms=new MemoryStream(bytes,0,bytes.Length-32))using(var r=new BinaryReader(ms)){
     if(r.ReadString()!="IWE-SURFACE-9-2"||r.ReadString()!=identity||r.ReadString()!=revision||r.ReadInt64()!=tile.X||r.ReadInt64()!=tile.Z||r.ReadInt32()!=tile.Level)throw new InvalidDataException("Refinement identity/revision");int n=r.ReadInt32();if(n!=16&&n!=32&&n!=64&&n!=128)throw new InvalidDataException("Refinement resolution");int vertices=(n+1)*(n+1),cells=n*n;var heights=new float[vertices];var sx=new float[vertices];var sz=new float[vertices];foreach(var a in new[]{heights,sx,sz})for(int i=0;i<a.Length;i++){a[i]=r.ReadSingle();if(float.IsNaN(a[i])||float.IsInfinity(a[i]))throw new InvalidDataException("Refinement nonfinite geometry");}
     var biomes=r.ReadBytes(cells);var materials=r.ReadBoolean()?r.ReadBytes(cells):null;if(biomes.Length!=cells||biomes.Any(v=>v>(byte)AdvancedBiome.Burnt)||materials!=null&&(materials.Length!=cells||materials.Any(v=>v>=AdvancedWorldGenerator.BlockNames.Length)))throw new InvalidDataException("Refinement material payload");var result=ProceduralLodData.Restore(tile,n,heights,sx,sz,biomes,materials);int mapResolution=r.ReadInt32();if(mapResolution!=0){if(mapResolution<16||mapResolution>512||(mapResolution&(mapResolution-1))!=0)throw new InvalidDataException("Refinement map resolution");var map=r.ReadBytes(mapResolution*mapResolution);if(map.Length!=mapResolution*mapResolution)throw new InvalidDataException("Refinement map truncated");result.SetMaterialMap(mapResolution,map);}if(ms.Position!=ms.Length)throw new InvalidDataException("Refinement trailing data");System.Threading.Interlocked.Increment(ref Hits);return result;
    }
   }catch(InvalidDataException){System.Threading.Interlocked.Increment(ref Rejected);System.Threading.Interlocked.Increment(ref Misses);return null;}catch(IOException){System.Threading.Interlocked.Increment(ref Rejected);System.Threading.Interlocked.Increment(ref Misses);return null;}catch(UnauthorizedAccessException){System.Threading.Interlocked.Increment(ref Rejected);System.Threading.Interlocked.Increment(ref Misses);return null;}catch(ArgumentException){System.Threading.Interlocked.Increment(ref Rejected);System.Threading.Interlocked.Increment(ref Misses);return null;}catch(FormatException){System.Threading.Interlocked.Increment(ref Rejected);System.Threading.Interlocked.Increment(ref Misses);return null;}}
  }
  public void Write(ProceduralLodData data,string revision)
  {
   lock(GateFor(data.Tile)){string temp=PathFor(data.Tile)+"."+Guid.NewGuid().ToString("N")+".tmp";try{byte[] payload;using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,Encoding.UTF8,true)){w.Write("IWE-SURFACE-9-2");w.Write(identity);w.Write(revision);w.Write(data.Tile.X);w.Write(data.Tile.Z);w.Write(data.Tile.Level);w.Write(data.Resolution);foreach(var a in new[]{data.Heights,data.SlopeX,data.SlopeZ})foreach(float v in a)w.Write(v);w.Write(data.Biomes);w.Write(data.SurfaceMaterials!=null);if(data.SurfaceMaterials!=null)w.Write(data.SurfaceMaterials);w.Write(data.MaterialResolution);if(data.DetailMaterials!=null)w.Write(data.DetailMaterials);}payload=ms.ToArray();}
    using(var f=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){f.Write(payload,0,payload.Length);using(var sha=SHA256.Create()){var hash=sha.ComputeHash(payload);f.Write(hash,0,hash.Length);}f.Flush(true);}string path=PathFor(data.Tile);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    lock(gate){files[Path.GetFullPath(path)]=DateTime.UtcNow;foreach(var old in files.OrderByDescending(p=>p.Value).Skip(capacity).Select(p=>p.Key).ToArray()){File.Delete(old);files.Remove(old);}}
   }catch(IOException){System.Threading.Interlocked.Increment(ref WriteFailures);}catch(UnauthorizedAccessException){System.Threading.Interlocked.Increment(ref WriteFailures);}finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}}
  }
 }
}
