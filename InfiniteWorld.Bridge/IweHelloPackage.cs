using System;
using InfiniteWorld.Protocol;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    /// <summary>Discovered by native NetPackageManager via loaded mod assemblies. No numeric IDs are assigned by IWE.</summary>
    public sealed class IweHelloPackage : NetPackage
    {
        public static Action<CompatibilityIdentity, bool, ClientInfo> Received;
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
        {inbox.Drain((peer,reply,context)=>{var handler=Received;if(handler!=null)handler(peer,reply,(ClientInfo)context);});}
        public static void ClearReceipts(){inbox.Clear();}
        public static CompatibilityIdentity Identity(string worldId)
        {return new CompatibilityIdentity(RuntimeGuard.GameVersion,CompatibilityIdentity.CurrentModVersion,CompatibilityIdentity.CurrentProtocolVersion,generators.Resolve(worldId,"fixture-v1")+"~iwe:"+BuildIdentity.Id,worldId);}
        public static void RequireDiscovery()
        {
            Type discovered;
            if (!NetPackageManager.knownPackageTypes.TryGetValue(typeof(IweHelloPackage).Name,out discovered) || discovered!=typeof(IweHelloPackage))
                throw new InvalidOperationException("Native NetPackageManager did not discover IweHelloPackage; refusing an unverified mapping.");
        }
    }
}
