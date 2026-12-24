using System;
using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>Boundary for one received message. The other messages and clients continue; on the server a client that keeps causing faults is disconnected.</summary>
 public static class PeerFaults
 {
  private static readonly StrikeCounter<ClientInfo> strikes=new StrikeCounter<ClientInfo>(8,60000);
  public static void Guard(string component,ClientInfo sender,Action work)
  {
   try{work();}
   catch(Exception error)when(FaultPolicy.Handleable(error)){Fault(component,sender,error);}
  }
  public static void Fault(string component,ClientInfo sender,Exception error)
  {
   bool drop=sender!=null&&strikes.Strike(sender,ServerHealth.ProcessClock());
   ServerHealth.Current.Report(new FaultContext(component,sender==null?null:"client:"+sender.ClientNumber,drop?"disconnect-client":"drop-message"),error);
   if(!drop)return;IweHelloPackage.ForgetValidated(sender);
   try{ConnectionManager.Instance.DisconnectClient(sender,false,false);}catch(Exception e)when(FaultPolicy.Handleable(e)){ServerHealth.Current.Report(new FaultContext("peer-disconnect","client:"+sender.ClientNumber),e);}
  }
  public static void Forget(ClientInfo sender){if(sender!=null)strikes.Forget(sender);}
  public static void Clear(){strikes.Clear();}
 }
}
