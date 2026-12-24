using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Which chunks of a world are known to differ from the generated state, kept
 /// across sessions. Until the server has answered after a rejoin, these chunks
 /// are not drawn from the generator, so nothing removed shows up again.
 /// </summary>
 public sealed class LodEditLedger
 {
  private const int Limit=65536;private readonly string path,identity;private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,long> rows=new Dictionary<ChunkCoordinate,long>();private bool dirty;public bool Rejected{get;private set;}
  public LodEditLedger(string path,string identity)
  {
   this.path=path;this.identity=identity;try{if(!File.Exists(path))return;var bytes=File.ReadAllBytes(path);if(bytes.Length<36||bytes.Length>Limit*24+4096)throw new InvalidDataException();using(var sha=SHA256.Create()){var h=sha.ComputeHash(bytes,0,bytes.Length-32);for(int i=0;i<32;i++)if(h[i]!=bytes[bytes.Length-32+i])throw new InvalidDataException();}using(var r=new BinaryReader(new MemoryStream(bytes,0,bytes.Length-32),Encoding.UTF8)){if(r.ReadString()!=identity)throw new InvalidDataException();int n=r.ReadInt32();if(n<0||n>Limit)throw new InvalidDataException();for(int i=0;i<n;i++)rows[new ChunkCoordinate(r.ReadInt64(),r.ReadInt64())]=r.ReadInt64();}}
   catch(IOException){rows.Clear();Rejected=true;}catch(UnauthorizedAccessException){rows.Clear();Rejected=true;}catch(InvalidDataException){rows.Clear();Rejected=true;}
  }
  public int Count{get{lock(gate)return rows.Count;}}
  public void Remember(ChunkCoordinate chunk,long revision){lock(gate){long old;if(rows.TryGetValue(chunk,out old)?old>=revision:rows.Count>=Limit)return;rows[chunk]=revision;dirty=true;}}
  /// <summary>Known changes in a tile and in the chunks along its border.</summary>
  public Dictionary<ChunkCoordinate,long> Touching(ProceduralTile tile)
  {
   var result=new Dictionary<ChunkCoordinate,long>();long x=tile.OriginX/16,z=tile.OriginZ/16;int n=tile.Size/16;lock(gate){if(rows.Count<(n+2)*(n+2)){foreach(var r in rows)if(r.Key.X>=x-1&&r.Key.Z>=z-1&&r.Key.X<=x+n&&r.Key.Z<=z+n)result.Add(r.Key,r.Value);}else for(int j=-1;j<=n;j++)for(int i=-1;i<=n;i++){long revision;var c=new ChunkCoordinate(x+i,z+j);if(rows.TryGetValue(c,out revision))result.Add(c,revision);}}return result;
  }
  // An unreadable ledger is set aside before a new one takes its name.
  private bool kept;private void KeepRejected(){if(!Rejected||kept||!File.Exists(path))return;string aside=path+".damaged";if(File.Exists(aside))File.Delete(aside);File.Move(path,aside);kept=true;}
  /// <summary>Writes only if something changed. Safe on a worker.</summary>
  public bool Save()
  {
   KeyValuePair<ChunkCoordinate,long>[] copy;lock(gate){if(!dirty)return true;dirty=false;copy=rows.ToArray();}
   try{Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms,Encoding.UTF8)){w.Write(identity);w.Write(copy.Length);foreach(var r in copy){w.Write(r.Key.X);w.Write(r.Key.Z);w.Write(r.Value);}w.Flush();byte[] hash;using(var sha=SHA256.Create())hash=sha.ComputeHash(ms.GetBuffer(),0,(int)ms.Length);w.Write(hash);w.Flush();KeepRejected();AtomicFile.Write(path,ms.ToArray());}return true;}
   catch(IOException){}catch(UnauthorizedAccessException){}lock(gate)dirty=true;return false;
  }
 }
}
