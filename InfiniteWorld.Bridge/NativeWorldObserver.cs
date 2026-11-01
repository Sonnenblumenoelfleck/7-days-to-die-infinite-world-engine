using System;
using System.Collections.Generic;
using InfiniteWorld.Core;

namespace InfiniteWorld.Bridge
{
    /// <summary>Read-only, sampled observations on the GameUpdate thread. No chunk callbacks are mutated.</summary>
    public sealed class NativeWorldObserver
    {
        private HashSet<ChunkCoordinate> previous = new HashSet<ChunkCoordinate>();
        public void Sample(World world)
        {
            if (world == null || world.ChunkCache == null) return;
            var current = new HashSet<ChunkCoordinate>();
            var cache = world.ChunkCache; var sync = cache.GetSyncRoot();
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
            previous = current;
        }
        public static WorldPosition ChunkOrigin(ChunkCoordinate coordinate)
        { return new WorldPosition(checked(coordinate.X * 16), checked(coordinate.Z * 16)); }
    }
}
