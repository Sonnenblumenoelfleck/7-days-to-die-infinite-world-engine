using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;

namespace InfiniteWorld.Server
{
    /// <summary>Logical region ownership. Contains no Unity objects or native chunk calls.</summary>
    public sealed class WorldManager : IRegionService, IChunkService
    {
        private sealed class Entry
        {
            public readonly TaskCompletionSource<WorldRegion> Ready = new TaskCompletionSource<WorldRegion>(TaskCreationOptions.RunContinuationsAsynchronously);
            public int References;
            public bool Unloading;
            public WorldRegion Data;
            public bool Generated, Prepared, Dirty;
            public RegionState State = RegionState.Preparing;
        }
        private readonly object gate = new object();
        private readonly Dictionary<RegionCoordinate, Entry> entries = new Dictionary<RegionCoordinate, Entry>();
        private readonly WorldConfiguration config;
        private readonly CoordinateConverter coordinates;
        private readonly IWorldGenerator generator;
        private readonly IWorldPersistenceProvider persistence;
        private readonly IWorldEvents events;
        private readonly IWorldLog log;
        private readonly SemaphoreSlim preparationSlots;
        public WorldManager(WorldConfiguration config, IWorldGenerator generator, IWorldPersistenceProvider persistence, IWorldEvents events, IWorldLog log)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.generator = generator ?? throw new ArgumentNullException("generator");
            this.persistence = persistence ?? throw new ArgumentNullException("persistence");
            this.events = events ?? throw new ArgumentNullException("events");
            this.log = log ?? throw new ArgumentNullException("log");
            coordinates = new CoordinateConverter(config); preparationSlots = new SemaphoreSlim(config.MaxParallelPreparations);
        }
        public RegionCoordinate Identify(WorldPosition position) { return coordinates.ToRegion(position); }
        public ChunkCoordinate IdentifyChunk(WorldPosition position) { return coordinates.ToChunk(position); }
        public int ResidentCount { get { lock (gate) return entries.Count; } }
        public RegionInspection[] Inspect()
        {
            lock(gate)
            {
                var result=new List<RegionInspection>();
                foreach(var pair in entries)
                {var e=pair.Value;result.Add(new RegionInspection(pair.Key,e.State,e.References,e.Generated,e.Prepared,e.Data!=null && !e.Dirty,e.Unloading));}
                return result.ToArray();
            }
        }
        public async Task<RegionLease> AcquireAsync(RegionCoordinate coordinate)
        {
            Entry entry; bool start = false;
            lock (gate)
            {
                if (!entries.TryGetValue(coordinate, out entry))
                {
                    if (entries.Count >= config.MaxResidentRegions) throw new RegionCapacityException("IWE resident region limit reached; unload unused regions first.");
                    entry = new Entry(); entries.Add(coordinate, entry); start = true;
                }
                if (entry.Unloading) throw new RegionCapacityException("Region is being saved and unloaded. Retry after unload.");
                entry.References = checked(entry.References + 1);
                if (entry.Data != null) entry.State = RegionState.Active;
            }
            if (start) StartPreparation(coordinate, entry);
            await entry.Ready.Task.ConfigureAwait(false);
            return new RegionLease(this, coordinate, entry);
        }
        private void StartPreparation(RegionCoordinate coordinate, Entry entry)
        {
            // Task body catches errors and completes the shared promise; no orphaned faulted tasks.
            Task.Run(async () =>
            {
                await preparationSlots.WaitAsync().ConfigureAwait(false);
                try
                {
                    var data = await persistence.LoadAsync(coordinate).ConfigureAwait(false);
                    bool generated = data == null;
                    if (generated) data = await generator.GenerateAsync(coordinate, config.Seed).ConfigureAwait(false);
                    if (data == null || !data.Coordinate.Equals(coordinate) || data.Seed != config.Seed || data.GeneratorVersion != generator.Version)
                        throw new InvalidOperationException("Region generator/seed/coordinate mismatch; refusing incompatible data.");
                    lock (gate) { entry.Generated = true; entry.State = generated ? RegionState.Generated : RegionState.Prepared; }
                    lock (gate) { entry.Prepared = true; entry.State = RegionState.Prepared; }
                    if (generated) await persistence.SaveAsync(data).ConfigureAwait(false);
                    lock (gate) { entry.Data = data; entry.Dirty = false; entry.State = RegionState.Loaded;
                        if (entry.References > 0) entry.State = RegionState.Active; }
                    // Notify outside locks before completing acquisition. Listeners must not block on pending acquisitions.
                    if (generated) Publish(WorldEventKind.RegionGenerated, coordinate);
                    Publish(WorldEventKind.RegionLoaded, coordinate);
                    entry.Ready.SetResult(data);
                }
                catch (Exception ex)
                {
                    lock (gate) { if (entries.ContainsKey(coordinate) && ReferenceEquals(entries[coordinate], entry)) entries.Remove(coordinate); }
                    entry.Ready.TrySetException(ex);
                }
                finally { preparationSlots.Release(); }
            });
        }
        public RegionState GetState(RegionCoordinate coordinate)
        {
            lock (gate) { Entry entry; return entries.TryGetValue(coordinate, out entry) ? entry.State : RegionState.Unloaded; }
        }
        public RegionStatus GetStatus(RegionCoordinate coordinate)
        {
            lock (gate)
            {
                Entry entry;
                if (!entries.TryGetValue(coordinate, out entry)) return new RegionStatus(RegionState.Unloaded, false, false, false, false, false);
                return new RegionStatus(entry.State, entry.Generated, entry.Prepared, entry.Data != null,
                    entry.Data != null && entry.References > 0, entry.Data != null && !entry.Dirty);
            }
        }
        public void UpdatePayload(RegionLease lease, byte[] payload)
        {
            lock (gate)
            {
                if (lease == null || !ReferenceEquals(lease.Owner, this) || lease.IsDisposed) throw new InvalidOperationException("An active region lease from this manager is required.");
                Entry entry = (Entry)lease.Token;
                entry.Data = entry.Data.WithPayload(payload); entry.Dirty = true;
            }
            Publish(WorldEventKind.WorldChanged, lease.Coordinate);
        }
        public async Task<bool> TryUnloadAsync(RegionCoordinate coordinate)
        {
            Entry entry;
            lock (gate)
            {
                if (!entries.TryGetValue(coordinate, out entry)) return true;
                if (entry.References != 0 || entry.Unloading || entry.Data == null) return false;
                entry.Unloading = true;
            }
            try
            {
                // Unchanged data is already stored. It can be released even while the database refuses writes.
                if (entry.Dirty) await persistence.SaveAsync(entry.Data).ConfigureAwait(false);
                lock (gate) { entry.Dirty = false; entry.State = RegionState.Saved; entries.Remove(coordinate); entry.State = RegionState.Unloaded; }
            }
            catch
            {
                lock (gate) { entry.Unloading = false; entry.State = RegionState.Inactive; }
                throw;
            }
            Publish(WorldEventKind.RegionUnloaded, coordinate);
            return true;
        }
        private void Publish(WorldEventKind kind, RegionCoordinate coordinate)
        {
            try { events.Publish(new WorldEvent(kind, coordinate)); }
            catch (Exception ex) { try { log.Error("IWE event publisher failed: " + kind, ex); } catch { } }
        }
        private void Release(Entry entry)
        {
            lock (gate) { entry.References--; if (entry.References == 0) entry.State = RegionState.Inactive; }
        }
        public sealed class RegionLease : IDisposable
        {
            internal readonly WorldManager Owner;
            internal readonly object Token;
            public readonly RegionCoordinate Coordinate;
            private int disposed;
            internal bool IsDisposed { get { return Volatile.Read(ref disposed) != 0; } }
            internal RegionLease(WorldManager owner, RegionCoordinate coordinate, object entry) { Owner = owner; Coordinate = coordinate; Token = entry; }
            public WorldRegion Region
            {
                get
                {
                    lock (Owner.gate) { if (IsDisposed) throw new ObjectDisposedException("RegionLease"); return ((Entry)Token).Data; }
                }
            }
            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) == 0) Owner.Release((Entry)Token);
            }
        }
    }
}
