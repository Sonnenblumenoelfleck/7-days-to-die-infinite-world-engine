using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>
 /// A player looks at a plant or a greenhouse device and asks why it does or does not grow; the server answers. Asking changes nothing. The server
 /// accepts few questions per player, only for blocks within reach, and a client accepts only answers.
 /// </summary>
 public sealed class IweFarmPackage:NetPackage
 {
  public FarmFrame Frame;public static Action<FarmFrame,ClientInfo> Received;private static readonly PeerInbox<ClientInfo,FarmFrame> pending=new PeerInbox<ClientInfo,FarmFrame>(128,2,4);
  public IweFarmPackage Setup(FarmFrame frame){Frame=frame;return this;}
  public override void read(PooledBinaryReader r){Frame=FarmFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);Frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){var role=RuntimeGuard.Current;if(role==null||Received==null||!IweHelloPackage.IsValidated(Sender)||role.Role=="server"!=(Sender!=null)||Frame.Question!=(Sender!=null))return;pending.Enqueue(Sender,Frame);}
  public static void Pump(){for(int i=0;i<8;i++){ClientInfo sender;FarmFrame f;if(!pending.TryTake(out sender,out f))return;var handler=Received;if(handler!=null)PeerFaults.Guard("farm-answer",sender,()=>handler(f,sender));}}
  public static void Clear(){while(true){ClientInfo c;FarmFrame f;if(!pending.TryTake(out c,out f))return;}}
 }
}
