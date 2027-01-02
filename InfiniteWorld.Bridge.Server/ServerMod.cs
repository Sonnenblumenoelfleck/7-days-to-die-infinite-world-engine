using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Bridge;
using InfiniteWorld.Hosting;
using InfiniteWorld.Persistence;
using Mono.Data.Sqlite;

namespace InfiniteWorld.Bridge.Server
{
    public sealed class ServerMod : IModApi
    {
        private readonly GameLog log = new GameLog();
        private GameAdmin admin;
        private bool worldEnding;
        private ServerWorldSession session;
        private NativeWorldObserver observer;
        private CompatibilityIdentity identity;
        private DateTime nextSample;
        private bool enabled;
        private DateTime testStopAt=DateTime.MaxValue;
        private const int ShutdownLimitMs=60000;
        // The native log prints the structured line; the component keeps the established event name.
        private sealed class HealthLog:IWorldLog{public void Error(string message,Exception error){string text=message??"";int end=text.IndexOfAny(new[]{' ',';',':'});Fault(end<1?text.Length==0?"session":text:text.Substring(0,end),error,text);}}
        private readonly HealthLog sessionLog=new HealthLog();
        private System.Threading.Timer watchdog;private int stallReported;
        private DateTime nextHealth,quitAt=DateTime.MaxValue;private HealthState lastHealth=HealthState.Healthy;
        private readonly Dictionary<ClientInfo, DateTime> awaiting = new Dictionary<ClientInfo, DateTime>();
        public void InitMod(Mod mod)
        {
            try{if(!RuntimeGuard.FirstStart(typeof(ServerMod),mod))return;}
            catch(Exception ex){log.Error("SERVER_INIT_REFUSED",ex);RuntimeGuard.RefuseWorld("IWE is installed twice");return;}
            // The barrier comes before every check, so that a failed check cannot leave the world start unguarded.
            try{Guard();}catch(Exception ex){log.Error("WORLD_BARRIER_FAILED",ex);RuntimeGuard.RefuseWorld("the world start cannot be guarded");}
            // Nothing of the game beyond the guard is named here: on another game version this method must still run to refuse the world.
            try{RuntimeGuard.Verify(mod,true,typeof(ServerMod).Assembly);Attach(mod);}
            catch(Exception ex) { log.Error("SERVER_INIT_FAILED; IWE disabled, no native world changes.",ex);RuntimeGuard.RefuseWorld("server integration did not start"); }
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Guard(){ModEvents.GameStarting.RegisterHandler(WorldOpening);}
        private void Attach(Mod mod)
        {
            IweHelloPackage.RequireDiscovery(); IweHelloPackage.Received = Receive;
            ModEvents.GameStartDone.RegisterHandler(WorldStarted);
            ModEvents.WorldShuttingDown.RegisterHandler(WorldEnding);
            ModEvents.GameShutdown.RegisterHandler(Shutdown);
            ModEvents.GameUpdate.RegisterHandler(Update);
            ModEvents.PlayerJoinedGame.RegisterHandler(PlayerJoined);
            ModEvents.PlayerDisconnected.RegisterHandler(PlayerLeft);
            ModEvents.UnityUpdate.RegisterHandler(Heartbeat);
            var health=new ServerHealth((line,error)=>log.Error(line,error),ServerHealth.ProcessClock);health.BecameCritical+=EnterSafeState;ServerHealth.Install(health);
            watchdog=new System.Threading.Timer(Watch,null,5000,5000);
            enabled = true;
            if(!RuntimeGuard.Enabled(GameCapability.ServerAdministration))GameLog.Info("ADMIN_BRIDGE_DISABLED reason=game-interface-changed");else try{admin=new GameAdmin(mod.Path);ModEvents.UnityUpdate.RegisterHandler(AdminUpdate);}catch(Exception ex){log.Error("ADMIN_BRIDGE_DISABLED; original server continues.",ex);}
            GameLog.Info("MOD_INITIALIZED server lifecycleHandlers=7 coreLoaded=true");
        }
        private static void WorldOpening(ref ModEvents.SGameStartingData data)
        {
            // The barrier must work even where the details below no longer fit the game.
            if(RuntimeGuard.WorldRequested&&RuntimeGuard.Current!=null)try{InspectStore();}catch(Exception ex)when(FaultPolicy.Handleable(ex)){Fault("WORLD_STORE_CHECK_FAILED",ex);RuntimeGuard.RefuseWorld("the world database is damaged or its state cannot be determined; restore the backup, nothing was changed");}
            RuntimeGuard.WorldStarting();
        }
        private static WorldStoreDecision openingStore;
        private static string StoreFolder(out string name,out string key)
        {
            name=GamePrefs.GetString(EnumGamePrefs.GameWorld)+"/"+GamePrefs.GetString(EnumGamePrefs.GameName);
            using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(name))).Replace("-","").ToLowerInvariant();
            return Path.Combine(GameIO.GetUserGameDataDir(),"IWE",key);
        }
        // Before the game opens the world: later its own first chunks would look like an older run.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InspectStore()
        {
            string name,key,folder=StoreFolder(out name,out key),root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");var definition=IweWorldDefinition.FromRoot(root);
            if(definition!=null){string problem=WorldEquipment.StartProblem(root,definition.Id);if(problem!=null){Fault("WORLD_NOT_READY",new InvalidDataException(problem),definition.Id);RuntimeGuard.RefuseWorld(problem);return;}}
            string unreadable=Unreadable(folder);if(unreadable!=null){Fault("WORLD_NOT_READABLE",new InvalidDataException(unreadable),definition==null?name:definition.Id);RuntimeGuard.RefuseWorld(unreadable);return;}
            var traces=new List<KeyValuePair<string,Func<bool>>>();
            if(definition!=null)
            {
                Action<string,string,string> trace=(label,directory,pattern)=>traces.Add(new KeyValuePair<string,Func<bool>>(label,()=>{if(!Directory.Exists(directory))return false;foreach(string file in Directory.EnumerateFiles(directory,pattern,SearchOption.AllDirectories))return true;return false;}));
                trace("saved-chunks",GameIO.GetSaveGameRegionDir(),"*.7rg");trace("registered-places",Path.Combine(root,"userdata/IWE/poi-index-v2"),"*.pois");trace("chunk-revisions",Path.Combine(GameIO.GetUserGameDataDir(),"IWE/StaticLod-v1",definition.Id,"revisions"),"*");
            }
            var decision=WorldStoreGuard.Inspect(folder,definition==null?name:definition.Id,traces);GameLog.Info(decision.Line());
            if(!decision.MayOpen){Fault("WORLD_DATABASE_"+decision.State.ToString().ToUpperInvariant(),new WorldStoreException(decision),decision.World);RuntimeGuard.RefuseWorld(new WorldStoreException(decision).Message);return;}
            if(decision.MayCreate)
            {
                // From here an interrupted first start can be repeated. The order of an operator is used up only once.
                if(decision.Authorized)GameLog.Info("IWE_WORLD_STORE_ORDER_USED world="+FaultLog.Value(decision.World)+" previousState="+decision.State);
                WorldStoreGuard.Begin(decision);decision=WorldStoreGuard.Inspect(folder,decision.World,traces);
            }
            else SqliteWorldPersistence.Verify(()=>new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=decision.Database,Pooling=false,FailIfMissing=true}.ToString()));
            openingStore=decision;
        }
        // A block or kind of data of a newer build must stop the start here. Later the game would already have replaced it, or would hang while it loads its power grid.
        private static string Unreadable(string folder)
        {
            string problem=WorldFeatures.Problem(folder);if(problem!=null)return problem;
            // The game reads its block lists only after this moment, so the names come from the files of the mods that it will read.
            var have=new HashSet<string>(StringComparer.Ordinal);foreach(var mod in ModManager.GetLoadedMods())foreach(string list in new[]{"blocks.xml","items.xml"}){string file=Path.Combine(mod.Path,"Config",list);if(File.Exists(file))foreach(string n in WorldFeatures.Declared(File.ReadAllText(file)))have.Add(n);}
            foreach(bool blocks in new[]{true,false})
            {
                string file=Path.Combine(GameIO.GetSaveGameDir(),blocks?"blockmappings.nim":"itemmappings.nim");if(!File.Exists(file))continue;string[] names;
                try{names=WorldFeatures.Names(File.ReadAllBytes(file));}
                // The game itself decides what to do with a list it cannot read. This check only reports that it had nothing to check.
                catch(InvalidDataException e){Log.Warning("[IWE] IWE_SAVE_NAMES_UNREADABLE file="+FaultLog.Value(file)+" reason="+FaultLog.Value(e.Message));continue;}
                problem=WorldFeatures.Missing(blocks?"blocks":"items",names,have.Contains);if(problem!=null)return problem;GameLog.Info("IWE_SAVE_NAMES_CHECKED kind="+(blocks?"blocks":"items")+" used="+names.Length+" iwe="+names.Count(n=>n.StartsWith("IWE_",StringComparison.Ordinal)));
            }
            return null;
        }
        private static string featureFolder;private DateTime nextFeatures;
        private static void NoteFeatures(){if(featureFolder!=null&&WorldFeatures.Note(featureFolder))GameLog.Info("IWE_FEATURES_NOTED file="+FaultLog.Value(WorldFeatures.FileName));}
        private static void Fault(string component,Exception error,string subject=null){ServerHealth.Current.Report(new FaultContext(component,subject),error);}
        /// <summary>One step of the update. Its failure is reported and does not keep the following steps from running.</summary>
        private static void Step(string component,Action work){try{work();}catch(Exception ex)when(FaultPolicy.Handleable(ex)){Fault(component,ex);}}
        private void Heartbeat(ref ModEvents.SUnityUpdateData data){ServerHealth.Current.Heartbeat();}
        // Runs on a timer thread, because a blocked game thread cannot report itself. Only observes; nothing is stopped from here.
        private void Watch(object state)
        {
            var health=ServerHealth.Current;bool stalled=health.IsReady&&health.HeartbeatAge>ServerHealth.HeartbeatLimitMs;
            if(stalled&&System.Threading.Interlocked.Exchange(ref stallReported,1)==0)Fault("server-update-stalled",new TimeoutException("No server update for "+health.HeartbeatAge+" ms."));
            else if(!stalled&&System.Threading.Interlocked.Exchange(ref stallReported,0)==1)GameLog.Info("SERVER_UPDATE_RESUMED");
        }
        // Consistency is in doubt: players keep their place, no new chunks are requested, IWE writes nothing more.
        // Vanilla saving is not touched. Ending the server is left to the operator unless requested explicitly.
        private void EnterSafeState(string reason)
        {
            StandaloneWorldIntegration.Session.Fail();
            bool quit=Environment.GetEnvironmentVariable("IWE_SHUTDOWN_ON_CRITICAL")=="1";if(quit)quitAt=DateTime.UtcNow.AddSeconds(10);
            GameLog.Info("IWE_SAFE_STATE reason="+FaultLog.Value(reason)+" iweWrites=blocked newChunks=blocked controlledShutdown="+(quit?"in10Seconds":"operator"));
        }
        private void WorldStarted(ref ModEvents.SGameStartDoneData data)
        {
            if(!enabled)return;
            var start=new object();StandaloneWorldIntegration.Session.Starting(start);
            try
            {
                if(session!=null)throw new InvalidOperationException("Previous world session has not shut down.");
                ServerHealth.Current.BeginWorld(null,null,Guid.NewGuid().ToString("N"));quitAt=DateTime.MaxValue;
                worldEnding=false;
                World world=GameManager.Instance.World;
                if(world==null)throw new InvalidOperationException("GameStartDone has no native World.");
                string name,key,folder=StoreFolder(out name,out key);var definition=IweWorldDefinition.FromRoot(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"));
                string worldKey=definition==null?name:definition.Id,database=Path.Combine(folder,WorldStoreGuard.DatabaseName);
                // An IWE world was judged before it was opened. Without that judgement only the files beside the database are asked, which can refuse but not guess.
                var decision=openingStore;openingStore=null;if(decision==null||decision.Folder!=folder||decision.World!=worldKey){decision=WorldStoreGuard.Inspect(folder,worldKey);GameLog.Info(decision.Line());if(definition!=null&&decision.State==WorldStoreState.New)decision.State=WorldStoreState.Unclear;}
                if(!decision.MayOpen){Fault("WORLD_DATABASE_"+decision.State.ToString().ToUpperInvariant(),new WorldStoreException(decision),worldKey);throw new WorldStoreException(decision);}
                Directory.CreateDirectory(folder);
                // The game converts its own saves. The operator should know when that can happen for the first time.
                string history=Path.Combine(folder,"game-versions.log");
                Step("RUNTIME_HISTORY_FAILED",()=>{string before=WorldRuntimeHistory.Note(history,RuntimeGuard.GameVersion,RuntimeGuard.Current.AssemblyHash,BuildIdentity.Id);if(before!=null)Log.Warning("[IWE] IWE_COMPATIBILITY_WARNING component=ChunkAccess state=Changed subject=world-last-run-with-"+FaultLog.Value(before)+" reason=\"back up this world before continuing\"");});
                var config=new WorldConfiguration(worldKey,definition==null?world.Seed:definition.Seed,maxResidentRegions:256);
                if(definition!=null)GameLog.Info("IWE_STANDALONE_WORLD id="+definition.Id+" format=1 terrainSeed="+definition.Seed+" nativeSeed="+world.Seed+" size="+definition.Size+" profile="+definition.ProfileFingerprint);
                IWorldGenerator generator=null;if(definition!=null){if(StandaloneWorldIntegration.GeneratorFactory==null)throw new InvalidOperationException("Standalone terrain integration not registered.");generator=StandaloneWorldIntegration.GeneratorFactory(config);}

                identity=IweHelloPackage.Identity(definition==null?key:definition.Id);
                ServerHealth.Current.Log.World=config.WorldId;ServerHealth.Current.Log.Profile=generator==null?"fixture-v1":generator.Version;
                session=new ServerWorldSession(config,()=>WorldStoreGuard.Open(decision,create=>new SqliteWorldPersistence(()=>new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=database,Pooling=false,FailIfMissing=!create}.ToString()),config,generator==null?"fixture-v1":generator.Version,create),ex=>Fault("WORLD_JOURNAL_FAILED",ex,"next-start")),sessionLog,GameLog.Info,generator,definition);
                observer=new NativeWorldObserver();nextSample=DateTime.MinValue;Step("SEASONS_START_FAILED",()=>SeasonServer.Start(folder,world));Step("WEATHER_START_FAILED",()=>WeatherServer.Start(folder,world));Step("BLOODMOON_START_FAILED",()=>MoonServer.Start(folder,world));featureFolder=folder;nextFeatures=DateTime.MinValue;
                Vector3i min=default(Vector3i),max=default(Vector3i);bool bounds=world.GetWorldExtent(out min,out max);
                GameLog.Info("WORLD_START name="+name+" seed="+world.Seed+" bounded="+bounds+" min="+min+" max="+max+" database="+database);
                ObserveStart(session,start,ServerHealth.Current.Epoch,session.StartAsync());
                int seconds;string testRoot=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
                if(int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds) && seconds>=10 && seconds<=300)
                {
                    if(string.IsNullOrEmpty(testRoot) || !File.Exists(Path.Combine(testRoot,".iwe-test-environment")) ||
                       !Path.GetFullPath(GameIO.GetUserGameDataDir()).StartsWith(Path.GetFullPath(testRoot)+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                        throw new InvalidOperationException("Automatic test shutdown requires an isolated marked test directory and matching user data path.");
                    testStopAt=DateTime.UtcNow.AddSeconds(seconds);GameLog.Info("TEST_AUTOSHUTDOWN_ARMED seconds="+seconds);
                }
            }
            catch(Exception ex)when(FaultPolicy.Handleable(ex)){StandaloneWorldIntegration.Session.Fail();ServerHealth.Current.Report(FaultScope.Critical,new FaultContext("WORLD_START_FAILED"),ex);}
        }
        // Without its own database IWE must not run a world. A result for a world that has ended meanwhile is ignored.
        private async void ObserveStart(ServerWorldSession started,object start,long world,Task operation)
        {
            try
            {
                await operation.ConfigureAwait(false);var regions=started.NativeRegions;if(regions==null||!StandaloneWorldIntegration.Session.TryReady(start))return;
                ServerHealth.Current.Track("regions",regions.Ledger,world);ServerHealth.Current.Gauge("residentRegions",()=>regions.Statistics.Regions,world);ServerHealth.Current.WorldReady(world);
            }
            catch(Exception ex)when(FaultPolicy.Handleable(ex)){if(ReferenceEquals(session,started)&&!worldEnding)ServerHealth.Current.Report(FaultScope.Critical,new FaultContext("SESSION_START_FAILED"),ex);else Fault("SESSION_START_FAILED",ex,"ended-world");}
        }
        // Regions are logical companions of native chunks. The tracker has already reported and scheduled what failed;
        // only a consistency error concerns the world as a whole.
        private async void ObserveSnapshot(ServerWorldSession source,Task operation)
        {
            try{await operation.ConfigureAwait(false);}
            catch(Exception ex)when(FaultPolicy.Handleable(ex)){if(FaultPolicy.Classify(ex)==FaultScope.Critical&&ReferenceEquals(session,source)&&!worldEnding)ServerHealth.Current.Report(FaultScope.Critical,new FaultContext("NATIVE_LINK_FAILED"),ex);}
        }
        private void Update(ref ModEvents.SGameUpdateData data)
        {
            if(!enabled)return;
            Step("HANDSHAKE_DISPATCH_FAILED",IweHelloPackage.Pump);
            if(!worldEnding){Step("SEASONS_UPDATE_FAILED",()=>SeasonServer.Update(GameManager.Instance.World));Step("WEATHER_UPDATE_FAILED",()=>WeatherServer.Update(GameManager.Instance.World));Step("BLOODMOON_UPDATE_FAILED",()=>MoonServer.Update(GameManager.Instance.World));}
            DateTime now=DateTime.UtcNow;
            if(now>=testStopAt){testStopAt=DateTime.MaxValue;GameLog.Info("TEST_REQUEST_NATIVE_SHUTDOWN");UnityEngine.Application.Quit();return;}
            if(now>=quitAt){quitAt=DateTime.MaxValue;GameLog.Info("IWE_CONTROLLED_SHUTDOWN reason="+FaultLog.Value(ServerHealth.Current.CriticalReason));UnityEngine.Application.Quit();return;}
            if(now<nextSample)return;nextSample=now.AddSeconds(2);if(now>=nextFeatures){nextFeatures=now.AddSeconds(30);Step("FEATURES_NOT_NOTED",NoteFeatures);}
            foreach(var pair in new List<KeyValuePair<ClientInfo,DateTime>>(awaiting))if(now>pair.Value)
            {awaiting.Remove(pair.Key);var client=pair.Key;log.Error("HANDSHAKE_TIMEOUT: compatible IWE client required.",new TimeoutException());Step("HANDSHAKE_DISCONNECT_FAILED",()=>ConnectionManager.Instance.DisconnectClient(client,false,false));}
            Step("READ_ONLY_OBSERVATION_FAILED",()=>
            {
                if(observer==null)return;var snapshot=observer.Sample(GameManager.Instance.World);var current=session;
                if(snapshot!=null && current!=null)ObserveSnapshot(current,current.SubmitNativeSnapshot(snapshot));
            });
            Step("HEALTH_REPORT_FAILED",()=>
            {
                var report=ServerHealth.Current.Inspect();if(report.State==lastHealth&&now<nextHealth)return;
                lastHealth=report.State;nextHealth=now.AddSeconds(15);GameLog.Info(report.Line());
            });
        }
        private void AdminUpdate(ref ModEvents.SUnityUpdateData data)
        {if(admin!=null && !worldEnding)try{admin.Pulse(session,observer);}catch(Exception ex)when(FaultPolicy.Handleable(ex)){Fault("ADMIN_CAPTURE_FAILED",ex);}}
        private void PlayerJoined(ref ModEvents.SPlayerJoinedGameData data)
        {
            var client=data.ClientInfo;if(client==null)return;
            if(admin!=null)Step("ADMIN_JOIN_FAILED",()=>admin.Joined(client));
            if(!enabled || identity==null)return;
            // A hello that could not be sent is not repeated: the client is disconnected by the handshake time limit.
            awaiting[client]=DateTime.UtcNow.AddSeconds(30);
            Step("HANDSHAKE_SEND_FAILED",()=>client.SendPackage(NetPackageManager.GetPackage<IweHelloPackage>().Setup(identity,false)));
        }
        private void PlayerLeft(ref ModEvents.SPlayerDisconnectedData data)
        {var client=data.ClientInfo;if(client!=null){awaiting.Remove(client);IweHelloPackage.ForgetValidated(client);PeerFaults.Forget(client);if(admin!=null)Step("ADMIN_LEAVE_FAILED",()=>admin.Left(client));}nextSample=DateTime.MinValue;}
        private void Receive(CompatibilityIdentity peer,bool response,ClientInfo sender)
        {
            if(!enabled || sender==null || identity==null)return;
            try
            {
                if(!response || !awaiting.ContainsKey(sender))throw new InvalidOperationException("Unexpected IWE handshake response.");
                identity.RequireCompatible(peer);awaiting.Remove(sender);IweHelloPackage.MarkValidated(sender);Step("SEASONS_JOIN_FAILED",()=>SeasonServer.Joined(sender));Step("SEEDS_JOIN_FAILED",()=>SeedOffice.Joined(sender));GameLog.Info("HANDSHAKE_ACCEPTED client="+sender.ClientNumber+" mod="+peer.ModVersion+" peerBuild="+WorldContract.Build(peer.GeneratorVersion)+" contract="+WorldContract.Current);
            }
            catch(Exception ex){awaiting.Remove(sender);log.Error("HANDSHAKE_REJECTED",ex);ConnectionManager.Instance.DisconnectClient(sender,false,false);}
        }
        private void WorldEnding(ref ModEvents.SWorldShuttingDownData data)
        {worldEnding=true;GameLog.Info("WORLD_END");StopSession();if(admin!=null)try{admin.Pulse(null,null,true);}catch(Exception ex){log.Error("ADMIN_FINAL_CAPTURE_FAILED",ex);}}
        private void StopSession()
        {
            worldEnding=true;Step("WEATHER_STOP_FAILED",WeatherServer.Stop);Step("SEASONS_STOP_FAILED",SeasonServer.Stop);Step("BLOODMOON_STOP_FAILED",MoonServer.Stop);Step("FEATURES_NOT_NOTED",NoteFeatures);featureFolder=null;SeedOffice.Clear();StandaloneWorldIntegration.Session.Stop();observer=null;identity=null;awaiting.Clear();IweHelloPackage.ClearReceipts();
            var current=session;if(current==null){ServerHealth.Current.EndWorld();return;}
            var stop=current.StopAsync();
            try
            {
                // Bounded, so a stuck disk cannot keep the native server from saving and leaving. An unfinished transaction is rolled back by SQLite.
                if(!stop.Wait(ShutdownLimitMs))throw new TimeoutException("IWE session did not stop within "+ShutdownLimitMs+" ms; its run is not marked as committed.");
                session=null;GameLog.Info("WORLD_MANAGER_STOPPED");
            }
            catch(Exception ex)when(FaultPolicy.Handleable(ex))
            {
                // The provider is closed once the task has ended. The next start opens and checks the database again; only a still running stop blocks it.
                if(stop.IsCompleted)session=null;
                Fault("SHUTDOWN_SAVE_FAILED",ex,"run-not-committed");
            }
            ServerHealth.Current.EndWorld();
        }
        private void Shutdown(ref ModEvents.SGameShutdownData data)
        {
            GameLog.Info("SHUTDOWN_BEGIN");StopSession();if(watchdog!=null){watchdog.Dispose();watchdog=null;}enabled=false;IweHelloPackage.Received=null;
            // Unregistering from the event currently being enumerated is unsafe; these delegates live until process exit.
            GameLog.Info("SHUTDOWN_COMPLETE sessionClosed="+(session==null));
            if(admin!=null)try{admin.Pulse(null,null,true);admin.Dispose();}catch(Exception ex){log.Error("ADMIN_SHUTDOWN_FAILED",ex);}
        }
    }
}
