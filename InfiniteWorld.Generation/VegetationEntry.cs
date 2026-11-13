using System;
namespace InfiniteWorld.Generation
{
 public sealed class VegetationEntry
 {
  public readonly AdvancedBiome Biome;public readonly string BlockName,Category;public readonly double Probability;public readonly int RotationMax;
  public VegetationEntry(AdvancedBiome biome,string block,string category,double probability,int rotation){Biome=biome;BlockName=block;Category=category;Probability=probability;RotationMax=rotation;}
 }
 public sealed class DecorationCounts
 {public long Candidates,Placed,Slope,Reserved,Density,Spacing;}
}
