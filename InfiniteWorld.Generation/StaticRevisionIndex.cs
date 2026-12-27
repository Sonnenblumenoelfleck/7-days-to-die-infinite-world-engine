using System;using System.Collections.Generic;using System.IO;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 // Durable world metadata, not an evictable mesh cache. Sparse 512m partitions.
 public sealed class StaticRevisionIndex
 {
  private readonly string root,identity;private readonly object gate=new object();private readonly Dictionary<ChunkCoordinate,Dictionary<ChunkCoordinate,long>> regions=new Dictionary<ChunkCoordinate,Dictionary<ChunkCoordinate,long>>();private readonly Dictionary<ChunkCoordinate,HashSet<ChunkCoordinate>> detailed=new Dictionary<ChunkCoordinate,HashSet<ChunkCoordinate>>();private readonly Queue<ChunkCoordinate> order=new Queue<ChunkCoordinate>();
  public StaticRevisionIndex(string root,string identity){this.root=root;this.identity=identity;Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  private Dictionary<ChunkCoordinate,long> Region(ChunkCoordinate cell){Dictionary<ChunkCoordinate,long> values;if(regions.TryGetValue(cell,out values))return values;values=new Dictionary<ChunkCoordinate,long>();var details=new HashSet<ChunkCoordinate>();string file=Path.Combine(root,cell.X+"_"+cell.Z+".rev1");if(File.Exists(file))try{Load(file,cell,values,details);}catch(Exception e)when(e is EndOfStreamException||e is InvalidDataException||e is FormatException||e is ArgumentException){throw new InvalidDataException("Static revision partition "+cell.X+"_"+cell.Z+".rev1 is damaged. It was left unchanged.",e);}if(regions.Count>=64){var evicted=order.Dequeue();regions.Remove(evicted);detailed.Remove(evicted);}regions.Add(cell,values);detailed.Add(cell,details);order.Enqueue(cell);return values;}
  private static ChunkCoordinate Cell(ChunkCoordinate c){return new ChunkCoordinate(CoordinateConverter.FloorDivide(c.X,32),CoordinateConverter.FloorDivide(c.Z,32));}
  public long Revision(ChunkCoordinate c){lock(gate){long revision;return Region(Cell(c)).TryGetValue(c,out revision)?revision:0;}}
  public bool Detailed(ChunkCoordinate c){lock(gate){var cell=Cell(c);Region(cell);return detailed[cell].Contains(c);}}
  /// <summary>Counts the change on disk first. When the write fails, memory still shows the previous revision and the caller can repeat the change.</summary>
  public long Changed(ChunkCoordinate c,bool? needsDetailed=null)
  {
   ServerHealth.Current.RequireWrites("chunk revision");
   lock(gate)
   {
    var cell=Cell(c);var region=new Dictionary<ChunkCoordinate,long>(Region(cell));var details=new HashSet<ChunkCoordinate>(detailed[cell]);long revision;region.TryGetValue(c,out revision);revision=checked(revision+1);region[c]=revision;
    if(needsDetailed.HasValue){if(needsDetailed.Value)details.Add(c);else details.Remove(c);}
    byte[] body;using(var memory=new MemoryStream()){using(var w=new BinaryWriter(memory,System.Text.Encoding.UTF8,true)){w.Write("IWE-STATIC-REVISIONS-2");w.Write(identity);w.Write(region.Count);foreach(var row in region.OrderBy(r=>r.Key.X).ThenBy(r=>r.Key.Z)){w.Write(row.Key.X);w.Write(row.Key.Z);w.Write(row.Value);w.Write(details.Contains(row.Key));}}body=memory.ToArray();}
    var hash=AtomicFile.Hash(body,0,body.Length);AtomicFile.Write(Path.Combine(root,cell.X+"_"+cell.Z+".rev1"),stream=>{stream.Write(body,0,body.Length);stream.Write(Seal,0,Seal.Length);stream.Write(hash,0,hash.Length);});
    regions[cell]=region;detailed[cell]=details;return revision;
   }
  }
  // The checksum follows the unchanged version 2 content. Older builds ignore it; files without it, written by them, stay readable.
  private static readonly byte[] Seal=System.Text.Encoding.ASCII.GetBytes("IWESHA2:");
  private void Load(string file,ChunkCoordinate cell,Dictionary<ChunkCoordinate,long> values,HashSet<ChunkCoordinate> details)
  {
   if(new FileInfo(file).Length>32768)throw new InvalidDataException("Static revision partition budget");byte[] bytes=File.ReadAllBytes(file);
   using(var memory=new MemoryStream(bytes,false))using(var r=new BinaryReader(memory))
   {
    string version=r.ReadString();if((version!="IWE-STATIC-REVISIONS-1"&&version!="IWE-STATIC-REVISIONS-2")||r.ReadString()!=identity)throw new InvalidDataException("Static revision identity");int count=r.ReadInt32();if(count<0||count>1024)throw new InvalidDataException("Static revision count");
    for(int i=0;i<count;i++){var key=new ChunkCoordinate(r.ReadInt64(),r.ReadInt64());long revision=r.ReadInt64();if(!Cell(key).Equals(cell)||revision<0)throw new InvalidDataException("Misplaced static revision");values.Add(key,revision);if(version=="IWE-STATIC-REVISIONS-1"||r.ReadBoolean())details.Add(key);}
    int end=(int)memory.Position;if(end==bytes.Length)return;if(bytes.Length!=end+Seal.Length+32||!AtomicFile.Same(Seal,bytes,end)||!AtomicFile.Same(AtomicFile.Hash(bytes,0,end),bytes,end+Seal.Length))throw new InvalidDataException("Static revision checksum");
   }
  }
  public KeyValuePair<ChunkCoordinate,long>[] Query(ProceduralTile tile,int border=0,int maxEntries=65536){lock(gate){var result=new List<KeyValuePair<ChunkCoordinate,long>>();long minX=CoordinateConverter.FloorDivide(tile.OriginX,16)-border,minZ=CoordinateConverter.FloorDivide(tile.OriginZ,16)-border,maxX=CoordinateConverter.FloorDivide(tile.OriginX+tile.Size-1,16)+border,maxZ=CoordinateConverter.FloorDivide(tile.OriginZ+tile.Size-1,16)+border;for(long z=CoordinateConverter.FloorDivide(minZ,32);z<=CoordinateConverter.FloorDivide(maxZ,32);z++)for(long x=CoordinateConverter.FloorDivide(minX,32);x<=CoordinateConverter.FloorDivide(maxX,32);x++)foreach(var row in Region(new ChunkCoordinate(x,z)))if(row.Key.X>=minX&&row.Key.X<=maxX&&row.Key.Z>=minZ&&row.Key.Z<=maxZ){if(result.Count>=maxEntries)throw new InvalidDataException("Static manifest requires finer spatial subdivision");result.Add(row);}return result.OrderBy(r=>r.Key.X).ThenBy(r=>r.Key.Z).ToArray();}}
 }
}
