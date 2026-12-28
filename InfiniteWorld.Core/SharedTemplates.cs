using System;using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// Large objects that many owners share. The last used ones are kept. All others live as long as somebody uses them, and are found again until then:
 /// so there is never a second copy beside one that is still in use.
 /// </summary>
 public sealed class SharedTemplates<T>where T:class
 {
  private readonly object gate=new object();private readonly int kept;private readonly Dictionary<string,WeakReference> known=new Dictionary<string,WeakReference>(StringComparer.Ordinal);private readonly Dictionary<string,T> recent=new Dictionary<string,T>(StringComparer.Ordinal);private readonly RecencyOrder<string> order=new RecencyOrder<string>();
  public SharedTemplates(int kept){if(kept<1)throw new ArgumentOutOfRangeException("kept");this.kept=kept;}
  /// <summary>Templates in memory.</summary>
  public int Count{get{lock(gate){int n=0;foreach(var w in known.Values)if(w.IsAlive)n++;return n;}}}
  public bool TryGet(string key,out T value){lock(gate){WeakReference w;value=known.TryGetValue(key,out w)?(T)w.Target:null;if(value==null)return false;Keep(key,value);return true;}}
  /// <summary>Adds a loaded template. If another thread was faster, its result is returned and used by both.</summary>
  public T Add(string key,T value){if(value==null)throw new ArgumentNullException("value");lock(gate){T first;if(TryGet(key,out first))return first;known[key]=new WeakReference(value);Keep(key,value);return value;}}
  public void Clear(){lock(gate){known.Clear();recent.Clear();order.Clear();}}
  // Only with gate held.
  private void Keep(string key,T value){recent[key]=value;order.Touch(key);string old;while(order.Count>kept&&order.TryOldest(out old)){order.Remove(old);recent.Remove(old);}}
 }
}
