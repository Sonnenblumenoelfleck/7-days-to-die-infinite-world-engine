#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal sealed class VanillaLodMaterials
 {
  private static Shader terrainShader;public static string TerrainShaderStatus="unresolved";
  // Native forward vertex lighting avoids deferred screen-space AO on far coarse surfaces.
  // Load only the installed built-in shader dependency; no texture/shader copy in the ZIP.
  public static Shader ResolveTerrainShader(){if(terrainShader!=null)return terrainShader;const string name="Legacy Shaders/VertexLit";Shader candidate=RadialFog.Find(RadialFog.Object)??Shader.Find(name);if(candidate==null){try{foreach(var bundle in AssetBundle.GetAllLoadedAssetBundles())if(bundle.name.IndexOf("unitybuiltinshaders",StringComparison.OrdinalIgnoreCase)>=0){candidate=bundle.LoadAllAssets<Shader>().FirstOrDefault(v=>v!=null&&v.name==name);if(candidate!=null)break;}}catch(Exception error){TerrainShaderStatus="forward shader load failed: "+error.Message;}}if(candidate!=null&&candidate.isSupported){terrainShader=candidate;TerrainShaderStatus="installed-forward-vertexlit deferredAO=false";}else{terrainShader=Shader.Find("Standard");TerrainShaderStatus="fallback-Standard forward shader unavailable; AO fix unavailable";}InfiniteWorld.Bridge.GameLog.Info("PP8_LOD_TERRAIN_SHADER "+TerrainShaderStatus+" globalAOUnchanged=true");return terrainShader;}
  // Terrain is diffuse. VertexLit uses _SpecColor/_Shininess, whereas Standard
  // uses metallic/smoothness. Configure both paths explicitly, including fallback.
  internal static void ConfigureTerrain(Material material)
  {
   foreach(string property in new[]{"_Glossiness","_GlossMapScale","_Metallic","_SpecularHighlights","_EnvironmentReflections","_GlossyReflections"})
    if(material.HasProperty(property))material.SetFloat(property,0);
   if(material.HasProperty("_SpecColor"))material.SetColor("_SpecColor",Color.black);
   material.DisableKeyword("_SPECGLOSSMAP");material.DisableKeyword("_METALLICGLOSSMAP");
   material.EnableKeyword("_GLOSSYREFLECTIONS_OFF");material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
  }
  internal static Shader InstalledShader(string name){var result=Shader.Find(name);if(result!=null)return result;foreach(var bundle in AssetBundle.GetAllLoadedAssetBundles())if(bundle.name.IndexOf("unitybuiltinshaders",StringComparison.OrdinalIgnoreCase)>=0){result=bundle.LoadAllAssets<Shader>().FirstOrDefault(v=>v!=null&&v.name==name);if(result!=null)return result;}return null;}
  public long BindingRevision{get{return bindings;}}
  public Texture2D LayerTexture(int layer){if(source==null||layer<0||layer>=source.depth)throw new InvalidOperationException("LOD material map layer outside native array");Texture2D texture;if(!layers.TryGetValue(layer,out texture)){texture=CopyLayer(source,layer);layers.Add(layer,texture);}return texture;}
  private Texture2DArray source;private readonly Dictionary<int,Material> volumeMaterials=new Dictionary<int,Material>();private readonly Dictionary<int,Texture2D> layers=new Dictionary<int,Texture2D>();private bool refresh;private float retry;private int detail=1;private long copyExceptions,bindings,textureBytes;public bool Ready{get;private set;}public string Status="Waiting for installed Vanilla terrain texture array";
  // Refresh derived textures atomically. Existing meshes keep valid old textures if copying fails.
  public void RequestRefresh(){refresh=true;retry=0;}
  private static void CopyMip(Texture2DArray array,int layer,int mip,Texture2D target){Graphics.CopyTexture(array,layer,mip,target,0,mip);}
  private Texture2D CopyLayer(Texture2DArray array,int layer){if(layer<0||layer>=array.depth)throw new InvalidOperationException("Native terrain texture layer outside installed array");var texture=new Texture2D(array.width,array.height,array.format,true,false){name="IWE installed Vanilla terrain layer "+layer,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4,ignoreMipmapLimit=true,mipMapBias=detail==0?2:detail==1?1:0};try{for(int mip=0;mip<Math.Min(array.mipmapCount,texture.mipmapCount);mip++)CopyMip(array,layer,mip,texture);return texture;}catch{UnityEngine.Object.Destroy(texture);throw;}}
  public bool Bind(Material[] materials)
  {
   if(Ready&&!refresh)return true;if(Time.realtimeSinceStartup<retry)return Ready;if(MeshDescription.meshes==null||MeshDescription.meshes.Length<=5)return Ready;var description=MeshDescription.meshes[5];Texture2DArray array=description.TexDiffuse as Texture2DArray;if(array==null){var native=description.BaseMaterial;if(native!=null)foreach(string name in native.GetTexturePropertyNames()){var candidate=native.GetTexture(name) as Texture2DArray;if(candidate!=null&&name.ToLowerInvariant().Contains("diff")){array=candidate;break;}}}if(array==null)return Ready;
   var staged=new Dictionary<int,Texture2D>();try{int[] map=AdvancedWorldGenerator.BlockNames.Select(name=>Block.GetBlockValue(name,false).Block.TerrainTAIndex).ToArray();foreach(int layer in map.Concat(layers.Keys).Distinct())staged.Add(layer,CopyLayer(array,layer));
    foreach(var texture in layers.Values)UnityEngine.Object.Destroy(texture);layers.Clear();foreach(var row in staged)layers.Add(row.Key,row.Value);staged.Clear();source=array;
    for(int i=0;i<materials.Length;i++){materials[i].color=Color.white;materials[i].mainTexture=layers[map[i]];ConfigureTerrain(materials[i]);}foreach(var row in volumeMaterials)row.Value.mainTexture=layers[row.Key];
    Ready=true;refresh=false;bindings++;textureBytes=layers.Values.Sum(t=>(long)UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t));Status="Vanilla terrain array="+array.name+" layers="+layers.Count+" size="+array.width+"x"+array.height+" mipLevels="+array.mipmapCount+" filtering=trilinear anisotropy=4 textureCopyExceptions="+copyExceptions+" textureBindings="+bindings+" trackedTextureBytes="+textureBytes;InfiniteWorld.Bridge.GameLog.Info("PP8_LOD_VANILLA_MATERIALS "+Status+" copiedIntoRelease=false");return true;
   }catch(Exception error){foreach(var texture in staged.Values)UnityEngine.Object.Destroy(texture);copyExceptions++;retry=Time.realtimeSinceStartup+2;Status="Vanilla texture refresh retry; retainedPrevious="+Ready+" textureCopyExceptions="+copyExceptions+" reason="+error.Message;return Ready;}
  }
  public Material VolumeMaterial(int layer){Material material;if(volumeMaterials.TryGetValue(layer,out material))return material;if(source==null||layer<0||layer>=source.depth)return null;Texture2D texture;if(!layers.TryGetValue(layer,out texture)){try{texture=CopyLayer(source,layer);layers.Add(layer,texture);}catch{copyExceptions++;return null;}}material=new Material(ResolveTerrainShader()){mainTexture=texture,color=Color.white};ConfigureTerrain(material);volumeMaterials.Add(layer,material);return material;}
  public void SetDetail(int value){if(detail==value)return;detail=value;foreach(var texture in layers.Values)texture.mipMapBias=detail==0?2:detail==1?1:0;}
  public void Stop(){foreach(var material in volumeMaterials.Values)UnityEngine.Object.Destroy(material);volumeMaterials.Clear();foreach(var texture in layers.Values)UnityEngine.Object.Destroy(texture);layers.Clear();Ready=false;refresh=false;source=null;}
 }
}
#endif
