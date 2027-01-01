using System;using System.Collections.Generic;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Large byte arrays that are used again. Meshes live for a moment between a worker and the graphics card; every new array brings the next garbage
 /// collection closer, and that one stops or blocks all threads of the game. Arrays come in steps of an eighth, so at most that share is unused.
 /// How much is kept: CacheLimits.Arrays.
 /// Whoever returns an array must not touch it again. An array that is never returned is only garbage.
 /// </summary>
 public static class BytePool
 {
  private const int Smallest=4096,Largest=8388608;private static readonly object gate=new object();private static readonly Dictionary<int,Stack<byte[]>> free=new Dictionary<int,Stack<byte[]>>();private static long held,made,reused;
  /// <summary>Length of the array handed out for this need. Small and huge ones are made to measure and not kept.</summary>
  public static int Step(int need){if(need<Smallest||need>Largest)return need;int step=512;while(step*16<need)step*=2;return (need+step-1)/step*step;}
  public static byte[] Rent(int need){if(need==0)return none;int size=Step(need);if(size>=Smallest&&size<=Largest)lock(gate){Stack<byte[]> s;if(free.TryGetValue(size,out s)&&s.Count>0){held-=size;reused++;return s.Pop();}made++;}return new byte[size];}
  private static readonly byte[] none=new byte[0];
  public static void Return(byte[] array){int n=array==null?0:array.Length;if(n<Smallest||n>Largest||Step(n)!=n)return;lock(gate){if(held+n>CacheLimits.Current.Arrays)return;Stack<byte[]> s;if(!free.TryGetValue(n,out s))free.Add(n,s=new Stack<byte[]>());s.Push(array);held+=n;}}
  public static void Clear(){lock(gate){free.Clear();held=0;}}
  public static long Held{get{lock(gate)return held;}}
  public static string Status{get{lock(gate)return "meshArraysReused="+reused+" meshArraysMade="+made+" meshArraysHeldBytes="+held;}}
 }
}
