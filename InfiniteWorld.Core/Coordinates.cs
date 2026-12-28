using System;

namespace InfiniteWorld.Core
{
    public struct WorldPosition : IEquatable<WorldPosition>
    {
        public readonly long X, Z;
        public WorldPosition(long x, long z) { X = x; Z = z; }
        public bool Equals(WorldPosition other) { return X == other.X && Z == other.Z; }
        public override bool Equals(object obj) { return obj is WorldPosition && Equals((WorldPosition)obj); }
        public override int GetHashCode() { unchecked { return X.GetHashCode() * 397 ^ Z.GetHashCode(); } }
        public override string ToString() { return X + "," + Z; }
    }
    public struct RegionCoordinate : IEquatable<RegionCoordinate>
    {
        public readonly long X, Z;
        public RegionCoordinate(long x, long z) { X = x; Z = z; }
        public bool Equals(RegionCoordinate other) { return X == other.X && Z == other.Z; }
        public override bool Equals(object obj) { return obj is RegionCoordinate && Equals((RegionCoordinate)obj); }
        public override int GetHashCode() { unchecked { return X.GetHashCode() * 397 ^ Z.GetHashCode(); } }
        public override string ToString() { return X + "," + Z; }
    }
    public struct ChunkCoordinate : IEquatable<ChunkCoordinate>
    {
        public readonly long X, Z;
        public ChunkCoordinate(long x, long z) { X = x; Z = z; }
        public bool Equals(ChunkCoordinate other) { return X == other.X && Z == other.Z; }
        public override bool Equals(object obj) { return obj is ChunkCoordinate && Equals((ChunkCoordinate)obj); }
        public override int GetHashCode() { unchecked { return X.GetHashCode() * 397 ^ Z.GetHashCode(); } }
    }
    /// <summary>Horizontal Unity-space projection; never an absolute global position.</summary>
    public struct LocalWorldPosition
    {
        public readonly float X, Z;
        public LocalWorldPosition(float x, float z) { X = x; Z = z; }
    }
    public struct WorldBounds
    {
        public readonly WorldPosition Min, MaxExclusive;
        public WorldBounds(WorldPosition min, WorldPosition maxExclusive)
        {
            if (min.X >= maxExclusive.X || min.Z >= maxExclusive.Z) throw new ArgumentException("Empty or reversed bounds.");
            Min = min; MaxExclusive = maxExclusive;
        }
        public bool Contains(WorldPosition p) { return p.X >= Min.X && p.X < MaxExclusive.X && p.Z >= Min.Z && p.Z < MaxExclusive.Z; }
    }
    public sealed class WorldConfiguration
    {
        public readonly string WorldId;
        public readonly long Seed;
        public readonly int RegionSize, ChunkSize, MaxResidentRegions, MaxParallelPreparations, LocalRadius;
        public WorldConfiguration(string worldId, long seed, int regionSize = 512, int chunkSize = 16,
            int maxResidentRegions = 16, int maxParallelPreparations = 2, int localRadius = 8192)
        {
            if (string.IsNullOrWhiteSpace(worldId)) throw new ArgumentException("World ID required.");
            if (regionSize <= 0 || chunkSize <= 0 || regionSize % chunkSize != 0) throw new ArgumentException("Region size must be a positive multiple of chunk size.");
            if (maxResidentRegions < 1 || maxParallelPreparations < 1 || localRadius < 1 || localRadius > 8192) throw new ArgumentOutOfRangeException("limits");
            WorldId = worldId; Seed = seed; RegionSize = regionSize; ChunkSize = chunkSize;
            MaxResidentRegions = maxResidentRegions; MaxParallelPreparations = maxParallelPreparations; LocalRadius = localRadius;
        }
    }
    public sealed class CoordinateConverter
    {
        private readonly WorldConfiguration config;
        public CoordinateConverter(WorldConfiguration config) { this.config = config ?? throw new ArgumentNullException("config"); }
        /// <summary>a-b as double, also where the difference leaves the range of long. Same result as with decimal, which takes many times longer
        /// and was a sixth of the planning time of a new region.</summary>
        public static double Difference(long a, long b)
        {
            const long exact = 1L << 53; long d = unchecked(a - b);
            return ((a ^ b) & (a ^ d)) < 0 || d > exact || d < -exact ? (double)((decimal)a - b) : d;
        }
        public static long FloorDivide(long value, int divisor)
        {
            if (divisor <= 0) throw new ArgumentOutOfRangeException("divisor");
            long q = value / divisor;
            return value % divisor < 0 ? q - 1 : q;
        }
        public static int PositiveRemainder(long value, int divisor)
        {
            if (divisor <= 0) throw new ArgumentOutOfRangeException("divisor");
            long r = value % divisor; return (int)(r < 0 ? r + divisor : r);
        }
        public RegionCoordinate ToRegion(WorldPosition p) { return new RegionCoordinate(FloorDivide(p.X, config.RegionSize), FloorDivide(p.Z, config.RegionSize)); }
        public ChunkCoordinate ToChunk(WorldPosition p) { return new ChunkCoordinate(FloorDivide(p.X, config.ChunkSize), FloorDivide(p.Z, config.ChunkSize)); }
        public WorldPosition FromRegion(RegionCoordinate r, int x, int z)
        {
            if (x < 0 || z < 0 || x >= config.RegionSize || z >= config.RegionSize) throw new ArgumentOutOfRangeException("offset");
            // Decimal avoids intermediate Int64 overflow at the partial edge region.
            return new WorldPosition(checked((long)((decimal)r.X * config.RegionSize + x)), checked((long)((decimal)r.Z * config.RegionSize + z)));
        }
        public WorldBounds Bounds(RegionCoordinate r)
        {
            var min = FromRegion(r, 0, 0);
            return new WorldBounds(min, new WorldPosition(checked(min.X + config.RegionSize), checked(min.Z + config.RegionSize)));
        }
        public LocalWorldPosition ToLocal(WorldPosition p, WorldPosition origin)
        {
            long x = checked(p.X - origin.X), z = checked(p.Z - origin.Z);
            if (x < -config.LocalRadius || x > config.LocalRadius || z < -config.LocalRadius || z > config.LocalRadius) throw new ArgumentOutOfRangeException("p", "Rebase origin before projecting this position.");
            return new LocalWorldPosition(x, z);
        }
        public WorldPosition ToGlobal(LocalWorldPosition p, WorldPosition origin)
        {
            if (float.IsNaN(p.X) || float.IsInfinity(p.X) || float.IsNaN(p.Z) || float.IsInfinity(p.Z) ||
                Math.Abs(p.X) > config.LocalRadius || Math.Abs(p.Z) > config.LocalRadius) throw new ArgumentOutOfRangeException("p");
            return new WorldPosition(checked(origin.X + (long)Math.Floor(p.X)), checked(origin.Z + (long)Math.Floor(p.Z)));
        }
    }
}
