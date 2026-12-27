using System;using System.IO;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge.Server
{
 /// <summary>
 /// Connects the optional seasons with the server: start and end of the world, world time, messages to clients. While the seasons are off nothing
 /// runs here except the message to a client that joins. No failure in this class can stop the world.
 /// </summary>
 internal static class SeasonServer
 {
  private static DateTime nextSync;private static readonly TimeSpan syncEvery=TimeSpan.FromSeconds(60);
  private static void Report(string where,Exception e){if(e==null)Log.Warning("[IWE] "+where);else ServerHealth.Current.Report(FaultScope.Isolated,new FaultContext("seasons",where,"normal-climate"),e);}
  public static void Start(string folder,World world)
  {
   Stop();if(!RuntimeGuard.Enabled(GameCapability.Seasons)||world==null)return;var c=new SeasonController(new SeasonFile(Path.Combine(folder,"seasons.txt")),Report);c.Changed+=Broadcast;c.Start(world.worldTime);Seasons.Server=c;nextSync=DateTime.UtcNow+syncEvery;GameLog.Info("IWE_SEASONS_STARTED state="+c.State+" cycleDays="+c.Record.CycleDays+" season="+c.Record.Season+" revision="+c.Record.Revision);
  }
  public static void Update(World world)
  {
   var c=Seasons.Server;if(c==null||!c.Active||world==null)return;c.Advance(world.worldTime);var now=DateTime.UtcNow;if(now<nextSync)return;nextSync=now+syncEvery;Broadcast(c.Record);
  }
  public static void Joined(ClientInfo client){var c=Seasons.Server;if(c!=null&&client!=null)Send(client,c.Frame);}
  private static void Broadcast(SeasonRecord r)
  {
   var c=Seasons.Server;var manager=ConnectionManager.Instance;if(c==null||manager==null||manager.Clients==null)return;var frame=c.Frame;foreach(var client in manager.Clients.list)if(client!=null&&!client.disconnecting&&IweHelloPackage.IsValidated(client))Send(client,frame);
  }
  private static void Send(ClientInfo client,SeasonFrame frame){PeerFaults.Guard("season-send",client,()=>client.SendPackage(NetPackageManager.GetPackage<IweSeasonPackage>().Setup(frame)));}
  public static string Execute(string action,bool? enabled,int? days,long? revision)
  {
   var c=Seasons.Server;var world=GameManager.Instance.World;if(c==null||world==null)throw new InvalidOperationException("Das Jahreszeiten-Modul ist auf diesem Server nicht verfügbar.");if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");
   if(action=="season_configure"){if(!enabled.HasValue||!days.HasValue)throw new ArgumentException("Einstellungen fehlen.");c.Configure(enabled.Value,days.Value,revision.Value,world.worldTime);}
   else if(action=="season_reset")c.Reset(revision.Value,world.worldTime);else if(action=="season_resync")c.Synchronise(revision.Value,world.worldTime);else throw new ArgumentException("Unsupported season action.");
   GameLog.Info("ADMIN_ACTION actor=admin action="+action+" enabled="+c.Record.Enabled+" cycleDays="+c.Record.CycleDays+" revision="+c.Record.Revision);return "Gespeichert und angewendet: Jahreszeiten "+(c.Active?"aktiv, "+c.Record.CycleDays+" Tage je Zyklus.":"aus, normales Klima.");
  }
  public static void Stop(){var c=Seasons.Server;Seasons.Server=null;if(c!=null){c.Shutdown();GameLog.Info("IWE_SEASONS_STOPPED revision="+c.Record.Revision);}}
 }
}
