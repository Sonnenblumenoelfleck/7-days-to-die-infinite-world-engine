namespace InfiniteWorld.Generation
{
 /// <summary>Height, water and main road of one column from one survey. The same values as Sample, Hydrology.Sample and RegionalRoads.Sample apart.</summary>
 public struct SurfaceSurvey
 {
  public TerrainSample Ground;public HydrologySample Water;public RegionalRoadSample Road;
  public static SurfaceSurvey At(AdvancedWorldGenerator source,long x,long z){AdvancedWorldGenerator.SurfacePoint s;source.Survey(x,z,AdvancedWorldGenerator.SurfaceStage.Complete,out s);return new SurfaceSurvey{Ground=s.Sample,Water=s.Water,Road=s.Road};}
  /// <summary>Column and survey of one place from one look at the plans.</summary>
  public static AdvancedColumn Column(AdvancedWorldGenerator source,long x,long z,out SurfaceSurvey survey){AdvancedWorldGenerator.SurfacePoint s;var column=source.SurfaceColumn(x,z,true,out s);survey=new SurfaceSurvey{Ground=s.Sample,Water=s.Water,Road=s.Road};return column;}
 }
}
