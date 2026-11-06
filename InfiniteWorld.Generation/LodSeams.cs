using System;using System.Collections.Generic;
namespace InfiniteWorld.Generation
{
 public static class LodSeams
 {
  public static bool Adjacent(ProceduralTile a,ProceduralTile b){return !LodStreamingPolicy.Overlaps(a,b)&&((a.OriginX+a.Size==b.OriginX||b.OriginX+b.Size==a.OriginX)&&a.OriginZ<=b.OriginZ+b.Size&&b.OriginZ<=a.OriginZ+a.Size||(a.OriginZ+a.Size==b.OriginZ||b.OriginZ+b.Size==a.OriginZ)&&a.OriginX<=b.OriginX+b.Size&&b.OriginX<=a.OriginX+a.Size);}
  public static float Height(ProceduralLodData data,int x,int z,IEnumerable<ProceduralLodData> neighbors){int n=data.Resolution,step=data.Tile.Size/n;if(x!=0&&z!=0&&x!=n&&z!=n)return data.Heights[z*(n+1)+x];long gx=data.Tile.OriginX+x*step,gz=data.Tile.OriginZ+z*step;float h=data.Heights[z*(n+1)+x];foreach(var other in neighbors){int stride=other.Tile.Size/other.Resolution;if(stride<=step||!Adjacent(data.Tile,other.Tile)||gx<other.Tile.OriginX||gx>other.Tile.OriginX+other.Tile.Size||gz<other.Tile.OriginZ||gz>other.Tile.OriginZ+other.Tile.Size)continue;double u=(double)(gx-other.Tile.OriginX)/stride,v=(double)(gz-other.Tile.OriginZ)/stride;int ix=Math.Min(other.Resolution-1,(int)u),iz=Math.Min(other.Resolution-1,(int)v);u-=ix;v-=iz;int k=iz*(other.Resolution+1)+ix;h=(float)((other.Heights[k]*(1-u)+other.Heights[k+1]*u)*(1-v)+(other.Heights[k+other.Resolution+1]*(1-u)+other.Heights[k+other.Resolution+2]*u)*v);step=stride;}return h;}
 }
}
