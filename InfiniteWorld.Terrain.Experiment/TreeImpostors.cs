#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Collects the lowest detail level of every installed tree model, which the game itself draws
 /// at a distance, and joins the pictures to one texture for the distant forest. Works on the
 /// main thread in small steps; the sheet is put together on a worker. Nothing is stored.
 /// </summary>
 internal sealed class TreeImpostors
 {
  internal const int Capture=1024;
  private readonly List<LodImpostorSource> sources=new List<LodImpostorSource>();private readonly Dictionary<string,int> known=new Dictionary<string,int>();private readonly List<float> heights=new List<float>();private readonly int[] models=Enumerable.Repeat(-1,LodSpecies.All.Length).ToArray();private readonly float[] scales=Enumerable.Repeat(1f,LodSpecies.All.Length).ToArray();
  private int next;private Task<LodImpostorSheet> building;private readonly CancellationTokenSource cancel=new CancellationTokenSource();private Texture2D atlas;private bool finished;private double captureMs,longestMs;private string reason="none";
  /// <summary>Where the picture of one model came from. Broad: trees that lose their leaves.</summary>
  public sealed class Origin{public int Model;public bool Broad;public Material Native;public Texture Picture;public float[] Positions,Uv;}
  public readonly List<Origin> Origins=new List<Origin>();
  /// <summary>A new copy of the picture as the game delivers it.</summary>
  public LodImpostorSource Copy(Origin o){return new LodImpostorSource(Capture,Capture,Read(o.Picture),o.Positions,o.Uv);}
  /// <summary>Puts changed parts into the texture of the distant forest without touching the rest. Main thread.</summary>
  public void Apply(LodImpostorPatch p)
  {
   var t=new Texture2D(p.Width,p.Height,TextureFormat.RGBA32,false,false){hideFlags=HideFlags.HideAndDontSave};try{t.SetPixelData(p.Rgba,0);t.Apply(false,false);Graphics.CopyTexture(t,0,0,0,0,p.Width,p.Height,atlas,0,p.Level,p.X,p.Y);}finally{UnityEngine.Object.Destroy(t);}
  }
  public bool CanRepaint{get{return Sheet!=null&&atlas!=null&&(SystemInfo.copyTextureSupport&UnityEngine.Rendering.CopyTextureSupport.Basic)!=0;}}
  /// <summary>Null until finished, or if the installed game offers no usable pictures.</summary>
  public LodImpostorSheet Sheet{get;private set;}public Material Material{get;private set;}public string Status="collecting";
  /// <summary>One model per call at most. True when done, with or without a result.</summary>
  public bool Prepare()
  {
   if(finished)return true;
   try
   {
    if(building==null)
    {
     bool captured=false;while(next<LodSpecies.All.Length&&!captured){var clock=System.Diagnostics.Stopwatch.StartNew();try{Collect(next,ref captured);}catch(Exception error){reason=LodSpecies.All[next].BlockName+": "+error.Message;}next++;captureMs+=clock.Elapsed.TotalMilliseconds;longestMs=Math.Max(longestMs,clock.Elapsed.TotalMilliseconds);}
     if(next<LodSpecies.All.Length)return false;if(sources.Count==0)return Finish("no pictures, simple crowns remain");var token=cancel.Token;building=LodWorkers.Shared.Run(()=>LodImpostorSheet.Build(sources,models,scales,token),token);return false;
    }
    if(!building.IsCompleted)return false;if(building.IsFaulted||building.IsCanceled||building.Result==null){if(building.IsFaulted)reason=building.Exception.GetBaseException().Message;return Finish("sheet unavailable, simple crowns remain");}
    var sheet=building.Result;var material=CreateMaterial(sheet);if(material==null)return Finish("cutout shader unavailable, simple crowns remain");
    atlas=new Texture2D(LodImpostorSheet.Size,LodImpostorSheet.Size,TextureFormat.RGBA32,LodImpostorSheet.MipCount,false){name="IWE distant trees of the installed game",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=1,ignoreMipmapLimit=true};for(int level=0;level<sheet.Mips.Length;level++)atlas.SetPixelData(sheet.Mips[level],level);atlas.Apply(false,true);
    material.mainTexture=atlas;Material=material;Sheet=sheet;return Finish("models="+sheet.Models+" species="+sheet.Species.Count(s=>s!=null)+"/"+sheet.Species.Length+" shader="+material.shader.name+" twoSided="+sheet.TwoSided+" textureBytes="+sheet.Mips.Sum(m=>(long)m.Length));
   }
   catch(Exception error){reason=error.Message;if(Material!=null)UnityEngine.Object.Destroy(Material);Material=null;Sheet=null;return Finish("failed, simple crowns remain");}
  }
  private bool Finish(string status){finished=true;sources.Clear();known.Clear();Status=status+" captureMs="+captureMs.ToString("F1")+" longestFrameMs="+longestMs.ToString("F1")+" lastProblem="+reason;InfiniteWorld.Bridge.GameLog.Info("IWE_LOD_TREE_IMPOSTORS "+Status);return true;}
  private static Material CreateMaterial(LodImpostorSheet sheet)
  {
   var shader=RadialFog.Find(RadialFog.Cutout)??VanillaTerrainMap.BundledShader("IWE/Vegetation/CutoutTwoSided");sheet.TwoSided=shader!=null;if(shader==null){shader=new[]{"Legacy Shaders/Transparent/Cutout/VertexLit","Legacy Shaders/Transparent/Cutout/Diffuse"}.Select(VanillaLodMaterials.InstalledShader).FirstOrDefault(s=>s!=null&&s.isSupported);if(shader==null)return null;}
   var material=new Material(shader){name="IWE distant trees",color=Color.white};VanillaLodMaterials.ConfigureTerrain(material);if(material.HasProperty("_Cutoff"))material.SetFloat("_Cutoff",LodImpostorSheet.Cutoff);if(material.HasProperty("_Emission"))material.SetColor("_Emission",Color.black);return material;
  }
  private void Collect(int species,ref bool captured)
  {
   var kind=LodSpecies.All[species];var block=Block.GetBlockValue("IWE_"+kind.BlockName,false);if(block.isair)block=Block.GetBlockValue(kind.BlockName,false);if(block.isair)return;var shape=block.Block.shape as BlockShapeModelEntity;var root=shape==null?null:shape.getPrefab();if(root==null)return;
   var group=root.GetComponentsInChildren<LODGroup>(true).FirstOrDefault();if(group==null)return;var levels=group.GetLODs();if(levels.Length<2)return;MeshFilter filter=null;Material material=null;foreach(var renderer in levels[levels.Length-1].renderers){var mesh=renderer as MeshRenderer;if(mesh==null||mesh.sharedMaterial==null||mesh.GetComponent<MeshFilter>()==null)continue;filter=mesh.GetComponent<MeshFilter>();material=mesh.sharedMaterial;break;}
   // Only the picture levels of the models qualify: a few planes with a texture that shows whole trees.
   if(filter==null||filter.sharedMesh==null||!material.IsKeywordEnabled("EFFECT_BILLBOARD")||!filter.sharedMesh.isReadable||filter.sharedMesh.vertexCount<12||filter.sharedMesh.vertexCount>96)return;var texture=material.mainTexture;if(texture==null)return;
   var matrix=Matrix4x4.Scale(root.localScale)*root.worldToLocalMatrix*filter.transform.localToWorldMatrix;var vertices=filter.sharedMesh.vertices;var uv=filter.sharedMesh.uv;int count=vertices.Length/6*6;if(uv.Length<count)return;var positions=new float[count*3];var coordinates=new float[count*2];float low=float.MaxValue,high=float.MinValue;for(int i=0;i<count;i++){var p=matrix.MultiplyPoint3x4(vertices[i]);positions[i*3]=p.x;positions[i*3+1]=p.y;positions[i*3+2]=p.z;coordinates[i*2]=uv[i].x;coordinates[i*2+1]=uv[i].y;low=Math.Min(low,p.y);high=Math.Max(high,p.y);}
   if(!(high-low>.2f&&high-low<120))return;string key=filter.sharedMesh.GetInstanceID()+":"+texture.GetInstanceID();int model;if(!known.TryGetValue(key,out model)){captured=true;model=sources.Count;sources.Add(new LodImpostorSource(Capture,Capture,Read(texture),positions,coordinates));heights.Add(high-low);known.Add(key,model);Origins.Add(new Origin{Model=model,Native=material,Picture=texture,Positions=positions,Uv=coordinates});}if(kind.Crown==LodCrown.Broadleaf)foreach(var o in Origins)if(o.Model==model)o.Broad=true;models[species]=model;scales[species]=(high-low)/heights[model];
  }
  // The installed textures are not readable; the graphics card hands out a reduced copy once.
  internal static byte[] Read(Texture source)
  {
   var target=RenderTexture.GetTemporary(Capture,Capture,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);var active=RenderTexture.active;bool write=GL.sRGBWrite;Texture2D copy=null;
   try{GL.sRGBWrite=QualitySettings.activeColorSpace==ColorSpace.Linear;Graphics.Blit(source,target);RenderTexture.active=target;copy=new Texture2D(Capture,Capture,TextureFormat.RGBA32,false,false);copy.ReadPixels(new Rect(0,0,Capture,Capture),0,0,false);return copy.GetRawTextureData();}
   finally{GL.sRGBWrite=write;RenderTexture.active=active;RenderTexture.ReleaseTemporary(target);if(copy!=null)UnityEngine.Object.Destroy(copy);}
  }
  public void Stop(){cancel.Cancel();if(building!=null)building.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);if(Material!=null)UnityEngine.Object.Destroy(Material);if(atlas!=null)UnityEngine.Object.Destroy(atlas);Material=null;atlas=null;Sheet=null;finished=true;}
 }
}
#endif
