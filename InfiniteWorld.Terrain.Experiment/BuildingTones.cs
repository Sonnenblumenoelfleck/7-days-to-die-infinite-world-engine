using System;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Colours of real blocks for the distant view, from the average colour the game stores with every block texture.</summary>
 public static class BuildingTones
 {
  private static readonly BlockFace[] faces={BlockFace.West,BlockFace.East,BlockFace.South,BlockFace.North,BlockFace.Top};
  /// <summary>One side of a block, rotation and paint included. Negative: nothing to draw.</summary>
  public static int Tone(BlockValue value,long paint,int side)
  {
   if(!StaticBlockSource.Renderable(value))return -1;var block=value.Block;int face=(int)faces[side],id=0;if(block.shape is BlockShapeNew){if(BlockShapeNew.convertRotationCached==null)throw new StaticLodPendingException();face=BlockShapeNew.convertRotationCached[value.rotation,face];}
   int mesh=block.MeshIndex;if(mesh==0&&BlockTextureData.list!=null){var data=BlockTextureData.list[Chunk.Value64FullToIndex(paint,(BlockFace)face)];if(data!=null)id=data.TextureID;}if(id==0)id=block.GetSideTextureId(value,(BlockFace)face,0);
   var meshes=MeshDescription.meshes;if(meshes!=null&&mesh<meshes.Length&&meshes[mesh].textureAtlas!=null){var map=meshes[mesh].textureAtlas.uvMapping;if(id>0&&id<map.Length&&map[id].blockW!=0)return Pack(map[id].color);}
   return block.bMapColorSet?Pack(block.MapColor):LodMass.Tone(LodMass.Classify(block.GetBlockName()));
  }
  private static int Pack(UnityEngine.Color c){return LodTone.Pack((int)(c.r*255+.5f),(int)(c.g*255+.5f),(int)(c.b*255+.5f));}
  /// <summary>By name, for tools. Null if the installed game has no such prefab.</summary>
  public static LodMass Read(string name,int rotation){Prefab prefab;try{prefab=NativePrefabs.Load(name,rotation);}catch(InvalidOperationException){return null;}return prefab==null?null:Read(prefab);}
  /// <summary>Outline of an installed prefab in its real colours.</summary>
  public static LodMass Read(Prefab prefab){var size=prefab.size;return LodMass.Read(size.x,size.y,size.z,(x,y,z,side)=>Tone(prefab.GetBlock(x,y,z),prefab.GetTexture(x,y,z)[0],side));}
 }
}
