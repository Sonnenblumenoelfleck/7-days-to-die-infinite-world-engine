#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 internal static class HydrologyLodRendering
 {
  public static ProceduralLodData Prepare(ProceduralLodData data,AdvancedWorldGenerator source,CancellationToken token)
  {
   if(source==null||source.Hydrology==null||data.HydrologySurface!=null)return data;
   var manifest=StaticBlockLodService.Manifest(data.Tile);var heights=new Dictionary<ChunkCoordinate,float[]>();var water=new Dictionary<ChunkCoordinate,HydrologySample[]>();
   Func<long,long,float?> edits=(x,z)=>StaticBlockSource.TerrainHeight(manifest,x,z,heights);
   Func<long,long,HydrologySample> sample=(x,z)=>{
    var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,16),CoordinateConverter.FloorDivide(z,16));long revision;if(!manifest.TryGetValue(c,out revision))return source.Hydrology.Sample(x,z);
    HydrologySample[] cells;if(!water.TryGetValue(c,out cells)){var snapshot=StaticBlockLodService.Snapshot(c,revision);cells=new HydrologySample[256];for(int sz=0;sz<16;sz++)for(int sx=0;sx<16;sx++){var s=source.Hydrology.Sample(c.X*16+sx,c.Z*16+sz);s.Wet=false;s.WaterDistance=-.5;for(int y=254;y>=0;y--){var value=snapshot.At(sx,y,sz).WaterMass;if(value<=195)continue;s.Wet=true;s.WaterHeight=y+new WaterValue(value).GetMassPercent();s.WaterDistance=.5;break;}cells[sz*16+sx]=s;}if(water.Count>=256)throw new InvalidOperationException("Hydrology edited water source budget exceeded");water.Add(c,cells);}return cells[(int)CoordinateConverter.PositiveRemainder(z,16)*16+(int)CoordinateConverter.PositiveRemainder(x,16)];
   };
   data.HydrologySurface=HydrologyLodMesh.Build(source,data,token,edits,sample);return data;
  }
  public static Material WaterMaterial()
  {
   // Built-in Standard is already validated by the main renderer on both APIs.
   // Native water uses a specialized vertex contract; never bind that shader to
   // an incompatible procedural vertex stream. This is an explicit flat far-water
   // fallback, with native water retaining the near representation.
   var shader=Shader.Find("Standard");if(shader==null||!shader.isSupported)throw new InvalidOperationException("Supported far-water shader unavailable");var m=new Material(shader){name="IWE planned far water",color=new Color(.16f,.30f,.38f,.82f),renderQueue=2990};m.SetFloat("_Mode",3);m.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);m.SetInt("_ZWrite",0);m.SetFloat("_Metallic",0);m.SetFloat("_Glossiness",.4f);m.EnableKeyword("_ALPHABLEND_ON");m.DisableKeyword("_ALPHATEST_ON");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");return m;
  }
  private static void Clip(List<HydroLodVertex> input,List<HydroLodVertex> output,int axis,float limit,bool lower)
  {
   output.Clear();var previous=input[input.Count-1];float a=(axis==0?previous.X:previous.Z)-limit;foreach(var next in input){float b=(axis==0?next.X:next.Z)-limit;if((a<=0)!=(b<=0))output.Add(HydroLodVertex.Mix(previous,next,a/(a-b)));if(lower?b<=0:b>=0)output.Add(next);previous=next;a=b;}
  }
  private static void Emit(List<HydroLodVertex> poly,ProceduralTile tile,Func<ChunkCoordinate,bool> hidden,List<HydroLodVertex> output,List<int> indices,int depth=0)
  {
   if(poly.Count<3)return;float minX=poly.Min(v=>v.X),maxX=poly.Max(v=>v.X),minZ=poly.Min(v=>v.Z),maxZ=poly.Max(v=>v.Z);long ax=CoordinateConverter.FloorDivide(tile.OriginX+(long)Math.Floor(minX),16),bx=CoordinateConverter.FloorDivide(tile.OriginX+(long)Math.Floor(Math.Max(minX,maxX-.0001f)),16),az=CoordinateConverter.FloorDivide(tile.OriginZ+(long)Math.Floor(minZ),16),bz=CoordinateConverter.FloorDivide(tile.OriginZ+(long)Math.Floor(Math.Max(minZ,maxZ-.0001f)),16);
   bool any=false;if(hidden!=null)for(long z=az;z<=bz&&!any;z++)for(long x=ax;x<=bx;x++)if(hidden(new ChunkCoordinate(x,z))){any=true;break;}
   if(any&&(ax!=bx||az!=bz)&&depth<24){int axis=ax!=bx?0:1;float boundary=(float)((axis==0?(ax+1)*16-tile.OriginX:(az+1)*16-tile.OriginZ));var a=new List<HydroLodVertex>(6);var b=new List<HydroLodVertex>(6);Clip(poly,a,axis,boundary,true);Clip(poly,b,axis,boundary,false);Emit(a,tile,hidden,output,indices,depth+1);Emit(b,tile,hidden,output,indices,depth+1);return;}
   if(any)return;int start=output.Count;output.AddRange(poly);for(int i=1;i<poly.Count-1;i++)indices.AddRange(new[]{start,start+i,start+i+1});
  }
  private static Mesh Mesh(HydroLodVertex[] source,int[][] triangles,ProceduralLodData data,ProceduralLodData[] neighbors,Func<ChunkCoordinate,bool> hidden,bool water)
  {
   var output=new List<HydroLodVertex>(source);var sub=new List<int>[triangles.Length];for(int i=0;i<sub.Length;i++){sub[i]=new List<int>();if(hidden==null){sub[i].AddRange(triangles[i]);continue;}for(int at=0;at<triangles[i].Length;at+=3){int ia=triangles[i][at],ib=triangles[i][at+1],ic=triangles[i][at+2];var a=source[ia];var b=source[ib];var c=source[ic];float minX=Math.Min(a.X,Math.Min(b.X,c.X)),maxX=Math.Max(a.X,Math.Max(b.X,c.X)),minZ=Math.Min(a.Z,Math.Min(b.Z,c.Z)),maxZ=Math.Max(a.Z,Math.Max(b.Z,c.Z));long ax=CoordinateConverter.FloorDivide(data.Tile.OriginX+(long)Math.Floor(minX),16),bx=CoordinateConverter.FloorDivide(data.Tile.OriginX+(long)Math.Floor(Math.Max(minX,maxX-.0001f)),16),az=CoordinateConverter.FloorDivide(data.Tile.OriginZ+(long)Math.Floor(minZ),16),bz=CoordinateConverter.FloorDivide(data.Tile.OriginZ+(long)Math.Floor(Math.Max(minZ,maxZ-.0001f)),16);bool any=false;for(long z=az;z<=bz&&!any;z++)for(long x=ax;x<=bx;x++)if(hidden(new ChunkCoordinate(x,z))){any=true;break;}if(!any){sub[i].AddRange(new[]{ia,ib,ic});continue;}if(ax==bx&&az==bz)continue;Emit(new List<HydroLodVertex>(3){a,b,c},data.Tile,hidden,output,sub[i]);}}
   var vertices=new Vector3[output.Count];var normals=new Vector3[output.Count];var uv=new Vector2[output.Count];int step=data.Tile.Size/data.Resolution;
   for(int i=0;i<output.Count;i++){var v=output[i];float y=water?v.WaterY:v.Y;
    if(!water&&!v.Feature&&(v.X==0||v.Z==0||v.X==data.Tile.Size||v.Z==data.Tile.Size)){bool vertical=v.X==0||v.X==data.Tile.Size;float along=(vertical?v.Z:v.X)/step;int cell=Math.Min(data.Resolution-1,(int)along);float f=along-cell;int x=vertical?(v.X==0?0:data.Resolution):cell,z=vertical?cell:(v.Z==0?0:data.Resolution);y=LodSeams.Height(data,x,z,neighbors)*(1-f)+LodSeams.Height(data,vertical?x:x+1,vertical?z+1:z,neighbors)*f;}
    vertices[i]=new Vector3(v.X+.5f,y,v.Z+.5f);normals[i]=water?Vector3.up:new Vector3(v.NX,1,v.NZ).normalized;uv[i]=new Vector2((v.X+.5f)/16,(v.Z+.5f)/16);
   }
   var mesh=new Mesh{name=water?"IWE authoritative far water":"IWE hydrology-aware terrain",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.vertices=vertices;mesh.normals=normals;mesh.uv=uv;mesh.subMeshCount=sub.Length;for(int i=0;i<sub.Length;i++)mesh.SetTriangles(sub[i],i);mesh.RecalculateBounds();return mesh;
  }
  public static Mesh Terrain(ProceduralLodData data,ProceduralLodData[] neighbors,Func<ChunkCoordinate,bool> hidden){return Mesh(data.HydrologySurface.Terrain,data.HydrologySurface.TerrainIndices,data,neighbors,hidden,false);}
  public static Mesh Water(ProceduralLodData data,Func<ChunkCoordinate,bool> native){return Mesh(data.HydrologySurface.Water,new[]{data.HydrologySurface.WaterIndices},data,new ProceduralLodData[0],native,true);}
 }
}
#endif
