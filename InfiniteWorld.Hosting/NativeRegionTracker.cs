using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Server;

namespace InfiniteWorld.Hosting
{
    public sealed class NativeLinkStatistics
    {
        public readonly int Chunks,Players,Regions,Added,Removed;
        public readonly double ReconcileMilliseconds;
        public NativeLinkStatistics(int chunks,int players,int regions,int added,int removed,double milliseconds)
        {Chunks=chunks;Players=players;Regions=regions;Added=added;Removed=removed;ReconcileMilliseconds=milliseconds;}
    }
    /// <summary>One IWE lease per required region, with distinct native chunk/player interest counts.
    /// This tracks sampled residency; it never requests, generates or unloads native chunks.</summary>
    public sealed class NativeRegionTracker
    {
        private sealed class Link{public WorldManager.RegionLease Lease;public int Chunks,Players;}
        private readonly object gate=new object();
        private readonly WorldManager manager;
        private readonly CoordinateConverter coordinates;
        private readonly int chunksPerRegion;
        private readonly IWorldEvents events;
        private readonly IWorldLog log;
        private readonly Action<string> info;
        private readonly Dictionary<RegionCoordinate,Link> links=new Dictionary<RegionCoordinate,Link>();
        private HashSet<ChunkCoordinate> previousChunks=new HashSet<ChunkCoordinate>();
        private Dictionary<int,RegionCoordinate> previousPlayers=new Dictionary<int,RegionCoordinate>();
        private NativeWorldSnapshot latest;
        private Task worker,shutdown;
        private long lastSequence=long.MinValue;
        private bool stopping;
        private volatile NativeLinkStatistics statistics=new NativeLinkStatistics(0,0,0,0,0,0);
        // Failures of one region neither stop the others nor the world. Capacity is not a fault of the region and is asked again with each sample.
        private readonly WorkLedger<RegionCoordinate> ledger=new WorkLedger<RegionCoordinate>(new RetryPolicy(6,2000,60000,300000,3),512,0);
        public WorkLedger<RegionCoordinate> Ledger{get{return ledger;}}
        private volatile RegionInterest[] interests=new RegionInterest[0];
        public RegionInterest[] InspectInterests(){return (RegionInterest[])interests.Clone();}
        public string BackgroundState{get{lock(gate)return stopping?"stopping":worker!=null && !worker.IsCompleted?"working":"idle";}}
        public NativeLinkStatistics Statistics{get{return statistics;}}
        public NativeRegionTracker(WorldManager manager,WorldConfiguration configuration,IWorldEvents events,IWorldLog log,Action<string> info)
        {
            this.manager=manager??throw new ArgumentNullException("manager");coordinates=new CoordinateConverter(configuration);
            chunksPerRegion=configuration.RegionSize/configuration.ChunkSize;
            this.events=events??throw new ArgumentNullException("events");this.log=log??throw new ArgumentNullException("log");this.info=info??throw new ArgumentNullException("info");
        }
        public RegionCoordinate RegionFor(ChunkCoordinate chunk)
        {return new RegionCoordinate(CoordinateConverter.FloorDivide(chunk.X,chunksPerRegion),CoordinateConverter.FloorDivide(chunk.Z,chunksPerRegion));}
        /// <summary>At most one worker plus the latest pending snapshot. Intermediate snapshots can be coalesced.</summary>
        public Task Submit(NativeWorldSnapshot snapshot)
        {
            if(snapshot==null)throw new ArgumentNullException("snapshot");
            lock(gate)
            {
                if(stopping)throw new InvalidOperationException("Native region tracker is stopping.");
                if(snapshot.Sequence<=lastSequence)throw new ArgumentException("Snapshot sequence must increase.");
                lastSequence=snapshot.Sequence;latest=snapshot;
                if(worker==null || worker.IsCompleted)worker=Task.Run((Func<Task>)Drain);
                return worker;
            }
        }
        private async Task Drain()
        {
            while(true)
            {
                NativeWorldSnapshot snapshot;
                lock(gate){snapshot=latest;latest=null;if(snapshot==null){worker=null;return;}}
                try{await Apply(snapshot).ConfigureAwait(false);}
                catch(Exception ex){log.Error("NATIVE_LINK_FAILED; original chunks unchanged, next sample may retry.",ex);throw;}
            }
        }
        private async Task Apply(NativeWorldSnapshot snapshot)
        {
            var watch=Stopwatch.StartNew();var wanted=new Dictionary<RegionCoordinate,Link>();
            foreach(var chunk in snapshot.Chunks){RegionCoordinate region=RegionFor(chunk);Link interest;if(!wanted.TryGetValue(region,out interest))wanted.Add(region,interest=new Link());interest.Chunks++;}
            var players=new Dictionary<int,RegionCoordinate>();
            foreach(var player in snapshot.Players)
            {
                var region=coordinates.ToRegion(player.Position);players.Add(player.EntityId,region);
                Link interest;if(!wanted.TryGetValue(region,out interest))wanted.Add(region,interest=new Link());interest.Players++;
            }
            // Retire obsolete interests first so ordinary movement can reuse a bounded resident budget.
            Exception first=null;
            foreach(var region in new List<RegionCoordinate>(links.Keys))if(!wanted.ContainsKey(region))
                try{await Release(region).ConfigureAwait(false);}
                // The manager keeps the data of a region it could not save; the link stays and the next sample saves again.
                catch(Exception ex)when(FaultPolicy.Handleable(ex)){first=Failed(region,"release",ex,first);}
            foreach(var pair in wanted)
            {
                Link link;if(!links.TryGetValue(pair.Key,out link))link=new Link();
                if(link.Lease==null)
                {
                    if(!ledger.TryQueue(pair.Key,ServerHealth.ProcessClock()))continue;
                    var prepare=Stopwatch.StartNew();ledger.Begin(pair.Key,ServerHealth.ProcessClock());
                    try{link.Lease=await manager.AcquireAsync(pair.Key).ConfigureAwait(false);}
                    catch(Exception ex)when(FaultPolicy.Handleable(ex)){first=Failed(pair.Key,"acquire",ex,first);continue;}
                    // A link exists only together with its lease.
                    links[pair.Key]=link;ledger.Activate(pair.Key);prepare.Stop();
                    info("NATIVE_REGION_ACQUIRED region="+pair.Key+" chunks="+pair.Value.Chunks+" players="+pair.Value.Players+" logicalPrepareMs="+prepare.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
                }
                link.Chunks=pair.Value.Chunks;link.Players=pair.Value.Players;
            }
            var chunks=new HashSet<ChunkCoordinate>(snapshot.Chunks);int added=0,removed=0;
            foreach(var chunk in chunks)if(!previousChunks.Contains(chunk)){added++;Publish(WorldEventKind.ChunkLoaded,RegionFor(chunk),chunk,null);}
            foreach(var chunk in previousChunks)if(!chunks.Contains(chunk)){removed++;Publish(WorldEventKind.ChunkUnloaded,RegionFor(chunk),chunk,null);}
            foreach(var player in previousPlayers)
            {RegionCoordinate now;if(!players.TryGetValue(player.Key,out now) || !now.Equals(player.Value))Publish(WorldEventKind.PlayerLeftRegion,player.Value,null,player.Key);}
            foreach(var player in players)
            {RegionCoordinate before;if(!previousPlayers.TryGetValue(player.Key,out before) || !before.Equals(player.Value))Publish(WorldEventKind.PlayerEnteredRegion,player.Value,null,player.Key);}
            var rows=new List<RegionInterest>();foreach(var pair in wanted)rows.Add(new RegionInterest(pair.Key,pair.Value.Chunks,pair.Value.Players));interests=rows.ToArray();
            previousChunks=chunks;previousPlayers=players;watch.Stop();
            statistics=new NativeLinkStatistics(chunks.Count,players.Count,links.Count,added,removed,watch.Elapsed.TotalMilliseconds);
            if(first!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
            info("NATIVE_REGION_LINK chunks="+chunks.Count+" players="+players.Count+" regions="+links.Count+" added="+added+" removed="+removed+" reconcileMs="+watch.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
        }
        private Exception Failed(RegionCoordinate region,string step,Exception error,Exception first)
        {
            // A full table is ordinary pressure while players spread out: nothing is wrong with this region.
            if(error is RegionCapacityException)ledger.Release(region);
            else if(step=="acquire")ledger.Fail(region,ServerHealth.ProcessClock(),error.GetType().Name);
            log.Error("NATIVE_LINK_REGION_FAILED step="+step+" region="+region+" state="+ledger.State(region)+"; original chunks unchanged.",error);
            // The gravest error is the one the caller has to see.
            return first==null||FaultPolicy.Classify(error)==FaultScope.Critical&&FaultPolicy.Classify(first)!=FaultScope.Critical?error:first;
        }
        private void Publish(WorldEventKind kind,RegionCoordinate region,ChunkCoordinate? chunk,int? player)
        {
            events.Publish(new WorldEvent(kind,region,chunk,player,true));
            if(player.HasValue)info("REGION_PLAYER_"+(kind==WorldEventKind.PlayerEnteredRegion?"ENTER":"LEAVE")+" entity="+player.Value+" region="+region+" sampled=true");
        }
        private async Task Release(RegionCoordinate region)
        {
            var link=links[region];if(link.Lease!=null){link.Lease.Dispose();link.Lease=null;ledger.Release(region);}
            // False means another owner (e.g. the lifecycle fixture) still holds the region.
            var watch=Stopwatch.StartNew();bool unloaded=await manager.TryUnloadAsync(region).ConfigureAwait(false);watch.Stop();links.Remove(region);
            info("NATIVE_REGION_RELEASED region="+region+" logicalUnloaded="+unloaded+" logicalReleaseMs="+watch.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
        }
        public Task StopAsync()
        {
            lock(gate)
            {
                if(shutdown!=null)return shutdown;stopping=true;var pending=worker;
                return shutdown=Task.Run(async()=>
                {
                    if(pending!=null)try{await pending.ConfigureAwait(false);}catch(Exception ex){log.Error("Native link update failed before shutdown; releasing partial leases.",ex);}
                    var errors=new List<Exception>();
                    foreach(var region in new List<RegionCoordinate>(links.Keys))try{await Release(region).ConfigureAwait(false);}catch(Exception ex){errors.Add(ex);}
                    if(errors.Count!=0)throw new AggregateException("Native region link save failed.",errors);
                    interests=new RegionInterest[0];statistics=new NativeLinkStatistics(0,0,0,0,0,0);info("NATIVE_REGION_LINK_STOPPED");
                });
            }
        }
    }
}
