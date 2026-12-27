using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public sealed class GlobalPoiRecord
 {
  public string Id,Prefab,Tags,QuestTags;public long X,Z;public int Y,Width,Height,Depth,NativeId;public byte Tier,Rotation;
  public GlobalPoiRecord Copy(){return (GlobalPoiRecord)MemberwiseClone();}
  public bool Same(GlobalPoiRecord b){return Id==b.Id&&Prefab==b.Prefab&&(Tags??"")==(b.Tags??"")&&(QuestTags??"")==(b.QuestTags??"")&&X==b.X&&Z==b.Z&&Y==b.Y&&Width==b.Width&&Height==b.Height&&Depth==b.Depth&&NativeId==b.NativeId&&Tier==b.Tier&&Rotation==b.Rotation;}
  public void Validate(){if(string.IsNullOrEmpty(Id)||Id.Length>256||string.IsNullOrEmpty(Prefab)||Prefab.Length>128||(Tags??"").Length>2048||(QuestTags??"").Length>2048||Width<1||Width>512||Depth<1||Depth>512||Height<1||Height>256||Y<0||Y+Height>256||Rotation>3||Tier>10||NativeId<0)throw new InvalidDataException("Invalid global POI record");}
 }
 /// <summary>Disk-partitioned POI metadata. Never opens native region/chunk files.
 /// Queries have explicit finite radius; no claim of a nearest POI beyond it.</summary>
 public sealed class PoiSpatialIndex
 {
  public const int RegionSize=1024,MaxRegionRecords=1024;
  private readonly string root,identity;private readonly object gate=new object();
  private readonly Dictionary<ChunkCoordinate,GlobalPoiRecord[]> cache=new Dictionary<ChunkCoordinate,GlobalPoiRecord[]>();
  private readonly Queue<ChunkCoordinate> fifo=new Queue<ChunkCoordinate>();private readonly int capacity;
  public int CachedRegions{get{lock(gate)return cache.Count;}}
  public PoiSpatialIndex(string root,string identity,int capacity=32){if(string.IsNullOrEmpty(identity)||identity.Length>256||capacity<1||capacity>256)throw new ArgumentException("Invalid POI index configuration");this.root=root;this.identity=identity;this.capacity=capacity;Directory.CreateDirectory(root);AtomicFile.RemoveLeftovers(root,TimeSpan.FromMinutes(10));}
  private string PathFor(ChunkCoordinate key){return Path.Combine(root,key.X.ToString(System.Globalization.CultureInfo.InvariantCulture)+"_"+key.Z.ToString(System.Globalization.CultureInfo.InvariantCulture)+".pois");}
  private void Remember(ChunkCoordinate key,GlobalPoiRecord[] records){if(cache.ContainsKey(key)){cache[key]=records;return;}if(cache.Count==capacity)cache.Remove(fifo.Dequeue());cache.Add(key,records);fifo.Enqueue(key);}
  private GlobalPoiRecord[] Read(ChunkCoordinate key)
  {try{return ReadFile(key);}catch(EndOfStreamException e){throw Damaged(key,e);}catch(InvalidDataException e){throw Damaged(key,e);}catch(FormatException e){throw Damaged(key,e);}catch(ArgumentException e){throw Damaged(key,e);}}
  private GlobalPoiRecord[] ReadFile(ChunkCoordinate key)
  {
   GlobalPoiRecord[] records;if(cache.TryGetValue(key,out records))return records;string path=PathFor(key);var list=new List<GlobalPoiRecord>();
   if(File.Exists(path))using(var stream=File.OpenRead(path))using(var r=new BinaryReader(stream)){
    if(r.ReadString()!="IWE-POI-REGION-1"||r.ReadString()!=identity)throw new InvalidDataException("POI index world/profile differs");int count=r.ReadInt32();if(count<0||count>MaxRegionRecords)throw new InvalidDataException("POI region exceeds budget");var ids=new HashSet<string>();
    for(int i=0;i<count;i++){var p=new GlobalPoiRecord{Id=r.ReadString(),Prefab=r.ReadString(),Tags=r.ReadString(),QuestTags=r.ReadString(),X=r.ReadInt64(),Z=r.ReadInt64(),Y=r.ReadInt32(),Width=r.ReadInt32(),Height=r.ReadInt32(),Depth=r.ReadInt32(),NativeId=r.ReadInt32(),Tier=r.ReadByte(),Rotation=r.ReadByte()};p.Validate();if(!ids.Add(p.Id)||!Key(p.X,p.Z).Equals(key))throw new InvalidDataException("Duplicate/misplaced POI record");list.Add(p);}if(stream.Position!=stream.Length)throw new InvalidDataException("Trailing POI index data");
   }
   records=list.ToArray();Remember(key,records);return records;
  }
  /// <summary>Reads every partition once. Native IDs in saves refer to these records, so a damaged file is named and left untouched, never replaced.</summary>
  public int Verify()
  {
   int n=0;foreach(string file in Directory.GetFiles(root,"*.pois"))
   {
    var parts=Path.GetFileNameWithoutExtension(file).Split('_');long x,z;var c=System.Globalization.CultureInfo.InvariantCulture;var s=System.Globalization.NumberStyles.AllowLeadingSign;
    if(parts.Length!=2||!long.TryParse(parts[0],s,c,out x)||!long.TryParse(parts[1],s,c,out z))throw new InvalidDataException("Unknown file in the POI index: "+Path.GetFileName(file));
    lock(gate)Read(new ChunkCoordinate(x,z));n++;
   }
   return n;
  }
  private static InvalidDataException Damaged(ChunkCoordinate key,Exception cause){return new InvalidDataException("POI index partition "+key.X+"_"+key.Z+".pois is damaged. It was left unchanged; restore it from a backup.",cause);}
  private static ChunkCoordinate Key(long x,long z){return new ChunkCoordinate(CoordinateConverter.FloorDivide(x,RegionSize),CoordinateConverter.FloorDivide(z,RegionSize));}
  public void Put(GlobalPoiRecord record)
  {
   record.Validate();lock(gate){var key=Key(record.X,record.Z);var old=Read(key);var list=old.ToList();int at=list.FindIndex(p=>p.Id==record.Id);if(at>=0){var prior=list[at];if(prior.Prefab!=record.Prefab||prior.X!=record.X||prior.Z!=record.Z||prior.Y!=record.Y||prior.NativeId!=record.NativeId||prior.Rotation!=record.Rotation)throw new InvalidDataException("POI identity cannot move or change prefab");if(prior.Same(record)&&File.Exists(PathFor(key)))return;list[at]=record.Copy();}else list.Add(record.Copy());if(list.Count>MaxRegionRecords)throw new InvalidOperationException("POI region metadata budget exceeded");
    ServerHealth.Current.RequireWrites("place record");AtomicFile.Write(PathFor(key),stream=>{using(var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){w.Write("IWE-POI-REGION-1");w.Write(identity);w.Write(list.Count);foreach(var p in list.OrderBy(p=>p.Id,StringComparer.Ordinal)){w.Write(p.Id);w.Write(p.Prefab);w.Write(p.Tags??"");w.Write(p.QuestTags??"");w.Write(p.X);w.Write(p.Z);w.Write(p.Y);w.Write(p.Width);w.Write(p.Height);w.Write(p.Depth);w.Write(p.NativeId);w.Write(p.Tier);w.Write(p.Rotation);}}});Remember(key,list.ToArray());
   }
  }
  public GlobalPoiRecord Find(string id,long x,long z){lock(gate){var p=Read(Key(x,z)).FirstOrDefault(r=>r.Id==id);return p==null?null:p.Copy();}}
  public GlobalPoiRecord[] Within(long x,long z,int radius,byte? tier=null,string tag=null)
  {
   if(radius<0||radius>8192)throw new ArgumentOutOfRangeException("radius","Explicit query radius must be 0..8192m");var result=new List<GlobalPoiRecord>();lock(gate){long left=CoordinateConverter.FloorDivide(checked(x-radius),RegionSize),right=CoordinateConverter.FloorDivide(checked(x+radius),RegionSize),bottom=CoordinateConverter.FloorDivide(checked(z-radius),RegionSize),top=CoordinateConverter.FloorDivide(checked(z+radius),RegionSize);
    for(long rz=bottom;rz<=top;rz++)for(long rx=left;rx<=right;rx++)foreach(var p in Read(new ChunkCoordinate(rx,rz))){decimal dx=(decimal)p.X-x,dz=(decimal)p.Z-z;if(dx*dx+dz*dz>(decimal)radius*radius||tier.HasValue&&p.Tier!=tier.Value||tag!=null&&!(p.Tags??"").Split(',').Any(t=>t.Trim()==tag))continue;result.Add(p.Copy());}}
   return result.OrderBy(p=>{decimal dx=(decimal)p.X-x,dz=(decimal)p.Z-z;return dx*dx+dz*dz;}).ThenBy(p=>p.Id,StringComparer.Ordinal).ToArray();
  }
 }
}
