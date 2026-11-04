namespace InfiniteWorld.Core
{
    public sealed class RegionInspection
    {
        public readonly RegionCoordinate Coordinate;
        public readonly RegionState State;
        public readonly int References;
        public readonly bool Generated,Prepared,Saved,Unloading;
        public RegionInspection(RegionCoordinate coordinate,RegionState state,int references,bool generated,bool prepared,bool saved,bool unloading)
        {Coordinate=coordinate;State=state;References=references;Generated=generated;Prepared=prepared;Saved=saved;Unloading=unloading;}
    }
    public sealed class RegionInterest
    {
        public readonly RegionCoordinate Coordinate;
        public readonly int Chunks,Players;
        public RegionInterest(RegionCoordinate coordinate,int chunks,int players){Coordinate=coordinate;Chunks=chunks;Players=players;}
    }
}
