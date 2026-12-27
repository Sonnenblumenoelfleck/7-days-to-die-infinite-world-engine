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
  // A client sends four messages per second.
  private static readonly PeerInbox<ClientInfo,IwePlayablePackage> inbox=new PeerInbox<ClientInfo,IwePlayablePackage>(1024,8,64);private static long dispatched,refused;
  public static string Diagnostics{get{return "controlReceived="+inbox.Received+" controlDispatched="+dispatched+" controlDropped="+inbox.Dropped+" controlRefused="+System.Threading.Interlocked.Read(ref refused)+" controlQueued="+inbox.Count;}}
  public IwePlayablePackage Setup(byte kind,Guid token,int revision,int sequence,int x,int z,bool ready){frame=new PlayableControlFrame(kind,token,revision,sequence,x,z,ready);return this;}
  public override void read(PooledBinaryReader r){frame=PlayableControlFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){if(Received==null)return;if(!IweHelloPackage.IsValidated(Sender)){System.Threading.Interlocked.Increment(ref refused);return;}var copy=new IwePlayablePackage().Setup(Kind,Token,Revision,Sequence,X,Z,Ready);inbox.Enqueue(Sender,copy);}
  public static void Pump(){for(int i=0;i<64;i++){IwePlayablePackage message;ClientInfo sender;if(!inbox.TryTake(out sender,out message))return;dispatched++;var h=Received;if(h!=null)PeerFaults.Guard("control-message",sender,()=>h(message,sender));}}
  public static void Forget(ClientInfo client){inbox.Forget(client);}public static void Clear(){inbox.Clear();}
  public static void RequireDiscovery(){Type type;if(!NetPackageManager.knownPackageTypes.TryGetValue(typeof(IwePlayablePackage).Name,out type)||type!=typeof(IwePlayablePackage))throw new InvalidOperationException("Playable control package not discovered.");}
 }
}
