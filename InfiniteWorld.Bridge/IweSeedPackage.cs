using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>
 /// Who gives back the seed of a destroyed plant. In the game it is the computer of the player. With IWE it is the server, but only for players it has told so:
 /// their computers then give none. So there is never none and never two.
 /// </summary>
 public static class SeedOffice
 {
  /// <summary>Server: this server gives seeds back.</summary>
  public static bool Serving;
  /// <summary>Client: the server has said that it does.</summary>
  public static volatile bool Served;
  private static readonly object gate=new object();private static readonly HashSet<PlatformUserIdentifierAbs> told=new HashSet<PlatformUserIdentifierAbs>();
  public static bool Told(PlatformUserIdentifierAbs player){if(player==null)return false;lock(gate)return told.Contains(player);}
  public static void Tell(params PlatformUserIdentifierAbs[] player){lock(gate)foreach(var p in player)if(p!=null)told.Add(p);}
  public static void Joined(ClientInfo client)
  {
   if(client==null)return;lock(gate){if(client.PlatformId!=null)told.Remove(client.PlatformId);if(client.CrossplatformId!=null)told.Remove(client.CrossplatformId);}
   if(Serving)PeerFaults.Guard("seed-send",client,()=>{client.SendPackage(NetPackageManager.GetPackage<IweSeedPackage>().Setup(true));Tell(client.PlatformId,client.CrossplatformId);});
  }
  public static void Clear(){Served=false;lock(gate)told.Clear();}
 }
 /// <summary>From the server to a client after the handshake. A server never accepts it.</summary>
 public sealed class IweSeedPackage:NetPackage
 {
  public bool Serving;public IweSeedPackage Setup(bool serving){Serving=serving;return this;}
  public override void read(PooledBinaryReader r){Serving=r.ReadBoolean();}
  public override void write(PooledBinaryWriter w){base.write(w);w.Write(Serving);}
  public override void ProcessPackage(World world,GameManager callbacks){var role=RuntimeGuard.Current;if(role==null||role.Role!="client"||Sender!=null||!IweHelloPackage.IsValidated(null))return;SeedOffice.Served=Serving;GameLog.Info("IWE_SEEDS_FROM_SERVER "+Serving);}
 }
}
