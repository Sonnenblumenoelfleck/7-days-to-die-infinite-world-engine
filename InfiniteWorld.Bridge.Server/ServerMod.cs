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
        private readonly Dictionary<ClientInfo, DateTime> awaiting = new Dictionary<ClientInfo, DateTime>();
        public void InitMod(Mod mod)
        {
            try
            {
                RuntimeGuard.Verify(mod,true);
                IweHelloPackage.RequireDiscovery(); IweHelloPackage.Received = Receive;
                ModEvents.GameStartDone.RegisterHandler(WorldStarted);
                ModEvents.WorldShuttingDown.RegisterHandler(WorldEnding);
                ModEvents.GameShutdown.RegisterHandler(Shutdown);
                ModEvents.GameUpdate.RegisterHandler(Update);
                ModEvents.PlayerJoinedGame.RegisterHandler(PlayerJoined);
                ModEvents.PlayerDisconnected.RegisterHandler(PlayerLeft);
                enabled = true;
                try{admin=new GameAdmin(mod.Path);ModEvents.UnityUpdate.RegisterHandler(AdminUpdate);}catch(Exception ex){log.Error("ADMIN_BRIDGE_DISABLED; original server continues.",ex);}
                GameLog.Info("MOD_INITIALIZED server lifecycleHandlers=6 coreLoaded=true");
            }
            catch(Exception ex) { log.Error("SERVER_INIT_FAILED; IWE disabled, no native world changes.",ex); }
        }
        private void WorldStarted(ref ModEvents.SGameStartDoneData data)
        {
            if(!enabled)return;
            try
            {
                if(session!=null)throw new InvalidOperationException("Previous world session has not shut down.");
                worldEnding=false;StandaloneWorldIntegration.ServerSessionReady=false;StandaloneWorldIntegration.ServerSessionFailed=false;
                World world=GameManager.Instance.World;
                if(world==null)throw new InvalidOperationException("GameStartDone has no native World.");
                string name=GamePrefs.GetString(EnumGamePrefs.GameWorld)+"/"+GamePrefs.GetString(EnumGamePrefs.GameName);
                string key;using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(name))).Replace("-","").ToLowerInvariant();
                string folder=Path.Combine(GameIO.GetUserGameDataDir(),"IWE",key);Directory.CreateDirectory(folder);
                string database=Path.Combine(folder,"world.sqlite");
                var definition=IweWorldDefinition.FromRoot(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"));
                var config=new WorldConfiguration(definition==null?name:definition.Id,definition==null?world.Seed:definition.Seed,maxResidentRegions:64);
                if(definition!=null)GameLog.Info("IWE_STANDALONE_WORLD id="+definition.Id+" format=1 terrainSeed="+definition.Seed+" nativeSeed="+world.Seed+" size="+definition.Size+" profile="+definition.ProfileFingerprint);
                IWorldGenerator generator=null;if(definition!=null){if(StandaloneWorldIntegration.GeneratorFactory==null)throw new InvalidOperationException("Standalone terrain integration not registered.");generator=StandaloneWorldIntegration.GeneratorFactory(config);}

                identity=IweHelloPackage.Identity(definition==null?key:definition.Id);
                session=new ServerWorldSession(config,()=>new SqliteWorldPersistence(()=>new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=database,Pooling=false}.ToString()),config,generator==null?"fixture-v1":generator.Version),log,GameLog.Info,generator,definition);
                observer=new NativeWorldObserver();nextSample=DateTime.MinValue;
                Vector3i min=default(Vector3i),max=default(Vector3i);bool bounds=world.GetWorldExtent(out min,out max);
                GameLog.Info("WORLD_START name="+name+" seed="+world.Seed+" bounded="+bounds+" min="+min+" max="+max+" database="+database);
                ObserveFailure(session.StartAsync());
                int seconds;string testRoot=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
                if(int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds) && seconds>=10 && seconds<=300)
                {
                    if(string.IsNullOrEmpty(testRoot) || !File.Exists(Path.Combine(testRoot,".iwe-test-environment")) ||
                       !Path.GetFullPath(GameIO.GetUserGameDataDir()).StartsWith(Path.GetFullPath(testRoot)+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                        throw new InvalidOperationException("Automatic test shutdown requires an isolated marked test directory and matching user data path.");
                    testStopAt=DateTime.UtcNow.AddSeconds(seconds);GameLog.Info("TEST_AUTOSHUTDOWN_ARMED seconds="+seconds);
                }
            }
            catch(Exception ex){StandaloneWorldIntegration.ServerSessionFailed=true;StandaloneWorldIntegration.ServerSessionReady=false;log.Error("WORLD_START_FAILED",ex);}
        }
        private async void ObserveFailure(Task operation)
        {try{await operation.ConfigureAwait(false);if(session!=null&&session.NativeRegions!=null&&!worldEnding&&!StandaloneWorldIntegration.ServerSessionFailed)StandaloneWorldIntegration.ServerSessionReady=true;}catch(Exception ex){StandaloneWorldIntegration.ServerSessionFailed=true;StandaloneWorldIntegration.ServerSessionReady=false;log.Error("SESSION_START_FAILED",ex);}}
        private void Update(ref ModEvents.SGameUpdateData data)
        {
            if(!enabled)return;
            try{IweHelloPackage.Pump();}catch(Exception ex){log.Error("HANDSHAKE_DISPATCH_FAILED",ex);}
            DateTime now=DateTime.UtcNow;
            if(now>=testStopAt){testStopAt=DateTime.MaxValue;GameLog.Info("TEST_REQUEST_NATIVE_SHUTDOWN");UnityEngine.Application.Quit();return;}
            if(now<nextSample)return;nextSample=now.AddSeconds(2);
            try
            {
                if(observer!=null)
                {
                    var snapshot=observer.Sample(GameManager.Instance.World);
                    if(snapshot!=null && session!=null)ObserveFailure(session.SubmitNativeSnapshot(snapshot));
                }
                foreach(var pair in new List<KeyValuePair<ClientInfo,DateTime>>(awaiting))
                    if(now>pair.Value){awaiting.Remove(pair.Key);log.Error("HANDSHAKE_TIMEOUT: compatible IWE client required.",new TimeoutException());ConnectionManager.Instance.DisconnectClient(pair.Key,false,false);}
            }
            catch(Exception ex){log.Error("READ_ONLY_OBSERVATION_FAILED",ex);}
        }
        private void AdminUpdate(ref ModEvents.SUnityUpdateData data)
        {if(admin!=null && !worldEnding)try{admin.Pulse(session,observer);}catch(Exception ex){log.Error("ADMIN_CAPTURE_FAILED",ex);}}
        private void PlayerJoined(ref ModEvents.SPlayerJoinedGameData data)
        {
            if(admin!=null)admin.Joined(data.ClientInfo);
            if(!enabled || identity==null)return;
            try{awaiting[data.ClientInfo]=DateTime.UtcNow.AddSeconds(30);data.ClientInfo.SendPackage(NetPackageManager.GetPackage<IweHelloPackage>().Setup(identity,false));}
            catch(Exception ex){log.Error("HANDSHAKE_SEND_FAILED",ex);}
        }
        private void PlayerLeft(ref ModEvents.SPlayerDisconnectedData data)
        {if(admin!=null)admin.Left(data.ClientInfo);if(data.ClientInfo!=null){awaiting.Remove(data.ClientInfo);IweHelloPackage.ForgetValidated(data.ClientInfo);}nextSample=DateTime.MinValue;}
        private void Receive(CompatibilityIdentity peer,bool response,ClientInfo sender)
        {
            if(!enabled || sender==null || identity==null)return;
            try
            {
                if(!response || !awaiting.ContainsKey(sender))throw new InvalidOperationException("Unexpected IWE handshake response.");
                identity.RequireCompatible(peer);awaiting.Remove(sender);IweHelloPackage.MarkValidated(sender);GameLog.Info("HANDSHAKE_ACCEPTED client="+sender.ClientNumber+" mod="+peer.ModVersion);
            }
            catch(Exception ex){awaiting.Remove(sender);log.Error("HANDSHAKE_REJECTED",ex);ConnectionManager.Instance.DisconnectClient(sender,false,false);}
        }
        private void WorldEnding(ref ModEvents.SWorldShuttingDownData data)
        {worldEnding=true;GameLog.Info("WORLD_END");StopSession();if(admin!=null)try{admin.Pulse(null,null,true);}catch(Exception ex){log.Error("ADMIN_FINAL_CAPTURE_FAILED",ex);}}
        private void StopSession()
        {
            worldEnding=true;StandaloneWorldIntegration.ServerSessionReady=false;observer=null;identity=null;awaiting.Clear();IweHelloPackage.ClearReceipts();
            var current=session;if(current==null)return;
            try{current.StopAsync().GetAwaiter().GetResult();session=null;GameLog.Info("WORLD_MANAGER_STOPPED");}
            catch(Exception ex){log.Error("SHUTDOWN_SAVE_FAILED: SQLite closed; inspect persisted IWE data before restart.",ex);}
        }
        private void Shutdown(ref ModEvents.SGameShutdownData data)
        {
            GameLog.Info("SHUTDOWN_BEGIN");StopSession();enabled=false;IweHelloPackage.Received=null;
            // Unregistering from the event currently being enumerated is unsafe; these delegates live until process exit.
            GameLog.Info("SHUTDOWN_COMPLETE sessionClosed="+(session==null));
            if(admin!=null)try{admin.Pulse(null,null,true);admin.Dispose();}catch(Exception ex){log.Error("ADMIN_SHUTDOWN_FAILED",ex);}
        }
    }
}
