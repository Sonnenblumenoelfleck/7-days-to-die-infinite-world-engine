#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Material of the ground of a chunk that is not loaded: the one of the loaded chunks, with the biomes of this chunk.</summary>
 internal sealed class NearGround
 {
  private readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();private Texture2D empty;private float refresh;
  /// <summary>Biomes of 18 x 18 columns, the chunk and one around it.</summary>
  public static byte[] Biomes(ChunkCoordinate c,Func<long,long,byte> at){var b=new byte[324];for(int z=-1;z<=16;z++)for(int x=-1;x<=16;x++)b[(z+1)*18+x+1]=at(c.X*16+x,c.Z*16+z);return b;}
  // Repeat addressing gives each chunk a window of 18 columns without moving the world positions its textures and light depend on.
  public static void Paint(ChunkCoordinate c,byte[] biomes,Texture2D first,Texture2D second)
  {
   // Main thread only, so the two pictures are used again and again.
   for(int z=-1;z<=16;z++)for(int x=-1;x<=16;x++)
   {
    byte id=biomes[(z+1)*18+x+1];int at=(int)CoordinateConverter.PositiveRemainder(c.Z*16+z+9,18)*18+(int)CoordinateConverter.PositiveRemainder(c.X*16+x+9,18);one[at]=new Color32(Full(id==1),Full(id==3),Full(id==9),Full(id==8));two[at]=new Color32(Full(id==5),0,0,0);
   }
   first.SetPixels32(one);second.SetPixels32(two);first.Apply(false,false);second.Apply(false,false);
  }
  private static readonly Color32[] one=new Color32[324],two=new Color32[324];private static byte Full(bool set){return set?(byte)255:(byte)0;}
  public static Texture2D Mask(string name){return new Texture2D(18,18,TextureFormat.RGBA32,false,true){name=name,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};}
  public MaterialPropertyBlock Properties(Texture2D first,Texture2D second)
  {
   if(empty==null){empty=new Texture2D(1,1,TextureFormat.RGBA32,false,true){name="IWE no finite splat controls"};empty.SetPixel(0,0,Color.clear);empty.Apply(false,false);}
   var p=new MaterialPropertyBlock();p.SetVector("_WorldDim",new Vector4(18,18,0,0));p.SetTexture("_CustomControl0",empty);p.SetTexture("_CustomControl1",empty);p.SetTexture("_ProcTexBiomeMask",first);p.SetTexture("_ProcTexBiomeMask2",second);return p;
  }
  private sealed class Plain{public Texture2D First,Second;public MaterialPropertyBlock Properties;}
  private readonly Dictionary<byte,Plain> plain=new Dictionary<byte,Plain>();
  /// <summary>
  /// Most chunks lie in one biome from edge to edge. Their pictures have the same colour everywhere, wherever the chunk is, so all of them use one pair
  /// and one set of properties. Null if the chunk has several biomes and needs pictures of its own.
  /// </summary>
  public MaterialPropertyBlock Shared(byte[] biomes)
  {
   byte id=biomes[0];foreach(byte b in biomes)if(b!=id)return null;Plain p;if(plain.TryGetValue(id,out p))return p.Properties;p=new Plain{First=Mask("IWE one biome mask 1"),Second=Mask("IWE one biome mask 2")};Paint(new ChunkCoordinate(0,0),biomes,p.First,p.Second);p.Properties=Properties(p.First,p.Second);plain.Add(id,p);return p.Properties;
  }
  /// <summary>Materials of a group, as the game chooses them for a loaded chunk.</summary>
  public Material Of(NearPiece piece,int part)
  {
   var all=MeshDescription.meshes;if(piece.Group!=5){var own=all[piece.Group].materials;return own==null||own.Length==0?null:own[Math.Min(part,own.Length-1)];}
   if(piece.Textures[part]>=5000)return all[1].material;var source=all[5].material;if(object.ReferenceEquals(source,seen)&&!object.ReferenceEquals(seen,null))return use;seen=source;return use=Ground(source);
  }
  // Asking for the name of a shader makes a new text every time, therefore once per picture and not once per draw call.
  private Material seen,use;public void Begin(){seen=use=null;}
  private Material Ground(Material source)
  {
   if(source==null)return null;if(source.shader==null||source.shader.name!="MicroSplat/Game"||!NativeTerrainRendering.Active)return source;
   Material copy;if(copies.TryGetValue(source,out copy))return copy;copy=new Material(source){shader=NativeTerrainRendering.PatchedShader};copies.Add(source,copy);return copy;
  }
  /// <summary>The game changes its material with the graphics settings and the world; the copies follow.</summary>
  public void Refresh(float now){if(now<refresh)return;refresh=now+2;foreach(var row in copies.ToArray()){if(row.Key==null){UnityEngine.Object.Destroy(row.Value);copies.Remove(row.Key);continue;}var shader=row.Value.shader;row.Value.CopyPropertiesFromMaterial(row.Key);row.Value.shader=shader;}}
  public void Stop(){foreach(var m in copies.Values)if(m!=null)UnityEngine.Object.Destroy(m);copies.Clear();foreach(var p in plain.Values){UnityEngine.Object.Destroy(p.First);UnityEngine.Object.Destroy(p.Second);}plain.Clear();if(empty!=null)UnityEngine.Object.Destroy(empty);empty=null;}
 }
}
#endif
