#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;using UnityEngine;using UnityEngine.Rendering.PostProcessing;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// The game measures fog along the viewing direction. Land at the side of the picture is therefore less hazy than land of
 /// the same distance in its middle, and turning the head showed what was hidden before. Copies of the installed shaders
 /// (tools/radial_fog.py) measure the distance to the camera and end at the chosen distance. This class hands them the
 /// values and lets the picture effect that puts fog over loaded chunks use its copy. Colour and strength come from the game.
 /// </summary>
 internal static class RadialFog
 {
  public const string Ground="IWE/Radial/Ground",GroundAdd="IWE/Radial/GroundAdd",Object="IWE/Radial/Object",Cutout="IWE/Radial/Cutout",Water="IWE/Radial/Water",Picture="IWE/Radial/Picture";
  private static readonly int ground=Shader.PropertyToID("_IweDistantFog_"),water=Shader.PropertyToID("_IweWatFog"),picture=Shader.PropertyToID("_IweFogProjection"),gameFog=Shader.PropertyToID("_FogParams");
  private static readonly Dictionary<PostProcessResources,Shader> replaced=new Dictionary<PostProcessResources,Shader>();private static float nextSearch;private static bool pictureMissing;
  /// <summary>Ground is the reason for all of this: without its copies everything stays as the game has it.</summary>
  public static bool Active{get{if(!checkedShaders){active=VanillaTerrainMap.BundledShader(Ground)!=null&&VanillaTerrainMap.BundledShader(GroundAdd)!=null;checkedShaders=true;}return active;}}private static bool active,checkedShaders;
  /// <summary>The copy, or null if it was not built or this graphics card cannot use it.</summary>
  public static Shader Find(string name){return Active?VanillaTerrainMap.BundledShader(name):null;}
  /// <summary>Right before the camera decides what it draws, after the game and the mod have chosen the strength of the fog.</summary>
  public static void Apply(Camera camera,int radius)
  {
   if(!Active)return;double density=RenderSettings.fogDensity;var projection=camera.projectionMatrix;float end=(float)LodVisibility.FadeScale(radius);
   Shader.SetGlobalVector(ground,new Vector4(0,(float)(density/Math.Log(2)),end,0));Shader.SetGlobalVector(water,new Vector4(Shader.GetGlobalVector(gameFog).x,0,end,0));
   Shader.SetGlobalVector(picture,new Vector4(projection.m00==0?0:1/projection.m00,projection.m11==0?0:1/projection.m11,end,0));Replace();
  }
  private static void Replace()
  {
   if(pictureMissing||Time.realtimeSinceStartup<nextSearch)return;nextSearch=Time.realtimeSinceStartup+(replaced.Count>0?30:2);var copy=Find(Picture);if(copy==null){pictureMissing=true;return;}
   foreach(var resources in Resources.FindObjectsOfTypeAll<PostProcessResources>()){if(resources==null||resources.shaders==null||resources.shaders.deferredFog==null||object.ReferenceEquals(resources.shaders.deferredFog,copy))continue;replaced[resources]=resources.shaders.deferredFog;resources.shaders.deferredFog=copy;GameLog.Info("IWE_LOD_RADIAL_FOG picture effect of "+resources.name+" uses the distance to the camera");}
  }
  /// <summary>Gives the game its own picture effect back.</summary>
  public static void Release(){foreach(var row in replaced)if(row.Key!=null&&row.Key.shaders!=null)row.Key.shaders.deferredFog=row.Value;replaced.Clear();nextSearch=0;}
  public static string Status{get{if(!Active)return "depth (radial shaders unavailable)";return "distance copies="+string.Join("+",new[]{Ground,GroundAdd,Object,Cutout,Water,Picture}.Where(n=>Find(n)!=null).Select(n=>n.Substring(n.LastIndexOf('/')+1)).ToArray())+" picture="+(replaced.Count>0?"replaced":pictureMissing?"game":"waiting");}}
 }
}
#endif
