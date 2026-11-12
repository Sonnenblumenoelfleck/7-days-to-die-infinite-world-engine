using System;using System.Collections.Generic;
namespace InfiniteWorld.Generation
{
 public sealed class LodRebuildTracker<T>
 {
  private readonly HashSet<T> pending=new HashSet<T>();public int Total{get;private set;}public int Completed{get;private set;}public int Retired{get;private set;}public int Pending{get{return pending.Count;}}
  public void Begin(IEnumerable<T> relevant){pending.Clear();foreach(var key in relevant){pending.Add(key);if(pending.Count>2048)throw new ArgumentException("LOD rebuild target budget");}Total=pending.Count;Completed=Retired=0;}
  public bool Complete(T key){if(!pending.Remove(key))return false;Completed++;return true;}
  public void Retain(ISet<T> relevant){Retired+=pending.RemoveWhere(key=>!relevant.Contains(key));}
  public void Clear(){pending.Clear();Total=Completed=Retired=0;}
 }
}
