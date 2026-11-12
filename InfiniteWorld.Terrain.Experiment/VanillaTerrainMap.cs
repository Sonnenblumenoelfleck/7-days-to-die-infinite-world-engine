#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 // A spatial control map decouples actual block texture identity from coarse mesh triangles.
 // Compiled native diffuse programs with a genuinely forward-only pass layout.
 // Keep opaque depth participation; a late transparent queue is not equivalent.
 internal sealed class VanillaTerrainMap
 {
  private static Shader baseShader,addShader;private static bool resolved;private static AssetBundle shaderBundle;
  public readonly List<Material> Materials=new List<Material>();private readonly List<Texture2D> controls=new List<Texture2D>();private readonly List<int[]> layers=new List<int[]>();private long binding=-1;public int Segments;public long Bytes{get{return controls.Sum(t=>(long)UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t));}}
  public static VanillaTerrainMap Create(ProceduralLodData data,VanillaLodMaterials pool)
  {
   if(data.DetailMaterials==null)return null;if(!resolved){string path=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(VanillaTerrainMap).Assembly.Location),"Rendering/lod-forward.bundle");shaderBundle=AssetBundle.LoadFromFile(path);if(shaderBundle==null)throw new InvalidOperationException("LOD forward shader bundle unavailable");var shaders=shaderBundle.LoadAllAssets<Shader>();baseShader=shaders.FirstOrDefault(v=>v.name=="IWE/Terrain/DiffuseForward");addShader=shaders.FirstOrDefault(v=>v.name=="IWE/Terrain/DiffuseAddForward");InfiniteWorld.Bridge.GameLog.Info("PP9_SPATIAL_SHADER_LOAD assets="+shaders.Length+" base="+(baseShader==null?"missing":baseShader.name+":"+baseShader.isSupported)+" add="+(addShader==null?"missing":addShader.name+":"+addShader.isSupported));resolved=true;}var first=baseShader;var add=addShader;if(first==null||add==null||!first.isSupported||!add.isSupported)throw new InvalidOperationException("LOD forward terrain shader unsupported");
   var result=new VanillaTerrainMap();try{var palette=data.DetailMaterials.Distinct().OrderBy(v=>v).ToArray();int n=data.MaterialResolution;result.Segments=palette.Length;
    for(int start=0;start<palette.Length;start+=4){var ids=palette.Skip(start).Take(4).Select(v=>(int)v).ToArray();var pixels=new Color32[n*n];for(int i=0;i<pixels.Length;i++){int channel=Array.IndexOf(ids,(int)data.DetailMaterials[i]);pixels[i]=new Color32((byte)(channel==0?255:0),(byte)(channel==1?255:0),(byte)(channel==2?255:0),(byte)(channel==3?255:0));}
     var texture=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="IWE authoritative terrain control",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4,ignoreMipmapLimit=true};result.controls.Add(texture);texture.SetPixels32(pixels);texture.Apply(true,false);
     var material=new Material(start==0?first:add){name="IWE spatial native terrain layers",renderQueue=1990+start/4};result.Materials.Add(material);result.layers.Add(ids);material.SetTexture("_Control",texture);material.SetShaderPassEnabled("ShadowCaster",false);
     for(int channel=0;channel<4;channel++){string property="_Splat"+channel;material.SetVector(property+"_ST",new Vector4(data.Tile.Size/16f,data.Tile.Size/16f,.5f/16,.5f/16));}
    }result.Bind(pool);return result;
   }catch{result.Dispose();throw;}
  }
  public void Bind(VanillaLodMaterials pool){if(binding==pool.BindingRevision)return;for(int i=0;i<Materials.Count;i++)for(int channel=0;channel<4;channel++)Materials[i].SetTexture("_Splat"+channel,pool.LayerTexture(layers[i][Math.Min(channel,layers[i].Length-1)]));binding=pool.BindingRevision;}
  public void Dispose(){foreach(var m in Materials)UnityEngine.Object.Destroy(m);Materials.Clear();foreach(var t in controls)UnityEngine.Object.Destroy(t);controls.Clear();}
 }
}
#endif
