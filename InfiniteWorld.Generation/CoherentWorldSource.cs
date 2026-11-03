using System;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public sealed class CoherentWorldSource : IInfiniteTerrainSource
 {
  private readonly CoherentTerrainProvider source;
  public CoherentWorldSource(CoherentTerrainProvider source){this.source=source??throw new ArgumentNullException("source");}
  public long Seed{get{return source.Profile.Seed;}}public string Fingerprint{get{return source.Profile.Fingerprint;}}
  public InfiniteTerrainPoint Sample(WorldPosition position){var p=source.Sample(position.X,position.Z);return new InfiniteTerrainPoint(p.Height,(byte)p.Biome,p.SurfaceBlock);}
  public sbyte Density(WorldPosition position,int y,bool terrain){return CoherentTerrainProvider.Density(source.Sample(position.X,position.Z).Height,y,terrain);}
 }
}
