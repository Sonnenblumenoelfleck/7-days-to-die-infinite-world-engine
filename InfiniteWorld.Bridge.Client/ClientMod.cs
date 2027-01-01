using System;
using System.IO;
using InfiniteWorld.Core;
using InfiniteWorld.Bridge;

namespace InfiniteWorld.Bridge.Client
{
    public sealed class ClientMod : IModApi
    {
        private readonly GameLog log=new GameLog();
        private NativeWorldObserver observer;
        private DateTime nextSample;
        private bool enabled;
        private DateTime testStopAt=DateTime.MaxValue;
        public void InitMod(Mod mod)
        {
            try{if(!RuntimeGuard.FirstStart(typeof(ClientMod),mod))return;RuntimeGuard.Verify(mod,false,typeof(ClientMod).Assembly);Attach();}
            catch(Exception ex){log.Error("CLIENT_INIT_FAILED; IWE disabled.",ex);}
        }
        private void Attach()
        {
#if IWE_NEGATIVE_HANDSHAKE_TEST
            string negativeRoot=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
            if(string.IsNullOrEmpty(negativeRoot) || !File.Exists(Path.Combine(negativeRoot,".iwe-test-environment")) ||
               !Path.GetFullPath(GameIO.GetUserGameDataDir()).StartsWith(Path.GetFullPath(negativeRoot)+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                throw new InvalidOperationException("Negative handshake fixture requires isolated marked test data.");
            GameLog.Info("NEGATIVE_HANDSHAKE_TEST_ENABLED: this fixture intentionally sends an incompatible version.");
#endif
            IweHelloPackage.RequireDiscovery();IweHelloPackage.Received=Receive;
            ModEvents.GameStartDone.RegisterHandler(WorldStarted);
            ModEvents.WorldShuttingDown.RegisterHandler(WorldEnding);
            ModEvents.GameShutdown.RegisterHandler(Shutdown);
            ModEvents.GameUpdate.RegisterHandler(Update);
            ModEvents.UnityUpdate.RegisterHandler(NetworkUpdate);
            int seconds;string root=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");
            if(int.TryParse(Environment.GetEnvironmentVariable("IWE_TEST_SHUTDOWN_SECONDS"),out seconds) && seconds>=10 && seconds<=300 &&
               !string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root,".iwe-test-environment")) &&
               Path.GetFullPath(GameIO.GetUserGameDataDir()).StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.Ordinal))
            {testStopAt=DateTime.UtcNow.AddSeconds(seconds);ModEvents.UnityUpdate.RegisterHandler(TestUpdate);}
            enabled=true;GameLog.Info("MOD_INITIALIZED client renderingUnchanged=true handshake=unconfirmed");
        }
        private void NetworkUpdate(ref ModEvents.SUnityUpdateData data)
        {if(enabled)try{IweHelloPackage.Pump();IweSeasonPackage.Pump();}catch(Exception ex){log.Error("HANDSHAKE_DISPATCH_FAILED",ex);}}
        private void TestUpdate(ref ModEvents.SUnityUpdateData data)
        {if(enabled && DateTime.UtcNow>=testStopAt){testStopAt=DateTime.MaxValue;GameLog.Info("CLIENT_TEST_REQUEST_NATIVE_SHUTDOWN");UnityEngine.Application.Quit();}}
        private void Receive(CompatibilityIdentity peer,bool response,ClientInfo sender)
        {
            if(!enabled)return;
            try
            {
                if(response || sender!=null)throw new InvalidOperationException("Unexpected IWE server announcement.");
                // Server chooses the world identity. The client checks software versions before echoing that identity.
                var local=IweHelloPackage.Identity(peer.WorldId);local.RequireCompatible(peer);
#if IWE_NEGATIVE_HANDSHAKE_TEST
                local=new CompatibilityIdentity(local.GameVersion,"0.0.0-test",local.ProtocolVersion,local.GeneratorVersion,local.WorldId);
                GameLog.Info("NEGATIVE_HANDSHAKE_TEST_REPLY version="+local.ModVersion);
#endif
                ConnectionManager.Instance.SendToServer(NetPackageManager.GetPackage<IweHelloPackage>().Setup(local,true),false);
                IweHelloPackage.MarkValidated(null,peer.WorldId);
                GameLog.Info("HANDSHAKE_SERVER_VALIDATED mod="+peer.ModVersion+" world="+peer.WorldId+" replySent=true");
            }
            catch(Exception ex){log.Error("HANDSHAKE_REJECTED",ex);ConnectionManager.Instance.Disconnect();}
        }
        private void WorldStarted(ref ModEvents.SGameStartDoneData data)
        {if(!enabled)return;observer=new NativeWorldObserver();nextSample=DateTime.MinValue;GameLog.Info("CLIENT_WORLD_START");}
        private void Update(ref ModEvents.SGameUpdateData data)
        {
            if(!enabled || observer==null || DateTime.UtcNow<nextSample)return;nextSample=DateTime.UtcNow.AddSeconds(10);
            try{observer.Sample(GameManager.Instance.World);}catch(Exception ex){log.Error("CLIENT_OBSERVATION_FAILED",ex);}
        }
        private void WorldEnding(ref ModEvents.SWorldShuttingDownData data)
        {observer=null;IweSeasonPackage.Clear();IweFarmPackage.Clear();IweClimatePackage.Clear();SeedOffice.Clear();IweHelloPackage.ClearReceipts();GameLog.Info("CLIENT_WORLD_END");}
        private void Shutdown(ref ModEvents.SGameShutdownData data)
        {observer=null;enabled=false;IweSeasonPackage.Clear();IweFarmPackage.Clear();IweClimatePackage.Clear();SeedOffice.Clear();IweHelloPackage.ClearReceipts();IweHelloPackage.Received=null;GameLog.Info("CLIENT_SHUTDOWN_COMPLETE");}
    }
}
