using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>IWE extension point, not a game API. Registered only by the enabled standalone terrain adapter.</summary>
 public static class StandaloneWorldIntegration
 {
  public static Func<WorldConfiguration,IWorldGenerator> GeneratorFactory;public static IweInfiniteWorld InfiniteWorld;public static bool InfiniteWorldEnabled;
  /// <summary>Written by the server mod only.</summary>
  public static readonly SessionGate Session=new SessionGate();
  public static bool ServerSessionReady{get{return Session.Phase==SessionPhase.Ready;}}public static bool ServerSessionFailed{get{return Session.Phase==SessionPhase.Failed;}}
 }
}
