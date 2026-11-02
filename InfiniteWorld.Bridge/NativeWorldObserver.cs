using System;
using System.Collections.Generic;
using System.Diagnostics;
using InfiniteWorld.Protocol;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    /// <summary>Read-only, sampled observations on the GameUpdate thread. No chunk callbacks are mutated.</summary>
    public sealed class NativeWorldObserver
    {
        public NativeWorldSnapshot LastSnapshot{get;private set;}
        public System.DateTime LastCaptureUtc{get;private set;}
        public int LastAdded{get;private set;}
        public int LastRemoved{get;private set;}
        private HashSet<ChunkCoordinate> previous = new HashSet<ChunkCoordinate>();
        public NativeWorldSnapshot Sample(World world)
        {
            if (world == null || world.ChunkCache == null) return null;
            var watch=Stopwatch.StartNew();
            var current = new HashSet<ChunkCoordinate>();
            var cache = world.ChunkCache; var sync = cache.GetSyncRoot();
            var scan=Stopwatch.StartNew();
            sync.EnterReadLock();
            try
            {
                foreach(var chunk in cache.GetChunkArray())
                {
                    if (current.Count >= 100000) throw new InvalidOperationException("Native observation limit exceeded.");
                    current.Add(new ChunkCoordinate(chunk.X, chunk.Z));
                }
            }
            finally { sync.ExitReadLock(); }
            scan.Stop();
            int added=0, removed=0;
            foreach(var c in current) if (!previous.Contains(c)) added++;
            foreach(var c in previous) if (!current.Contains(c)) removed++;
            GameLog.Info("NATIVE_SNAPSHOT chunks=" + current.Count + " observedAdded=" + added + " observedRemoved=" + removed + " players=" + world.Players.Count);
            // Entity block positions are native logical coordinates; do not add Origin.OriginPos again.
            for(int i=0; i<Math.Min(world.Players.list.Count, 8); i++)
            {
                var p = world.Players.list[i].GetBlockPosition();
                var global = new WorldPosition(p.x,p.z);
                GameLog.Info("PLAYER_BLOCK globalXZ=" + global + " nativeY=" + p.y);
            }
            var people=new List<NativePlayerSample>();
            foreach(var player in world.Players.list)
            {var block=player.GetBlockPosition();people.Add(new NativePlayerSample(player.entityId,new WorldPosition(block.x,block.z)));}
            var snapshot=new NativeWorldSnapshot(Stopwatch.GetTimestamp(),current,people);
            watch.Stop();
            GameLog.Info("NATIVE_SAMPLE_METRIC captureMs="+watch.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" nativeScanMs="+scan.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" chunkCount="+current.Count+" sampled=true");
            LastSnapshot=snapshot;LastCaptureUtc=System.DateTime.UtcNow;LastAdded=added;LastRemoved=removed;
            previous = current;
            return snapshot;
        }
        public static WorldPosition ChunkOrigin(ChunkCoordinate coordinate)
        { return NativeCoordinateCodec.ChunkOrigin(coordinate); }
    }
}
