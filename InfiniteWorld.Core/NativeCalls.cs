using System;
using System.Collections.Generic;
using System.Threading;
namespace InfiniteWorld.Core
{
 /// <summary>One changing call into the engine at a time, without any other IWE lock being held. Whoever waits gives up after a limit:
 /// if the running call needs something the waiting thread holds, both continue, and the refused work is repeated later.</summary>
 public sealed class NativeLane
 {
  private readonly object lane=new object();private readonly int limit;private volatile string running;private long timeouts,calls;
  public NativeLane(int limitMs){if(limitMs<1)throw new ArgumentOutOfRangeException("limitMs");limit=limitMs;}
  public string Running{get{return running;}}public long Timeouts{get{return Interlocked.Read(ref timeouts);}}public long Calls{get{return Interlocked.Read(ref calls);}}
  public bool Inside{get{return Monitor.IsEntered(lane);}}
  /// <summary>TimeoutException: nothing was done, the caller may repeat it.</summary>
  public T Run<T>(string operation,Func<T> native)
  {
   if(native==null)throw new ArgumentNullException("native");
   // The engine has called back into IWE from inside a call. A second change in the middle of the first one is never safe.
   if(Monitor.IsEntered(lane)){Interlocked.Increment(ref timeouts);throw new TimeoutException("Native call "+operation+" refused inside "+running+".");}
   if(!Monitor.TryEnter(lane,limit)){Interlocked.Increment(ref timeouts);throw new TimeoutException("Native call "+operation+" waited "+limit+" ms for "+running+".");}
   try{running=operation;Interlocked.Increment(ref calls);return native();}finally{running=null;Monitor.Exit(lane);}
  }
 }
 /// <summary>What a registration has produced. Native: object of the engine. Info: immutable public description.</summary>
 public sealed class PlaceEntry<TNative,TInfo>{public readonly TNative Native;public readonly TInfo Info;public PlaceEntry(TNative native,TInfo info){Native=native;Info=info;}}
 /// <summary>Places the engine knows, each registered once. The table lock is held only to look up, reserve and commit; the engine is called
 /// between those steps. Reading never waits for the engine.</summary>
 public sealed class PlaceRegistry<TNative,TInfo>where TNative:class where TInfo:class
 {
  private readonly object gate=new object();private readonly NativeLane lane;private readonly int capacity;private readonly Action<Exception,string> removalFailed;
  private readonly Dictionary<string,PlaceEntry<TNative,TInfo>> active=new Dictionary<string,PlaceEntry<TNative,TInfo>>(StringComparer.Ordinal);private readonly RecencyOrder<string> order=new RecencyOrder<string>(),held=new RecencyOrder<string>();private readonly HashSet<string> isHeld=new HashSet<string>(StringComparer.Ordinal);private readonly int holdLimit;private long released;
  private int epoch;private bool open;private long version,stale;private TInfo[] view;
  /// <summary>capacity: places that may be replaced. holdLimit: places that are held in addition. Together they bound the table.</summary>
  public PlaceRegistry(NativeLane lane,int capacity,Action<Exception,string> removalFailed,int holdLimit=0){if(holdLimit<0)throw new ArgumentOutOfRangeException("holdLimit");this.holdLimit=holdLimit;if(capacity<1)throw new ArgumentOutOfRangeException("capacity");this.lane=lane??throw new ArgumentNullException("lane");this.capacity=capacity;this.removalFailed=removalFailed??throw new ArgumentNullException("removalFailed");}
  public int Count{get{lock(gate)return active.Count;}}public long Version{get{lock(gate)return version;}}public long Stale{get{lock(gate)return stale;}}
  public int Held{get{lock(gate)return isHeld.Count;}}
  /// <summary>Holds that were given up because the limit was reached. The place then counts as an ordinary one and is replaced only if it is unused.</summary>
  public long Released{get{return Interlocked.Read(ref released);}}
  /// <summary>Keeps a registered place, whatever else is registered: a quest may point to it. False if it is not registered.</summary>
  public bool Hold(string id)
  {
   lock(gate)
   {
    if(!active.ContainsKey(id)||holdLimit==0)return false;if(isHeld.Contains(id)){held.Touch(id);return true;}
    string old;if(isHeld.Count>=holdLimit&&held.TryOldest(out old)){held.Remove(old);isHeld.Remove(old);order.Touch(old);Interlocked.Increment(ref released);}
    order.Remove(id);isHeld.Add(id);held.Touch(id);return true;
   }
  }
  // Only with gate held.
  private void Used(string id){if(isHeld.Contains(id))held.Touch(id);else order.Touch(id);}
  /// <summary>Begins a world. The number belongs to it; registrations with another one have no effect.</summary>
  public int Open(){lock(gate){Forget();open=true;return ++epoch;}}
  public void Close(){lock(gate){Forget();open=false;epoch++;}}
  private void Forget(){active.Clear();order.Clear();held.Clear();isHeld.Clear();view=null;version++;}
  public bool Current(int world){lock(gate)return open&&world==epoch;}
  public TNative Find(string id){lock(gate){PlaceEntry<TNative,TInfo> e;return active.TryGetValue(id,out e)?e.Native:null;}}
  /// <summary>Being asked for keeps a place registered.</summary>
  public bool Known(string id){lock(gate){if(!active.ContainsKey(id))return false;Used(id);return true;}}
  /// <summary>Immutable list of the registered places, made again after a change.</summary>
  public TInfo[] View(){lock(gate){if(view==null){view=new TInfo[active.Count];int i=0;foreach(var e in active.Values)view[i++]=e.Info;}return view;}}
  /// <summary>create runs at most once per place, also with several threads. It returns null for a place that cannot exist.
  /// remove takes the longest unused place out of the engine when the table is full.</summary>
  public TNative Register(int world,string id,Func<PlaceEntry<TNative,TInfo>> create,Action<TNative> remove)
  {
   if(string.IsNullOrEmpty(id)||create==null||remove==null)throw new ArgumentException("Place registration");
   lock(gate){if(!open||world!=epoch){stale++;return null;}PlaceEntry<TNative,TInfo> e;if(active.TryGetValue(id,out e)){Used(id);return e.Native;}}
   return lane.Run("register:"+id,()=>
   {
    // Another thread may have been first while this one waited.
    lock(gate){if(!open||world!=epoch){stale++;return null;}PlaceEntry<TNative,TInfo> e;if(active.TryGetValue(id,out e)){Used(id);return e.Native;}}
    var made=create();if(made==null)return null;var gone=new List<KeyValuePair<string,PlaceEntry<TNative,TInfo>>>();
    lock(gate)
    {
     // The world has ended during the call. The engine object belongs to that world and is not carried into the next one.
     if(!open||world!=epoch){stale++;return null;}
     // Released holds can make more than one place superfluous.
     string evicted;while(active.Count-isHeld.Count>=capacity&&order.TryOldest(out evicted)){gone.Add(new KeyValuePair<string,PlaceEntry<TNative,TInfo>>(evicted,active[evicted]));active.Remove(evicted);order.Remove(evicted);}
     active.Add(id,made);order.Touch(id);view=null;version++;
    }
    foreach(var old in gone)try{remove(old.Value.Native);}catch(Exception e)when(FaultPolicy.Handleable(e)){removalFailed(e,old.Key);}
    return made.Native;
   });
  }
 }
 /// <summary>The traders players were last near, so that the buildings their quests may point to are known again after a restart, before anybody
 /// comes close. Derived data: a damaged file only means that they are registered later, when somebody approaches.</summary>
 public sealed class RecentTraders
 {
  public const int Limit=16;private readonly object gate=new object();private readonly List<KeyValuePair<long,long>> rows=new List<KeyValuePair<long,long>>();private readonly string profile;
  public RecentTraders(string profile){if(string.IsNullOrEmpty(profile)||profile.IndexOf('\n')>=0)throw new ArgumentException("profile");this.profile=profile;}
  public KeyValuePair<long,long>[] Rows{get{lock(gate)return rows.ToArray();}}
  /// <summary>Newest first. True if the list has changed and is worth writing; a new order alone is not.</summary>
  public bool Near(long x,long z){lock(gate){var row=new KeyValuePair<long,long>(x,z);bool known=rows.Remove(row);rows.Insert(0,row);if(rows.Count>Limit)rows.RemoveAt(Limit);return !known;}}
  public string Text(){lock(gate){var b=new System.Text.StringBuilder("IWE-QUEST-TRADERS-1\n"+profile+"\n");foreach(var r in rows)b.Append(r.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(r.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');return b.ToString();}}
  /// <summary>False and unchanged if the text is damaged or belongs to another world.</summary>
  public bool Read(string text)
  {
   var lines=(text??"").Split('\n');if(lines.Length<3||lines.Length>Limit+3||lines[0]!="IWE-QUEST-TRADERS-1"||lines[1]!=profile||lines[lines.Length-1]!="")return false;var next=new List<KeyValuePair<long,long>>();
   for(int i=2;i<lines.Length-1;i++){var p=lines[i].Split(',');long x,z;if(p.Length!=2||!long.TryParse(p[0],System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out x)||!long.TryParse(p[1],System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out z))return false;next.Add(new KeyValuePair<long,long>(x,z));}
   lock(gate){rows.Clear();rows.AddRange(next);}return true;
  }
 }
 /// <summary>Reads an object that belongs to somebody else: found under its owner's lock, read without it, and accepted only if it is still the same one.</summary>
 public static class SnapshotRead
 {
  /// <summary>find takes and releases the owner's lock. False: nothing there, or it changed hands during every attempt.</summary>
  public static bool Try<TItem,T>(Func<TItem> find,Func<TItem,T> read,out T result,int attempts=2)where TItem:class
  {
   for(int i=0;i<attempts;i++)
   {
    var item=find();if(item==null)break;T value;
    // A recycled object may fail in any way while it is read. That is an error only if it was still the valid one.
    try{value=read(item);}catch(Exception e)when(FaultPolicy.Handleable(e)&&!ReferenceEquals(find(),item)){continue;}
    if(ReferenceEquals(find(),item)){result=value;return true;}
   }
   result=default(T);return false;
  }
  /// <summary>Repeats a read whose version changed meanwhile. The default value means: ask again later.</summary>
  public static T Versioned<T>(Func<long> version,Func<long,T> read,int attempts=2)where T:class
  {
   for(int i=0;i<attempts;i++){long before=version();var value=read(before);if(value==null||version()==before)return value;}return null;
  }
 }
}
