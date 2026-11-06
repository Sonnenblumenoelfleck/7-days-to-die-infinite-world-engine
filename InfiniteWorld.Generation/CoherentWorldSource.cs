using System;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public sealed class CoherentWorldSource : IInfiniteTerrainSource
 {
  private readonly CoherentTerrainProvider source;private readonly AdvancedWorldGenerator advanced;
  public CoherentWorldSource(CoherentTerrainProvider source,AdvancedWorldGenerator advanced=null){this.advanced=advanced;this.source=source??throw new ArgumentNullException("source");}
  public long Seed{get{return source.Profile.Seed;}}public string Fingerprint{get{return advanced==null?source.Profile.Fingerprint:AdvancedWorldProfile.Fingerprint(source.Profile,advanced.Features,advanced.CityDensity,advanced.Settings);}}
  public InfiniteTerrainPoint Sample(WorldPosition position){var p=advanced==null?source.Sample(position.X,position.Z):advanced.Sample(position.X,position.Z);if(advanced==null)return new InfiniteTerrainPoint(p.Height,(byte)p.Biome,p.SurfaceBlock);var c=advanced.Column(position.X,position.Z);return new InfiniteTerrainPoint(p.Height,(byte)c.Biome,AdvancedWorldGenerator.BlockNames[(int)c.Surface]);}
  public sbyte Density(WorldPosition position,int y,bool terrain){return CoherentTerrainProvider.Density(Sample(position).Height,y,terrain);}
 }
}
