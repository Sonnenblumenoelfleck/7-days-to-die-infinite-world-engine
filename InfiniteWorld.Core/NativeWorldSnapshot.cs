using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using InfiniteWorld.Core;

namespace InfiniteWorld.Core
{
    public struct NativePlayerSample
    {
        public readonly int EntityId;
        public readonly WorldPosition Position;
        public NativePlayerSample(int entityId,WorldPosition position){EntityId=entityId;Position=position;}
    }
    /// <summary>Owned, immutable values only. No native Chunk, Entity or Unity references.</summary>
    public sealed class NativeWorldSnapshot
    {
        public readonly long Sequence;
        public readonly ReadOnlyCollection<ChunkCoordinate> Chunks;
        public readonly ReadOnlyCollection<NativePlayerSample> Players;
        public NativeWorldSnapshot(long sequence,IEnumerable<ChunkCoordinate> chunks,IEnumerable<NativePlayerSample> players)
        {
            if(chunks==null || players==null)throw new ArgumentNullException("samples");
            var unique=new HashSet<ChunkCoordinate>();var copy=new List<ChunkCoordinate>();
            foreach(var chunk in chunks){if(copy.Count>=100000)throw new ArgumentException("Chunk sample limit exceeded.");if(!unique.Add(chunk))throw new ArgumentException("Duplicate native chunk.");copy.Add(chunk);}
            var ids=new HashSet<int>();var people=new List<NativePlayerSample>();
            foreach(var player in players){if(people.Count>=4096 || !ids.Add(player.EntityId))throw new ArgumentException("Invalid player snapshot.");people.Add(player);}
            Sequence=sequence;Chunks=copy.AsReadOnly();Players=people.AsReadOnly();
        }
    }
}
