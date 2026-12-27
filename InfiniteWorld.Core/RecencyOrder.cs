using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>Keys in the order of their last use. The owner removes the oldest one when its own table is full. Not synchronized.</summary>
 public sealed class RecencyOrder<TKey>
 {
  private readonly LinkedList<TKey> order=new LinkedList<TKey>();private readonly Dictionary<TKey,LinkedListNode<TKey>> nodes=new Dictionary<TKey,LinkedListNode<TKey>>();
  public int Count{get{return nodes.Count;}}
  public void Touch(TKey key){LinkedListNode<TKey> node;if(nodes.TryGetValue(key,out node)){order.Remove(node);order.AddLast(node);}else nodes.Add(key,order.AddLast(key));}
  public bool TryOldest(out TKey key){if(order.First==null){key=default(TKey);return false;}key=order.First.Value;return true;}
  public void Remove(TKey key){LinkedListNode<TKey> node;if(!nodes.TryGetValue(key,out node))return;nodes.Remove(key);order.Remove(node);}
  public void Clear(){nodes.Clear();order.Clear();}
 }
}
