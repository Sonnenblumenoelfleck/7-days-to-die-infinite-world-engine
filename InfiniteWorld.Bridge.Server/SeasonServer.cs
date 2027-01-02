using System;using System.IO;using System.Linq;using System.Threading.Tasks;using InfiniteWorld.Core;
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
  private static DateTime nextFarmSave;private static bool climateTaken,waterTaken;private static Task farmWriting;private static readonly TimeSpan farmSaveEvery=TimeSpan.FromSeconds(120);
  public static void Start(string folder,World world){try{Begin(folder,world);}finally{Seasons.FarmPending=false;}}
  private static void Begin(string folder,World world)
  {
   Stop();if(!RuntimeGuard.Enabled(GameCapability.Seasons)||world==null)return;var c=new SeasonController(new SeasonFile(Path.Combine(folder,"seasons.txt")),Report);c.Changed+=Broadcast;c.Start(world.worldTime);Seasons.Server=c;nextSync=DateTime.UtcNow+syncEvery;GameLog.Info("IWE_SEASONS_STARTED state="+c.State+" cycleDays="+c.Record.CycleDays+" season="+c.Record.Season+" revision="+c.Record.Revision);
   var climate=new ClimateController(new ClimateFiles(folder),()=>{var s=Seasons.Server;return s!=null&&s.Active?s.Record:null;},Report);var f=new FarmController(new FarmFiles(folder),()=>{var s=Seasons.Server;return s!=null&&s.Active?s.Record:null;},Report,climate);climate.Start();f.Start();var connect=Seasons.ConnectFarm;if(connect!=null)connect(f);Seasons.Farm=f;nextFarmSave=DateTime.UtcNow+farmSaveEvery;IweFarmPackage.Received=Asked;IweClimatePackage.Received=Operated;
   GameLog.Info("IWE_FARMING_STARTED connected="+(connect!=null)+" rules="+f.Rules.Enabled+" active="+f.Active+" plants="+f.Plants+" revision="+f.Rules.Revision);var k=climate.Rules;GameLog.Info("IWE_CLIMATE_STARTED light="+k.Light+" networks="+k.Networks+" survival="+k.Survival+" revision="+k.Revision);
  }
  /// <summary>A player looks at a plant. Only for blocks close to this player.</summary>
  private static void Asked(FarmFrame q,ClientInfo client)
  {
   var f=Seasons.Farm;var world=GameManager.Instance.World;var ask=Seasons.AskFarm;if(f==null||world==null||ask==null||!q.Question)return;var player=world.GetEntity(client.entityId);if(player==null)return;double dx=player.position.x-q.X,dy=player.position.y-q.Y,dz=player.position.z-q.Z;if(dx*dx+dy*dy+dz*dz>144)return;
   var a=ask(q.X,q.Y,q.Z);client.SendPackage(NetPackageManager.GetPackage<IweFarmPackage>().Setup(new FarmFrame{X=q.X,Y=q.Y,Z=q.Z,Active=f.Active||f.Surroundings.Active,Answer=a??new FarmAnswer{Total=-1}}));
  }
  /// <summary>A player turns a thermostat or a valve. Only within reach, and not in the land of somebody else.</summary>
  private static void Operated(ClimateFrame q,ClientInfo client)
  {
   var f=Seasons.Farm;var game=GameManager.Instance;var world=game.World;if(f==null||world==null||q.Kind!=ClimateFrame.OperateKind)return;var player=world.GetEntity(client.entityId);if(player==null||player.IsDead())return;double dx=player.position.x-q.X,dy=player.position.y-q.Y,dz=player.position.z-q.Z;if(dx*dx+dy*dy+dz*dz>64)return;
   var owner=game.getPersistentPlayerData(client);if(owner==null||world.GetLandClaimOwner(new Vector3i(q.X,q.Y,q.Z),owner)==EnumLandClaimOwner.Other)return;if(f.Operate(q.X,q.Y,q.Z,q.Step))Asked(new FarmFrame{Question=true,X=q.X,Y=q.Y,Z=q.Z},client);
  }
  private static void UpdateFarm(World world)
  {
   var f=Seasons.Farm;if(f==null)return;IweFarmPackage.Pump();IweClimatePackage.Pump();f.Update(GameTimer.Instance.ticks,world.worldTime);var bodies=Seasons.Bodies;if(bodies!=null)try{bodies(f.Surroundings,GameTimer.Instance.ticks);}catch(Exception e)when(FaultPolicy.Handleable(e)){Seasons.Bodies=null;Report("bodies",e);}var now=DateTime.UtcNow;if(now<nextFarmSave||farmWriting!=null&&!farmWriting.IsCompleted)return;nextFarmSave=now+farmSaveEvery;Written(f);var bytes=f.TakeChanges();var state=f.Surroundings.TakeChanges();var water=f.Water.TakeChanges();climateTaken=state!=null;waterTaken=water!=null;if(bytes!=null||state!=null||water!=null)farmWriting=Task.Run(()=>{if(bytes!=null)f.Write(bytes);if(state!=null)f.Surroundings.Write(state);if(water!=null)f.Water.Write(water);});
  }
  private static void Written(FarmController f){var t=farmWriting;farmWriting=null;if(t!=null&&t.IsFaulted){f.NotWritten();if(climateTaken)f.Surroundings.NotWritten();if(waterTaken)f.Water.NotWritten();Report("farm-plants-not-stored",t.Exception.GetBaseException());}}
  private static void StopFarm()
  {
   var f=Seasons.Farm;Seasons.Farm=null;IweFarmPackage.Received=null;IweFarmPackage.Clear();IweClimatePackage.Received=null;IweClimatePackage.Clear();if(f==null)return;try{if(farmWriting!=null&&!farmWriting.Wait(10000))throw new TimeoutException("Plant progress is still being written");}catch(AggregateException){/* reported below */}Written(f);var bytes=f.TakeChanges();if(bytes!=null)f.Write(bytes);var state=f.Surroundings.TakeChanges(true);if(state!=null)f.Surroundings.Write(state);var water=f.Water.TakeChanges();if(water!=null)f.Water.Write(water);GameLog.Info("IWE_FARMING_STOPPED plants="+f.Plants+" looks="+f.Looks+" stages="+f.Stages+" surveys="+f.Surveys);
  }
  public static void Update(World world)
  {
   if(world!=null)UpdateFarm(world);var c=Seasons.Server;if(c==null||!c.Active||world==null)return;c.Advance(world.worldTime);var now=DateTime.UtcNow;if(now<nextSync)return;nextSync=now+syncEvery;Broadcast(c.Record);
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
  /// <summary>Rules of farming from the dashboard. They act at once; no block is changed.</summary>
  public static string Configure(FarmRules rules,long? revision)
  {
   var f=Seasons.Farm;if(f==null||GameManager.Instance.World==null)throw new InvalidOperationException("Der saisonale Anbau ist auf diesem Server nicht verfügbar.");if(Seasons.ConnectFarm==null)throw new InvalidOperationException("Der saisonale Anbau passt nicht zu dieser Spielversion.");if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");var now=f.Rules;rules=new FarmRules(rules.Enabled,rules.ForestOnly,rules.WinterRest,rules.FrostDamage,rules.Speed,0,now.Water,now.Drought,now.Use,now.Rain);f.Configure(rules,revision.Value);
   GameLog.Info("ADMIN_ACTION actor=admin action=farm_configure enabled="+rules.Enabled+" forestOnly="+rules.ForestOnly+" winterRest="+rules.WinterRest+" frostDamage="+rules.FrostDamage+" speed="+rules.Speed+" revision="+f.Rules.Revision);return "Gespeichert und angewendet: saisonaler Anbau "+(!rules.Enabled?"aus, die Pflanzen wachsen wie im Spiel.":f.Active?"aktiv.":"vorgemerkt; er wirkt, sobald die Jahreszeiten eingeschaltet sind.");
  }
  /// <summary>Rules for rain and irrigation from the dashboard. They are a part of the farming rules; the others stay as they are.</summary>
  public static string ConfigureWater(bool enabled,bool drought,int use,double rain,long? revision)
  {
   var f=Seasons.Farm;if(f==null||GameManager.Instance.World==null)throw new InvalidOperationException("Die Bewässerung ist auf diesem Server nicht verfügbar.");if(Seasons.ConnectFarm==null)throw new InvalidOperationException("Die Bewässerung passt nicht zu dieser Spielversion.");if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");var now=f.Rules;f.Configure(new FarmRules(now.Enabled,now.ForestOnly,now.WinterRest,now.FrostDamage,now.Speed,0,enabled,drought,use,rain),revision.Value);
   var r=f.Rules;GameLog.Info("ADMIN_ACTION actor=admin action=water_configure enabled="+r.Water+" drought="+r.Drought+" use="+r.Use+" rain="+r.Rain.ToString(System.Globalization.CultureInfo.InvariantCulture)+" revision="+r.Revision);return "Gespeichert und angewendet: Regen und Bewässerung "+(!r.Water?"aus, alle Pflanzen gelten als bewässert.":f.Active?"aktiv. Alle Felder gelten jetzt als frisch gegossen, wenn die Regel vorher aus war.":"vorgemerkt; sie wirken, sobald Jahreszeiten und saisonaler Anbau eingeschaltet sind.");
  }
  /// <summary>Switches of light, heating networks and body temperature from the dashboard.</summary>
  public static string ConfigureClimate(ClimateRules rules,long? revision)
  {
   var f=Seasons.Farm;if(f==null||GameManager.Instance.World==null)throw new InvalidOperationException("Das Raumklima ist auf diesem Server nicht verfügbar.");if(Seasons.ConnectFarm==null)throw new InvalidOperationException("Das Raumklima passt nicht zu dieser Spielversion.");if(!revision.HasValue)throw new ArgumentException("Revision fehlt.");var c=f.Surroundings;c.Configure(rules,revision.Value);
   GameLog.Info("ADMIN_ACTION actor=admin action=climate_configure light="+rules.Light+" networks="+rules.Networks+" survival="+rules.Survival+" revision="+c.Rules.Revision);var on=new[]{rules.Light?"Pflanzenlicht":null,rules.Networks?"Heiz- und Luftnetze":null,rules.Survival?"Körpertemperatur":null}.Where(n=>n!=null).ToArray();var season=Seasons.Server;return "Gespeichert und angewendet: "+(on.Length==0?"alle Zusatzfunktionen aus.":string.Join(", ",on)+(season!=null&&season.Active?(rules.Light&&!f.Active?" aktiv. Das Pflanzenlicht wirkt erst mit eingeschaltetem saisonalem Anbau.":" aktiv."):" vorgemerkt; sie wirken, sobald die Jahreszeiten eingeschaltet sind."));
  }
  public static void Stop(){Seasons.FarmPending=true;try{StopFarm();}catch(Exception e)when(FaultPolicy.Handleable(e)){Report("farm-final-save",e);}var c=Seasons.Server;Seasons.Server=null;if(c!=null){c.Shutdown();GameLog.Info("IWE_SEASONS_STOPPED revision="+c.Record.Revision);}}
 }
}
