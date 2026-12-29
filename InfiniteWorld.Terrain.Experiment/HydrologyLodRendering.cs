#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Distant water drawn by the game's own distant water shader and water textures. Its waves
 /// are laid out in world space, so near and far water continue each other.
 /// </summary>
 internal sealed class DistantWater
 {
  private const string ShaderName="Game/Water Distant Surface";
  public readonly Material Material;public readonly MaterialPropertyBlock Overrides=new MaterialPropertyBlock();public readonly string Status;private readonly Texture2D depth;
  public DistantWater()
  {
   var native=MeshDescription.meshes!=null&&MeshDescription.meshes.Length>MeshDescription.MESH_WATER&&MeshDescription.meshes[MeshDescription.MESH_WATER].materials!=null?MeshDescription.meshes[MeshDescription.MESH_WATER].materials.FirstOrDefault():null;var shader=RadialFog.Find(RadialFog.Water)??GlobalAssets.FindShader(ShaderName);
   if(native!=null&&shader!=null&&shader.isSupported)
   {
    Material=new Material(native){name="IWE distant water",shader=shader};Material.renderQueue=-1;
    // Far water is seen flat and lies on simplified ground: opaque, as the shader does by itself beyond 30 metres.
    Overrides.SetFloat("_MinAlpha",1);Overrides.SetTexture("_ClipChunks",Texture2D.blackTexture);
    // The shader drops pixels without ground in the depth texture. Distant ground is not part of
    // that texture on every graphics path; a neutral depth keeps the surface closed everywhere.
    depth=new Texture2D(1,1,TextureFormat.RGBA32,false,true){name="IWE neutral depth",hideFlags=HideFlags.HideAndDontSave};depth.SetPixel(0,0,new Color(.5f,.5f,.5f,.5f));depth.Apply(false,true);Overrides.SetTexture("_CameraDepthTexture",depth);
    Status="game-distant-water shader="+shader.name+" textures="+(Material.mainTexture!=null)+"/"+(Material.HasProperty("_BumpMap")&&Material.GetTexture("_BumpMap")!=null)+" queue="+Material.renderQueue;
   }
   else
   {
    var fallback=VanillaLodMaterials.InstalledShader("Legacy Shaders/VertexLit");if(fallback==null||!fallback.isSupported)throw new InvalidOperationException("No supported shader for distant water");
    // Lit and fogged like the ground, in the water colour of the game's own map.
    Material=new Material(fallback){name="IWE distant water fallback",mainTexture=native==null?null:native.mainTexture,color=native!=null&&native.mainTexture!=null?Color.white:BlockLiquidv2.Color,renderQueue=1999};VanillaLodMaterials.ConfigureTerrain(Material);Status="fallback-vertexlit shader="+(shader!=null)+" nativeMaterial="+(native!=null);
   }
   InfiniteWorld.Bridge.GameLog.Info("IWE_LOD_WATER "+Status);
  }
  public void Destroy(){UnityEngine.Object.Destroy(Material);if(depth!=null)UnityEngine.Object.Destroy(depth);}
 }
}
#endif
