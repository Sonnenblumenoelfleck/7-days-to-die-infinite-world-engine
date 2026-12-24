using System;
using System.Collections.Generic;
using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>Fixed-size control message. Transport sender is supplied by the original networking stack.</summary>
 public sealed class IwePlayablePackage : NetPackage
 {
  private PlayableControlFrame frame;
  public byte Kind{get{return frame.Kind;}}public Guid Token{get{return frame.Token;}}public int Revision{get{return frame.Revision;}}public int Sequence{get{return frame.Sequence;}}public int X{get{return frame.X;}}public int Z{get{return frame.Z;}}public bool Ready{get{return frame.Ready;}}
  public static Action<IwePlayablePackage,ClientInfo> Received;
  private static readonly object gate=new object();private static readonly Queue<Tuple<IwePlayablePackage,ClientInfo>> inbox=new Queue<Tuple<IwePlayablePackage,ClientInfo>>();
  private static long received,dispatched,dropped;
  public static string Diagnostics{get{lock(gate)return "controlReceived="+received+" controlDispatched="+dispatched+" controlDropped="+dropped+" controlQueued="+inbox.Count;}}
  public IwePlayablePackage Setup(byte kind,Guid token,int revision,int sequence,int x,int z,bool ready){frame=new PlayableControlFrame(kind,token,revision,sequence,x,z,ready);return this;}
  public override void read(PooledBinaryReader r){frame=PlayableControlFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){if(Received==null)return;var copy=new IwePlayablePackage().Setup(Kind,Token,Revision,Sequence,X,Z,Ready);lock(gate){received++;if(inbox.Count<64)inbox.Enqueue(Tuple.Create(copy,Sender));else dropped++;}}
  public static void Pump(){for(int i=0;i<64;i++){Tuple<IwePlayablePackage,ClientInfo> row;lock(gate){if(inbox.Count==0)return;row=inbox.Dequeue();dispatched++;}var h=Received;if(h!=null)PeerFaults.Guard("control-message",row.Item2,()=>h(row.Item1,row.Item2));}}
  public static void Clear(){lock(gate)inbox.Clear();}
  public static void RequireDiscovery(){Type type;if(!NetPackageManager.knownPackageTypes.TryGetValue(typeof(IwePlayablePackage).Name,out type)||type!=typeof(IwePlayablePackage))throw new InvalidOperationException("Playable control package not discovered.");}
 }
}
