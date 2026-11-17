using System;
using System.Threading;

namespace InfiniteWorld.Generation
{
 /// <summary>Client-only render settings; never part of the world profile.</summary>
 public sealed class LodQualitySettings
 {
  public readonly string Name;
  public readonly int NearCells,MaxCells,DefaultRadius,Workers,Uploads;
  public readonly double ErrorPixels,UploadMilliseconds;
  private LodQualitySettings(string name,int near,int max,int radius,int workers,int uploads,double pixels,double milliseconds)
  {Name=name;NearCells=near;MaxCells=max;DefaultRadius=radius;Workers=workers;Uploads=uploads;ErrorPixels=pixels;UploadMilliseconds=milliseconds;}
  public static LodQualitySettings Parse(string name)
  {
   switch((name??"Balanced").ToLowerInvariant()){
    case "performance":return new LodQualitySettings("Performance",32,64,2048,1,1,6,2);
    case "balanced":return new LodQualitySettings("Balanced",64,128,4096,2,2,3,3);
    case "quality":return new LodQualitySettings("Quality",128,128,8192,2,2,1.5,4);
    case "ultra":return new LodQualitySettings("Ultra",128,128,16384,2,2,1,5);
    default:throw new ArgumentException("IWE_LOD_QUALITY must be Performance, Balanced, Quality or Ultra");
   }
  }
  public int BaseResolution(ProceduralTile tile){return NearCells;}
  public static LodQualitySettings FromGraphics(LodGraphicsSettings settings)
  {
   settings.Validate();int[] cells={16,32,64};int[] caps={32,64,128};double[] error={6,3,1.5};
   return new LodQualitySettings(settings.Profile,cells[settings.Geometry],caps[settings.Geometry],settings.Radius,settings.Workers,settings.Uploads,error[settings.Geometry],settings.Geometry==0?2:settings.Geometry==1?3:4);
  }
  public static double ProjectedError(double meters,double distance,int viewportHeight,double verticalFov)
  {
   if(meters<0||distance<0||viewportHeight<1||verticalFov<=0||verticalFov>=179)throw new ArgumentOutOfRangeException("projection");
   return meters*viewportHeight/(2*Math.Tan(verticalFov*Math.PI/360)*Math.Max(1,distance));
  }
  public static double Distance(ProceduralTile tile,long x,long z)
  {
   decimal dx=Math.Max(0,Math.Max((decimal)tile.OriginX-x,(decimal)x-tile.OriginX-tile.Size));
   decimal dz=Math.Max(0,Math.Max((decimal)tile.OriginZ-z,(decimal)z-tile.OriginZ-tile.Size));
   return Math.Sqrt((double)(dx*dx+dz*dz));
  }
 }

 // Per-job memoization of immutable generator samples. No world state or revisions are cached here.
 public sealed class LodSurfaceSamples
 {
  private struct Point{public float Height;public byte Material,Biome,Flags;}
  private readonly System.Collections.Generic.Dictionary<InfiniteWorld.Core.ChunkCoordinate,Point> points=new System.Collections.Generic.Dictionary<InfiniteWorld.Core.ChunkCoordinate,Point>();
  private readonly AdvancedWorldGenerator source;private readonly bool macro;public long Hits,Misses;public int Count{get{return points.Count;}}
  public LodSurfaceSamples(AdvancedWorldGenerator source,bool macro=false){this.source=source;this.macro=macro;}
  private void Save(InfiniteWorld.Core.ChunkCoordinate key,Point point){if(points.Count<131072||points.ContainsKey(key))points[key]=point;}
  public float Height(long x,long z){var key=new InfiniteWorld.Core.ChunkCoordinate(x,z);Point p;points.TryGetValue(key,out p);if((p.Flags&1)!=0){Hits++;return p.Height;}Misses++;p.Height=(macro?source.SampleMacroSurface(x,z):source.Sample(x,z)).Height;p.Flags|=1;Save(key,p);return p.Height;}
  public byte Material(long x,long z){var key=new InfiniteWorld.Core.ChunkCoordinate(x,z);Point p;points.TryGetValue(key,out p);if((p.Flags&2)!=0){Hits++;return p.Material;}Misses++;var column=macro?source.MacroSurfaceColumn(x,z):source.Column(x,z);p.Material=(byte)column.Surface;p.Biome=(byte)column.Biome;p.Flags|=6;Save(key,p);return p.Material;}
  public byte Biome(long x,long z){var key=new InfiniteWorld.Core.ChunkCoordinate(x,z);Point p;points.TryGetValue(key,out p);if((p.Flags&4)!=0){Hits++;return p.Biome;}Misses++;p.Biome=(byte)source.Biome(x,z);p.Flags|=4;Save(key,p);return p.Biome;}

 }

 public static class AdaptiveLodBuilder
 {
  /// <summary>
  /// Estimate midpoint interpolation error at a bounded 8x8 lattice. This is
  /// an estimator, not a proof of the maximum error between every vertex.
  /// Runs on CPU workers, without Unity calls or native chunks.
  /// </summary>
  public static double EstimateError(ProceduralLodData data,Func<long,long,float> height)
  {
   int n=data.Resolution,step=data.Tile.Size/n,stride=Math.Max(1,n/8);double error=0;
   if(step==1)return 0;
   for(int z=0;z<n;z+=stride)for(int x=0;x<n;x+=stride){
    int a=z*(n+1)+x;
    double interpolated=(data.Heights[a]+data.Heights[a+1]+data.Heights[a+n+1]+data.Heights[a+n+2])*.25;
    float actual=height(checked(data.Tile.OriginX+x*step+step/2),checked(data.Tile.OriginZ+z*step+step/2));
    error=Math.Max(error,Math.Abs(actual-interpolated));
   }
   return error;
  }
  // A flat heightfield can still contain a narrow road or a snow/rock boundary.
  // Refinement must therefore consider material changes independently of height error.
  public static bool HasMaterialDetail(ProceduralLodData data,Func<long,long,byte> material,CancellationToken token)
  {
   if(data.SurfaceMaterials==null)return false;
   int n=data.Resolution,step=data.Tile.Size/n;if(step<=1)return false;
   for(int z=0;z<n;z++){token.ThrowIfCancellationRequested();for(int x=0;x<n;x++){
    byte center=data.SurfaceMaterials[z*n+x];long wx=checked(data.Tile.OriginX+x*step),wz=checked(data.Tile.OriginZ+z*step);
    // Keep samples inside their own cell, including negative-coordinate cells.
    foreach(int dz in new[]{0,step-1})foreach(int dx in new[]{0,step-1})
     if(material(checked(wx+dx),checked(wz+dz))!=center)return true;
   }}return false;
  }
  // Geometry and material density are independent. A coarse terrain triangle can
  // retain spatially resolved native texture-layer identities instead of a dominant color.
  public static void BuildMaterialMap(ProceduralLodData data,Func<long,long,byte> material,int maximumResolution,CancellationToken token)
  {
   if(maximumResolution!=128&&maximumResolution!=256&&maximumResolution!=512)throw new ArgumentOutOfRangeException("maximumResolution");
   int n=16;while(n<maximumResolution&&data.Tile.Size/n>4)n*=2;
   // Unit block detail for small tiles; bounded four-metre samples farther away.
   n=Math.Max(n,Math.Min(128,data.Tile.Size));int step=data.Tile.Size/n;var map=new byte[n*n];
   for(int z=0;z<n;z++){token.ThrowIfCancellationRequested();for(int x=0;x<n;x++)map[z*n+x]=material(checked(data.Tile.OriginX+x*step+step/2),checked(data.Tile.OriginZ+z*step+step/2));}
   data.SetMaterialMap(n,map);
  }
  public static ProceduralLodData Build(CoherentTerrainProvider source,ProceduralTile tile,CancellationToken token,
   LodQualitySettings quality,long playerX,long playerZ,int viewportHeight,double verticalFov,
   Func<long,long,float?> edits=null,AdvancedWorldGenerator advanced=null,bool surfaceMaterials=true,Func<long,long,byte?> materialEdits=null,LodSurfaceSamples samples=null)
  {
   Func<long,long,byte> material=advanced==null||!surfaceMaterials?null:(Func<long,long,byte>)((x,z)=>(materialEdits==null?null:materialEdits(x,z))??(samples==null?(byte)advanced.Column(x,z).Surface:samples.Material(x,z)));
   int resolution=quality.BaseResolution(tile);double distance=Math.Max(32,LodQualitySettings.Distance(tile,playerX,playerZ));
   Func<long,long,float> height=(x,z)=>(edits==null?null:edits(x,z))??(advanced==null?source.Sample(x,z).Height:(samples==null?advanced.Sample(x,z).Height:samples.Height(x,z)));
   while(true){
    token.ThrowIfCancellationRequested();
    var data=new ProceduralLodData(source,tile,token,edits,
     advanced==null?null:(Func<long,long,byte>)((x,z)=>samples==null?(byte)advanced.Biome(x,z):samples.Biome(x,z)),resolution,
     material,advanced==null?null:(Func<long,long,float>)((x,z)=>samples==null?advanced.Sample(x,z).Height:samples.Height(x,z)));
    if(resolution>=quality.MaxCells||(!HasMaterialDetail(data,material,token)&&LodQualitySettings.ProjectedError(EstimateError(data,height),distance,viewportHeight,verticalFov)<=quality.ErrorPixels))return data;
    resolution*=2;
   }
  }
 }
}
