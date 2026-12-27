using System;
using System.Threading.Tasks;

namespace InfiniteWorld.Core
{
    public enum RegionState { Preparing, Generated, Prepared, Loaded, Active, Inactive, Saved, Unloaded }
    public sealed class RegionStatus
    {
        public readonly RegionState State;
        public readonly bool Generated, Prepared, Loaded, Active, Saved;
        public RegionStatus(RegionState state, bool generated, bool prepared, bool loaded, bool active, bool saved)
        { State = state; Generated = generated; Prepared = prepared; Loaded = loaded; Active = active; Saved = saved; }
    }
    public enum WorldEventKind { RegionGenerated, RegionLoaded, RegionUnloaded, ChunkLoaded, ChunkUnloaded, WorldChanged, PlayerEnteredRegion, PlayerLeftRegion }
    public sealed class WorldEvent
    {
        public readonly WorldEventKind Kind;
        public readonly RegionCoordinate Coordinate;
        public readonly ChunkCoordinate? Chunk;
        public readonly int? PlayerEntityId;
        public readonly bool Sampled;
        public WorldEvent(WorldEventKind kind, RegionCoordinate coordinate) : this(kind, coordinate, null, null, false) { }
        public WorldEvent(WorldEventKind kind, RegionCoordinate coordinate, ChunkCoordinate? chunk, int? playerEntityId, bool sampled)
        { Kind=kind; Coordinate=coordinate; Chunk=chunk; PlayerEntityId=playerEntityId; Sampled=sampled; }
    }
    public interface IWorldLog { void Error(string message, Exception error); }
    public interface IWorldEventListener { void OnWorldEvent(WorldEvent message); }
    public interface IWorldEvents { IDisposable Subscribe(IWorldEventListener listener); void Publish(WorldEvent message); }
    public interface IWorldService { }
    public interface IRegionService : IWorldService { RegionCoordinate Identify(WorldPosition position); }
    public interface IChunkService : IWorldService { ChunkCoordinate IdentifyChunk(WorldPosition position); }
    public interface IWorldServices { IWorldEvents Events { get; } IRegionService Regions { get; } }
    public interface IWorldModule
    {
        string ModuleId { get; }
        void Initialize(IWorldServices services);
        void OnWorldLoaded();
        void OnWorldUnloaded();
        void Shutdown();
    }
    // Contracts for future extension hosts; no game integration is implied.
    public interface IWorldModuleRegistry { void Register(IWorldModule module); }
    public interface IStreamingExtension { int Priority(RegionCoordinate region, WorldPosition observer); }
    public sealed class WorldRegion
    {
        public const int MaxPayloadBytes = 1024 * 1024;
        public readonly RegionCoordinate Coordinate;
        public readonly long Seed;
        public readonly string GeneratorVersion;
        private readonly byte[] payload;
        public WorldRegion(RegionCoordinate coordinate, long seed, string generatorVersion, byte[] payload)
        {
            if (string.IsNullOrWhiteSpace(generatorVersion)) throw new ArgumentException("Generator version required.");
            if (payload == null || payload.Length > MaxPayloadBytes) throw new ArgumentException("Invalid region payload.");
            Coordinate = coordinate; Seed = seed; GeneratorVersion = generatorVersion; this.payload = (byte[])payload.Clone();
        }
        public byte[] GetPayload() { return (byte[])payload.Clone(); }
        public WorldRegion WithPayload(byte[] value) { return new WorldRegion(Coordinate, Seed, GeneratorVersion, value); }
    }
    public interface IWorldGenerator
    {
        string Version { get; }
        Task<WorldRegion> GenerateAsync(RegionCoordinate region, long seed);
    }
    public interface IWorldPersistenceProvider
    {
        Task<WorldRegion> LoadAsync(RegionCoordinate region);
        Task SaveAsync(WorldRegion region);
    }
    /// <summary>What two IWE builds must have in common, sent inside the generator identity: the world with its generator, the packet formats
    /// and the world rules both roles apply. The build itself is only named for diagnosis, so builds that differ
    /// elsewhere, for example in the dashboard, can play together. Without a known contract everything must be equal.</summary>
    public static class WorldContract
    {
        private const string Mark="~c:",BuildMark="~b:";public const int MaximumLength=128;
        public static string Current{get{return BuildIdentity.NetworkContractId.Substring(0,12)+BuildIdentity.WorldRulesId.Substring(0,12);}}
        public static string Compose(string generator){return Compose(generator,Current,BuildIdentity.Id);}
        public static string Compose(string generator,string contract,string build)
        {
            if(string.IsNullOrWhiteSpace(generator)||generator.IndexOf('~')>=0||contract==null||contract.Length!=24)throw new ArgumentException("Generator identity and contract required.");
            string text=generator+Mark+contract,named=text+BuildMark+build.Substring(0,Math.Min(12,build.Length));return named.Length<=MaximumLength?named:text;
        }
        private static string Required(string text){int at=text.IndexOf(BuildMark,StringComparison.Ordinal);return text.IndexOf(Mark,StringComparison.Ordinal)<0||at<0?text:text.Substring(0,at);}
        /// <summary>First characters of the peer build, or "unknown".</summary>
        public static string Build(string text){int at=text==null?-1:text.IndexOf(BuildMark,StringComparison.Ordinal);return at<0?"unknown":text.Substring(at+BuildMark.Length);}
        public static void Require(string own,string peer)
        {
            if(string.IsNullOrWhiteSpace(own)||string.IsNullOrWhiteSpace(peer))throw new InvalidOperationException("IWE compatibility rejected: generator identity missing.");
            string a=Required(own),b=Required(peer);if(a==b)return;int x=a.IndexOf(Mark,StringComparison.Ordinal),y=b.IndexOf(Mark,StringComparison.Ordinal);
            string part=x<0||y<0||a.Substring(0,x)!=b.Substring(0,y)?"generator profile or generator implementation":a.Length!=b.Length||a.Substring(x+Mark.Length,12)!=b.Substring(y+Mark.Length,Math.Min(12,b.Length-y-Mark.Length))?"network format":"world rules";
            throw new InvalidOperationException("IWE compatibility rejected: "+part+" differs (IWE builds "+Build(own)+" and "+Build(peer)+").");
        }
    }
    /// <summary>Shared contract only. No network transport or authenticated peer identity yet.</summary>
    public sealed class CompatibilityIdentity
    {
        public const string TargetGameVersion = "3.4.0";
        public const string CurrentModVersion = "0.1.0";
        public const int CurrentProtocolVersion = 1;
        public readonly string GameVersion, ModVersion, GeneratorVersion, WorldId;
        public readonly int ProtocolVersion;
        public CompatibilityIdentity(string gameVersion, string modVersion, int protocolVersion, string generatorVersion, string worldId)
        {
            GameVersion = gameVersion; ModVersion = modVersion; ProtocolVersion = protocolVersion; GeneratorVersion = generatorVersion; WorldId = worldId;
        }
        public void RequireCompatible(CompatibilityIdentity peer)
        {
            if(peer==null)throw new InvalidOperationException("IWE compatibility rejected: missing peer identity.");
            // Which game builds IWE runs on is decided locally at start. Between peers both sides must run the same one: IWE cannot translate
            // the native protocol of different builds.
            if(string.IsNullOrWhiteSpace(GameVersion) || peer.GameVersion!=GameVersion)
                throw new InvalidOperationException("IWE compatibility rejected: game build expected "+GameVersion+", received "+peer.GameVersion+".");
            if(ModVersion!=CurrentModVersion || peer.ModVersion!=ModVersion)
                throw new InvalidOperationException("IWE compatibility rejected: mod version differs.");
            if(ProtocolVersion!=CurrentProtocolVersion || peer.ProtocolVersion!=ProtocolVersion)
                throw new InvalidOperationException("IWE compatibility rejected: protocol differs.");
            WorldContract.Require(GeneratorVersion,peer.GeneratorVersion);
            if(string.IsNullOrWhiteSpace(WorldId) || peer.WorldId!=WorldId)
                throw new InvalidOperationException("IWE compatibility rejected: world identity differs.");
        }
    }
}
