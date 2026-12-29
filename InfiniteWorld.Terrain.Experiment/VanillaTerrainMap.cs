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
  private static Shader[] shaders=new Shader[0];
  private static void Resolve(){if(!resolved){string path=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(VanillaTerrainMap).Assembly.Location),"Rendering/lod-forward.bundle");shaderBundle=AssetBundle.LoadFromFile(path);if(shaderBundle==null)throw new InvalidOperationException("LOD forward shader bundle unavailable");shaders=shaderBundle.LoadAllAssets<Shader>();baseShader=shaders.FirstOrDefault(v=>v.name=="IWE/Terrain/DiffuseForward");addShader=shaders.FirstOrDefault(v=>v.name=="IWE/Terrain/DiffuseAddForward");InfiniteWorld.Bridge.GameLog.Info("PP9_SPATIAL_SHADER_LOAD assets="+shaders.Length+" base="+(baseShader==null?"missing":baseShader.name+":"+baseShader.isSupported)+" add="+(addShader==null?"missing":addShader.name+":"+addShader.isSupported));resolved=true;}}
  /// <summary>A supported shader of the bundle built from the installed game, or null.</summary>
  public static Shader BundledShader(string name){Resolve();return shaders.FirstOrDefault(s=>s!=null&&s.name==name&&s.isSupported);}
  public static VanillaTerrainMap Create(ProceduralTile tile,LodTileMeshes data,VanillaLodMaterials pool)
  {
   Resolve();var first=RadialFog.Find(RadialFog.Ground)??baseShader;var add=RadialFog.Find(RadialFog.GroundAdd)??addShader;if(first==null||add==null||!first.isSupported||!add.isSupported)throw new InvalidOperationException("LOD forward terrain shader unsupported");
   var result=new VanillaTerrainMap();try{int n=data.MapSize;float cell=tile.Size/(float)(n-1);
    // Texel centres are lattice points, therefore scale and offset differ from size/16 by half a cell.
    var scale=new Vector4(n*cell/16,n*cell/16,(.5f-.5f*cell)/16,(.5f-.5f*cell)/16);
    result.size=n;for(int pass=0;pass<data.Controls.Length;pass++){var map=data.Controls[pass];
     var texture=Control(n,LodShade.Apply(map.Pixels,data.Shade));result.controls.Add(texture);
     var material=new Material(pass==0?first:add){name="IWE spatial native terrain layers",renderQueue=1990+pass};result.Materials.Add(material);result.layers.Add(map.Layers);result.Segments+=map.Layers.Length;material.SetTexture("_Control",texture);material.SetShaderPassEnabled("ShadowCaster",false);for(int channel=0;channel<4;channel++)material.SetVector("_Splat"+channel+"_ST",scale);
    }result.Bind(pool);return result;
   }catch{result.Dispose();throw;}
  }
  private int size;
  private static Texture2D Control(int n,byte[] pixels){var texture=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="IWE authoritative terrain control",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4,ignoreMipmapLimit=true};texture.SetPixelData(pixels,0);texture.Apply(true,true);return texture;}
  /// <summary>New texture weights with the shade in them, prepared by a worker.</summary>
  public void Shade(byte[][] pixels){if(pixels.Length!=controls.Count)return;for(int i=0;i<pixels.Length;i++){var next=Control(size,pixels[i]);var old=controls[i];controls[i]=next;Materials[i].SetTexture("_Control",next);UnityEngine.Object.Destroy(old);}}
  public void Bind(VanillaLodMaterials pool){if(binding==pool.BindingRevision)return;for(int i=0;i<Materials.Count;i++)for(int channel=0;channel<4;channel++)Materials[i].SetTexture("_Splat"+channel,pool.LayerTexture(layers[i][Math.Min(channel,layers[i].Length-1)]));binding=pool.BindingRevision;}
  public void Dispose(){foreach(var m in Materials)UnityEngine.Object.Destroy(m);Materials.Clear();foreach(var t in controls)UnityEngine.Object.Destroy(t);controls.Clear();}
 }
}
#endif
