using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 public sealed class TraderPlace
 {
  public readonly string Id;public readonly int X,Y,Z,Width,Height,Depth;
  public TraderPlace(string id,int x,int y,int z,int width,int height,int depth){Id=id;X=x;Y=y;Z=z;Width=width;Height=height;Depth=depth;}
 }
 /// <summary>What the game offers for its trader areas. Only the game thread calls it.</summary>
 public interface ITraderAreas
 {
  bool Present(TraderPlace place);
  /// <summary>Lets the game look for the trader areas of all its registered places.</summary>
  void Refresh();
  /// <summary>Adds one area itself, if Refresh did not. False if the game does not offer a known way.</summary>
  bool Add(TraderPlace place);
  /// <summary>Tells connected players about the areas.</summary>
  void Publish();
 }
 /// <summary>
 /// Makes registered trader places known as trader areas. A place counts as active only after the game itself reports its area. An area that is
 /// already there is never added again, so a reload, a return or a second player cannot produce a second one.
 /// </summary>
 public sealed class TraderActivation
 {
  private readonly object gate=new object();private readonly Dictionary<string,TraderPlace> waiting=new Dictionary<string,TraderPlace>(StringComparer.Ordinal),active=new Dictionary<string,TraderPlace>(StringComparer.Ordinal);private readonly HashSet<string> faulty=new HashSet<string>(StringComparer.Ordinal);
  private readonly ITraderAreas areas;private readonly WorkLedger<string> ledger;private readonly Action<string,int,Exception> failed;private readonly int capacity;private readonly long interval;private long next;private bool unpublished;
  public TraderActivation(ITraderAreas areas,Action<string,int,Exception> failed,RetryPolicy policy=null,int capacity=1024,long intervalMs=1000){this.areas=areas??throw new ArgumentNullException("areas");this.failed=failed??throw new ArgumentNullException("failed");this.capacity=capacity;interval=intervalMs;ledger=new WorkLedger<string>(policy??new RetryPolicy(4,2000,30000,300000,3),capacity,0);}
  public int Waiting{get{lock(gate)return waiting.Count;}}public int Active{get{lock(gate)return active.Count;}}public int Faulty{get{lock(gate)return faulty.Count;}}
  public bool IsActive(string id){lock(gate)return active.ContainsKey(id);}
  /// <summary>Any thread. Returns false if the table is full; the place is then asked for again with its region.</summary>
  public bool Registered(TraderPlace place){lock(gate){if(active.ContainsKey(place.Id)||waiting.ContainsKey(place.Id))return true;if(waiting.Count+active.Count>=capacity)return false;waiting.Add(place.Id,place);return true;}}
  /// <summary>The place left the registry. The area stays, because the building stays in the world.</summary>
  public void Removed(string id){lock(gate){waiting.Remove(id);active.Remove(id);faulty.Remove(id);}ledger.Forget(id);}
  public void Clear(){lock(gate){waiting.Clear();active.Clear();faulty.Clear();unpublished=false;}ledger.Clear();next=0;}
  /// <summary>Game thread only. At most one refresh of the game per call, however many places are waiting.</summary>
  public void Pump(long now)
  {
   if(now<next)return;next=now+interval;TraderPlace[] due;lock(gate)due=waiting.Values.OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();due=due.Where(p=>ledger.TryQueue(p.Id,now)).Take(16).ToArray();
   if(due.Length>0)
   {
    Exception error=null;var missing=new List<TraderPlace>();foreach(var p in due)if(!Try(p,()=>areas.Present(p),ref error))missing.Add(p);else Done(p);
    if(missing.Count>0){try{areas.Refresh();}catch(Exception e)when(FaultPolicy.Handleable(e)){error=e;}}
    foreach(var p in missing)
    {
     Exception own=error;if(Try(p,()=>areas.Present(p),ref own)||Try(p,()=>areas.Add(p)&&areas.Present(p),ref own)){Done(p);continue;}
     lock(gate)if(waiting.ContainsKey(p.Id))faulty.Add(p.Id);ledger.Fail(p.Id,now,own==null?"NoTraderArea":own.GetType().Name);failed(p.Id,ledger.FailureCount(p.Id),own??new InvalidOperationException("The game reports no trader area at this place"));
    }
   }
   bool publish;lock(gate){publish=unpublished;unpublished=false;}if(!publish)return;try{areas.Publish();}catch(Exception e)when(FaultPolicy.Handleable(e)){failed("clients",1,e);}
  }
  private static bool Try(TraderPlace p,Func<bool> action,ref Exception error){try{return action();}catch(Exception e)when(FaultPolicy.Handleable(e)){error=e;return false;}}
  private void Done(TraderPlace p){lock(gate){if(waiting.Remove(p.Id)){active[p.Id]=p;unpublished=true;}faulty.Remove(p.Id);}ledger.Activate(p.Id);ledger.Release(p.Id);}
 }
 /// <summary>
 /// Reports a building once when the last player has left it. The game can restore a building for a quest without telling IWE about each block;
 /// the distant view is therefore renewed for exactly this building. Game thread only.
 /// </summary>
 public sealed class VisitedPlaces
 {
  public struct Area{public string Id;public long X,Z;public int Width,Depth;}
  private readonly Dictionary<string,Area> visited=new Dictionary<string,Area>(StringComparer.Ordinal);private readonly int capacity,margin;public int Count{get{return visited.Count;}}
  public VisitedPlaces(int capacity=64,int margin=32){this.capacity=capacity;this.margin=margin;}
  public void Clear(){visited.Clear();}
  private static bool Inside(Area a,long x,long z,int margin){return x>=a.X-margin&&z>=a.Z-margin&&x<a.X+a.Width+margin&&z<a.Z+a.Depth+margin;}
  /// <summary>players: positions of all connected players. places: buildings near them.</summary>
  public Area[] Update(IEnumerable<KeyValuePair<long,long>> players,IEnumerable<Area> places)
  {
   var at=players.ToArray();var left=visited.Values.Where(a=>!at.Any(p=>Inside(a,p.Key,p.Value,margin))).OrderBy(a=>a.Id,StringComparer.Ordinal).ToArray();foreach(var a in left)visited.Remove(a.Id);
   foreach(var a in places)if(visited.Count<capacity&&!visited.ContainsKey(a.Id)&&at.Any(p=>Inside(a,p.Key,p.Value,0)))visited.Add(a.Id,a);return left;
  }
 }
}
