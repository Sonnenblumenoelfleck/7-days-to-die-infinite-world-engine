using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>Seasons as this process sees them: the controller on the server, what the server has said on a client. Null record: normal climate.</summary>
 public static class Seasons
 {
  public static SeasonController Server;public static readonly SeasonMirror Client=new SeasonMirror();
  /// <summary>Seasonal farming of this server, or null on a client. It acts only while the seasons are active and its rules are switched on.</summary>
  public static FarmController Farm;
  /// <summary>Set by the part that knows blocks and plants of the game: connects a controller with the world, and answers for one block.</summary>
  public static Action<FarmController> ConnectFarm;public static Func<int,int,int,FarmAnswer?> AskFarm;/// <summary>Set by the same part: calculates the body temperature of all players and sends it to them.</summary>
  public static Action<ClimateController,ulong> Bodies;
  /// <summary>Extreme weather of this server, or null on a client, which gets it as weather of the game.</summary>
  public static ExtremeWeather Weather;public delegate bool BiomeReader(BiomeDefinition.BiomeType type,out SeasonBiome biome);/// <summary>Set by the part that changes the weather of the game. Without it there is no extreme weather.</summary>
  public static BiomeReader BiomeOf;
  /// <summary>True while the world starts or ends. Overdue plants wait then, because nobody knows the rules yet.</summary>
  public static bool FarmPending=true;
  public static SeasonRecord Now(ulong worldTime){var s=Server;return s!=null?(s.Active?s.Record:null):Client.At(worldTime);}
 }
 /// <summary>State of the seasons from the server to a client. A server never accepts it, so no client can change the seasons.</summary>
 public sealed class IweSeasonPackage:NetPackage
 {
  public SeasonFrame Frame;private static readonly object gate=new object();private static SeasonFrame waiting;private static bool pending;
  public IweSeasonPackage Setup(SeasonFrame frame){Frame=frame;return this;}
  public override void read(PooledBinaryReader r){Frame=SeasonFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);Frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){if(RuntimeGuard.Current==null||RuntimeGuard.Current.Role!="client"||Sender!=null||!IweHelloPackage.IsValidated(null))return;lock(gate){if(pending&&waiting.Instance==Frame.Instance&&Frame.Revision<waiting.Revision)return;waiting=Frame;pending=true;}}
  public static void Pump(){SeasonFrame f;lock(gate){if(!pending)return;f=waiting;pending=false;}bool before=Seasons.Client.Active;if(Seasons.Client.Accept(f)&&Seasons.Client.Active!=before)GameLog.Info("IWE_SEASONS_"+(f.Enabled?"ON":"OFF")+" cycleDays="+f.CycleDays+" revision="+f.Revision);}
  public static void Clear(){lock(gate)pending=false;Seasons.Client.Clear();}
 }
}
