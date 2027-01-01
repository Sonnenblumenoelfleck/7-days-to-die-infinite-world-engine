using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// Writes derived files one after another behind the work that made them. The queue is bounded; what does not fit is left out and is a cache miss
 /// later. Only for data that can be made again: nothing here may ever be the only copy.
 /// </summary>
 public sealed class BackgroundWriter
 {
  private readonly object gate=new object();private readonly Queue<Action> waiting=new Queue<Action>();private readonly int limit;private bool running;private long dropped,failed,written;
  /// <summary>Who runs the writing, null for the pool of the runtime. Has to run everything it takes.</summary>
  public static volatile Action<Action> Runner;
  public BackgroundWriter(int limit){if(limit<1)throw new ArgumentOutOfRangeException("limit");this.limit=limit;}
  public int Pending{get{lock(gate)return waiting.Count+(running?1:0);}}
  public long Dropped{get{lock(gate)return dropped;}}
  public long Failed{get{lock(gate)return failed;}}
  public long Written{get{lock(gate)return written;}}
  public bool Offer(Action write)
  {
   if(write==null)throw new ArgumentNullException("write");lock(gate){if(waiting.Count>=limit){dropped++;return false;}waiting.Enqueue(write);if(running)return true;running=true;}
   var runner=Runner;if(runner!=null)runner(Run);else Task.Run((Action)Run);return true;
  }
  private void Run()
  {
   while(true)
   {
    Action next;lock(gate){if(waiting.Count==0){running=false;Monitor.PulseAll(gate);return;}next=waiting.Dequeue();}
    bool fine=false;try{next();fine=true;}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.CacheFailed();}
    finally{lock(gate){if(fine)written++;else failed++;}}
   }
  }
  /// <summary>Waits until everything offered so far is on the disk. False if that takes longer; the rest is then discarded except for the running entry.</summary>
  public bool Drain(int milliseconds)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();lock(gate){while(running){int left=(int)(milliseconds-clock.ElapsedMilliseconds);if(left<=0){dropped+=waiting.Count;waiting.Clear();return false;}Monitor.Wait(gate,left);}return true;}
  }
 }
 /// <summary>Finds damaged cache files. Fast, not cryptographic: it protects against torn and changed bytes, not against an attacker.</summary>
 public static class FastChecksum
 {
  private const ulong A=0x9E3779B185EBCA87UL,B=0xC2B2AE3D27D4EB4FUL,C=0x165667B19E3779F9UL;
  // Every step is reversible in the state and in the word, so a change within one word can never cancel out.
  public static ulong Of(byte[] bytes,int offset,int count)
  {
   if(bytes==null)throw new ArgumentNullException("bytes");if(offset<0||count<0||offset>bytes.Length-count)throw new ArgumentOutOfRangeException("count");
   unchecked
   {
    ulong h=C+(ulong)count;int i=offset,end=offset+count,words=count>>3;var block=new ulong[Math.Min(words,512)];
    while(words>0){int n=Math.Min(words,block.Length);Buffer.BlockCopy(bytes,i,block,0,n*8);for(int k=0;k<n;k++){h^=block[k]*A;h=((h<<27)|(h>>37))*B+C;}i+=n*8;words-=n;}
    ulong rest=0;for(int shift=0;i<end;i++,shift+=8)rest|=(ulong)bytes[i]<<shift;h^=rest*A;h=((h<<27)|(h>>37))*B+C;h^=h>>33;h*=B;h^=h>>29;return h;
   }
  }
 }
}
