using System;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 /// <summary>IWE extension point, not a game API. Registered only by the enabled standalone terrain adapter.</summary>
 public static class StandaloneWorldIntegration
 {public static Func<WorldConfiguration,IWorldGenerator> GeneratorFactory;public static IweInfiniteWorld InfiniteWorld;public static bool InfiniteWorldEnabled;public static volatile bool ServerSessionReady,ServerSessionFailed;}
}
