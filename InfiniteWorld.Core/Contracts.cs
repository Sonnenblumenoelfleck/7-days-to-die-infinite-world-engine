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
            if (peer == null || GameVersion != TargetGameVersion || peer.GameVersion != TargetGameVersion ||
                string.IsNullOrWhiteSpace(ModVersion) || string.IsNullOrWhiteSpace(GeneratorVersion) || string.IsNullOrWhiteSpace(WorldId) ||
                ModVersion != CurrentModVersion || ProtocolVersion != CurrentProtocolVersion ||
                peer.ModVersion != ModVersion || peer.ProtocolVersion != ProtocolVersion || peer.GeneratorVersion != GeneratorVersion || peer.WorldId != WorldId)
                throw new InvalidOperationException("IWE compatibility rejected: expected game V3.4.0, matching IWE, protocol, generator and world identity.");
        }
    }
}
