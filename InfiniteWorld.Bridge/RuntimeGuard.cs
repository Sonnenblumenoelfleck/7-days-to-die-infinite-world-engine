using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    public static class RuntimeGuard
    {
        public static GameBuildProfile Current { get; private set; }
        public static string GameVersion{get{if(Current==null)throw new InvalidOperationException("Runtime profile not verified.");return Current.GameVersion;}}
        private static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        public static void Verify(Mod mod, bool dedicated)
        {
            if(mod==null||mod.VersionString!=CompatibilityIdentity.CurrentModVersion)throw new InvalidOperationException("IWE ModInfo.xml version mismatch.");
            if(GameManager.IsDedicatedServer!=dedicated)throw new InvalidOperationException("Wrong IWE package role.");
            var assembly=typeof(GameManager).Assembly;var constants=assembly.GetType("Constants",true);
            var profile=VerifiedGameProfiles.Require(dedicated?"server":"client",Literal(constants,"cVersionMajor"),Literal(constants,"cVersionMinor"),Literal(constants,"cVersionBuild"),Hash(File.ReadAllBytes(assembly.Location)));
            if(UnityEngine.Application.unityVersion!=profile.UnityVersion)throw new InvalidOperationException("Unity runtime differs from the reviewed game profile.");
            Current=profile;
            Log.Out("[IWE] PROFILE_ACCEPTED role="+profile.Role+" game=V"+profile.GameVersion.Replace(" ","-")+" mod="+mod.VersionString+" modBuild="+BuildIdentity.Id+" sha256="+profile.AssemblyHash);
        }
        public static void RequirePatchTarget(MethodBase method)
        {
            if(Current==null||method==null||method.DeclaringType.Assembly!=typeof(GameManager).Assembly)throw new InvalidOperationException("Patch has no verified game profile/target.");
            foreach(var expected in Current.Methods)
                if(expected.Token==method.MetadataToken&&expected.Type==method.DeclaringType.FullName.Replace('+','/')&&expected.Name==method.Name&&expected.Parameters==method.GetParameters().Length)
                {var body=method.GetMethodBody();if(body==null||Hash(body.GetILAsByteArray())!=expected.IlHash)throw new InvalidOperationException("Patch IL differs: "+expected.Signature);return;}
            throw new InvalidOperationException("Patch token/signature not reviewed for "+Current.GameVersion+" "+Current.Role+": "+method);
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
