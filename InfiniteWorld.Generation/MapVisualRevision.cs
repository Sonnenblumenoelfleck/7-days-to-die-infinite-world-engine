using System;
namespace InfiniteWorld.Generation
{
 // b10's explored-edge alpha depends on all eight neighboring map records.
 public static class MapVisualRevision
 {
  public static byte Neighbors(long x,long z,Func<long,long,bool> contains)
  {byte result=0;int bit=0;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++){if(dx==0&&dz==0)continue;if(contains(checked(x+dx),checked(z+dz)))result|=(byte)(1<<bit);bit++;}return result;}
  public static bool Same(ushort[] a,ushort[] b,byte neighborsA,byte neighborsB)
  {if(neighborsA!=neighborsB)return false;if(a==null||b==null)return a==b;if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
 }
}
