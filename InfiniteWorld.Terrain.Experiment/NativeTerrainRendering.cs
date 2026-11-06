#if IWE_TERRAIN_CLIENT
using System;using System.Reflection;using System.Runtime.CompilerServices;using HarmonyLib;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 // Scoped native material data, not an RGB correction or global shader override.
 public static class NativeTerrainRendering
 {
  internal static volatile bool Active;public static long AsphaltOverrides,ChunkBindings;
  internal sealed class Observation{public string Shader,Vertex,Mask,Parameters,Arrays;public Vector3 Local;}
  internal static readonly ConditionalWeakTable<Chunk,Observation> Observations=new ConditionalWeakTable<Chunk,Observation>();
  public static void Install(Harmony h){if(!AdvancedWorldAdapter.Enabled)return;var color=typeof(VoxelMeshTerrain).GetMethod("GetColorForTexId",new[]{typeof(Transvoxel.BuildVertex).MakeByRefType()});RuntimeGuard.RequirePatchTarget(color);h.Patch(color,postfix:new HarmonyMethod(typeof(NativeTerrainRendering).GetMethod("Color")));var copy=typeof(ChunkGameObject).GetMethod("copyToMesh",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(int)},null);RuntimeGuard.RequirePatchTarget(copy);h.Patch(copy,postfix:new HarmonyMethod(typeof(NativeTerrainRendering).GetMethod("Copied")));}
  public static void Color(VoxelMeshTerrain __instance,ref Transvoxel.BuildVertex __0){if(!Active||__instance.IsPreviewVoxelMesh)return;
   // Original cColAsphalt.a=.8 retains 20% of the finite procedural biome
   // backdrop. The actual asphalt texture/normal/roughness are unchanged.
   if(VoxelMeshTerrain.DecodeMainTexId(__0.texture)==10){__0.color.a=1;System.Threading.Interlocked.Increment(ref AsphaltOverrides);}}
  public static void Copied(ChunkGameObject __instance){if(!Active||__instance.chunk==null)return;var binding=__instance.GetComponent<NativeTerrainMaskBinding>();if(binding==null)binding=__instance.gameObject.AddComponent<NativeTerrainMaskBinding>();binding.Bind(__instance);}
  public static Color[] ReadBiomeMasks(Chunk chunk){var n=new int[5];for(int z=0;z<16;z++)for(int x=0;x<16;x++){byte b=chunk.GetBiomeId(x,z);int i=b==1?0:b==3?1:b==9?2:b==8?3:b==5?4:-1;if(i>=0)n[i]++;}return new[]{new Color(n[0]/256f,n[1]/256f,n[2]/256f,n[3]/256f),new Color(n[4]/256f,0,0,0)};}
  public static string Describe(Chunk c){Observation o;if(c==null||!Observations.TryGetValue(c,out o))return "Native shader/vertex/masks: Not instrumented (no observed mesh upload)";return "Native shader="+o.Shader+" vertex0="+o.Vertex+" mask="+o.Mask+" localRender="+o.Local+" origin="+Origin.position+" parameters="+o.Parameters+" textureArrays="+o.Arrays+" masks=chunk-biome histogram; shader arrays unchanged";}
 }
 public sealed class NativeTerrainMaskBinding:MonoBehaviour
 {
  private Texture2D first,second;private Chunk chunk;private ChunkGameObject owner;private int stamp=-1;private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
  private void Textures(){if(first!=null)return;first=new Texture2D(1,1,TextureFormat.RGBA32,false,true){name="IWE native chunk biome mask 1",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point};second=new Texture2D(1,1,TextureFormat.RGBA32,false,true){name="IWE native chunk biome mask 2",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Point};}
  public void Bind(ChunkGameObject gameObjectChunk)
  {
   owner=gameObjectChunk;chunk=owner.chunk;var weights=new int[5];for(int z=0;z<16;z++)for(int x=0;x<16;x++){byte biome=chunk.GetBiomeId(x,z);int index=biome==1?0:biome==3?1:biome==9?2:biome==8?3:biome==5?4:-1;if(index>=0)weights[index]++;}
   if(weights[0]+weights[1]+weights[2]+weights[3]+weights[4]==0)return;int hash=17;foreach(int n in weights)hash=unchecked(hash*31+n);Textures();if(hash!=stamp){stamp=hash;first.SetPixel(0,0,new Color(weights[0]/256f,weights[1]/256f,weights[2]/256f,weights[3]/256f));second.SetPixel(0,0,new Color(weights[4]/256f,0,0,0));first.Apply(false,false);second.Apply(false,false);}
   var observation=NativeTerrainRendering.Observations.GetValue(chunk,c=>new NativeTerrainRendering.Observation());
   foreach(var layer in owner.layers){if(layer==null||layer.m_MeshRenderer==null)continue;for(int i=0;i<layer.m_MeshRenderer.Length;i++){var r=layer.m_MeshRenderer[i];if(r==null||r.sharedMaterial==null||r.sharedMaterial.shader==null||r.sharedMaterial.shader.name!="MicroSplat/Game")continue;r.GetPropertyBlock(block);block.SetTexture("_ProcTexBiomeMask",first);block.SetTexture("_ProcTexBiomeMask2",second);r.SetPropertyBlock(block);observation.Shader=r.sharedMaterial.shader.name;observation.Local=r.transform.position;observation.Parameters="WorldDim:"+r.sharedMaterial.GetVector("_WorldDim")+",ShaderMode:"+r.sharedMaterial.GetFloat("_ShaderMode")+",BiomeCurveWeight:"+r.sharedMaterial.GetFloat("_ProcBiomeCurveWeight");var array=r.sharedMaterial.GetTexture("_Diffuse");observation.Arrays=array==null?"absent":array.name;observation.Mask=string.Join(",",weights);var filter=layer.m_MeshFilter[i];if(filter!=null&&filter.sharedMesh!=null&&filter.sharedMesh.isReadable){var colors=filter.sharedMesh.colors;observation.Vertex=colors.Length==0?"absent":colors[0].ToString();}else observation.Vertex="Not readable";}}
   NativeTerrainRendering.ChunkBindings++;
  }
  private void OnDisable(){if(owner==null)return;foreach(var layer in owner.layers){if(layer==null||layer.m_MeshRenderer==null)continue;foreach(var r in layer.m_MeshRenderer){if(r==null||r.sharedMaterial==null||r.sharedMaterial.shader==null||r.sharedMaterial.shader.name!="MicroSplat/Game")continue;r.GetPropertyBlock(block);block.SetTexture("_ProcTexBiomeMask",r.sharedMaterial.GetTexture("_ProcTexBiomeMask"));block.SetTexture("_ProcTexBiomeMask2",r.sharedMaterial.GetTexture("_ProcTexBiomeMask2"));r.SetPropertyBlock(block);}}}
  private void OnDestroy(){if(first!=null)Destroy(first);if(second!=null)Destroy(second);}
 }
}
#endif
