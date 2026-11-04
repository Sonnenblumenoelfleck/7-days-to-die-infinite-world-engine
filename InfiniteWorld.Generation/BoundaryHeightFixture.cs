using System;
using System.Threading.Tasks;
using InfiniteWorld.Core;

namespace InfiniteWorld.Generation
{
    /// <summary>Isolated height samples with a shared ghost edge. Not native terrain or a replacement RAW provider.</summary>
    public sealed class BoundaryHeightFixture : IWorldGenerator
    {
        private readonly WorldConfiguration configuration;
        private readonly CoordinateConverter converter;
        public string Version{get{return "height-fixture-v1";}}
        public BoundaryHeightFixture(WorldConfiguration configuration)
        {
            this.configuration=configuration??throw new ArgumentNullException("configuration");
            if(configuration.RegionSize>512)throw new ArgumentException("Fixture region size is limited to 512.");
            converter=new CoordinateConverter(configuration);
        }
        public static byte Height(long x,long z,long seed)
        {
            // Integer interpolation before conversion: no absolute Int64 -> float/double loss.
            long gx=CoordinateConverter.FloorDivide(x,64),gz=CoordinateConverter.FloorDivide(z,64);
            int rx=CoordinateConverter.PositiveRemainder(x,64),rz=CoordinateConverter.PositiveRemainder(z,64);
            int a=Point(gx,gz,seed)*(64-rx)+Point(gx+1,gz,seed)*rx;
            int b=Point(gx,gz+1,seed)*(64-rx)+Point(gx+1,gz+1,seed)*rx;
            return (byte)((a*(64-rz)+b*rz)/4096);
        }
        private static int Point(long x,long z,long seed)
        {
            unchecked
            {
                ulong h=(ulong)seed ^ ((ulong)x*0x9e3779b97f4a7c15UL) ^ ((ulong)z*0xbf58476d1ce4e5b9UL);
                h=(h^(h>>30))*0xbf58476d1ce4e5b9UL;h=(h^(h>>27))*0x94d049bb133111ebUL;h^=h>>31;
                return 64+(int)(h%33);
            }
        }
        public Task<WorldRegion> GenerateAsync(RegionCoordinate region,long seed)
        {
            var origin=converter.FromRegion(region,0,0);int edge=configuration.RegionSize+1;
            var samples=new byte[checked(edge*edge)];
            for(int z=0;z<edge;z++)for(int x=0;x<edge;x++)samples[z*edge+x]=Height(checked(origin.X+x),checked(origin.Z+z),seed);
            return Task.FromResult(new WorldRegion(region,seed,Version,samples));
        }
    }
}
