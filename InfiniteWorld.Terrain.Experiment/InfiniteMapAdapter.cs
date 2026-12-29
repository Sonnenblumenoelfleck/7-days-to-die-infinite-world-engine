#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Threading;using System.Runtime.CompilerServices;using HarmonyLib;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class InfiniteMapAdapter
 {
  private const int Batch=1024,PagesPerFrame=8;
  private sealed class State
  {
   public IMapChunkDatabase Database;public readonly GlobalMapViewport View=new GlobalMapViewport();public readonly MapSurface<Color32> Surface=new MapSurface<Color32>();public readonly Queue<Vector2i> Pending=new Queue<Vector2i>(),Validate=new Queue<Vector2i>(),Near=new Queue<Vector2i>();
   public readonly MapTileWorker<Color32> Worker=new MapTileWorker<Color32>(work=>ThreadPool.QueueUserWorkItem(o=>work()));public readonly MapRequestSweep Sweep=new MapRequestSweep();public MapTileComposer<Color32> Composer;public Texture2D[] Staging;public readonly Color32[] Page=new Color32[MapSurface<Color32>.Page*MapSurface<Color32>.Page];
   public float NextNear,NextSend,NextRefresh,NextApply;public bool RefreshWanted,Reported,FailureLogged;public decimal CursorX,CursorZ;
   public int LastFrame=-10;public float Opened;public double FirstVisibleMs=-1,VisibleMs=-1,CoverageMs=-1,PumpMs,PumpSum,PumpMax;public long Frames,Pages,FullUploads,Generation,ComparedAtOpen;public int MaxPages;
   public void Free(){if(Staging!=null)foreach(var t in Staging)UnityEngine.Object.Destroy(t);Staging=null;Worker.Cancel();}
  }
  private static ConditionalWeakTable<XUiC_MapArea,State> states=new ConditionalWeakTable<XUiC_MapArea,State>();
  private static XUiC_MapArea active;
  public static string Diagnostics{get{State s;if(active==null||!states.TryGetValue(active,out s))return "Map closed";return Report(s);}}
  private static string Report(State s)
  {
   double average,p95;s.Worker.Times(out average,out p95);long compared=s.Worker.Compared-s.ComparedAtOpen;double seconds=Math.Max(.001,(s.CoverageMs<0?(Time.realtimeSinceStartup-s.Opened)*1000:s.CoverageMs)/1000);
   return "Map globalCenter="+s.View.X+","+s.View.Z+" firstVisibleMs="+s.FirstVisibleMs.ToString("F0")+" allVisibleMs="+s.VisibleMs.ToString("F0")+" wholeWindowMs="+s.CoverageMs.ToString("F0")+" tileRequests="+compared+" requestsPerSecond="+(compared/seconds).ToString("F0")+" cacheHitRate="+s.Worker.HitRate.ToString("P1")+" tileAvgUs="+average.ToString("F1")+" tileP95Us="+p95.ToString("F1")+" mainThreadMs="+s.PumpMs.ToString("F2")+" mainThreadAvgMs="+(s.PumpSum/Math.Max(1,s.Frames)).ToString("F2")+" mainThreadMaxMs="+s.PumpMax.ToString("F2")+" uploadPages="+s.Pages+" maxPagesPerFrame="+s.MaxPages+" fullUploads="+s.FullUploads+" waiting="+(s.Pending.Count+s.Near.Count+s.Validate.Count)+" cacheMB="+((MapSurface<Color32>.Size*MapSurface<Color32>.Size*4L+MapSurface<Color32>.Tiles*MapSurface<Color32>.Tiles*9L)/1048576.0).ToString("F1")+" serverAreasAsked="+s.Sweep.Asked+" generation="+s.Generation+" windowMoves="+s.Surface.Moves+" bounds=Int64 source=native-exploration-db";
  }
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
   if(!s.Surface.Covers(s.View.X,s.View.Z,VisibleHalf(map))){s.Surface.Place(CoordinateConverter.FloorDivide(s.View.BlockX,16),CoordinateConverter.FloorDivide(s.View.BlockZ,16));Whole(map,s);s.NextRefresh=0;Missing(s);}
   map.mapMiddlePosPixel=new Vector2((float)(s.View.X-s.Surface.AnchorX),(float)(s.View.Z-s.Surface.AnchorZ));map.mapMiddlePosChunks=Vector2.zero;map.mapScrollTextureOffset=Vector2.zero;map.mapScrollTextureChunksOffsetX=map.mapScrollTextureChunksOffsetZ=0;map.positionMap();
  }
  private static void Whole(XUiC_MapArea map,State s){map.mapTexture.SetPixelData(s.Surface.Pixels,0);map.mapTexture.Apply(false);s.Surface.AllUploaded();s.FullUploads++;}
  private static void Missing(State s){s.Pending.Clear();s.Validate.Clear();s.Near.Clear();foreach(var tile in s.Surface.Order(s.View.X,s.View.Z,false))s.Pending.Enqueue(new Vector2i((int)tile.X,(int)tile.Z));}
  public static bool Center(XUiC_MapArea __instance,Vector3 __0){if(!Enabled)return true;if(float.IsNaN(__0.x)||float.IsNaN(__0.z)||float.IsInfinity(__0.x)||float.IsInfinity(__0.z))return false;var s=states.GetOrCreateValue(__instance);s.View.Center(checked((long)Math.Floor((double)__0.x)),checked((long)Math.Floor((double)__0.z)));active=__instance;ApplyCenter(__instance,s);__instance.updateFullMap();return false;}
  public static void CenterGlobal(XUiC_MapArea map,long x,long z){if(!Enabled)throw new InvalidOperationException("IWE map is not bound");var s=states.GetOrCreateValue(map);s.View.Center(x,z);active=map;ApplyCenter(map,s);map.updateFullMap();}
  public static bool Pan(XUiC_MapArea __instance,Vector2 __0){if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);if(float.IsNaN(__0.x)||float.IsNaN(__0.y)||float.IsInfinity(__0.x)||float.IsInfinity(__0.y))return false;decimal scale=(decimal)(__instance.xui.GetPixelRatioFactor()*.4719101f*__instance.zoomScale);if(s.View.Pan(-(decimal)__0.x*scale,-(decimal)__0.y*scale)){ApplyCenter(__instance,s);__instance.updateFullMap();}return false;}
  public static bool Refresh(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;var s=states.GetOrCreateValue(__instance);active=__instance;ApplyCenter(__instance,s);
   // The game asks once when new pieces arrive. The wish is kept until it can be followed.
   s.RefreshWanted=true;return false;
  }
  private static void Again(State s){if(!s.RefreshWanted||s.Pending.Count>0||s.Validate.Count>0||Time.realtimeSinceStartup<s.NextRefresh)return;s.RefreshWanted=false;s.NextRefresh=Time.realtimeSinceStartup+.5f;s.Generation++;foreach(var tile in s.Surface.Order(s.View.X,s.View.Z,true))s.Validate.Enqueue(new Vector2i((int)tile.X,(int)tile.Z));}
  // The server looks at the reported centre with every tick, 20 times a second. One centre at a time, and only half as often.
  private static void Announce(XUiC_MapArea map,State s)
  {
   if(Time.realtimeSinceStartup<s.NextSend||!GameManager.Instance.World.IsRemote()||map.localPlayer==null)return;s.NextSend=Time.realtimeSinceStartup+.1f;
   ChunkCoordinate centre;if(!s.Sweep.Next(CoordinateConverter.FloorDivide(s.View.BlockX,16),CoordinateConverter.FloorDivide(s.View.BlockZ,16),(int)Math.Ceiling(VisibleHalf(map)/16),out centre))return;decimal x=(decimal)centre.X*16+8,z=(decimal)centre.Z*16+8;
   if(Math.Abs(x)>int.MaxValue-4096m||Math.Abs(z)>int.MaxValue-4096m)return;ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageMapPosition>().Setup(map.localPlayer.entityId,new Vector2i((int)x,(int)z)),false);
  }
  // The game reports only the centre itself. Announce covers it together with everything else in view.
  public static bool Send(XUiC_MapArea __instance)
  {
   if(!Enabled)return true;State s;if(!states.TryGetValue(__instance,out s))return false;
   return false;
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
  /// <summary>Exploration record of a chunk, or null. Source of the world map and of the round map alike. Reads plain arrays; no object of the engine.</summary>
  internal static ushort[] Record(IMapChunkDatabase db,ChunkCoordinate c){return Representable(db,c)?db.GetMapColors(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z)):null;}
  /// <summary>Colour the interface of the game multiplies its map with, for the round map.</summary>
  internal static Color Tint{get{var m=active==null||active.xuiTexture==null?null:active.xuiTexture.Material;if(m!=null&&m.HasProperty("_Color"))tint=m.GetColor("_Color");return tint;}}private static Color tint=new Color(.85f,.85f,.85f);
  public static void Pump(XUiC_MapArea __instance)
  {
   State s;if(!Enabled||!__instance.isOpen||!states.TryGetValue(__instance,out s)||!s.Surface.Placed||__instance.localPlayer==null)return;var timer=Stopwatch.StartNew();
   if(Time.frameCount-s.LastFrame>2){s.Opened=Time.realtimeSinceStartup;s.FirstVisibleMs=s.VisibleMs=s.CoverageMs=-1;s.PumpSum=s.PumpMax=s.Frames=0;s.Pages=s.FullUploads=0;s.MaxPages=0;s.Reported=false;s.ComparedAtOpen=s.Worker.Compared;s.Sweep.Clear();s.RefreshWanted=true;s.NextRefresh=0;}s.LastFrame=Time.frameCount;
   // At the widest zoom the window of the game is larger than its texture, which would repeat the opposite side at the edge.
   float widest=(float)((MapSurface<Color32>.Size/2-32)/(VisibleHalf(__instance)/__instance.zoomScale));if(__instance.zoomScale>widest)__instance.zoomScale=widest;ApplyCenter(__instance,s);Nearby(__instance,s);Announce(__instance,s);Again(s);
   var db=__instance.localPlayer.ChunkObserver.mapDatabase;if(db==null)return;if(!object.ReferenceEquals(db,s.Database)){bool other=s.Database!=null;s.Database=db;if(other){s.Worker.Cancel();s.Sweep.Clear();s.Surface.Clear();Missing(s);Whole(__instance,s);}}
   Collect(s,timer);Order(__instance,s,db);Upload(__instance,s);Finish(__instance,s,timer);
   // Refreshes are requested by the native map, never recursively by completion.
   if(__instance.uiLblCursorPos!=null)__instance.uiLblCursorPos.Text="X "+Math.Floor(s.CursorX)+" Z "+Math.Floor(s.CursorZ);
  }
  private static void Collect(State s,Stopwatch timer)
  {
   MapTileResult<Color32> r;while(timer.Elapsed.TotalMilliseconds<2&&s.Worker.TryTake(out r)){int x,z;if(s.Surface.TryTile(r.Chunk,out x,out z))s.Surface.Paint(x,z,r.Pixels,r.Stamp);s.Worker.Return(r.Pixels);}
   if(s.Worker.Failure!=null&&!s.FailureLogged){s.FailureLogged=true;new GameLog().Error("IWE_MAP_WORKER_FAILED",s.Worker.Failure);}
  }
  private static void Order(XUiC_MapArea map,State s,IMapChunkDatabase db)
  {
   // A batch starts only when the results of the last one are drawn: otherwise its tiles would be taken for missing once more.
   if(s.Worker.Busy||s.Worker.Waiting>0||s.Near.Count+s.Pending.Count+s.Validate.Count==0)return;
   if(s.Composer==null){var masks=map.fowChunkMaskAlphas;if(masks==null||masks.Length!=13||masks.Any(m=>m==null||m.Length!=256))return;s.Composer=new MapTileComposer<Color32>((c,a)=>{var v=Utils.FromColor5To32(c);v.a=a;return v;},masks);}
   // The older record type of the game is not made for a second thread. It is read here in small steps instead.
   bool worker=db is MapChunkDatabaseByRegion;int limit=worker?Batch:96;var batch=new List<MapTileRequest>(limit);
   while(batch.Count<limit){var queue=s.Near.Count>0?s.Near:s.Pending.Count>0?s.Pending:s.Validate;if(queue.Count==0)break;var tile=queue.Dequeue();ChunkCoordinate c;if(s.Surface.TryChunk(tile.x,tile.y,out c))batch.Add(new MapTileRequest{Chunk=c,Stamp=s.Surface.Stamp(tile.x,tile.y)});}
   if(batch.Count==0)return;var composer=s.Composer;bool fog=map.bFowMaskEnabled;Func<ChunkCoordinate,ushort[]> record=c=>Record(db,c);Func<ChunkCoordinate,byte> near=c=>Neighbors(db,c);
   if(worker)s.Worker.Begin(batch.ToArray(),record,near,composer,fog);else Inline(s,batch,record,near,composer,fog);
  }
  private static void Inline(State s,List<MapTileRequest> batch,Func<ChunkCoordinate,ushort[]> record,Func<ChunkCoordinate,byte> near,MapTileComposer<Color32> composer,bool fog)
  {
   foreach(var r in batch){int x,z;if(!s.Surface.TryTile(r.Chunk,out x,out z))continue;var live=record(r.Chunk);byte n=live==null?(byte)0:near(r.Chunk);ulong stamp=MapTileComposer<Color32>.Stamp(live,n);if(stamp==r.Stamp)continue;Color32[] pixels=null;if(live!=null){pixels=new Color32[256];composer.Draw(live,n,fog,pixels);}s.Surface.Paint(x,z,pixels,stamp);}
  }
  // Only changed squares go to the graphics card, a limited number per frame and the visible ones first.
  private static void Upload(XUiC_MapArea map,State s)
  {
   if(s.Surface.Dirty==0)return;const int size=MapSurface<Color32>.Page;bool direct=(SystemInfo.copyTextureSupport&UnityEngine.Rendering.CopyTextureSupport.Basic)!=0;if(!direct&&Time.realtimeSinceStartup<s.NextApply)return;
   if(direct&&s.Staging==null)s.Staging=Enumerable.Range(0,PagesPerFrame).Select(i=>new Texture2D(size,size,TextureFormat.RGBA32,false){name="IWE map upload "+i,hideFlags=HideFlags.HideAndDontSave}).ToArray();
   int pages=0,x,y;while(pages<PagesPerFrame&&s.Surface.TakePage(s.View.X,s.View.Z,out x,out y))
   {
    s.Surface.CopyPage(x,y,s.Page);if(direct){var part=s.Staging[pages];part.SetPixelData(s.Page,0);part.Apply(false);Graphics.CopyTexture(part,0,0,0,0,size,size,map.mapTexture,0,0,x,y);}else map.mapTexture.SetPixels32(x,y,size,size,s.Page);pages++;
   }
   if(!direct){map.mapTexture.Apply(false);s.FullUploads++;s.NextApply=Time.realtimeSinceStartup+.1f;}s.Pages+=pages;s.MaxPages=Math.Max(s.MaxPages,pages);if(s.FirstVisibleMs<0)s.FirstVisibleMs=(Time.realtimeSinceStartup-s.Opened)*1000;
  }
  private static void Finish(XUiC_MapArea map,State s,Stopwatch timer)
  {
   double now=(Time.realtimeSinceStartup-s.Opened)*1000;if(s.VisibleMs<0&&s.Surface.Uploaded(s.View.X,s.View.Z,VisibleHalf(map))&&s.Surface.Complete(s.View.X,s.View.Z,VisibleHalf(map))){s.VisibleMs=now;if(s.FirstVisibleMs<0)s.FirstVisibleMs=now;}
   if(s.CoverageMs<0&&s.VisibleMs>=0&&s.Pending.Count==0&&!s.Worker.Busy&&s.Worker.Waiting==0&&s.Surface.Dirty==0)s.CoverageMs=now;s.PumpMs=timer.Elapsed.TotalMilliseconds;s.PumpSum+=s.PumpMs;s.PumpMax=Math.Max(s.PumpMax,s.PumpMs);s.Frames++;
   if(!s.Reported&&s.CoverageMs>=0){s.Reported=true;GameLog.Info("IWE_MAP_PERFORMANCE "+Report(s));}
  }
  public static void Reset(){State s;if(active!=null&&states.TryGetValue(active,out s))s.Free();active=null;states=new ConditionalWeakTable<XUiC_MapArea,State>();}
  public static void Cleanup(XUiC_MapArea __instance){State s;if(states.TryGetValue(__instance,out s))s.Free();states.Remove(__instance);if(object.ReferenceEquals(active,__instance))active=null;}
 }
}
#endif
