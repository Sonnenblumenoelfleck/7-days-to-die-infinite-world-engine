using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Water of one tile as outlines, not as samples: rivers are kept as their real
 /// centre line and width, lakes as a shore polygon. A river can therefore never
 /// fall between two samples and disappear with distance.
 /// </summary>
 public sealed class LodWater
 {
  public struct Reach{public float X0,Z0,X1,Z1,Y0,Y1,Half0,Half1;}
  public static readonly LodWater Empty=new LodWater(new Reach[0],new float[0],new int[0]);
  public readonly Reach[] Reaches;
  /// <summary>x,y,z triples of lake surfaces, relative to the tile origin.</summary>
  public readonly float[] LakeVertices;public readonly int[] LakeIndices;
  public LodWater(Reach[] reaches,float[] vertices,int[] indices)
  {
   if(reaches==null||vertices==null||indices==null||vertices.Length%3!=0||indices.Length%3!=0)throw new ArgumentException("LOD water payload");foreach(int i in indices)if(i<0||i*3>=vertices.Length)throw new ArgumentException("LOD water index");Reaches=reaches;LakeVertices=vertices;LakeIndices=indices;
  }
  public bool Any{get{return Reaches.Length>0||LakeIndices.Length>0;}}
  public long Bytes{get{return Reaches.Length*32L+LakeVertices.Length*4L+LakeIndices.Length*4L;}}
  private struct Shore{public double X,Z,D;}
  public static LodWater Collect(AdvancedWorldGenerator world,ProceduralTile key,CancellationToken token)
  {
   if(world.Hydrology==null)return Empty;long x0=key.OriginX,z0=key.OriginZ;double size=key.Size;var reaches=new List<Reach>();var vertices=new List<float>();var indices=new List<int>();
   for(long cz=CoordinateConverter.FloorDivide(z0,4096);cz<=CoordinateConverter.FloorDivide(z0+key.Size-1,4096);cz++)for(long cx=CoordinateConverter.FloorDivide(x0,4096);cx<=CoordinateConverter.FloorDivide(x0+key.Size-1,4096);cx++)
   {
    token.ThrowIfCancellationRequested();var plan=world.Hydrology.Plan(cx,cz);if(plan.IsDry)continue;
    foreach(var r in plan.Reaches)
    {
     // Clipped to the tile, so neighbours never draw the same piece twice.
     double ax=r.X0-x0,az=r.Z0-z0,dx=r.X1-r.X0,dz=r.Z1-r.Z0,low=0,high=1;if(!Clip(ax,dx,size,ref low,ref high)||!Clip(az,dz,size,ref low,ref high)||high-low<1e-9)continue;
     // Inside of a lake the lake surface is drawn instead.
     if(plan.Lake!=null&&plan.Lake.ShoreDistance(r.X0,r.Z0)>4&&plan.Lake.ShoreDistance(r.X1,r.Z1)>4)continue;
     reaches.Add(new Reach{X0=(float)(ax+dx*low),Z0=(float)(az+dz*low),X1=(float)(ax+dx*high),Z1=(float)(az+dz*high),Y0=(float)(r.Water0+(r.Water1-r.Water0)*low),Y1=(float)(r.Water0+(r.Water1-r.Water0)*high),Half0=(float)r.Width,Half1=(float)r.Width});
    }
    if(plan.Lake!=null)Lake(plan.Lake,world.Terrain,x0,z0,size,vertices,indices);
   }
   return reaches.Count==0&&indices.Count==0?Empty:new LodWater(reaches.ToArray(),vertices.ToArray(),indices.ToArray());
  }
  private static bool Clip(double origin,double delta,double size,ref double low,ref double high){if(Math.Abs(delta)<1e-9)return origin>=0&&origin<size;double a=-origin/delta,b=(size-origin)/delta;if(a>b){double t=a;a=b;b=t;}low=Math.Max(low,a);high=Math.Min(high,b);return low<high;}
  // Marching squares on the lake's own lattice. Its resolution follows the lake,
  // not the tile, so a pond keeps its outline in the coarsest tile.
  private static void Lake(LakePlan lake,CoherentTerrainProvider terrain,long x0,long z0,double size,List<float> vertices,List<int> indices)
  {
   double extent=(lake.GridSize-1)*LakePlan.Cell;if(lake.MinX-x0>size||lake.MinZ-z0>size||lake.MinX+extent<x0||lake.MinZ+extent<z0)return;int step=lake.Radius>=300?32:lake.Radius>=90?16:8,count=(int)Math.Ceiling(extent/step);
   var field=new double[(count+1)*(count+1)];for(int z=0;z<=count;z++)for(int x=0;x<=count;x++){long gx=lake.MinX+x*(long)step,gz=lake.MinZ+z*(long)step;double d=lake.ShoreDistance(gx,gz);if(d> -step*2&&lake.Islands.Count>0)d=lake.Sample(gx,gz,terrain,false,"").WaterDistance;field[z*(count+1)+x]=Math.Max(-1000,d);}
   var input=new List<Shore>(8);var output=new List<Shore>(8);
   for(int z=0;z<count;z++)for(int x=0;x<count;x++)
   {
    int i=z*(count+1)+x;double a=field[i],b=field[i+1],c=field[i+count+2],d=field[i+count+1];if(a<=0&&b<=0&&c<=0&&d<=0)continue;double px=lake.MinX-x0+x*step,pz=lake.MinZ-z0+z*step;if(px>=size||pz>=size||px+step<=0||pz+step<=0)continue;
    input.Clear();input.Add(new Shore{X=px,Z=pz,D=a});input.Add(new Shore{X=px,Z=pz+step,D=d});input.Add(new Shore{X=px+step,Z=pz+step,D=c});input.Add(new Shore{X=px+step,Z=pz,D=b});
    Cut(input,output,v=>v.D);Cut(output,input,v=>v.X);Cut(input,output,v=>size-v.X);Cut(output,input,v=>v.Z);Cut(input,output,v=>size-v.Z);if(output.Count<3)continue;
    int start=vertices.Count/3;foreach(var v in output){vertices.Add((float)v.X);vertices.Add((float)lake.WaterHeight);vertices.Add((float)v.Z);}for(int k=1;k<output.Count-1;k++){indices.Add(start);indices.Add(start+k);indices.Add(start+k+1);}
   }
  }
  private static void Cut(List<Shore> input,List<Shore> output,Func<Shore,double> side)
  {
   output.Clear();if(input.Count==0)return;var p=input[input.Count-1];double dp=side(p);foreach(var q in input){double dq=side(q);if((dp>0)!=(dq>0)){double t=dp/(dp-dq);output.Add(new Shore{X=p.X+(q.X-p.X)*t,Z=p.Z+(q.Z-p.Z)*t,D=p.D+(q.D-p.D)*t});}if(dq>0)output.Add(q);p=q;dp=dq;}
  }
 }
}
