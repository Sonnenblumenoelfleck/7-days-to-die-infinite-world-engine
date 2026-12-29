using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>
 /// A player already in the world asks for another distance of loaded chunks; the server answers with what it grants.
 /// The game itself negotiates this only once, while joining. The server decides exactly as it does then.
 /// </summary>
 public sealed class IweViewDistancePackage:NetPackage
 {
  public int Distance;public static Action<int,ClientInfo> Received;private static readonly PeerInbox<ClientInfo,int> pending=new PeerInbox<ClientInfo,int>(128,2,4);
  public IweViewDistancePackage Setup(int distance){Distance=distance;return this;}
  public override void read(PooledBinaryReader r){if(r.ReadByte()!=1)throw new System.IO.InvalidDataException("View distance protocol");Distance=r.ReadByte();}
  public override void write(PooledBinaryWriter w){base.write(w);w.Write((byte)1);w.Write((byte)Math.Max(0,Math.Min(255,Distance)));}
  public override void ProcessPackage(World world,GameManager callbacks){var role=RuntimeGuard.Current;if(role==null||Received==null||!IweHelloPackage.IsValidated(Sender)||role.Role=="server"!=(Sender!=null))return;pending.Enqueue(Sender,Distance);}
  public static void Pump(){for(int i=0;i<8;i++){ClientInfo sender;int distance;if(!pending.TryTake(out sender,out distance))return;var handler=Received;if(handler!=null)PeerFaults.Guard("view-distance",sender,()=>handler(distance,sender));}}
  public static void Clear(){while(true){ClientInfo c;int d;if(!pending.TryTake(out c,out d))return;}}
 }
}
