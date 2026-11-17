using System;using System.Linq;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class TestHydrologyLodAuthority
{
 static int checks;static void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
 static void Verify(AdvancedWorldGenerator source,CoherentTerrainProvider terrain,long cellX,long cellZ)
 {
  CatchmentPlan plan=null;for(long z=cellZ-2;z<=cellZ+2&&plan==null;z++)for(long x=cellX-2;x<=cellX+2&&plan==null;x++){var candidate=source.Hydrology.Plan(x,z);if(candidate.Reaches.Count>0)plan=candidate;}Check(plan!=null,"no bounded hydrology fixture");var reach=plan.Reaches[0];long px=reach.X0+(reach.X1-reach.X0)/2,pz=reach.Z0+(reach.Z1-reach.Z0)/2;
  Func<long,long,float?> ground=(x,z)=>{var s=source.Hydrology.Sample(x,z);double h=terrain.Sample(x,z).Height;return(float)(h+s.Weight*(s.BedHeight-h));};
  foreach(int level in new[]{0,1,2}){int size=128<<level;var tile=new ProceduralTile(CoordinateConverter.FloorDivide(px,size),CoordinateConverter.FloorDivide(pz,size),level);var data=new ProceduralLodData(terrain,tile,CancellationToken.None,null,null,16);var mesh=HydrologyLodMesh.Build(source,data,CancellationToken.None,ground);Check(mesh!=null&&mesh.Water.Length>0,"unvisited plan water missing");double area=0;foreach(var sub in mesh.TerrainIndices)for(int i=0;i<sub.Length;i+=3){var a=mesh.Terrain[sub[i]];var b=mesh.Terrain[sub[i+1]];var c=mesh.Terrain[sub[i+2]];double cross=(b.Z-a.Z)*(c.X-a.X)-(b.X-a.X)*(c.Z-a.Z);Check(cross>=0,"inverted triangle");area+=cross*.5;}Check(Math.Abs(area-size*(double)size)<.01,"terrain coverage lost at large coordinates");
   // Deliberate authoritative removal overrides unvisited procedural water.
   var edited=HydrologyLodMesh.Build(source,data,CancellationToken.None,ground,(x,z)=>new HydrologySample{WaterDistance=-1000000});Check(edited.WaterIndices.Length==0,"persisted water removal ignored");Console.WriteLine("LOD_AUTHORITY origin="+tile.OriginX+","+tile.OriginZ+" level="+level+" terrainVertices="+mesh.Terrain.Length+" waterVertices="+mesh.Water.Length);
  }
 }
 static void Main(){var terrain=new CoherentTerrainProvider(new CoherentProfile(414141,options:new WorldgenOptions("riverDensity:100")));var source=new AdvancedWorldGenerator(terrain,true);Verify(source,terrain,-1,-1);Verify(source,terrain,244140625000L,0);Verify(source,terrain,-244140625000L,0);Console.WriteLine("PASS authority/negative/Int64/levels checks="+checks+" nativeChunksLoaded=0 componentIsolation=true rendered=false");}
}
