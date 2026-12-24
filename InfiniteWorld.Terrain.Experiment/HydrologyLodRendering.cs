#if IWE_TERRAIN_CLIENT
using System;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class HydrologyLodRendering
 {
  public static Material WaterMaterial()
  {
   // Built-in Standard is already validated by the main renderer on both APIs.
   // Native water uses a specialized vertex contract; never bind that shader to
   // an incompatible procedural vertex stream. This is an explicit flat far-water
   // fallback, with native water retaining the near representation.
   var shader=Shader.Find("Standard");if(shader==null||!shader.isSupported)throw new InvalidOperationException("Supported far-water shader unavailable");var m=new Material(shader){name="IWE planned far water",color=new Color(.16f,.30f,.38f,.82f),renderQueue=2990};m.SetFloat("_Mode",3);m.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);m.SetInt("_ZWrite",0);m.SetFloat("_Metallic",0);m.SetFloat("_Glossiness",.4f);m.EnableKeyword("_ALPHABLEND_ON");m.DisableKeyword("_ALPHATEST_ON");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");return m;
  }
 }
}
#endif
