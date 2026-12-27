using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Landscape has ground, water and forests only and never plans roads; Complete is the final surface.</summary>
 public enum LodTileStage:byte{Landscape,Complete}
 /// <summary>
 /// Sampled surface of one quadtree tile: a height lattice with a one-sample
 /// border, ground material per lattice point, water outlines and far trees.
 /// It holds the generated world only. Saved or changed chunks are laid over it
 /// when a mesh is built and are never written into the cached tile.
 /// </summary>
 public sealed class LodTile
 {
  public readonly ProceduralTile Key;public readonly LodTileStage Stage;public readonly int Cells;
  /// <summary>(Cells+3)^2 heights, row by row, starting one step outside of the tile.</summary>
  public readonly float[] Heights;
  /// <summary>(Cells+1)^2 AdvancedWorldGenerator.BlockNames index.</summary>
  public readonly byte[] Materials;
  /// <summary>Road surface over the ground material: covered share 0..255. Null without roads.</summary>
  public readonly byte[] Paving,PavingMaterial;
  public readonly LodWater Water;public readonly LodForest Forest;public readonly LodStructures Structures;
  public int Step{get{return Key.Size/Cells;}}
  public LodTile(ProceduralTile key,LodTileStage stage,int cells,float[] heights,byte[] materials,byte[] paving,byte[] pavingMaterial,LodWater water,LodForest forest,LodStructures structures=null)
  {
   if(!ValidCells(key,cells)||heights==null||heights.Length!=(cells+3)*(cells+3)||materials==null||materials.Length!=(cells+1)*(cells+1)||paving!=null&&paving.Length!=materials.Length||(paving==null)!=(pavingMaterial==null)||pavingMaterial!=null&&pavingMaterial.Length!=materials.Length)throw new ArgumentException("LOD tile payload");
   Key=key;Stage=stage;Cells=cells;Heights=heights;Materials=materials;Paving=paving;PavingMaterial=pavingMaterial;Water=water??LodWater.Empty;Forest=forest??LodForest.Empty;Structures=structures??LodStructures.Empty;
  }
  public static bool ValidCells(ProceduralTile key,int cells){return cells>=16&&cells<=256&&(cells&(cells-1))==0&&cells<=key.Size;}
  public float At(int x,int z){return Heights[(z+1)*(Cells+3)+x+1];}
  /// <summary>Bilinear height inside of the tile, in blocks relative to its origin.</summary>
  public static float Height(float[] heights,int cells,int step,double x,double z)
  {
   double u=Math.Max(0,Math.Min(cells,x/step)),v=Math.Max(0,Math.Min(cells,z/step));int ix=Math.Min(cells-1,(int)u),iz=Math.Min(cells-1,(int)v),w=cells+3,i=(iz+1)*w+ix+1;u-=ix;v-=iz;
   return (float)((heights[i]*(1-u)+heights[i+1]*u)*(1-v)+(heights[i+w]*(1-u)+heights[i+w+1]*u)*v);
  }
  public long Bytes{get{return Heights.Length*4L+Materials.Length*(Paving==null?1:3)+Water.Bytes+Forest.Bytes+Structures.Bytes+200;}}
 }
 public static class LodTileBuilder
 {
  /// <summary>Bump when the content of a cached tile changes for the same world and generator.</summary>
  public const string Version="lod-tile-2";
  public static LodTile Build(AdvancedWorldGenerator world,ProceduralTile key,LodTileStage stage,int cells,int treeDetail,CancellationToken token)
  {
   if(world==null)throw new ArgumentNullException("world");if(!LodTile.ValidCells(key,cells))throw new ArgumentOutOfRangeException("cells");
   int width=cells+3,step=key.Size/cells;long ox=key.OriginX,oz=key.OriginZ;var heights=new float[width*width];var materials=new byte[(cells+1)*(cells+1)];var survey=stage==LodTileStage.Complete?AdvancedWorldGenerator.SurfaceStage.Complete:AdvancedWorldGenerator.SurfaceStage.Landscape;
   // Roads narrower than a sample are drawn by covered area instead of by chance.
   bool drawRoads=stage==LodTileStage.Complete&&step>=4&&world.Features;var points=new AdvancedWorldGenerator.SurfacePoint[materials.Length];
   for(int z=-1;z<=cells+1;z++){token.ThrowIfCancellationRequested();for(int x=-1;x<=cells+1;x++){AdvancedWorldGenerator.SurfacePoint p;world.Survey(checked(ox+x*(long)step),checked(oz+z*(long)step),survey,out p);heights[(z+1)*width+x+1]=(int)(Math.Max(0,Math.Min(255.5f,p.Sample.Height))*256+.5f)/256f;if(x>=0&&z>=0&&x<=cells&&z<=cells)points[z*(cells+1)+x]=p;}}
   for(int z=0;z<=cells;z++){token.ThrowIfCancellationRequested();for(int x=0;x<=cells;x++)
   {
    int i=z*(cells+1)+x;long gx=ox+x*(long)step,gz=oz+z*(long)step;var p=points[i];if(world.Terrain.Natural==null)p.Biome=world.Biome(gx,gz);
    // The ground slope that decides rock and scree is that of the native column.
    double slope=world.Terrain.Natural!=null?p.Natural.Slope:world.GroundSlope(gx,gz);materials[i]=(byte)world.SurfaceMaterial(ref p,gx,gz,slope,!drawRoads);
   }}
   byte[] paving=null,pavingMaterial=null;LodStructures structures=null;if(stage==LodTileStage.Complete&&world.Features)LodRoads.Draw(world,key,cells,drawRoads,token,out paving,out pavingMaterial,out structures);
   token.ThrowIfCancellationRequested();var water=LodWater.Collect(world,key,token);var forest=treeDetail<0?LodForest.Empty:LodForest.Collect(world,key,stage==LodTileStage.Complete,treeDetail,token);
   return new LodTile(key,stage,cells,heights,materials,paving,pavingMaterial,water,forest,structures);
  }
 }
 /// <summary>Area-true rasterisation of roads and streets, so that a road stays a continuous line at every distance.</summary>
 internal static class LodRoads
 {
  private sealed class Canvas
  {
   public readonly int N,Step;public readonly long X,Z;public readonly float[] Asphalt,Dirt;
   public Canvas(ProceduralTile key,int cells){N=cells+1;Step=key.Size/cells;X=key.OriginX;Z=key.OriginZ;Asphalt=new float[N*N];Dirt=new float[N*N];}
   // Splits a straight run into short pieces and spreads their area on the lattice.
   public void Line(double ax,double az,double bx,double bz,double width,bool dirt)
   {
    double dx=bx-ax,dz=bz-az,length=Math.Sqrt(dx*dx+dz*dz);if(length<=0)return;double limit=(N-1)*(double)Step+width;if(Math.Max(ax,bx)<-width||Math.Max(az,bz)<-width||Math.Min(ax,bx)>limit||Math.Min(az,bz)>limit)return;
    double unit=Math.Max(1,Math.Min(Step,width)*.5);int along=Math.Max(1,(int)Math.Ceiling(length/unit)),across=Math.Max(1,(int)Math.Ceiling(width/unit));float area=(float)(length/along*(width/across)/((double)Step*Step));var target=dirt?Dirt:Asphalt;
    for(int i=0;i<along;i++)for(int k=0;k<across;k++){double t=(i+.5)/along,side=((k+.5)/across-.5)*width,u=(ax+dx*t-dz/length*side)/Step,v=(az+dz*t+dx/length*side)/Step;int ix=(int)Math.Floor(u),iz=(int)Math.Floor(v);if(ix<-1||iz<-1||ix>=N||iz>=N)continue;float fx=(float)(u-ix),fz=(float)(v-iz);Add(target,ix,iz,area*(1-fx)*(1-fz));Add(target,ix+1,iz,area*fx*(1-fz));Add(target,ix,iz+1,area*(1-fx)*fz);Add(target,ix+1,iz+1,area*fx*fz);}
   }
   private void Add(float[] target,int x,int z,float value){if(x>=0&&z>=0&&x<N&&z<N)target[z*N+x]+=value;}
  }
  public static void Draw(AdvancedWorldGenerator world,ProceduralTile key,int cells,bool paint,CancellationToken token,out byte[] paving,out byte[] material,out LodStructures structures)
  {
   paving=material=null;var sites=new List<LodStructures.Site>();var decks=new List<LodStructures.Deck>();
   Action<SettlementLot> build=lot=>{if(lot.X<key.OriginX||lot.Z<key.OriginZ||lot.X>=key.OriginX+key.Size||lot.Z>=key.OriginZ+key.Size)return;var p=VanillaPrefabCatalog.Choose(lot,world.Terrain.Profile.Seed);if(p!=null)sites.Add(new LodStructures.Site{X=(int)(lot.X-p.Width/2-key.OriginX),Z=(int)(lot.Z-p.Depth/2-key.OriginZ),Y=lot.GroundY+p.YOffset+1,Prefab=LodStructures.IndexOf(p)});};
   var canvas=new Canvas(key,cells);long x0=key.OriginX,z0=key.OriginZ,x1=x0+key.Size,z1=z0+key.Size;bool any=false;
   long cx0=CoordinateConverter.FloorDivide(x0-64,4096),cx1=CoordinateConverter.FloorDivide(x1+64,4096),cz0=CoordinateConverter.FloorDivide(z0-64,4096),cz1=CoordinateConverter.FloorDivide(z1+64,4096);
   var roads=new Dictionary<string,RegionalRoadPlan>();var places=new Dictionary<string,RuralPoiPlan>();
   for(long cz=cz0;cz<=cz1;cz++)for(long cx=cx0;cx<=cx1;cx++)
   {
    token.ThrowIfCancellationRequested();long ax=Math.Max(x0-64,cx*4096),az=Math.Max(z0-64,cz*4096),bx=Math.Min(x1+64,cx*4096+4095),bz=Math.Min(z1+64,cz*4096+4095);if(ax>bx||az>bz)continue;
    foreach(var road in world.RegionalRoads.Touching(ax,az,bx,bz))roads[road.Id]=road;
    foreach(var place in world.RuralPois.Touching((ax+bx)/2,(az+bz)/2,ax,az,bx,bz))places[place.Id]=place;
    var city=world.Settlements.Plan(cx,cz);if(!city.Accepted||city.X+city.HalfSize<x0||city.X-city.HalfSize>x1||city.Z+city.HalfSize<z0||city.Z-city.HalfSize>z1)continue;any=true;foreach(var lot in city.Lots)if(lot.Occupied)build(lot);if(paint)foreach(var street in city.Streets)canvas.Line(street.X0-x0,street.Z0-z0,street.X1-x0,street.Z1-z0,street.Width+1,street.Dirt);
   }
   foreach(var road in roads.Values){token.ThrowIfCancellationRequested();for(int i=1;i<road.X.Length;i++){if(Math.Max(road.X[i-1],road.X[i])<x0-16||Math.Min(road.X[i-1],road.X[i])>x1+16||Math.Max(road.Z[i-1],road.Z[i])<z0-16||Math.Min(road.Z[i-1],road.Z[i])>z1+16)continue;any=true;
    if(road.BridgeDeck!=null&&road.BridgeDeck[i-1]&&road.BridgeDeck[i]){long mx=(road.X[i-1]+road.X[i])/2,mz=(road.Z[i-1]+road.Z[i])/2;if(mx>=x0&&mz>=z0&&mx<x1&&mz<z1)decks.Add(new LodStructures.Deck{X0=road.X[i-1]-x0,Z0=road.Z[i-1]-z0,Y0=(float)road.Y[i-1],X1=road.X[i]-x0,Z1=road.Z[i]-z0,Y1=(float)road.Y[i]});}
    else if(paint)canvas.Line(road.X[i-1]-x0,road.Z[i-1]-z0,road.X[i]-x0,road.Z[i]-z0,2*RegionalCharacter.HalfWidth(road.Class),road.Class==RoadClass.Track);}}
   foreach(var place in places.Values){build(place.Lot);if(paint&&place.HasAccess){any=true;canvas.Line(place.JunctionX-x0,place.JunctionZ-z0,place.EntranceX-x0,place.EntranceZ-z0,6,true);}}
   structures=sites.Count==0&&decks.Count==0?LodStructures.Empty:new LodStructures(sites.ToArray(),decks.ToArray());if(!any||!paint)return;paving=new byte[canvas.N*canvas.N];material=new byte[paving.Length];
   for(int i=0;i<paving.Length;i++){float a=Math.Min(1,canvas.Asphalt[i]),d=Math.Min(1-a,canvas.Dirt[i]);bool asphalt=a>=d;paving[i]=(byte)(255*Math.Min(1,a+d)+.5f);material[i]=(byte)(asphalt?GroundMaterial.Asphalt:GroundMaterial.Dirt);}
  }
 }
}
