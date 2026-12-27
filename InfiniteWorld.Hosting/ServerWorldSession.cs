using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Server;

namespace InfiniteWorld.Hosting
{
    /// <summary>Owns only the two private lifecycle fixtures. Never reads or writes native chunk data.</summary>
    public sealed class ServerWorldSession
    {
        private readonly object gate = new object();
        private readonly WorldConfiguration configuration;
        private readonly Func<IWorldPersistenceProvider> openStore;
        private readonly IWorldLog log;
        private readonly IWorldGenerator generator;private readonly IweWorldDefinition definition;
        private readonly Action<string> info;
        private readonly List<WorldManager.RegionLease> leases = new List<WorldManager.RegionLease>();
        private IWorldPersistenceProvider store;
        private Task startup, shutdown;private bool started;
        private volatile NativeRegionTracker nativeRegions;
        public int RegionSize{get{return configuration.RegionSize;}}
        public int ChunkSize{get{return configuration.ChunkSize;}}
        public NativeRegionTracker NativeRegions{get{return nativeRegions;}}
        public IWorldEvents Events { get; private set; }
        public WorldManager Manager { get; private set; }
        public long CommittedRunAtStart { get; private set; }
        public long CurrentRun { get; private set; }
        public ServerWorldSession(WorldConfiguration configuration, Func<IWorldPersistenceProvider> openStore, IWorldLog log, Action<string> info, IWorldGenerator generator=null, IweWorldDefinition definition=null)
        {
            this.generator=generator;this.definition=definition;
            this.configuration = configuration ?? throw new ArgumentNullException("configuration");
            this.openStore = openStore ?? throw new ArgumentNullException("openStore");
            this.log = log ?? throw new ArgumentNullException("log");
            this.info = info ?? throw new ArgumentNullException("info");
        }
        public Task StartAsync()
        {
            lock (gate)
            {
                if (shutdown != null) throw new InvalidOperationException("Session is stopping; create a new session for a new world.");
                return startup ?? (startup = Task.Run((Func<Task>)Start));
            }
        }
        private async Task Start()
        {
            store = openStore();
            Events = new WorldEvents(log);
            Manager = new WorldManager(configuration, generator??new TestRegionGenerator(), store, Events, log);
            info("WORLD_MANAGER_INITIALIZED world=" + configuration.WorldId + " seed=" + configuration.Seed);
            if(definition!=null){var metadata=store as IWorldMetadataPersistence;if(metadata==null)throw new InvalidOperationException("Standalone metadata persistence missing.");CommittedRunAtStart=metadata.ReadCommittedRun(definition);CurrentRun=checked(CommittedRunAtStart+1);}
            else {
            foreach (var coordinate in new[] { new RegionCoordinate(0, 0), new RegionCoordinate(1, 0) })
                leases.Add(await Manager.AcquireAsync(coordinate).ConfigureAwait(false));
            var payload = leases[0].Region.GetPayload();
            const string prefix = "IWE_SESSION_V1:";
            string previous = Encoding.UTF8.GetString(payload);
            if (previous.StartsWith(prefix, StringComparison.Ordinal))
            {
                long count;
                if (!long.TryParse(previous.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1)
                    throw new InvalidOperationException("Invalid persisted IWE lifecycle marker.");
                CommittedRunAtStart = count;
            }
            else if (payload.Length != 32) throw new InvalidOperationException("Unrecognized IWE lifecycle fixture payload.");
            CurrentRun = checked(CommittedRunAtStart + 1);
            Manager.UpdatePayload(leases[0], Encoding.UTF8.GetBytes(prefix + CurrentRun.ToString(CultureInfo.InvariantCulture)));
            }
            nativeRegions = new NativeRegionTracker(Manager,configuration,Events,log,info);
            started = true;
            info("SESSION_READY restoredRun=" + CommittedRunAtStart + " currentRun=" + CurrentRun + " regions="+Manager.ResidentCount+" nativeChunksUntouched=true");
        }
        public Task SubmitNativeSnapshot(NativeWorldSnapshot snapshot)
        {
            lock(gate)
            {
                if(shutdown!=null || nativeRegions==null)return Task.FromResult(0);
                return nativeRegions.Submit(snapshot);
            }
        }
        public Task StopAsync()
        {
            lock (gate) return shutdown ?? (shutdown = Task.Run((Func<Task>)Stop));
        }
        private async Task Stop()
        {
            Task pending; lock (gate) pending = startup;
            if (pending != null)
            {
                try { await pending.ConfigureAwait(false); }
                catch (Exception ex) { log.Error("IWE session initialization failed; draining owned resources.", ex); }
            }
            Exception nativeError=null;
            if(nativeRegions!=null)try{await nativeRegions.StopAsync().ConfigureAwait(false);}catch(Exception ex){nativeError=ex;}
            foreach (var lease in leases) lease.Dispose();
            // Dispose provider only after all saves have settled. A failed save remains an explicit failure.
            try
            {
                if (Manager != null && definition==null)
                    foreach (var coordinate in new[] { new RegionCoordinate(0, 0), new RegionCoordinate(1, 0) })
                        if (!await Manager.TryUnloadAsync(coordinate).ConfigureAwait(false)) throw new InvalidOperationException("IWE shutdown found an unexpected active region owner.");
                if(nativeError!=null)throw new InvalidOperationException("Native region links could not all be persisted.",nativeError);
                // A run that never began is not counted. Its cause has been reported by the start itself.
                if(!started){info("SESSION_CLOSED committed=false reason=start-incomplete");return;}
                if(definition!=null)((IWorldMetadataPersistence)store).CommitRun(CommittedRunAtStart,CurrentRun);
                info("SESSION_SAVED committedRun=" + CurrentRun + " residentRegions=" + (Manager == null ? 0 : Manager.ResidentCount));
            }
            finally { var disposable = store as IDisposable; if (disposable != null) disposable.Dispose(); }
        }
    }
}
