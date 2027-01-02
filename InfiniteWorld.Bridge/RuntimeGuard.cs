using System;
using System.IO;
using System.Reflection;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    /// <summary>Checks the running game once for every IWE assembly and keeps the single decision. Every native patch asks here.</summary>
    public static class RuntimeGuard
    {
        public const int RefusedExitCode=78;
        private static readonly object gate=new object();private static readonly System.Collections.Generic.HashSet<Assembly> known=new System.Collections.Generic.HashSet<Assembly>();
        private static CompatibilityCheck check;private static GameIdentity identity;private static bool refusing;
        /// <summary>The running game once IWE may use it, otherwise null.</summary>
        public static GameIdentity Current{get{var d=Decision;return d!=null&&d.WorldAllowed?d.Game:null;}}
        public static CompatibilityDecision Decision{get;private set;}
        public static string GameVersion{get{if(Current==null)throw new InvalidOperationException("Game compatibility not established.");return Current.Version.ToString();}}
        public static bool Enabled(GameCapability capability){return Decision!=null&&Decision.Enabled(capability);}
        /// <summary>False when this part has already been started from the same folder. Throws for a second copy in another folder.</summary>
        public static bool FirstStart(Type part,Mod mod){if(StartGuard.Process.Enter(part.FullName,mod==null?null:mod.Path))return true;GameLog.Info("INIT_REPEATED part="+part.Name+" ignored=true");return false;}
        /// <summary>Set by the terrain mod after its last required patch. Without it an IWE world must not start.</summary>
        public static volatile bool WorldPrepared;
        public static bool WorldRequested
        {
            get
            {
                string terrain=Environment.GetEnvironmentVariable("IWE_NATIVE_TERRAIN"),root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
                return terrain=="coherent-v2"||terrain=="height-v1"||!string.IsNullOrEmpty(root)&&File.Exists(Path.Combine(root,".iwe-world"));
            }
        }
        // A Steam client has no prepared folder, so its approval lies beside the mods.
        private static string Approval(string mods)
        {
            string text=Environment.GetEnvironmentVariable("IWE_COMPATIBILITY_APPROVAL")??"";
            foreach(string folder in new[]{Environment.GetEnvironmentVariable("IWE_TEST_ROOT"),mods})
            {
                string file=string.IsNullOrEmpty(folder)?null:Path.Combine(folder,".iwe-compatibility-approval");
                if(file!=null&&File.Exists(file)&&new FileInfo(file).Length<4096)text+=" "+File.ReadAllText(file);
            }
            return text;
        }
        public static void Verify(Mod mod,bool dedicated,Assembly component)
        {
            if(mod==null||mod.VersionString!=CompatibilityIdentity.CurrentModVersion)throw new InvalidOperationException("IWE ModInfo.xml version mismatch.");
            if(GameManager.IsDedicatedServer!=dedicated)throw new InvalidOperationException("Wrong IWE package role.");
            lock(gate)
            {
                if(check==null)
                {
                    var game=typeof(GameManager).Assembly;identity=new GameIdentity(dedicated?"server":"client",CompatibilityCheck.Version(game),CompatibilityCheck.FileHash(game.Location),UnityEngine.Application.unityVersion);
                    // IWE_COMPATIBILITY_STRICT=1 treats a reviewed game like an unknown one, to test the check itself.
                    check=new CompatibilityCheck(identity,game,asUnreviewed:Environment.GetEnvironmentVariable("IWE_COMPATIBILITY_STRICT")=="1");known.Add(typeof(RuntimeGuard).Assembly);check.Use(mod.Path);check.Add(typeof(RuntimeGuard).Assembly);
                    if(component!=typeof(RuntimeGuard).Assembly&&known.Add(component))check.Add(component);Decide(Path.GetDirectoryName(mod.Path.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)));
                }
                else if(known.Add(component)){check.Use(mod.Path);check.Add(component);Decide(Path.GetDirectoryName(mod.Path.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)));}
            }
            if(!Decision.WorldAllowed){RefuseWorld(Decision.Reason);throw new InvalidOperationException("IWE does not run on this game version: "+Decision.Reason+". See IWE_COMPATIBILITY_REJECTED.");}
            Log.Out("[IWE] PROFILE_ACCEPTED role="+identity.Role+" game=V"+identity.Version.ToString().Replace(" ","-")+" mod="+mod.VersionString+" modBuild="+BuildIdentity.Id+" sha256="+identity.AssemblyHash+" compatibility="+Decision.Status);
        }
        private static void Decide(string mods)
        {
            Decision=check.Decide(Approval(mods));
            foreach(string line in Decision.Lines())if(line.StartsWith("IWE_COMPATIBILITY_REJECTED",StringComparison.Ordinal))Log.Error("[IWE] "+line);else if(line.StartsWith("IWE_COMPATIBILITY_WARNING",StringComparison.Ordinal))Log.Warning("[IWE] "+line);else GameLog.Info(line);
        }
        /// <summary>An IWE world must never continue with the vanilla generator. A dedicated server that was asked for one ends instead,
        /// before the world is opened. Without an IWE world the original server simply continues without IWE.</summary>
        public static void RefuseWorld(string reason)
        {
            if(!GameManager.IsDedicatedServer||!WorldRequested)return;
            if(!refusing){refusing=true;Log.Error("[IWE] IWE_WORLD_START_REFUSED reason="+FaultLog.Value(reason)+" existingData=unchanged vanillaGeneration=prevented exitCode="+RefusedExitCode);UnityEngine.Application.Quit(RefusedExitCode);}
        }
        /// <summary>Last barrier, raised by the game before it opens the world.</summary>
        public static void WorldStarting()
        {
            if(!GameManager.IsDedicatedServer||!WorldRequested||!refusing&&WorldPrepared&&Current!=null)return;
            RefuseWorld("IWE terrain integration did not finish its start");End();
        }
        [System.Runtime.InteropServices.DllImport("libc",EntryPoint="_exit")] private static extern void EndProcess(int code);
        // Environment.Exit waits inside Unity for the frame that is calling it and never returns. No world is open yet, so nothing is left to be written.
        private static void End()
        {
            if(Environment.OSVersion.Platform==PlatformID.Unix)try{System.Threading.Thread.Sleep(300);EndProcess(RefusedExitCode);}catch(Exception e)when(e is DllNotFoundException||e is EntryPointNotFoundException){/* next line */}
            Environment.Exit(RefusedExitCode);
        }
        /// <summary>Only listed, unambiguous methods whose capability passed the check may be patched.</summary>
        public static void RequirePatchTarget(MethodBase method)
        {
            lock(gate)if(check==null||Decision==null||!check.Accepts(method,Decision))throw new InvalidOperationException("Native patch target not accepted for V"+(identity==null?"unknown":identity.Version.ToString()+" "+identity.Role)+": "+(method==null?"missing":GameSignature.Of(method)));
        }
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
