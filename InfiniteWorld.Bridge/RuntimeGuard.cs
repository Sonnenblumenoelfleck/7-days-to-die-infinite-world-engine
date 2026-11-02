using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    public static class RuntimeGuard
    {
        public const string ServerHash = "36d6f6e85b9a53bb0f84951106beed9201bee26e10fff6cb37da4707e32cfb43";
        public const string ClientHash = "9e0a2c60586852e44d37a12629122341cd65ee8971f30a5c6d3bcafeb41b5efb";
        public static void Verify(Mod mod, bool dedicated)
        {
            if (mod == null || mod.VersionString != CompatibilityIdentity.CurrentModVersion)
                throw new InvalidOperationException("IWE ModInfo.xml version must match " + CompatibilityIdentity.CurrentModVersion);
            if (GameManager.IsDedicatedServer != dedicated) throw new InvalidOperationException("Wrong IWE package: install the Server package only on a dedicated server, Client only on a client.");
            var assembly = typeof(GameManager).Assembly;
            var constants = assembly.GetType("Constants", true);
            if (Literal(constants,"cVersionMajor") != 3 || Literal(constants,"cVersionMinor") != 40 || Literal(constants,"cVersionBuild") != 9)
                throw new InvalidOperationException("Unsupported game: IWE requires exactly 7 Days to Die V3.4.0 b9.");
            string hash;
            using(var input = File.OpenRead(assembly.Location)) using(var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            if (hash != (dedicated ? ServerHash : ClientHash)) throw new InvalidOperationException("Unknown V3.4.0 b9 game assembly SHA256=" + hash + ". IWE remains disabled.");
            Log.Out("[IWE] PROFILE_ACCEPTED role=" + (dedicated ? "server" : "client") + " game=V3.4.0-b9 mod=" + mod.VersionString + " gameAssembly=" + assembly.GetName().Version + " sha256=" + hash + " coreAssembly=" + typeof(WorldPosition).Assembly.GetName().Version);
            Log.Out("[IWE] runtime=" + Environment.Version + " core=" + typeof(object).Assembly.FullName + " Unity=" + UnityEngine.Application.unityVersion + " HarmonyPatches=0");
        }
        private static int Literal(Type type, string name)
        { return (int)type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue(); }
    }
    public sealed class GameLog : IWorldLog
    {
        public static event Action<string,string> Diagnostic;
        private static void Notify(string level,string message)
        {var handler=Diagnostic;if(handler!=null)foreach(Action<string,string> callback in handler.GetInvocationList())try{callback(level,message);}catch{}}
        public void Error(string message, Exception error) { Log.Error("[IWE] " + message + " " + error);Notify("ERROR",message+" "+(error==null?"":error.GetType().Name)); }
        public static void Info(string message) { Log.Out("[IWE] " + message);Notify("INFO",message); }
    }
}
