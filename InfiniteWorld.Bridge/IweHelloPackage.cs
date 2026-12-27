using System;
using InfiniteWorld.Protocol;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    /// <summary>Discovered by native NetPackageManager via loaded mod assemblies. No numeric IDs are assigned by IWE.</summary>
    public sealed class IweHelloPackage : NetPackage
    {
        public static Action<CompatibilityIdentity, bool, ClientInfo> Received;
        private static readonly object validationGate=new object();private static readonly System.Collections.Generic.HashSet<ClientInfo> validated=new System.Collections.Generic.HashSet<ClientInfo>();private static readonly System.Collections.Generic.Dictionary<ClientInfo,Guid> epochs=new System.Collections.Generic.Dictionary<ClientInfo,Guid>();private static bool serverValidated;public static string ValidatedServerWorld{get;private set;}
        public static void MarkValidated(ClientInfo client,string world=null){lock(validationGate){if(client==null){serverValidated=true;ValidatedServerWorld=world;}else{validated.Add(client);epochs[client]=Guid.NewGuid();}}}
        public static Guid ValidationEpoch(ClientInfo client){lock(validationGate){Guid epoch;return client!=null&&epochs.TryGetValue(client,out epoch)?epoch:Guid.Empty;}}
        public static bool IsValidated(ClientInfo client){lock(validationGate)return client==null?serverValidated:validated.Contains(client);}
        public static void ForgetValidated(ClientInfo client){lock(validationGate){if(client==null){serverValidated=false;ValidatedServerWorld=null;}else{validated.Remove(client);epochs.Remove(client);}}if(client==null)return;inbox.Forget(client);IwePlayablePackage.Forget(client);IweStaticBlocksPackage.Forget(client);}
        private static readonly GeneratorIdentityRegistry generators=new GeneratorIdentityRegistry();
        public static void RegisterGeneratorIdentity(string world,string version){generators.RegisterWorld(world,version);}
        private static readonly HandshakeInbox inbox=new HandshakeInbox();
        private CompatibilityIdentity identity;
        private bool response;
        public IweHelloPackage Setup(CompatibilityIdentity value, bool isResponse)
        { identity = value; response = isResponse; return this; }
        public override void read(PooledBinaryReader reader)
        {
            identity = HandshakeCodec.Read(reader,out response);
        }
        public override void write(PooledBinaryWriter writer)
        {
            base.write(writer); HandshakeCodec.Write(writer,identity,response);
        }
        public override void ProcessPackage(World world, GameManager callbacks)
        {
            if(Received!=null && !inbox.Enqueue(identity,response,Sender)) Log.Warning("[IWE] Handshake inbox full; dropping message.");
        }
        public static void Pump()
        {inbox.Drain((peer,reply,context)=>{var handler=Received;var sender=(ClientInfo)context;if(handler!=null)PeerFaults.Guard("handshake-message",sender,()=>handler(peer,reply,sender));});}
        public static void ClearReceipts(){inbox.Clear();PeerFaults.Clear();lock(validationGate){validated.Clear();epochs.Clear();serverValidated=false;ValidatedServerWorld=null;}}
        public static CompatibilityIdentity Identity(string worldId)
        {return new CompatibilityIdentity(RuntimeGuard.GameVersion,CompatibilityIdentity.CurrentModVersion,CompatibilityIdentity.CurrentProtocolVersion,WorldContract.Compose(Environment.GetEnvironmentVariable("IWE_NATIVE_TERRAIN")=="coherent-v2"?generators.ResolveRequired(worldId):generators.Resolve(worldId,"fixture-v1")),worldId);}
        public static void RequireDiscovery()
        {
            Type discovered;
            if (!NetPackageManager.knownPackageTypes.TryGetValue(typeof(IweHelloPackage).Name,out discovered) || discovered!=typeof(IweHelloPackage))
                throw new InvalidOperationException("Native NetPackageManager did not discover IweHelloPackage; refusing an unverified mapping.");
        }
    }
}
