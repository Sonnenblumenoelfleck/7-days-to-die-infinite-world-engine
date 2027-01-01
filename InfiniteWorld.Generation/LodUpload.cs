using System;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// A mesh of a distant tile as the graphics card takes it: vertices one after another (position, normal, tangent of the water, texture coordinates; all in
 /// full precision) and indices of two or four bytes. A worker makes it, so that the main thread of the game only hands two blocks of memory over.
 /// </summary>
 public sealed class LodUpload
 {
  public readonly int Vertices,Stride,IndexSize;public readonly bool Tangents;public readonly byte[] Indices;/// <summary>Null after Sent.</summary>
  public byte[] Data{get;private set;}
  /// <summary>Smallest and largest corner.</summary>
  public readonly float[] Low={float.MaxValue,float.MaxValue,float.MaxValue},High={float.MinValue,float.MinValue,float.MinValue};
  public int IndexCount{get{return Indices.Length/IndexSize;}}
  private LodUpload(LodMesh m,bool tangents)
  {
   int n=Vertices=m.Vertices;Tangents=tangents;int words=tangents?12:8;Stride=words*4;int size=n*words;if(work==null||work.Length<size)work=new float[Math.Max(65536,size+size/4)];var all=work;Array.Clear(all,0,size);for(int i=0,at=0;i<n;i++)
   {
    for(int k=0;k<3;k++){float v=m.Positions[i*3+k];all[at++]=v;if(v<Low[k])Low[k]=v;if(v>High[k])High[k]=v;}
    all[at++]=m.Normals[i*3];all[at++]=m.Normals[i*3+1];all[at++]=m.Normals[i*3+2];if(tangents){all[at]=1;all[at+3]=-1;at+=4;}all[at++]=m.Uv[i*2];all[at++]=m.Uv[i*2+1];
   }
   Data=new byte[size*4];Buffer.BlockCopy(all,0,Data,0,Data.Length);IndexSize=n>65535?4:2;Indices=new byte[m.Indices.Length*IndexSize];
   if(IndexSize==4)Buffer.BlockCopy(m.Indices,0,Indices,0,Indices.Length);else for(int i=0,at=0;i<m.Indices.Length;i++){int v=m.Indices[i];Indices[at++]=(byte)v;Indices[at++]=(byte)(v>>8);}
  }
  // Work array of a worker; the largest tiles need about two megabytes.
  [ThreadStatic]private static float[] work;
  /// <summary>The vertices are on the graphics card.</summary>
  public void Sent(){Data=null;}
  /// <summary>Null for an empty mesh.</summary>
  public static LodUpload Pack(LodMesh mesh,bool tangents=false){return mesh==null||mesh.Indices.Length==0?null:new LodUpload(mesh,tangents);}
  /// <summary>
  /// Prepares everything of a tile for the main thread. The numbers in full are not needed after that; only the lists of triangles stay, because tiles
  /// close to the player choose from them.
  /// </summary>
  public static void Prepare(LodTileMeshes tile)
  {
   tile.Uploads=new[]{Pack(tile.Terrain),Pack(tile.Water,true),Pack(tile.Trees),Pack(tile.Solids)};tile.Terrain=Lists(tile.Terrain);tile.Water=Lists(tile.Water);tile.Trees=Lists(tile.Trees);tile.Solids=Lists(tile.Solids);
   var maps=new byte[tile.Controls.Length][];for(int i=0;i<maps.Length;i++)maps[i]=LodShade.Apply(tile.Controls[i].Pixels,tile.Shade);tile.Maps=maps;
  }
  private static readonly float[] none=new float[0];
  private static LodMesh Lists(LodMesh m){return m==null?null:new LodMesh(none,none,none,m.Indices,m.Parts);}
 }
}
