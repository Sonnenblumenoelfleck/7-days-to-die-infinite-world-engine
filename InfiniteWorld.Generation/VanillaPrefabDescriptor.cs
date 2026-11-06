using System;
namespace InfiniteWorld.Generation
{
 public sealed class VanillaPrefabDescriptor
 {
  public readonly string Name,Tags,QuestTags;public readonly int Width,Height,Depth,Tier,Rotation,North,TileBlocks,SleeperVolumes;private readonly byte[] terrain;
  public VanillaPrefabDescriptor(string name,string tags,string quests,int width,int height,int depth,int tier,int rotation,int north,int tiles,int sleepers,string packed)
  {Name=name;Tags=tags;QuestTags=quests;Width=width;Height=height;Depth=depth;Tier=tier;Rotation=rotation;North=north;TileBlocks=tiles;SleeperVolumes=sleepers;terrain=Convert.FromBase64String(packed);if(terrain.Length!=width*depth*2)throw new ArgumentException("Prefab summary dimensions differ");}
  public bool At(SettlementLot lot,long x,long z,out int heightOffset,out GroundMaterial? material)
  {
   decimal dx=(decimal)x-(lot.X-Width/2),dz=(decimal)z-(lot.Z-Depth/2);heightOffset=0;material=null;if(dx<0||dx>=Width||dz<0||dz>=Depth)return false;int at=((int)dz*Width+(int)dx)*2;heightOffset=terrain[at]-1;material=terrain[at+1]==255?(GroundMaterial?)null:(GroundMaterial)terrain[at+1];return true;
  }
  public int TerrainOffset(int x,int z){return terrain[(z*Width+x)*2]-1;}
  public GroundMaterial? Surface(int x,int z){byte m=terrain[(z*Width+x)*2+1];return m==255?(GroundMaterial?)null:(GroundMaterial)m;}
 }
}
