#if IWE_TERRAIN_CLIENT
using System;using System.Globalization;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// SkyManager.Update writes the far plane of the camera every frame and never lets it exceed 2,800 blocks. A far plane limits
 /// depth: in the middle of the picture the world ended there, at its sides up to half as far again, and the chosen
 /// distance had no effect. Before the camera decides what it draws it gets a far plane behind everything that exists, so
 /// that this plane never decides what is visible: the distance to the player does (tiles in Draw, light in RadialFog).
 /// Unity asks for such changes exactly there (Camera.onPreCull), therefore no code of the game is patched.
 /// </summary>
 internal static class DistantViewCamera
 {
  private static bool attached;private static Camera player;private static int radius,haze;private static double density;
  /// <summary>Called when the game has finished its frame, right before the camera decides what it draws.</summary>
  public static Action Culling;
  public static float GameFarClip{get;private set;}public static float FarClip{get;private set;}public static double GameDensity{get;private set;}public static float Weather{get;private set;}public static bool GameFog{get;private set;}
  /// <summary>Distance behind which nothing can be seen now.</summary>
  public static double Visible{get{return radius<=0?0:LodVisibility.Effective(radius,density);}}
  /// <summary>Distance and haze wanted by the renderer. Without a camera the game keeps its own values.</summary>
  public static void Request(Camera camera,int distance,int adaptHaze){player=camera;radius=distance;haze=adaptHaze;if(!attached){attached=true;Camera.onPreCull+=BeforeCulling;}Apply();}
  public static void Release(){if(attached){attached=false;Camera.onPreCull-=BeforeCulling;}player=null;radius=0;RadialFog.Release();}
  private static void BeforeCulling(Camera camera){if(object.ReferenceEquals(camera,player))try{Apply();if(Culling!=null)Culling();}catch(Exception error)when(FaultPolicy.Handleable(error)){Release();ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("distant-view-camera",recovery:"view-stays-limited-to-2800"),error);}}
  private static void Apply()
  {
   if(player==null||radius<=0)return;var entity=GameManager.Instance==null||GameManager.Instance.World==null?null:GameManager.Instance.World.GetPrimaryPlayer();if(entity==null||entity.playerCamera!=player)return;
   double fog=SkyManager.GetFogDensity();GameDensity=LodVisibility.Density(fog);density=GameDensity;Weather=WeatherManager.currentWeather==null?0:WeatherManager.currentWeather.FogPercent();
   // Water, the arrival in the world and fog set by a command look as the game wants them.
   var environment=GameManager.Instance.World.m_WorldEnvironment;GameFog=haze==0||entity.IsUnderwaterCamera||entity.InWorldLookPercent<1||entity.bPlayingSpawnIn||SkyManager.fogDebugDensity>=0||environment!=null&&environment.fogDensityOverride>=0;
   if(!GameFog){density=LodVisibility.Adapted(GameDensity,Weather,radius);if(density<GameDensity){RenderSettings.fogDensity=(float)density;var values=Shader.GetGlobalVector("_FogParams");values.x=(float)density;Shader.SetGlobalVector("_FogParams",values);}}
   GameFarClip=player.farClipPlane;if(GameFarClip>LodVisibility.GameFarClip+1)GameFarClip=(float)Math.Min(LodVisibility.GameFarClip,LodVisibility.Reach(GameDensity));FarClip=(float)LodVisibility.FarClip(GameFarClip,radius);player.farClipPlane=FarClip;RadialFog.Apply(player,radius);
  }
  public static string Status{get{var c=CultureInfo.InvariantCulture;return "view chosen="+radius+" visible="+Visible.ToString("F0",c)+" farClip="+FarClip.ToString("F0",c)+" gameFarClip="+GameFarClip.ToString("F0",c)+" fogDensity="+(density*1000).ToString("F3",c)+"/km game="+(GameDensity*1000).ToString("F3",c)+"/km weatherFog="+(Weather*100).ToString("F0",c)+"% light50%At="+(density<=0?"unlimited":(Math.Log(2)/density).ToString("F0",c))+" light1%At="+(density<=0?"unlimited":(Math.Log(100)/density).ToString("F0",c))+" fog="+(GameFog?"game":"adapted")+" fogMeasures="+RadialFog.Status+" active="+attached;}}
 }
}
#endif
