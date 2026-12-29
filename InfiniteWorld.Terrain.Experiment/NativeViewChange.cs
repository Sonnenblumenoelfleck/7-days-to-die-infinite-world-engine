using System;using System.Collections.Generic;using System.Diagnostics;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Bridge;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Another distance of loaded chunks without joining again, and the throughput a large one needs. A dedicated server of the
 /// game lights two chunks per player and frame and sends three per tick: at twenty frames that is forty chunks a second, while
 /// a distance of 32 has 4,489 chunks and a vehicle crosses a row of 67 of them every second. Uses the functions of the game
 /// itself, more often and only while an observer beyond the limit of the game is waiting. Nothing changes for distances up to 12.
 /// </summary>
 public static class NativeViewChange
 {
  private const int GameLimit=12;private static bool installed;private static Timer pulse;private static ChunkManager lighting;private static ulong lastTick;private static DateTime nextRequest;private static int asked;private static readonly Dictionary<int,DateTime> last=new Dictionary<int,DateTime>();
  public static int Changes{get;private set;}public static int Waiting{get;private set;}
  public static void Install()
  {
   if(installed)return;installed=true;IweViewDistancePackage.Received=Received;ModEvents.UnityUpdate.RegisterHandler(Update);ModEvents.WorldShuttingDown.RegisterHandler(Stop);
  }
  private static void Stop(ref ModEvents.SWorldShuttingDownData data){Rest();IweViewDistancePackage.Clear();last.Clear();asked=0;Waiting=0;}
  private static void Rest(){lighting=null;var t=pulse;pulse=null;if(t!=null)t.Dispose();}
  private static void Update(ref ModEvents.SUnityUpdateData data)
  {
   try{IweViewDistancePackage.Pump();var world=GameManager.Instance==null?null:GameManager.Instance.World;if(world==null||world.m_ChunkManager==null||!NativeChunkStreaming.Active){if(pulse!=null)Rest();return;}if(ConnectionManager.Instance.IsServer)Serve(world.m_ChunkManager);}
   catch(Exception error)when(FaultPolicy.Handleable(error)){Rest();ServerHealth.Current.Report(FaultPolicy.Classify(error),new FaultContext("native-view-change",recovery:"game-rate-stays"),error);}
  }
  private static void Serve(ChunkManager manager)
  {
   int waiting=0,most=0;foreach(var o in manager.m_ObservedEntities){if(o.viewDim<=GameLimit||o.entityIdToSendChunksTo==-1)continue;waiting+=o.chunksToLoad.list.Count;most=Math.Max(most,o.viewDim);}Waiting=waiting;
   if(waiting==0){if(pulse!=null)Rest();return;}
   // The game wakes its lighting thread once per frame. Each round is as small as before.
   lighting=manager;if(pulse==null)pulse=new Timer(unused=>{var m=lighting;if(m!=null)m.calcThreadWaitHandle.Set();},null,10,10);
   ulong tick=GameTimer.Instance.ticks;if(tick==lastTick)return;lastTick=tick;for(int i=0;i<NativeViewPolicy.ExtraSendRounds(most);i++)manager.SendChunksToClients();
  }
  /// <summary>Gives an observer another distance. What it already has stays; the game loads or removes only the difference.</summary>
  public static void Resize(ChunkManager.ChunkObserver observer,int distance)
  {
   NativeViewPolicy.Validate(distance);if(observer.viewDim==distance)return;
   // The buckets are one per ring. Main thread only, like every use of them by the game.
   observer.chunksToLoad=new BucketHashSetList(distance+2);observer.chunksAround=new BucketHashSetList(distance+2);observer.viewDim=distance;observer.curChunkPos=new Vector3i(int.MaxValue,0,int.MaxValue);GameManager.Instance.World.m_ChunkManager.isInternalForceUpdate=true;Changes++;
  }
  private static void Received(int distance,ClientInfo sender)
  {
   var world=GameManager.Instance.World;if(world==null||!NativeChunkStreaming.Active)return;
   if(sender!=null)
   {
    var player=world.GetEntity(sender.entityId) as EntityPlayer;if(player==null||player.ChunkObserver==null)return;DateTime before;var now=DateTime.UtcNow;int granted=distance;
    // One change per second and player; the last answer stays valid.
    if(last.TryGetValue(sender.entityId,out before)&&now-before<TimeSpan.FromSeconds(1))granted=player.ChunkObserver.viewDim;else{last[sender.entityId]=now;NativeChunkStreaming.Admit(sender,ref granted);Resize(player.ChunkObserver,granted);}
    sender.SendPackage(NetPackageManager.GetPackage<IweViewDistancePackage>().Setup(granted));GameLog.Info("IWE_NATIVE_VIEW_CHANGED player="+sender.entityId+" requested="+distance+" granted="+granted);return;
   }
   var local=world.GetPrimaryPlayer();if(local==null||local.ChunkObserver==null||distance<NativeViewPolicy.Minimum||distance>NativeViewPolicy.Maximum)return;
   GameStats.Set(EnumGameStats.AllowedViewDistance,distance);Resize(local.ChunkObserver,distance);GameLog.Info("IWE_NATIVE_VIEW_CHANGED requested="+asked+" granted="+distance+" reconnect=false");
  }
  /// <summary>Client: the chosen distance shall apply now. The server answers; until then nothing changes.</summary>
  public static bool Request(int distance)
  {
   NativeViewPolicy.Validate(distance);var world=GameManager.Instance==null?null:GameManager.Instance.World;if(world==null||!NativeChunkStreaming.Active||ConnectionManager.Instance.IsServer||!IweHelloPackage.IsValidated(null)||world.GetPrimaryPlayer()==null)return false;
   if(DateTime.UtcNow<nextRequest)return false;nextRequest=DateTime.UtcNow.AddSeconds(1.2);asked=distance;ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<IweViewDistancePackage>().Setup(distance));return true;
  }
 }
}
