#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Runtime.CompilerServices;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class InfiniteMapAdapter
 {
  private sealed class TilePixels{public Color[] Pixels;public ushort[] SourceColors;public byte Neighbors;public LinkedListNode<ChunkCoordinate> Node;}
  private sealed class PixelCache{public readonly Dictionary<ChunkCoordinate,TilePixels> Cache=new Dictionary<ChunkCoordinate,TilePixels>();public readonly LinkedList<ChunkCoordinate> Lru=new LinkedList<ChunkCoordinate>();}
  private static ConditionalWeakTable<IMapChunkDatabase,PixelCache> databaseCaches=new ConditionalWeakTable<IMapChunkDatabase,PixelCache>();
  private sealed class State
  {
   public PixelCache Pixels=new PixelCache();public Dictionary<ChunkCoordinate,TilePixels> Cache{get{return Pixels.Cache;}}public LinkedList<ChunkCoordinate> Lru{get{return Pixels.Lru;}}public IMapChunkDatabase Database;public long CacheHits,CacheMisses;public readonly GlobalMapViewport View=new GlobalMapViewport();public readonly Queue<Vector2i> Pending=new Queue<Vector2i>();public long Loaded,Unknown,Generation,Uploads;public readonly Queue<Vector2i> Validate=new Queue<Vector2i>();public long Rebuilds;public double PumpMs,FirstVisibleMs,CoverageMs;public float RefreshStarted;public bool Upload,HasTexture,RepaintAll;public long TextureAnchorX,TextureAnchorZ;public long ViewRevision=-1;public readonly Color32[] Blank=new Color32[2048*2048];public float NextApply,NextRefresh;public decimal CursorX,CursorZ;
  }
  private static ConditionalWeakTable<XUiC_MapArea,State> states=new ConditionalWeakTable<XUiC_MapArea,State>();
  private static XUiC_MapArea active;
  public static string Diagnostics{get{State s;if(active==null||!states.TryGetValue(active,out s))return "Map closed";return "Map globalCenter="+s.View.X+","+s.View.Z+" tile="+CoordinateConverter.FloorDivide(s.View.BlockX,16)+","+CoordinateConverter.FloorDivide(s.View.BlockZ,16)+" cacheTiles="+s.Cache.Count+" cacheHits="+s.CacheHits+" cacheMisses="+s.CacheMisses+" pending="+s.Pending.Count+" nativeColorRecords="+s.Loaded+" noNativeColorRecord="+s.Unknown+" textureUploads="+s.Uploads+" rebuilds="+s.Rebuilds+" lastPumpMs="+s.PumpMs.ToString("F2")+" firstVisibleMs="+s.FirstVisibleMs.ToString("F1")+" coverageMs="+s.CoverageMs.ToString("F1")+" validationPending="+s.Validate.Count+" generation="+s.Generation+" bounds=Int64 viewportTexture=2048x2048 source=native-exploration-db";}}
  private static bool Enabled{get{return InfiniteNativeWorldAdapter.Enabled&&AdvancedWorldAdapter.Enabled&&IweHelloPackage.IsValidated(null);}}
  public static void Install(Harmony harmony)
  {
   Patch(harmony,"PositionMapAt","Center");Patch(harmony,"DragMap","Pan");Patch(harmony,"updateFullMap","Refresh");Patch(harmony,"SendMapPositionToServer","Send");Patch(harmony,"worldPosToScreenPos","Project");Patch(harmony,"screenPosToWorldPos","UnprojectBegin");Patch(harmony,"screenPosToWorldPos","Unproject",false);Patch(harmony,"teleportPlayerOnMap","GuardAction");Patch(harmony,"OnWaypointCreated","GuardAction");Patch(harmony,"OnSetWaypoint","GuardAction");Patch(harmony,"Update","Pump",false);Patch(harmony,"Cleanup","Cleanup",false);
  }
  private static void Patch(Harmony h,string name,string handler,bool prefix=true){var target=AccessTools.Method(typeof(XUiC_MapArea),name);RuntimeGuard.RequirePatchTarget(target);var method=new HarmonyMethod(typeof(InfiniteMapAdapter),handler);h.Patch(target,prefix:prefix?method:null,postfix:prefix?null:method);}
  private static void ApplyCenter(XUiC_MapArea map,State s){map.mapMiddlePosPixel=new Vector2((float)(s.View.X-s.View.AnchorX),(float)(s.View.Z-s.View.AnchorZ));map.mapMiddlePosChunks=Vector2.zero;map.mapScrollTextureOffset=Vector2.zero;map.mapScrollTextureChunksOffsetX=map.mapScrollTextureChunksOffsetZ=0;map.positionMap();}
  public static bool Center(XUiC_MapArea __instance,Vector3 __0){if(!Enabled)return true;if(float.IsNaN(__0.x)||float.IsNaN(__0.z)||float.IsInfinity(__0.x)||float.IsInfinity(__0.z))return false;var s=states.GetOrCreateValue(__instance);s.View.Center(checked((long)Math.Floor((double)__0.x)),checked((long)Math.Floor((double)__0.z)));active=__instance;ApplyCenter(__instance,s);__instance.updateFullMap();return false;}
  public static void CenterGlobal(XUiC_MapArea map,long x,long z){if(!Enabled)throw new InvalidOperationException("IWE map is not bound");var s=states.GetOrCreateValue(map);s.View.Center(x,z);active=map;ApplyCenter(map,s);map.updateFullMap();}
  public static bool Pan(XUiC_MapArea __instance,Vector2 __0){if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);if(float.IsNaN(__0.x)||float.IsNaN(__0.y)||float.IsInfinity(__0.x)||float.IsInfinity(__0.y))return false;decimal scale=(decimal)(__instance.xui.GetPixelRatioFactor()*.4719101f*__instance.zoomScale);if(s.View.Pan(-(decimal)__0.x*scale,-(decimal)__0.y*scale)){ApplyCenter(__instance,s);__instance.updateFullMap();}return false;}
  public static bool Refresh(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);active=__instance;bool sameView=s.HasTexture&&s.TextureAnchorX==s.View.AnchorX&&s.TextureAnchorZ==s.View.AnchorZ;if(sameView&&(s.Pending.Count>0||s.Validate.Count>0||Time.realtimeSinceStartup<s.NextRefresh))return false;s.NextRefresh=Time.realtimeSinceStartup+5;s.ViewRevision=s.View.Revision;s.Pending.Clear();s.Validate.Clear();s.RefreshStarted=Time.realtimeSinceStartup;s.FirstVisibleMs=s.CoverageMs=-1;s.RepaintAll=!sameView;s.HasTexture=true;s.TextureAnchorX=s.View.AnchorX;s.TextureAnchorZ=s.View.AnchorZ;s.Generation++;s.Loaded=s.Unknown=0;ApplyCenter(__instance,s);
   // Exactly the native 2048-pixel texture footprint. Ring order prioritizes the screen center.
   foreach(var tile in GlobalMapViewport.TileOffsets(64))s.Pending.Enqueue(new Vector2i((int)tile.X,(int)tile.Z));
   if(!sameView){__instance.mapTexture.SetPixels32(s.Blank);s.Upload=true;}Send(__instance);return false;
  }
  public static bool Send(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;State s;if(!states.TryGetValue(__instance,out s))return false;
   if(s.View.X<int.MinValue+2048m||s.View.X>int.MaxValue-2048m||s.View.Z<int.MinValue+2048m||s.View.Z>int.MaxValue-2048m)return false;
   if(GameManager.Instance.World.IsRemote()&&__instance.localPlayer!=null)ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageMapPosition>().Setup(__instance.localPlayer.entityId,new Vector2i((int)s.View.X,(int)s.View.Z)),false);return false;
  }
  public static bool Project(XUiC_MapArea __instance,Vector3 __0,ref Vector3 __result){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return true;float dx=(float)(((decimal)__0.x-s.View.X)*(decimal)(2.119048f/__instance.zoomScale)),dz=(float)(((decimal)__0.z-s.View.Z)*(decimal)(2.119048f/__instance.zoomScale));__result=new Vector3(Mathf.Clamp(dx,-1000000,1000000)+__instance.cTexMiddle.x,Mathf.Clamp(dz,-1000000,1000000)-__instance.cTexMiddle.y,0);return false;}
  public static void UnprojectBegin(ref bool __1,out bool __state){__state=__1;if(Enabled)__1=false;}
  public static bool GuardAction(XUiC_MapArea __instance){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return true;if(s.View.X>int.MinValue+4096m&&s.View.X<int.MaxValue-4096m&&s.View.Z>int.MinValue+4096m&&s.View.Z<int.MaxValue-4096m)return true;XUiC_MessageBoxWindowGroup.ShowOk(__instance.xui,"IWE","This destination cannot yet be used by the game. The map can still be moved here.");return false;}
  public static void Unproject(XUiC_MapArea __instance,ref Vector3 __result,bool __state){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return;s.CursorX=(decimal)__result.x+s.View.AnchorX;s.CursorZ=(decimal)__result.z+s.View.AnchorZ;__result.y=0;if(__state&&s.CursorX>=int.MinValue&&s.CursorX<=int.MaxValue&&s.CursorZ>=int.MinValue&&s.CursorZ<=int.MaxValue&&InfiniteNativeWorldAdapter.CanSample((long)s.CursorX,(long)s.CursorZ))__result.y=GameManager.Instance.World.GetHeightAt((float)s.CursorX,(float)s.CursorZ);__result.x=(float)s.CursorX;__result.z=(float)s.CursorZ;}
  public static void Pump(XUiC_MapArea __instance)
  {
   State s;if(!Enabled||!__instance.isOpen||!states.TryGetValue(__instance,out s))return;var timer=Stopwatch.StartNew();int budget=256,reads=0;
   while((s.Pending.Count>0||s.Validate.Count>0)&&budget-->0&&timer.Elapsed.TotalMilliseconds<2){bool validate=s.Pending.Count==0;var tile=validate?s.Validate.Dequeue():s.Pending.Dequeue();ChunkCoordinate c;if(!s.View.TryTile(tile.x,tile.y,out c))continue;decimal wx=(decimal)c.X*16,wz=(decimal)c.Z*16;var db=__instance.localPlayer.ChunkObserver.mapDatabase;
    bool representable=wx>=int.MinValue&&wx<=int.MaxValue-16&&wz>=int.MinValue&&wz<=int.MaxValue-16;
    if(!(db is MapChunkDatabaseByRegion)&&(c.X<short.MinValue||c.X>short.MaxValue||c.Z<short.MinValue||c.Z>short.MaxValue))representable=false;
    if(!object.ReferenceEquals(db,s.Database)){s.Pixels=databaseCaches.GetOrCreateValue(db);s.Database=db;}
    int px=(tile.x+64)*16,pz=(tile.y+64)*16;TilePixels ready;
    if(!validate&&s.RepaintAll&&s.Cache.TryGetValue(c,out ready)){s.CacheHits++;s.Lru.Remove(ready.Node);s.Lru.AddLast(ready.Node);__instance.mapTexture.SetPixels(px,pz,16,16,ready.Pixels);s.Upload=true;s.Validate.Enqueue(tile);if(ready.SourceColors!=null)s.Loaded++;else s.Unknown++;continue;}
    if(reads++>=32){if(validate)s.Validate.Enqueue(tile);else s.Pending.Enqueue(tile);break;}
    bool changedPixels=!validate&&s.RepaintAll;if(representable){var colors=db.GetMapColors(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z));byte neighbors=colors==null?(byte)0:MapVisualRevision.Neighbors(c.X,c.Z,(nx,nz)=>nx>=int.MinValue&&nx<=int.MaxValue&&nz>=int.MinValue&&nz<=int.MaxValue&&db.Contains(WorldChunkCache.MakeChunkKey((int)nx,(int)nz)));TilePixels cached;if(s.Cache.TryGetValue(c,out cached)&&MapVisualRevision.Same(colors,cached.SourceColors,neighbors,cached.Neighbors)){s.CacheHits++;s.Lru.Remove(cached.Node);s.Lru.AddLast(cached.Node);if(!validate&&s.RepaintAll)__instance.mapTexture.SetPixels(px,pz,16,16,cached.Pixels);}else{changedPixels=true;s.CacheMisses++;s.Rebuilds++;__instance.updateMapSection((int)wx,(int)wz,(int)wx+16,(int)wz+16,px,pz,px+16,pz+16);if(cached!=null){s.Lru.Remove(cached.Node);s.Cache.Remove(c);}if(s.Cache.Count>=16384){var key=s.Lru.First.Value;s.Lru.RemoveFirst();s.Cache.Remove(key);}cached=new TilePixels{Pixels=__instance.mapTexture.GetPixels(px,pz,16,16),SourceColors=colors==null?null:(ushort[])colors.Clone(),Neighbors=neighbors,Node=s.Lru.AddLast(c)};s.Cache[c]=cached;}if(!validate){if(colors!=null)s.Loaded++;else s.Unknown++;}}else if(!validate)s.Unknown++;s.Upload|=changedPixels;
   }
   if(s.Upload&&(Time.realtimeSinceStartup>=s.NextApply||s.Pending.Count==0)){__instance.mapTexture.Apply(false);s.Uploads++;if(s.FirstVisibleMs<0)s.FirstVisibleMs=(Time.realtimeSinceStartup-s.RefreshStarted)*1000;s.Upload=false;s.NextApply=Time.realtimeSinceStartup+.1f;}
   if(s.Pending.Count==0&&s.CoverageMs<0)s.CoverageMs=(Time.realtimeSinceStartup-s.RefreshStarted)*1000;s.PumpMs=timer.Elapsed.TotalMilliseconds;
   // Refreshes are requested by the native map, never recursively by completion.
   if(__instance.uiLblCursorPos!=null)__instance.uiLblCursorPos.Text="X "+Math.Floor(s.CursorX)+" Z "+Math.Floor(s.CursorZ);
  }
  public static void Reset(){active=null;databaseCaches=new ConditionalWeakTable<IMapChunkDatabase,PixelCache>();states=new ConditionalWeakTable<XUiC_MapArea,State>();}
  public static void Cleanup(XUiC_MapArea __instance){states.Remove(__instance);if(object.ReferenceEquals(active,__instance))active=null;}
 }
}
#endif
