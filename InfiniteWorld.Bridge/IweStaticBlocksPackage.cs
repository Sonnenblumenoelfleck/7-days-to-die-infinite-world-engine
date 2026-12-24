using System;using System.Collections.Generic;
namespace InfiniteWorld.Bridge
{
 // Authenticated metadata/snapshot transport. Requests never carry world writes.
 public sealed class IweStaticBlocksPackage:NetPackage
 {
  public byte Kind,Level;public long X,Z,Revision;public byte[] Payload=new byte[0];public static Action<IweStaticBlocksPackage,ClientInfo> Received;private static readonly Queue<Tuple<IweStaticBlocksPackage,ClientInfo>> pending=new Queue<Tuple<IweStaticBlocksPackage,ClientInfo>>();private static readonly object gate=new object();public static long Dropped;
  public IweStaticBlocksPackage Setup(byte kind,long x,long z,byte level=0,long revision=0,byte[] payload=null){Kind=kind;X=x;Z=z;Level=level;Revision=revision;Payload=payload??new byte[0];return this;}
  public override void read(PooledBinaryReader r){if(r.ReadByte()!=2)throw new System.IO.InvalidDataException("Static block protocol");Kind=r.ReadByte();Level=r.ReadByte();X=r.ReadInt64();Z=r.ReadInt64();Revision=r.ReadInt64();int count=r.ReadInt32();if(Kind>4||Level>7||count<0||count>2097152||Revision<0||((Kind==0||Kind==2||Kind==4)&&count!=0))throw new System.IO.InvalidDataException("Static block packet budget");
   // A server accepts requests only. Refuse replies before their payload is allocated.
   var role=RuntimeGuard.Current;if(role!=null&&role.Role=="server"&&Kind!=0&&Kind!=2)throw new System.IO.InvalidDataException("Static block reply sent to a server");Payload=r.ReadBytes(count);if(Payload.Length!=count)throw new System.IO.EndOfStreamException();}
  public override void write(PooledBinaryWriter w){base.write(w);w.Write((byte)2);w.Write(Kind);w.Write(Level);w.Write(X);w.Write(Z);w.Write(Revision);w.Write(Payload.Length);w.Write(Payload);}
  public override void ProcessPackage(World world,GameManager callbacks){var role=RuntimeGuard.Current;if(role==null||Received==null)return;bool server=role.Role=="server";if(server?(Sender==null||!IweHelloPackage.IsValidated(Sender)||Kind!=0&&Kind!=2):(Sender!=null||!IweHelloPackage.IsValidated(null)||Kind==0||Kind==2))return;var copy=new IweStaticBlocksPackage().Setup(Kind,X,Z,Level,Revision,Payload);lock(gate){if(pending.Count>=64){Dropped++;return;}pending.Enqueue(Tuple.Create(copy,Sender));}}
  public static void Pump(){for(int i=0;i<4;i++){Tuple<IweStaticBlocksPackage,ClientInfo> item;lock(gate){if(pending.Count==0)return;item=pending.Dequeue();}var handler=Received;if(handler!=null)PeerFaults.Guard("static-block-message",item.Item2,()=>handler(item.Item1,item.Item2));}}
  public static void Clear(){lock(gate)pending.Clear();}
 }
}
