#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Runtime.CompilerServices;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class InfiniteMapAdapter
 {
  private sealed class TilePixels{public Color32[] Pixels;public ushort[] SourceColors;public byte Neighbors;public LinkedListNode<ChunkCoordinate> Node;}
  private sealed class PixelCache{public readonly Dictionary<ChunkCoordinate,TilePixels> Cache=new Dictionary<ChunkCoordinate,TilePixels>();public readonly LinkedList<ChunkCoordinate> Lru=new LinkedList<ChunkCoordinate>();}
  private static ConditionalWeakTable<IMapChunkDatabase,PixelCache> databaseCaches=new ConditionalWeakTable<IMapChunkDatabase,PixelCache>();
  private sealed class State
  {
   public PixelCache Pixels=new PixelCache();public Dictionary<ChunkCoordinate,TilePixels> Cache{get{return Pixels.Cache;}}public LinkedList<ChunkCoordinate> Lru{get{return Pixels.Lru;}}public IMapChunkDatabase Database;public long CacheHits,CacheMisses;public readonly GlobalMapViewport View=new GlobalMapViewport();public readonly Queue<Vector2i> Pending=new Queue<Vector2i>();public long Loaded,Unknown,Generation,Uploads;public readonly Queue<Vector2i> Validate=new Queue<Vector2i>(),Near=new Queue<Vector2i>();public readonly MapSurface<Color32> Surface=new MapSurface<Color32>();public float NextNear,NextSend;public decimal SentX=decimal.MaxValue,SentZ;public long Rebuilds;public double PumpMs,FirstVisibleMs,CoverageMs;public float RefreshStarted;public bool Upload;public float NextApply,NextRefresh;public decimal CursorX,CursorZ;
  }
  private static ConditionalWeakTable<XUiC_MapArea,State> states=new ConditionalWeakTable<XUiC_MapArea,State>();
  private static XUiC_MapArea active;
  public static string Diagnostics{get{State s;if(active==null||!states.TryGetValue(active,out s))return "Map closed";return "Map globalCenter="+s.View.X+","+s.View.Z+" tile="+CoordinateConverter.FloorDivide(s.View.BlockX,16)+","+CoordinateConverter.FloorDivide(s.View.BlockZ,16)+" cacheTiles="+s.Cache.Count+" cacheHits="+s.CacheHits+" cacheMisses="+s.CacheMisses+" pending="+s.Pending.Count+" nativeColorRecords="+s.Loaded+" noNativeColorRecord="+s.Unknown+" textureUploads="+s.Uploads+" rebuilds="+s.Rebuilds+" lastPumpMs="+s.PumpMs.ToString("F2")+" firstVisibleMs="+s.FirstVisibleMs.ToString("F1")+" coverageMs="+s.CoverageMs.ToString("F1")+" validationPending="+s.Validate.Count+" generation="+s.Generation+" windowMoves="+s.Surface.Moves+" bounds=Int64 viewportTexture=2048x2048 source=native-exploration-db";}}
  private static bool Enabled{get{return InfiniteNativeWorldAdapter.Enabled&&AdvancedWorldAdapter.Enabled&&IweHelloPackage.IsValidated(null);}}
  public static void Install(Harmony harmony)
  {
   Patch(harmony,"PositionMapAt","Center");Patch(harmony,"DragMap","Pan");Patch(harmony,"updateFullMap","Refresh");Patch(harmony,"SendMapPositionToServer","Send");Patch(harmony,"worldPosToScreenPos","Project");Patch(harmony,"screenPosToWorldPos","UnprojectBegin");Patch(harmony,"screenPosToWorldPos","Unproject",false);Patch(harmony,"teleportPlayerOnMap","GuardAction");Patch(harmony,"OnWaypointCreated","GuardAction");Patch(harmony,"OnSetWaypoint","GuardAction");Patch(harmony,"Update","Pump",false);Patch(harmony,"Cleanup","Cleanup",false);
  }
  private static void Patch(Harmony h,string name,string handler,bool prefix=true){var target=AccessTools.Method(typeof(XUiC_MapArea),name);RuntimeGuard.RequirePatchTarget(target);var method=new HarmonyMethod(typeof(InfiniteMapAdapter),handler);h.Patch(target,prefix:prefix?method:null,postfix:prefix?null:method);}
  // Blocks from the centre of the window to its edge at the current zoom.
  private static double VisibleHalf(XUiC_MapArea map){return Math.Max(Math.Abs(map.cTexMiddle.x),Math.Abs(map.cTexMiddle.y))*.4719101*map.zoomScale;}
  // The texture stays in place while the visible part is on it. Only when it moves it is uploaded, in the same frame as the new offset: a texture that
  // follows later would show the whole map shifted for some frames.
  private static void ApplyCenter(XUiC_MapArea map,State s)
  {
   if(!s.Surface.Covers(s.View.X,s.View.Z,VisibleHalf(map))){s.Surface.Place(CoordinateConverter.FloorDivide(s.View.BlockX,16),CoordinateConverter.FloorDivide(s.View.BlockZ,16));map.mapTexture.SetPixels32(s.Surface.Pixels);map.mapTexture.Apply(false);s.Uploads++;s.Upload=false;s.NextRefresh=0;Missing(s);}
   map.mapMiddlePosPixel=new Vector2((float)(s.View.X-s.Surface.AnchorX),(float)(s.View.Z-s.Surface.AnchorZ));map.mapMiddlePosChunks=Vector2.zero;map.mapScrollTextureOffset=Vector2.zero;map.mapScrollTextureChunksOffsetX=map.mapScrollTextureChunksOffsetZ=0;map.positionMap();
  }
  private static void Missing(State s){s.Pending.Clear();s.Validate.Clear();s.Near.Clear();foreach(var tile in s.Surface.Order(s.View.X,s.View.Z,false))s.Pending.Enqueue(new Vector2i((int)tile.X,(int)tile.Z));}
  public static bool Center(XUiC_MapArea __instance,Vector3 __0){if(!Enabled)return true;if(float.IsNaN(__0.x)||float.IsNaN(__0.z)||float.IsInfinity(__0.x)||float.IsInfinity(__0.z))return false;var s=states.GetOrCreateValue(__instance);s.View.Center(checked((long)Math.Floor((double)__0.x)),checked((long)Math.Floor((double)__0.z)));active=__instance;ApplyCenter(__instance,s);__instance.updateFullMap();return false;}
  public static void CenterGlobal(XUiC_MapArea map,long x,long z){if(!Enabled)throw new InvalidOperationException("IWE map is not bound");var s=states.GetOrCreateValue(map);s.View.Center(x,z);active=map;ApplyCenter(map,s);map.updateFullMap();}
  public static bool Pan(XUiC_MapArea __instance,Vector2 __0){if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);if(float.IsNaN(__0.x)||float.IsNaN(__0.y)||float.IsInfinity(__0.x)||float.IsInfinity(__0.y))return false;decimal scale=(decimal)(__instance.xui.GetPixelRatioFactor()*.4719101f*__instance.zoomScale);if(s.View.Pan(-(decimal)__0.x*scale,-(decimal)__0.y*scale)){ApplyCenter(__instance,s);__instance.updateFullMap();}return false;}
  public static bool Refresh(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);active=__instance;ApplyCenter(__instance,s);
   if(s.Pending.Count>0||s.Validate.Count>0||Time.realtimeSinceStartup<s.NextRefresh)return false;
   s.NextRefresh=Time.realtimeSinceStartup+5;s.RefreshStarted=Time.realtimeSinceStartup;s.FirstVisibleMs=s.CoverageMs=-1;s.Generation++;s.Loaded=s.Unknown=0;foreach(var tile in s.Surface.Order(s.View.X,s.View.Z,true))s.Validate.Enqueue(new Vector2i((int)tile.X,(int)tile.Z));s.SentX=decimal.MaxValue;return false;
  }
  // The server sends explored areas around the map centre. It hears about a new centre at most four times a second.
  private static void Announce(XUiC_MapArea __instance,State s){if((s.SentX!=s.View.X||s.SentZ!=s.View.Z)&&Time.realtimeSinceStartup>=s.NextSend){s.NextSend=Time.realtimeSinceStartup+.25f;s.SentX=s.View.X;s.SentZ=s.View.Z;Send(__instance);}}
  public static bool Send(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;State s;if(!states.TryGetValue(__instance,out s))return false;
   if(s.View.X<int.MinValue+2048m||s.View.X>int.MaxValue-2048m||s.View.Z<int.MinValue+2048m||s.View.Z>int.MaxValue-2048m)return false;
   if(GameManager.Instance.World.IsRemote()&&__instance.localPlayer!=null)ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageMapPosition>().Setup(__instance.localPlayer.entityId,new Vector2i((int)s.View.X,(int)s.View.Z)),false);return false;
  }
  public static bool Project(XUiC_MapArea __instance,Vector3 __0,ref Vector3 __result){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return true;float dx=(float)(((decimal)__0.x-s.View.X)*(decimal)(2.119048f/__instance.zoomScale)),dz=(float)(((decimal)__0.z-s.View.Z)*(decimal)(2.119048f/__instance.zoomScale));__result=new Vector3(Mathf.Clamp(dx,-1000000,1000000)+__instance.cTexMiddle.x,Mathf.Clamp(dz,-1000000,1000000)-__instance.cTexMiddle.y,0);return false;}
  public static void UnprojectBegin(ref bool __1,out bool __state){__state=__1;if(Enabled)__1=false;}
  public static bool GuardAction(XUiC_MapArea __instance){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return true;if(s.View.X>int.MinValue+4096m&&s.View.X<int.MaxValue-4096m&&s.View.Z>int.MinValue+4096m&&s.View.Z<int.MaxValue-4096m)return true;XUiC_MessageBoxWindowGroup.ShowOk(__instance.xui,"IWE","This destination cannot yet be used by the game. The map can still be moved here.");return false;}
  public static void Unproject(XUiC_MapArea __instance,ref Vector3 __result,bool __state){State s;if(!Enabled||!states.TryGetValue(__instance,out s))return;s.CursorX=(decimal)__result.x+s.Surface.AnchorX;s.CursorZ=(decimal)__result.z+s.Surface.AnchorZ;__result.y=0;if(__state&&s.CursorX>=int.MinValue&&s.CursorX<=int.MaxValue&&s.CursorZ>=int.MinValue&&s.CursorZ<=int.MaxValue&&InfiniteNativeWorldAdapter.CanSample((long)s.CursorX,(long)s.CursorZ))__result.y=GameManager.Instance.World.GetHeightAt((float)s.CursorX,(float)s.CursorZ);__result.x=(float)s.CursorX;__result.z=(float)s.CursorZ;}
  // Around the player the map changes while it is open. These tiles are looked at twice a second, all others after each other.
  private static void Nearby(XUiC_MapArea map,State s)
  {
   if(Time.realtimeSinceStartup<s.NextNear||s.Near.Count>0||map.localPlayer==null)return;s.NextNear=Time.realtimeSinceStartup+.5f;var p=map.localPlayer.GetBlockPosition();var c=IweInfiniteWorld.ChunkAt(new WorldPosition(p.x,p.z));int x,z;
   for(int dz=-8;dz<=8;dz++)for(int dx=-8;dx<=8;dx++)if(s.Surface.TryTile(new ChunkCoordinate(c.X+dx,c.Z+dz),out x,out z)&&s.Surface.Painted(x,z))s.Near.Enqueue(new Vector2i(x,z));
  }
  private static bool Representable(IMapChunkDatabase db,ChunkCoordinate c){decimal wx=(decimal)c.X*16,wz=(decimal)c.Z*16;return wx>=int.MinValue&&wx<=int.MaxValue-16&&wz>=int.MinValue&&wz<=int.MaxValue-16&&(db is MapChunkDatabaseByRegion||c.X>=short.MinValue&&c.X<=short.MaxValue&&c.Z>=short.MinValue&&c.Z<=short.MaxValue);}
  private static byte Neighbors(IMapChunkDatabase db,ChunkCoordinate c){return MapVisualRevision.Neighbors(c.X,c.Z,(nx,nz)=>nx>=int.MinValue&&nx<=int.MaxValue&&nz>=int.MinValue&&nz<=int.MaxValue&&db.Contains(WorldChunkCache.MakeChunkKey((int)nx,(int)nz)));}
  public static void Pump(XUiC_MapArea __instance)
  {
   State s;if(!Enabled||!__instance.isOpen||!states.TryGetValue(__instance,out s)||!s.Surface.Placed)return;var timer=Stopwatch.StartNew();
   // At the widest zoom the window of the game is larger than its texture, which would repeat the opposite side at the edge.
   float widest=(float)((MapSurface<Color32>.Size/2-32)/(VisibleHalf(__instance)/__instance.zoomScale));if(__instance.zoomScale>widest)__instance.zoomScale=widest;ApplyCenter(__instance,s);Nearby(__instance,s);Announce(__instance,s);
   var db=__instance.localPlayer.ChunkObserver.mapDatabase;if(!object.ReferenceEquals(db,s.Database)){bool other=s.Database!=null;s.Pixels=databaseCaches.GetOrCreateValue(db);s.Database=db;if(other){s.Surface.Clear();Missing(s);__instance.mapTexture.SetPixels32(s.Surface.Pixels);s.Upload=true;}}
   int budget=256,reads=0;
   while(budget-->0&&timer.Elapsed.TotalMilliseconds<2)
   {
    var queue=s.Near.Count>0?s.Near:s.Pending.Count>0?s.Pending:s.Validate;if(queue.Count==0)break;bool first=object.ReferenceEquals(queue,s.Pending);var tile=queue.Peek();ChunkCoordinate c;if(!s.Surface.TryChunk(tile.x,tile.y,out c)){queue.Dequeue();continue;}int px=(tile.x+64)*16,pz=(tile.y+64)*16;TilePixels known;
    if(!Representable(db,c)){queue.Dequeue();if(first){s.Surface.Paint(tile.x,tile.y,null);s.Unknown++;}continue;}
    // A tile seen before appears at once and is compared with the exploration record afterwards.
    if(first&&s.Cache.TryGetValue(c,out known)){queue.Dequeue();s.CacheHits++;Touch(s,known);Show(__instance,s,tile,px,pz,known.Pixels);if(known.SourceColors!=null)s.Loaded++;else s.Unknown++;s.Validate.Enqueue(tile);continue;}
    if(reads++>=32)break;queue.Dequeue();
    // Copied before drawing. If the record changes while it is drawn, the next comparison notices it.
    var live=db.GetMapColors(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z));var colors=live==null?null:(ushort[])live.Clone();byte neighbors=colors==null?(byte)0:Neighbors(db,c);if(first){if(colors!=null)s.Loaded++;else s.Unknown++;}
    if(s.Cache.TryGetValue(c,out known)&&MapVisualRevision.Same(colors,known.SourceColors,neighbors,known.Neighbors)){s.CacheHits++;Touch(s,known);if(first)Show(__instance,s,tile,px,pz,known.Pixels);continue;}
    s.CacheMisses++;s.Rebuilds++;Color32[] pixels=null;
    if(colors!=null){__instance.updateMapSection((int)c.X*16,(int)c.Z*16,(int)c.X*16+16,(int)c.Z*16+16,px,pz,px+16,pz+16);pixels=Array.ConvertAll(__instance.mapTexture.GetPixels(px,pz,16,16),v=>(Color32)v);s.Surface.Paint(tile.x,tile.y,pixels);s.Upload=true;}
    else Show(__instance,s,tile,px,pz,Unexplored);
    if(known!=null){s.Lru.Remove(known.Node);s.Cache.Remove(c);}if(s.Cache.Count>=24576){var key=s.Lru.First.Value;s.Lru.RemoveFirst();s.Cache.Remove(key);}s.Cache[c]=new TilePixels{Pixels=pixels??Unexplored,SourceColors=colors,Neighbors=neighbors,Node=s.Lru.AddLast(c)};
   }
   if(s.Upload&&(Time.realtimeSinceStartup>=s.NextApply||s.Pending.Count==0&&s.Near.Count==0)){__instance.mapTexture.Apply(false);s.Uploads++;if(s.FirstVisibleMs<0)s.FirstVisibleMs=(Time.realtimeSinceStartup-s.RefreshStarted)*1000;s.Upload=false;s.NextApply=Time.realtimeSinceStartup+.1f;}
   if(s.Pending.Count==0&&s.CoverageMs<0)s.CoverageMs=(Time.realtimeSinceStartup-s.RefreshStarted)*1000;s.PumpMs=timer.Elapsed.TotalMilliseconds;
   // Refreshes are requested by the native map, never recursively by completion.
   if(__instance.uiLblCursorPos!=null)__instance.uiLblCursorPos.Text="X "+Math.Floor(s.CursorX)+" Z "+Math.Floor(s.CursorZ);
  }
  private static readonly Color32[] Unexplored=new Color32[256];
  private static void Touch(State s,TilePixels t){s.Lru.Remove(t.Node);s.Lru.AddLast(t.Node);}
  private static void Show(XUiC_MapArea map,State s,Vector2i tile,int px,int pz,Color32[] pixels){s.Surface.Paint(tile.x,tile.y,pixels);map.mapTexture.SetPixels32(px,pz,16,16,pixels);s.Upload=true;}
  public static void Reset(){active=null;databaseCaches=new ConditionalWeakTable<IMapChunkDatabase,PixelCache>();states=new ConditionalWeakTable<XUiC_MapArea,State>();}
  public static void Cleanup(XUiC_MapArea __instance){states.Remove(__instance);if(object.ReferenceEquals(active,__instance))active=null;}
 }
}
#endif
