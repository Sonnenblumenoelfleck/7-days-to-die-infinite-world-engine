using System;
using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>Bounded handoff from the network to the consumer thread. Every sender has its own limit and the senders are served in turn,
 /// so one of them can neither use up the space nor the time of the others. A null sender is the only peer of a client: the server.</summary>
 public sealed class PeerInbox<TPeer,T> where TPeer:class
 {
  private sealed class Box{public TPeer Peer;public readonly Queue<T> Items=new Queue<T>();}
  private static readonly object server=new object();
  private readonly object gate=new object();private readonly Dictionary<object,Box> boxes=new Dictionary<object,Box>();private readonly Queue<Box> turn=new Queue<Box>();
  private readonly int capacity,perPeer,fromServer;private int count;private long received,dropped;
  /// <summary>capacity: all senders together. perPeer: one client. fromServer: messages without a sender.</summary>
  public PeerInbox(int capacity,int perPeer,int fromServer){if(capacity<1||perPeer<1||fromServer<1)throw new ArgumentOutOfRangeException("capacity");this.capacity=capacity;this.perPeer=perPeer;this.fromServer=fromServer;}
  public int Count{get{lock(gate)return count;}}public long Received{get{lock(gate)return received;}}public long Dropped{get{lock(gate)return dropped;}}
  public bool Enqueue(TPeer peer,T item)
  {
   lock(gate)
   {
    received++;Box box;object key=(object)peer??server;bool known=boxes.TryGetValue(key,out box);
    if(count>=capacity||known&&box.Items.Count>=(peer==null?fromServer:perPeer)){dropped++;return false;}
    // A box exists only while it holds messages, so departed senders leave nothing behind.
    if(!known){boxes.Add(key,box=new Box{Peer=peer});turn.Enqueue(box);}
    box.Items.Enqueue(item);count++;return true;
   }
  }
  public bool TryTake(out TPeer peer,out T item)
  {
   lock(gate)
   {
    if(turn.Count==0){peer=null;item=default(T);return false;}
    var box=turn.Dequeue();peer=box.Peer;item=box.Items.Dequeue();count--;
    if(box.Items.Count>0)turn.Enqueue(box);else boxes.Remove((object)box.Peer??server);return true;
   }
  }
  /// <summary>Drops what a departed sender left waiting.</summary>
  public int Forget(TPeer peer)
  {
   lock(gate)
   {
    object key=(object)peer??server;Box box;if(!boxes.TryGetValue(key,out box))return 0;boxes.Remove(key);count-=box.Items.Count;
    for(int i=turn.Count;i>0;i--){var other=turn.Dequeue();if(!ReferenceEquals(other,box))turn.Enqueue(other);}return box.Items.Count;
   }
  }
  public void Clear(){lock(gate){boxes.Clear();turn.Clear();count=0;}}
 }
}
