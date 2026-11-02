using System;
namespace InfiniteWorld.Generation
{
 /// <summary>Finite M5 sampling envelope, not a declaration that terrain is loaded or safe to enter.</summary>
 public sealed class WorldExpansionWindow
 {
  public const string Canonical="IWE-EXPANSION-1\nbootstrap=4096\nsamplingMin=-3072\nsamplingMax=3072\nprobeChunkX=128\nprobeChunkZ=0\nadmission=closed\n";
  public const string Identity="m5-e3072-closed-v1";
  public const int Min=-3072,Max=3072;
  public WorldExpansionWindow(CoherentProfile profile,string configuration)
  {
   if(profile==null||profile.MinX!=-2048||profile.MinZ!=-2048||profile.MaxX!=2048||profile.MaxZ!=2048)throw new ArgumentException("Expansion requires a centered 4096 bootstrap.");
   if(configuration!=Canonical)throw new ArgumentException("Unreviewed expansion configuration.");
  }
  public bool Contains(long x,long z){return x>=Min&&x<Max&&z>=Min&&z<Max;}
  public bool ContainsEdge(long x,long z){return x>=Min&&x<=Max&&z>=Min&&z<=Max;}
  public bool IntersectsTile(long x,long z,int size)
  {if(size<1)throw new ArgumentOutOfRangeException("size");decimal ox=(decimal)x*size,oz=(decimal)z*size;return ox<Max&&ox+size>Min&&oz<Max&&oz+size>Min;}
  public bool ContainsTile(long x,long z,int size)
  {if(size<1)throw new ArgumentOutOfRangeException("size");decimal ox=(decimal)x*size,oz=(decimal)z*size;return ox>=Min&&ox+size<=Max&&oz>=Min&&oz+size<=Max;}
 }
}
