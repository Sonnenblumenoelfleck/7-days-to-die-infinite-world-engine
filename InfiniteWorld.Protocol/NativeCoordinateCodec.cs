using System;
using InfiniteWorld.Core;
namespace InfiniteWorld.Protocol
{
    public static class NativeCoordinateCodec
    {
        public static WorldPosition ChunkOrigin(ChunkCoordinate chunk)
        {return new WorldPosition(checked(chunk.X*16),checked(chunk.Z*16));}
        public static long Pack24(int x,int z)
        {
            if(x < -8388608 || x>8388607 || z < -8388608 || z>8388607)throw new ArgumentOutOfRangeException("coordinate","Native key uses signed 24-bit axes.");
            return ((long)z&0xffffffL)<<24 | ((long)x&0xffffffL);
        }
        public static ChunkCoordinate Unpack24(long key)
        {return new ChunkCoordinate((int)(key<<8)>>8,(int)(key>>16)>>8);}
        public static bool FitsOverwritePacket(ChunkCoordinate chunk)
        {return chunk.X>=short.MinValue && chunk.X<=short.MaxValue && chunk.Z>=short.MinValue && chunk.Z<=short.MaxValue;}
    }
}
