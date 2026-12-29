#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.IO;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>One material group of a chunk as plain arrays, made on a worker and handed to the graphics card by the main thread.</summary>
 public sealed class NearMesh
 {
  public int Group;public Vector3[] Vertices,Normals;public Vector4[] Tangents;public Color[] Colors;public Vector2[] Uv,Uv2,Uv3,Uv4;public int[][] Triangles;/// <summary>First texture of every part of the ground; empty for all other groups.</summary>
  public int[] Textures;
  public int TriangleCount{get{return Triangles.Sum(t=>t.Length)/3;}}
  /// <summary>Bytes of the vertices and indices as they are handed over.</summary>
  public long Bytes{get{return Vertices.Length*12L+Normals.Length*12L+Tangents.Length*16L+Colors.Length*16L+(Uv.Length+Uv2.Length+Uv3.Length+Uv4.Length)*8L+Triangles.Sum(t=>t.Length)*(Vertices.Length>65535?4L:2L);}}
  private static T[] Take<T>(ArrayListMP<T> list)where T:new(){if(list==null||list.Count==0)return new T[0];var a=new T[list.Count];Array.Copy(list.Items,a,a.Length);return a;}
  /// <summary>
  /// Grass and pictures on walls stay away: the game itself shows plants of a chunk up to 112 blocks and decals up to 41 blocks from the player,
  /// nearer than the ring at usual view distances. Null for an empty group.
  /// </summary>
  public static NearMesh From(VoxelMesh m,int group)
  {
   if(m.m_Vertices.Count==0)return null;var r=new NearMesh{Group=group,Vertices=Take(m.m_Vertices),Normals=Take(m.m_Normals),Tangents=Take(m.m_Tangents),Colors=Take(m.m_ColorVertices),Uv=Take(m.m_Uvs),Uv2=Take(m.UvsCrack),Uv3=Take(m.m_Uvs3),Uv4=Take(m.m_Uvs4)};var ground=m as VoxelMeshTerrain;
   if(ground==null){r.Triangles=new[]{Take(m.m_Indices)};r.Textures=new int[0];}else{r.Triangles=ground.submeshes.Select(s=>Take(s.triangles)).ToArray();r.Textures=ground.submeshes.Select(s=>VoxelMeshTerrain.DecodeMainTexId(s.textureIds.Data[0])).ToArray();}
   return r.Triangles.All(t=>t.Length==0)?null:r;
  }
  /// <summary>Only the triangles of blocks that can be seen from outside.</summary>
  public NearMesh Outside(Func<int,int,int,bool> visible)
  {
   var known=new Dictionary<int,bool>();var map=new int[Vertices.Length];for(int i=0;i<map.Length;i++)map[i]=-1;var kept=new List<int>();var parts=new int[Triangles.Length][];
   for(int p=0;p<parts.Length;p++)
   {
    var from=Triangles[p];var list=new List<int>(from.Length);
    for(int t=0;t+2<from.Length;t+=3)
    {
     int a=from[t],b=from[t+1],c=from[t+2];var middle=(Vertices[a]+Vertices[b]+Vertices[c])/3;if(Normals.Length==Vertices.Length)middle-=(Normals[a]+Normals[b]+Normals[c])*.01f;
     int x=Math.Max(0,Math.Min(15,(int)Math.Floor(middle.x))),y=Math.Max(0,Math.Min(255,(int)Math.Floor(middle.y))),z=Math.Max(0,Math.Min(15,(int)Math.Floor(middle.z))),key=(z*16+x)*256+y;bool show;if(!known.TryGetValue(key,out show))known.Add(key,show=visible(x,y,z));if(!show)continue;
     for(int k=0;k<3;k++){int v=from[t+k];if(map[v]<0){map[v]=kept.Count;kept.Add(v);}list.Add(map[v]);}
    }
    parts[p]=list.ToArray();
   }
   if(kept.Count==0)return null;if(kept.Count==Vertices.Length)return this;
   return new NearMesh{Group=Group,Textures=Textures,Triangles=parts,Vertices=Pick(Vertices,kept),Normals=Pick(Normals,kept),Tangents=Pick(Tangents,kept),Colors=Pick(Colors,kept),Uv=Pick(Uv,kept),Uv2=Pick(Uv2,kept),Uv3=Pick(Uv3,kept),Uv4=Pick(Uv4,kept)};
  }
  private T[] Pick<T>(T[] from,List<int> kept){if(from.Length!=Vertices.Length)return from.Length==0?from:new T[0];var a=new T[kept.Count];for(int i=0;i<a.Length;i++)a[i]=from[kept[i]];return a;}
  /// <summary>Main thread. The arrays are not needed afterwards; no copy stays in memory.</summary>
  public Mesh Upload()
  {
   var mesh=new Mesh{name="IWE near chunk",indexFormat=Vertices.Length>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};mesh.vertices=Vertices;if(Uv.Length>0)mesh.uv=Uv;if(Uv2.Length>0)mesh.uv2=Uv2;if(Uv3.Length>0)mesh.uv3=Uv3;if(Uv4.Length>0)mesh.uv4=Uv4;if(Colors.Length>0)mesh.colors=Colors;
   mesh.subMeshCount=Triangles.Length;for(int i=0;i<Triangles.Length;i++)mesh.SetTriangles(Triangles[i],i,false);mesh.RecalculateBounds();if(Normals.Length>0)mesh.normals=Normals;else mesh.RecalculateNormals();if(Tangents.Length>0)mesh.tangents=Tangents;else if(Group==5)mesh.RecalculateTangents();
   // The same packing of vertices as for a loaded chunk.
   mesh.RecalculateUVDistributionMetrics(1e-9f);GameUtils.SetMeshVertexAttributes(mesh,false);mesh.UploadMeshData(true);return mesh;
  }
  /// <summary>Which blocks of width x depth chunks are seen from outside. Only air and plants are open; windows and doors close a room.</summary>
  public static BuildingHull Outline(long x0,long z0,int width,int depth,Func<ChunkCoordinate,StaticBlockSnapshot> read)
  {
   var all=new StaticBlockSnapshot[width*depth];for(int z=0;z<depth;z++)for(int x=0;x<width;x++)all[z*width+x]=read(new ChunkCoordinate(x0+x,z0+z));int top=1;foreach(var s in all)for(int i=0;i<65536;i++)if(s.Blocks[i].Raw!=0&&(i&255)>=top)top=(i&255)+1;top=Math.Min(256,top+1);
   return new BuildingHull(width*16,top,depth*16,(x,y,z)=>{var block=new BlockValue{rawData=all[(z>>4)*width+(x>>4)].At(x&15,y,z&15).Raw};if(block.isair)return true;if(block.isTerrain||block.ischild)return false;var shape=block.Block.shape;return !(shape is BlockShapeNew)&&!(shape is BlockShapeCube)&&(!(shape is BlockShapeModelEntity)||block.Block.IsTerrainDecoration);});
  }
  private const int Most=1000000;
  private static int Size(BinaryReader r){int n=r.ReadInt32();if(n<0||n>Most)throw new InvalidDataException("Mesh size");return n;}
  private static void Put(BinaryWriter w,Vector2[] a){w.Write(a.Length);foreach(var v in a){w.Write(v.x);w.Write(v.y);}}
  private static void Put(BinaryWriter w,Vector3[] a){w.Write(a.Length);foreach(var v in a){w.Write(v.x);w.Write(v.y);w.Write(v.z);}}
  private static Vector2[] Pairs(BinaryReader r){var a=new Vector2[Size(r)];for(int i=0;i<a.Length;i++)a[i]=new Vector2(r.ReadSingle(),r.ReadSingle());return a;}
  private static Vector3[] Points(BinaryReader r){var a=new Vector3[Size(r)];for(int i=0;i<a.Length;i++)a[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());return a;}
  public void Write(BinaryWriter w)
  {
   w.Write((byte)Group);Put(w,Vertices);Put(w,Normals);w.Write(Tangents.Length);foreach(var t in Tangents){w.Write(t.x);w.Write(t.y);w.Write(t.z);w.Write(t.w);}w.Write(Colors.Length);foreach(var c in Colors){w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);}Put(w,Uv);Put(w,Uv2);Put(w,Uv3);Put(w,Uv4);
   w.Write(Triangles.Length);foreach(var t in Triangles){w.Write(t.Length);foreach(int i in t)w.Write(i);}w.Write(Textures.Length);foreach(int t in Textures)w.Write(t);
  }
  public static NearMesh Read(BinaryReader r)
  {
   var m=new NearMesh{Group=r.ReadByte(),Vertices=Points(r),Normals=Points(r)};m.Tangents=new Vector4[Size(r)];for(int i=0;i<m.Tangents.Length;i++)m.Tangents[i]=new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());m.Colors=new Color[Size(r)];for(int i=0;i<m.Colors.Length;i++)m.Colors[i]=new Color(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());m.Uv=Pairs(r);m.Uv2=Pairs(r);m.Uv3=Pairs(r);m.Uv4=Pairs(r);
   m.Triangles=new int[Size(r)][];for(int p=0;p<m.Triangles.Length;p++){var t=new int[Size(r)];for(int i=0;i<t.Length;i++){t[i]=r.ReadInt32();if(t[i]<0||t[i]>=m.Vertices.Length)throw new InvalidDataException("Mesh index");}m.Triangles[p]=t;}m.Textures=new int[Size(r)];for(int i=0;i<m.Textures.Length;i++)m.Textures[i]=r.ReadInt32();if(m.Group>5)throw new InvalidDataException("Mesh group");return m;
  }
 }
 internal struct NearPiece{public Mesh Mesh;public int Group;public int[] Textures;public Bounds Bounds;public long Triangles,Bytes;}
}
#endif
