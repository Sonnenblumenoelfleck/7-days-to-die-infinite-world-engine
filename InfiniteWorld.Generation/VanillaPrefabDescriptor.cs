using System;using System.IO;using System.IO.Compression;using System.Collections.Generic;
namespace InfiniteWorld.Generation
{
 public sealed class VanillaPrefabDescriptor
 {
  public readonly string Name,Tags,QuestTags;public readonly int Width,Height,Depth,Tier,Rotation,North,TileBlocks,SleeperVolumes;public readonly string Category,Biomes,Townships;public readonly int YOffset;private readonly string packed;private readonly bool compressed;private static readonly object gate=new object();private static readonly Dictionary<VanillaPrefabDescriptor,byte[]> decoded=new Dictionary<VanillaPrefabDescriptor,byte[]>();private static readonly Queue<VanillaPrefabDescriptor> order=new Queue<VanillaPrefabDescriptor>();private byte[] terrain{get{lock(gate){byte[] bytes;if(decoded.TryGetValue(this,out bytes))return bytes;bytes=Convert.FromBase64String(packed);if(compressed){using(var input=new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress))using(var output=new MemoryStream()){input.CopyTo(output);bytes=output.ToArray();}}if(bytes.Length!=Width*Depth*2)throw new InvalidDataException("Native surface summary dimensions differ");if(decoded.Count>=64)decoded.Remove(order.Dequeue());decoded.Add(this,bytes);order.Enqueue(this);return bytes;}}}
  public VanillaPrefabDescriptor(string name,string tags,string quests,int width,int height,int depth,int tier,int rotation,int north,int tiles,int sleepers,string packed,string category="Residential",int yOffset=-1,string biomes="",string townships="",bool compressed=false,PrefabAccessRecord access=null,int index=-1)
  {Name=name;Tags=tags;QuestTags=quests;Width=width;Height=height;Depth=depth;Tier=tier;Rotation=rotation;North=north;TileBlocks=tiles;SleeperVolumes=sleepers;this.packed=packed;this.compressed=compressed;Category=category;YOffset=yOffset;Biomes=biomes;Townships=townships;Access=access;Index=index;}
  /// <summary>Only for places that are not in the built-in catalogue: their entrances and their number.</summary>
  public readonly PrefabAccessRecord Access;public readonly int Index;
  public bool At(SettlementLot lot,long x,long z,out int heightOffset,out GroundMaterial? material)
  {
   decimal dx=(decimal)x-(lot.X-Width/2),dz=(decimal)z-(lot.Z-Depth/2);heightOffset=0;material=null;if(dx<0||dx>=Width||dz<0||dz>=Depth)return false;int at=((int)dz*Width+(int)dx)*2;heightOffset=terrain[at]-1+YOffset+1;material=terrain[at+1]==255?(GroundMaterial?)null:(GroundMaterial)terrain[at+1];return true;
  }
  public int TerrainOffset(int x,int z){return terrain[(z*Width+x)*2]-1;}
  public GroundMaterial? Surface(int x,int z){byte m=terrain[(z*Width+x)*2+1];return m==255?(GroundMaterial?)null:(GroundMaterial)m;}
 }
}
