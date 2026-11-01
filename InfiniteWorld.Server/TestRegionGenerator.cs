using System;
using System.Threading.Tasks;
using InfiniteWorld.Core;

namespace InfiniteWorld.Server
{
    /// <summary>Stable fixture bytes only, not 7DTD terrain. Explicit little-endian format.</summary>
    public sealed class TestRegionGenerator : IWorldGenerator
    {
        public string Version { get { return "fixture-v1"; } }
        public Task<WorldRegion> GenerateAsync(RegionCoordinate region, long seed)
        {
            var bytes = new byte[32];
            Write(bytes, 0, unchecked((ulong)seed)); Write(bytes, 8, unchecked((ulong)region.X)); Write(bytes, 16, unchecked((ulong)region.Z));
            ulong hash = 14695981039346656037UL;
            unchecked { for (int i = 0; i < 24; i++) hash = (hash ^ bytes[i]) * 1099511628211UL; }
            Write(bytes, 24, hash);
            return Task.FromResult(new WorldRegion(region, seed, Version, bytes));
        }
        private static void Write(byte[] bytes, int offset, ulong value) { for (int i = 0; i < 8; i++) bytes[offset + i] = (byte)(value >> (8 * i)); }
    }
}
