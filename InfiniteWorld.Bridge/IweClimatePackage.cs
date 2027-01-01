using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>
 /// Body temperature from the server to the player it belongs to, and the wish of a player to turn a thermostat or valve. The server accepts only
 /// wishes, a client only body temperatures; the server checks distance and land claims before anything happens.
 /// </summary>
 public sealed class IweClimatePackage:NetPackage
 {
  public ClimateFrame Frame;public static Action<ClimateFrame,ClientInfo> Received;private static readonly PeerInbox<ClientInfo,ClimateFrame> pending=new PeerInbox<ClientInfo,ClimateFrame>(128,4,8);
  public IweClimatePackage Setup(ClimateFrame frame){Frame=frame;return this;}
  public override void read(PooledBinaryReader r){Frame=ClimateFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);Frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){var role=RuntimeGuard.Current;if(role==null||Received==null||!IweHelloPackage.IsValidated(Sender)||role.Role=="server"!=(Sender!=null)||Frame.Kind==ClimateFrame.OperateKind!=(Sender!=null))return;pending.Enqueue(Sender,Frame);}
  public static void Pump(){for(int i=0;i<8;i++){ClientInfo sender;ClimateFrame f;if(!pending.TryTake(out sender,out f))return;var handler=Received;if(handler!=null)PeerFaults.Guard("climate",sender,()=>handler(f,sender));}}
  public static void Clear(){while(true){ClientInfo c;ClimateFrame f;if(!pending.TryTake(out c,out f))return;}}
 }
}
