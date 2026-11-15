#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.IO;using System.Reflection;using System.Runtime.CompilerServices;using HarmonyLib;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 // Scoped native material data, not an RGB correction or global shader override.
 public static class NativeTerrainRendering
 {
  private static AssetBundle shaderBundle;private static Shader patchedShader;
  private static Shader TerrainShader(){if(patchedShader!=null)return patchedShader;string path=Path.Combine(Path.GetDirectoryName(typeof(NativeTerrainRendering).Assembly.Location),"Rendering/terrain.bundle");shaderBundle=AssetBundle.LoadFromFile(path);if(shaderBundle==null)throw new InvalidOperationException("PP5 terrain shader bundle failed to load");patchedShader=shaderBundle.LoadAsset<Shader>("Assets/AssetBundles/TerrainTextures/Microsplat/MicroSplat.shader");if(patchedShader==null)throw new InvalidOperationException("PP5 native shader unavailable");GameLog.Info("PP5_TERRAIN_SHADER_LOADED coordinateSentinel=neutralized");return patchedShader;}
  internal static Shader PatchedShader{get{return TerrainShader();}}
  internal static volatile bool Active;public static long AsphaltOverrides,ChunkBindings;
  internal sealed class Observation{public string Shader,Vertex,Mask,Parameters,Arrays;public Vector3 Local;public long Uploads;public string LastUpload;}
  internal static readonly ConditionalWeakTable<Chunk,Observation> Observations=new ConditionalWeakTable<Chunk,Observation>();
  public static void Install(Harmony h){if(!AdvancedWorldAdapter.Enabled)return;LinuxFullscreenCoordinator.Install(h);var color=typeof(VoxelMeshTerrain).GetMethod("GetColorForTexId",new[]{typeof(Transvoxel.BuildVertex).MakeByRefType()});RuntimeGuard.RequirePatchTarget(color);h.Patch(color,postfix:new HarmonyMethod(typeof(NativeTerrainRendering).GetMethod("Color")));var copy=typeof(ChunkGameObject).GetMethod("copyToMesh",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(int)},null);RuntimeGuard.RequirePatchTarget(copy);h.Patch(copy,postfix:new HarmonyMethod(typeof(NativeTerrainRendering).GetMethod("Copied")));}
  public static void Color(VoxelMeshTerrain __instance,ref Transvoxel.BuildVertex __0){if(!Active||__instance.IsPreviewVoxelMesh)return;
   // Original cColAsphalt.a=.8 retains 20% of the finite procedural biome
   // backdrop. The actual asphalt texture/normal/roughness are unchanged.
   if(VoxelMeshTerrain.DecodeMainTexId(__0.texture)==10){__0.color.a=1;System.Threading.Interlocked.Increment(ref AsphaltOverrides);}}
  public static void Copied(ChunkGameObject __instance){if(!Active||__instance.chunk==null)return;var binding=__instance.GetComponent<NativeTerrainMaskBinding>();if(binding==null)binding=__instance.gameObject.AddComponent<NativeTerrainMaskBinding>();binding.Bind(__instance);}
  public static byte BiomeIdFor(InfiniteWorld.Generation.AdvancedBiome biome){string name=biome==InfiniteWorld.Generation.AdvancedBiome.Snow?"snow":biome==InfiniteWorld.Generation.AdvancedBiome.Desert?"desert":biome==InfiniteWorld.Generation.AdvancedBiome.Wasteland?"wasteland":biome==InfiniteWorld.Generation.AdvancedBiome.Burnt?"burnt_forest":"pine_forest";// The native registry is absent in the main menu/headless UI fixture.
   // These fallback IDs were read from the verified installed b10 biomes.xml;
   // real loaded worlds continue to use their native name registry.
   if(BiomeDefinition.nameToId!=null)return BiomeDefinition.nameToId[name];return biome==InfiniteWorld.Generation.AdvancedBiome.Snow?(byte)1:biome==InfiniteWorld.Generation.AdvancedBiome.Desert?(byte)5:biome==InfiniteWorld.Generation.AdvancedBiome.Wasteland?(byte)8:biome==InfiniteWorld.Generation.AdvancedBiome.Burnt?(byte)9:(byte)3;}
  public static Color[] ReadBiomeMasks(Chunk chunk){var n=new int[5];for(int z=0;z<16;z++)for(int x=0;x<16;x++){byte b=chunk.GetBiomeId(x,z);int i=b==1?0:b==3?1:b==9?2:b==8?3:b==5?4:-1;if(i>=0)n[i]++;}return new[]{new Color(n[0]/256f,n[1]/256f,n[2]/256f,n[3]/256f),new Color(n[4]/256f,0,0,0)};}
  public static string Describe(Chunk c){Observation o;if(c==null||!Observations.TryGetValue(c,out o))return "Native shader/vertex/masks: Not instrumented (no observed mesh upload)";return "Native shader="+o.Shader+" vertex0="+o.Vertex+" mask="+o.Mask+" localRender="+o.Local+" origin="+Origin.position+" parameters="+o.Parameters+" textureArrays="+o.Arrays+" observedUploads="+o.Uploads+" lastUploadUtc="+o.LastUpload+" masks=18x18 global per-column halo; coordinate sentinel neutralized; shader arrays unchanged";}
 }
 public sealed class NativeTerrainMaskBinding:MonoBehaviour
 {
  private readonly Dictionary<Renderer,Material> originals=new Dictionary<Renderer,Material>();private readonly Dictionary<Material,Material> materials=new Dictionary<Material,Material>();
  private Texture2D first,second,emptyControls;private Chunk chunk;private ChunkGameObject owner;private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
  private void Textures(){if(first!=null)return;emptyControls=new Texture2D(1,1,TextureFormat.RGBA32,false,true){name="IWE no finite splat controls"};emptyControls.SetPixel(0,0,Color.clear);emptyControls.Apply(false,false);first=new Texture2D(18,18,TextureFormat.RGBA32,false,true){name="IWE native chunk biome mask 1",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};second=new Texture2D(18,18,TextureFormat.RGBA32,false,true){name="IWE native chunk biome mask 2",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};}
  public void Bind(ChunkGameObject gameObjectChunk)
  {
   owner=gameObjectChunk;chunk=owner.chunk;var weights=new int[5];for(int z=0;z<16;z++)for(int x=0;x<16;x++){byte biome=chunk.GetBiomeId(x,z);int index=biome==1?0:biome==3?1:biome==9?2:biome==8?3:biome==5?4:-1;if(index>=0)weights[index]++;}
   if(weights[0]+weights[1]+weights[2]+weights[3]+weights[4]==0)return;Textures();
   // Repeat addressing gives each renderer a bounded 18-column window without
   // offsetting world positions used by native triplanar textures or lighting.
   var a=new Color[324];var b=new Color[324];var world=GameManager.Instance.World;
   for(int z=-1;z<=16;z++)for(int x=-1;x<=16;x++){
    int gx=checked(chunk.X*16+x),gz=checked(chunk.Z*16+z);var neighbor=world==null?null:world.ChunkCache.GetChunkSync(WorldChunkCache.MakeChunkKey(gx>>4,gz>>4));
    byte id=neighbor!=null?neighbor.GetBiomeId(gx&15,gz&15):NativeTerrainRendering.BiomeIdFor(AdvancedWorldAdapter.Source.Biome(gx,gz));
    int px=((gx+9)%18+18)%18,pz=((gz+9)%18+18)%18,at=pz*18+px;
    a[at]=new Color(id==1?1:0,id==3?1:0,id==9?1:0,id==8?1:0);b[at]=new Color(id==5?1:0,0,0,0);
   }
   first.SetPixels(a);second.SetPixels(b);first.Apply(false,false);second.Apply(false,false);
   var observation=NativeTerrainRendering.Observations.GetValue(chunk,c=>new NativeTerrainRendering.Observation());observation.Uploads++;observation.LastUpload=DateTime.UtcNow.ToString("O");
   foreach(var layer in owner.layers){if(layer==null||layer.m_MeshRenderer==null)continue;for(int i=0;i<layer.m_MeshRenderer.Length;i++){var r=layer.m_MeshRenderer[i];if(r==null||r.sharedMaterial==null||r.sharedMaterial.shader==null||r.sharedMaterial.shader.name!="MicroSplat/Game")continue;if(!originals.ContainsKey(r)){var original=r.sharedMaterial;Material replacement;if(!materials.TryGetValue(original,out replacement)){replacement=new Material(original){shader=NativeTerrainRendering.PatchedShader};materials.Add(original,replacement);}originals.Add(r,original);r.sharedMaterial=replacement;}r.GetPropertyBlock(block);block.SetVector("_WorldDim",new Vector4(18,18,0,0));block.SetTexture("_CustomControl0",emptyControls);block.SetTexture("_CustomControl1",emptyControls);block.SetTexture("_ProcTexBiomeMask",first);block.SetTexture("_ProcTexBiomeMask2",second);r.SetPropertyBlock(block);observation.Shader=r.sharedMaterial.shader.name;observation.Local=r.transform.position;observation.Parameters="WorldDim:"+block.GetVector("_WorldDim")+",ShaderMode:"+r.sharedMaterial.GetFloat("_ShaderMode")+",BiomeCurveWeight:"+r.sharedMaterial.GetFloat("_ProcBiomeCurveWeight");var array=r.sharedMaterial.GetTexture("_Diffuse");observation.Arrays=array==null?"absent":array.name;observation.Mask=string.Join(",",weights);var filter=layer.m_MeshFilter[i];if(filter!=null&&filter.sharedMesh!=null&&filter.sharedMesh.isReadable){var colors=filter.sharedMesh.colors;observation.Vertex=colors.Length==0?"absent":colors[0].ToString();}else observation.Vertex="Not readable";}}
   NativeTerrainRendering.ChunkBindings++;
  }
  private void OnDisable(){foreach(var pair in originals){var r=pair.Key;if(r==null)continue;r.sharedMaterial=pair.Value;r.GetPropertyBlock(block);block.SetVector("_WorldDim",pair.Value.GetVector("_WorldDim"));foreach(string name in new[]{"_ProcTexBiomeMask","_ProcTexBiomeMask2","_CustomControl0","_CustomControl1"})block.SetTexture(name,pair.Value.GetTexture(name));r.SetPropertyBlock(block);}originals.Clear();foreach(var material in materials.Values)Destroy(material);materials.Clear();}
  private void OnDestroy(){if(emptyControls!=null)Destroy(emptyControls);if(first!=null)Destroy(first);if(second!=null)Destroy(second);}
 }
}
#endif
