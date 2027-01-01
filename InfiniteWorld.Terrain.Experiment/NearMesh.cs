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
  // Arrays borrowed from the mesh generator are longer than what is in them: number of vertices and of indices per part. -1, null: the arrays are exact.
  internal int count=-1;internal int[] lengths;
  internal int Count{get{return count<0?Vertices.Length:count;}}internal int Length(int part){return lengths==null?Triangles[part].Length:lengths[part];}
  internal bool Full(Array a){return count<0?a.Length==Vertices.Length:a.Length>0;}
  private static class Nothing<T>{public static readonly T[] Array=new T[0];}
  private static T[] Borrow<T>(ArrayListMP<T> list,int n)where T:new(){return list==null||list.Count!=n?Nothing<T>.Array:list.Items;}
  /// <summary>From without copies, for a caller that is finished with the result before the generator makes the next chunk.</summary>
  internal static NearMesh Borrowed(VoxelMesh m,int group)
  {
   int n=m.m_Vertices.Count;if(n==0)return null;if(m.m_Normals.Count!=n||m.m_Tangents.Count!=n&&m.m_Tangents.Count!=0)return From(m,group);
   var r=new NearMesh{Group=group,count=n,Vertices=m.m_Vertices.Items,Normals=m.m_Normals.Items,Tangents=Borrow(m.m_Tangents,n),Colors=Borrow(m.m_ColorVertices,n),Uv=Borrow(m.m_Uvs,n),Uv2=Borrow(m.UvsCrack,n),Uv3=Borrow(m.m_Uvs3,n),Uv4=Borrow(m.m_Uvs4,n)};var ground=m as VoxelMeshTerrain;bool any=false;
   if(ground==null){r.Triangles=new[]{m.m_Indices.Items??Nothing<int>.Array};r.lengths=new[]{m.m_Indices.Count};r.Textures=Nothing<int>.Array;}
   else{int parts=ground.submeshes.Count;r.Triangles=new int[parts][];r.lengths=new int[parts];r.Textures=new int[parts];for(int i=0;i<parts;i++){var s=ground.submeshes[i];r.lengths[i]=s.triangles.Count;r.Triangles[i]=s.triangles.Items??Nothing<int>.Array;r.Textures[i]=VoxelMeshTerrain.DecodeMainTexId(s.textureIds.Data[0]);}}
   foreach(int l in r.lengths)any|=l>0;return any?r:null;
  }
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
   var known=new Dictionary<int,bool>();int all=Count;var map=new int[all];for(int i=0;i<map.Length;i++)map[i]=-1;var kept=new List<int>();var parts=new int[Triangles.Length][];
   for(int p=0;p<parts.Length;p++)
   {
    var from=Triangles[p];int length=Length(p);var list=new List<int>(length);
    for(int t=0;t+2<length;t+=3)
    {
     int a=from[t],b=from[t+1],c=from[t+2];var middle=(Vertices[a]+Vertices[b]+Vertices[c])/3;if(Full(Normals))middle-=(Normals[a]+Normals[b]+Normals[c])*.01f;
     int x=Math.Max(0,Math.Min(15,(int)Math.Floor(middle.x))),y=Math.Max(0,Math.Min(255,(int)Math.Floor(middle.y))),z=Math.Max(0,Math.Min(15,(int)Math.Floor(middle.z))),key=(z*16+x)*256+y;bool show;if(!known.TryGetValue(key,out show))known.Add(key,show=visible(x,y,z));if(!show)continue;
     for(int k=0;k<3;k++){int v=from[t+k];if(map[v]<0){map[v]=kept.Count;kept.Add(v);}list.Add(map[v]);}
    }
    parts[p]=list.ToArray();
   }
   if(kept.Count==0)return null;if(kept.Count==all)return this;
   return new NearMesh{Group=Group,Textures=Textures,Triangles=parts,Vertices=Pick(Vertices,kept),Normals=Pick(Normals,kept),Tangents=Pick(Tangents,kept),Colors=Pick(Colors,kept),Uv=Pick(Uv,kept),Uv2=Pick(Uv2,kept),Uv3=Pick(Uv3,kept),Uv4=Pick(Uv4,kept)};
  }
  private T[] Pick<T>(T[] from,List<int> kept){if(!Full(from))return Nothing<T>.Array;var a=new T[kept.Count];for(int i=0;i<a.Length;i++)a[i]=from[kept[i]];return a;}
  /// <summary>Which blocks of width x depth chunks are seen from outside. Only air and plants are open; windows and doors close a room.</summary>
  public static BuildingHull Outline(long x0,long z0,int width,int depth,Func<ChunkCoordinate,StaticBlockSnapshot> read)
  {
   var all=new StaticBlockSnapshot[width*depth];var open=new bool[all.Length][];int top=1;
   for(int z=0;z<depth;z++)for(int x=0;x<width;x++)
   {
    var s=all[z*width+x]=read(new ChunkCoordinate(x0+x,z0+z));var see=open[z*width+x]=new bool[s.Kinds];var solid=new bool[s.Kinds];for(int k=0;k<see.Length;k++){var block=new BlockValue{rawData=s.Voxel(k).Raw};solid[k]=block.rawData!=0;see[k]=Open(block);}
    if(solid[0])top=256;var cells=s.Cells;for(int c=0;c<256;c++)for(int y=s.Top-1;y>=top;y--)if(solid[cells[c*s.Top+y]]){top=y+1;break;}
   }
   top=Math.Min(256,top+1);return new BuildingHull(width*16,top,depth*16,(x,y,z)=>{int i=(z>>4)*width+(x>>4);return open[i][all[i].Kind(x&15,y,z&15)];});
  }
  private static bool Open(BlockValue block)
  {
   if(block.isair)return true;if(block.isTerrain||block.ischild)return false;var shape=block.Block.shape;return !(shape is BlockShapeNew)&&!(shape is BlockShapeCube)&&(!(shape is BlockShapeModelEntity)||block.Block.IsTerrainDecoration);
  }
 }
 /// <summary>
 /// The same mesh in the vertex format in which the game keeps its chunks on the graphics card (GameUtils.SetMeshVertexAttributes: position in full, all else
 /// in half precision). Made on a worker, so that the main thread only copies two blocks of memory; also the form of the cache files.
 /// </summary>
 public sealed class PackedMesh
 {
  private const int Most=1000000,Fixed=28;private static readonly UnityEngine.Rendering.MeshUpdateFlags quiet=UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices|UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds|UnityEngine.Rendering.MeshUpdateFlags.DontNotifyMeshUsers|UnityEngine.Rendering.MeshUpdateFlags.DontResetBoneBounds;
  /// <summary>Bits of "Parts": normals, tangents, colours, then the four sets of texture coordinates.</summary>
  private const int HasNormal=1,HasTangent=2,HasColour=4,HasUv=8;
  public int Group,Count,Parts;/// <summary>Arrays from BytePool: longer than their content, which is VertexBytes and IndexBytes.</summary>
  public byte[] Vertices,Indices;public int VertexBytes,IndexBytes;public int[] Lengths,Textures;public Bounds Bounds;public Bounds[] PartBounds;/// <summary>Texture density of the four sets of coordinates, as Unity would find it.</summary>
  public float[] Density;
  public int Stride{get{return Size(Parts);}}public bool Wide{get{return Count>65535;}}
  public int TriangleCount{get{int n=0;foreach(int l in Lengths)n+=l;return n/3;}}public long Bytes{get{return (long)VertexBytes+IndexBytes;}}
  /// <summary>Gives the arrays back. Only the last user of a mesh may call it, and only once.</summary>
  public void Recycle(){var v=Vertices;var i=Indices;Vertices=Indices=null;BytePool.Return(v);BytePool.Return(i);}
  private static int Size(int parts){int n=12;for(int i=0;i<3;i++)if((parts&1<<i)!=0)n+=8;for(int i=3;i<7;i++)if((parts&1<<i)!=0)n+=4;return n;}
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]private struct Bits{[System.Runtime.InteropServices.FieldOffset(0)]public float F;[System.Runtime.InteropServices.FieldOffset(0)]public uint U;}
  /// <summary>Nearest half, ties away from zero, as the conversion inside Unity (probe "performance-halves").</summary>
  public static ushort Half(float value)
  {
   Bits b;b.U=0;b.F=value;uint u=b.U,sign=u>>16&0x8000,rest=u&0x7FFFFFFF;if(rest>=0x47800000)return (ushort)(sign|(rest>0x7F800000?0x7E00u:0x7C00u));
   if(rest<0x38800000){if(rest<0x33000000)return (ushort)sign;int shift=(int)(126-(rest>>23));uint m=rest&0x7FFFFF|0x800000,h=m>>shift,left=m&((1u<<shift)-1),half=1u<<(shift-1);if(left>=half)h++;return (ushort)(sign|h);}
   uint r=(rest-0x38000000)>>13,low=rest&0x1FFF;if(low>=0x1000)r++;return (ushort)(sign|r);
  }
  /// <param name="join">
  /// The game splits the ground of a chunk by its textures, yet draws all parts with one material, except those from 5000 on. Parts of one material
  /// become one here: the same triangles, fewer draw calls.
  /// </param>
  public static PackedMesh From(NearMesh m,bool join=true)
  {
   if(join&&m.Group==5&&m.Triangles.Length>1)m=Joined(m);
   int n=m.Count;if(n==0||!m.Full(m.Normals)||!m.Full(m.Tangents)&&m.Tangents.Length!=0)throw new InvalidOperationException("Chunk mesh without normals");
   var r=new PackedMesh{Group=m.Group,Count=n,Textures=m.Textures,Parts=HasNormal|(m.Full(m.Tangents)?HasTangent:0)|(m.Full(m.Colors)?HasColour:0)};var uvs=new[]{m.Uv,m.Uv2,m.Uv3,m.Uv4};for(int k=0;k<4;k++)if(m.Full(uvs[k]))r.Parts|=HasUv<<k;
   int stride=r.Stride,words=stride/2;var half=Room(ref halves,n*words);var place=Room(ref places,n*3);Array.Clear(half,0,n*words);int w=6;for(int i=0;i<n;i++){var v=m.Vertices[i];place[i*3]=v.x;place[i*3+1]=v.y;place[i*3+2]=v.z;}
   for(int i=0,at=w;i<n;i++,at+=words){var v=m.Normals[i];half[at]=Half(v.x);half[at+1]=Half(v.y);half[at+2]=Half(v.z);}w+=4;
   if((r.Parts&HasTangent)!=0){for(int i=0,at=w;i<n;i++,at+=words){var v=m.Tangents[i];half[at]=Half(v.x);half[at+1]=Half(v.y);half[at+2]=Half(v.z);half[at+3]=Half(v.w);}w+=4;}
   if((r.Parts&HasColour)!=0){for(int i=0,at=w;i<n;i++,at+=words){var v=m.Colors[i];half[at]=Half(v.r);half[at+1]=Half(v.g);half[at+2]=Half(v.b);half[at+3]=Half(v.a);}w+=4;}
   for(int k=0;k<4;k++)if((r.Parts&HasUv<<k)!=0){var uv=uvs[k];for(int i=0,at=w;i<n;i++,at+=words){var v=uv[i];half[at]=Half(v.x);half[at+1]=Half(v.y);}w+=2;}
   r.VertexBytes=n*stride;r.Vertices=BytePool.Rent(r.VertexBytes);Buffer.BlockCopy(half,0,r.Vertices,0,r.VertexBytes);for(int i=0;i<n;i++)Buffer.BlockCopy(place,i*12,r.Vertices,i*stride,12);
   int total=0;for(int p=0;p<m.Triangles.Length;p++)total+=m.Length(p);r.Lengths=new int[m.Triangles.Length];r.PartBounds=new Bounds[m.Triangles.Length];r.IndexBytes=total*(r.Wide?4:2);r.Indices=BytePool.Rent(r.IndexBytes);var narrow=r.Wide?null:Room(ref narrows,total);int put=0;
   var all=Bounds3.Empty;for(int i=0;i<n;i++)all.Add(m.Vertices[i]);r.Bounds=all.Box;
   for(int p=0;p<m.Triangles.Length;p++){var t=m.Triangles[p];int length=m.Length(p);r.Lengths[p]=length;var box=Bounds3.Empty;for(int i=0;i<length;i++)box.Add(m.Vertices[t[i]]);r.PartBounds[p]=box.Box;if(r.Wide)Buffer.BlockCopy(t,0,r.Indices,put*4,length*4);else for(int i=0;i<length;i++)narrow[put+i]=(ushort)t[i];put+=length;}
   if(!r.Wide)Buffer.BlockCopy(narrow,0,r.Indices,0,r.IndexBytes);r.Density=Densities(m,uvs,total/3);return r;
  }
  // Work arrays of a worker. Ones for unusually large meshes are not kept.
  [ThreadStatic]private static ushort[] halves,narrows;[ThreadStatic]private static float[] places;[ThreadStatic]private static int[][] joined;
  private static T[] Room<T>(ref T[] kept,int n){if(kept!=null&&kept.Length>=n)return kept;var a=new T[Math.Max(4096,n+n/4)];if(a.Length<=2097152)kept=a;return a;}
  [ThreadStatic]private static TextureDensity density;
  private static float[] Densities(NearMesh m,Vector2[][] uvs,int triangles)
  {
   var d=density??(density=new TextureDensity());var result=new[]{TextureDensity.None,TextureDensity.None,TextureDensity.None,TextureDensity.None};d.Mesh(triangles);
   for(int p=0;p<m.Triangles.Length;p++){var part=m.Triangles[p];int length=m.Length(p);for(int i=0;i+2<length;i+=3){var a=m.Vertices[part[i]];var b=m.Vertices[part[i+1]];var c=m.Vertices[part[i+2]];d.World(b.x-a.x,b.y-a.y,b.z-a.z,c.x-a.x,c.y-a.y,c.z-a.z);}}d.Ready();
   for(int k=0;k<4;k++)
   {
    var uv=uvs[k];if(!m.Full(uv))continue;d.Begin();for(int p=0;p<m.Triangles.Length;p++){var part=m.Triangles[p];int length=m.Length(p);for(int i=0;i+2<length;i+=3){var a=uv[part[i]];var b=uv[part[i+1]];var c=uv[part[i+2]];d.Texture(Math.Abs((b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x))*.5f);}}result[k]=d.End();
   }
   return result;
  }
  private static NearMesh Joined(NearMesh m)
  {
   var rooms=joined??(joined=new int[2][]);var parts=new List<int[]>(2);var textures=new List<int>(2);var lengths=new List<int>(2);
   for(int other=0;other<2;other++)
   {
    int all=0,found=0,first=-1;for(int i=0;i<m.Triangles.Length;i++)if(m.Textures[i]>=5000==(other==1)){all+=m.Length(i);found++;if(first<0)first=i;}if(found==0)continue;
    if(found==1)parts.Add(m.Triangles[first]);else{var to=Room(ref rooms[other],all);int at=0;for(int i=first;i<m.Triangles.Length;i++)if(m.Textures[i]>=5000==(other==1)){int length=m.Length(i);Array.Copy(m.Triangles[i],0,to,at,length);at+=length;}parts.Add(to);}lengths.Add(all);textures.Add(m.Textures[first]);
   }
   return new NearMesh{Group=m.Group,count=m.count,lengths=lengths.ToArray(),Vertices=m.Vertices,Normals=m.Normals,Tangents=m.Tangents,Colors=m.Colors,Uv=m.Uv,Uv2=m.Uv2,Uv3=m.Uv3,Uv4=m.Uv4,Triangles=parts.ToArray(),Textures=textures.ToArray()};
  }
  private struct Bounds3{private Vector3 low,high;private bool any;public static Bounds3 Empty{get{return new Bounds3();}}public void Add(Vector3 v){if(!any){low=high=v;any=true;return;}if(v.x<low.x)low.x=v.x;else if(v.x>high.x)high.x=v.x;if(v.y<low.y)low.y=v.y;else if(v.y>high.y)high.y=v.y;if(v.z<low.z)low.z=v.z;else if(v.z>high.z)high.z=v.z;}public Bounds Box{get{return new Bounds((low+high)*.5f,high-low);}}}
  /// <summary>Main thread. The arrays are not needed afterwards; no copy stays in memory.</summary>
  public Mesh Upload(){var mesh=Create();mesh.UploadMeshData(true);return mesh;}
  // Unity derives the texture density from every triangle, which took three quarters of the hand-over. The worker knows the value already (TextureDensity).
  // There is no way to set it, but Unity keeps it when the contents of a mesh change: one triangle that has exactly this density goes first.
  private static readonly float[] first=new float[33];private static readonly ushort[] firstIndices={0,1,2};private static readonly UnityEngine.Rendering.VertexAttributeDescriptor[] firstLayout=First();
  private static UnityEngine.Rendering.VertexAttributeDescriptor[] First(){var l=new UnityEngine.Rendering.VertexAttributeDescriptor[5];l[0]=new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Position,UnityEngine.Rendering.VertexAttributeFormat.Float32,3);for(int i=0;i<4;i++)l[i+1]=new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.TexCoord0+i,UnityEngine.Rendering.VertexAttributeFormat.Float32,2);return l;}
  private void SetDensity(Mesh mesh)
  {
   float most=1;foreach(float d in Density)most=Math.Max(most,d);float leg=(float)Math.Sqrt(2.0*most);first[11]=leg;first[23]=leg;for(int k=0;k<4;k++){float side=(float)Math.Sqrt(2.0*most/Density[k]);first[11+3+k*2]=side;first[22+3+k*2+1]=side;}
   mesh.SetVertexBufferParams(3,firstLayout);mesh.SetVertexBufferData(first,0,0,33,0,quiet);mesh.SetIndexBufferParams(3,UnityEngine.Rendering.IndexFormat.UInt16);mesh.SetIndexBufferData(firstIndices,0,0,3,quiet);mesh.subMeshCount=1;mesh.SetSubMesh(0,new UnityEngine.Rendering.SubMeshDescriptor(0,3),quiet);mesh.RecalculateUVDistributionMetrics(1e-9f);
  }
  internal Mesh Create()
  {
   var mesh=new Mesh{name="IWE near chunk"};SetDensity(mesh);var layout=layouts[Parts]??(layouts[Parts]=Layout(Parts));mesh.SetVertexBufferParams(Count,layout);mesh.SetVertexBufferData(Vertices,0,0,VertexBytes,0,quiet);int size=Wide?4:2;
   mesh.SetIndexBufferParams(IndexBytes/size,Wide?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16);mesh.SetIndexBufferData(Indices,0,0,IndexBytes,quiet);mesh.subMeshCount=Lengths.Length;int start=0;
   for(int i=0;i<Lengths.Length;i++){mesh.SetSubMesh(i,new UnityEngine.Rendering.SubMeshDescriptor(start,Lengths[i],MeshTopology.Triangles){bounds=PartBounds[i],firstVertex=0,vertexCount=Count},quiet);start+=Lengths[i];}
   mesh.bounds=Bounds;return mesh;
  }
  private static readonly UnityEngine.Rendering.VertexAttributeDescriptor[][] layouts=new UnityEngine.Rendering.VertexAttributeDescriptor[128][];
  private static UnityEngine.Rendering.VertexAttributeDescriptor[] Layout(int parts)
  {
   var list=new List<UnityEngine.Rendering.VertexAttributeDescriptor>{new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Position,UnityEngine.Rendering.VertexAttributeFormat.Float32,3)};var wide=new[]{UnityEngine.Rendering.VertexAttribute.Normal,UnityEngine.Rendering.VertexAttribute.Tangent,UnityEngine.Rendering.VertexAttribute.Color};
   for(int i=0;i<3;i++)if((parts&1<<i)!=0)list.Add(new UnityEngine.Rendering.VertexAttributeDescriptor(wide[i],UnityEngine.Rendering.VertexAttributeFormat.Float16,4));for(int i=0;i<4;i++)if((parts&HasUv<<i)!=0)list.Add(new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.TexCoord0+i,UnityEngine.Rendering.VertexAttributeFormat.Float16,2));return list.ToArray();
  }
  // Neighbouring vertices of a chunk are alike. Each byte of a vertex is stored as a row of its own, as the difference to the vertex before; the same with
  // the indices. That loses nothing and leaves long runs of zeros, which the fastest compression handles well.
  private static void Split(byte[] from,int length,byte[] to,ref int at,int stride){int n=length/stride;for(int b=0;b<stride;b++){byte last=0;for(int i=0,k=b;i<n;i++,k+=stride){byte v=from[k];to[at++]=(byte)(v-last);last=v;}}}
  private static void Join(byte[] from,ref int at,byte[] to,int length,int stride){int n=length/stride;for(int b=0;b<stride;b++){byte last=0;for(int i=0,k=b;i<n;i++,k+=stride){last+=from[at++];to[k]=last;}}}
  internal int StoredSize{get{return Fixed+16+24+Lengths.Length*28+Textures.Length*4+VertexBytes+IndexBytes;}}
  private static void Put(byte[] to,ref int at,int v){to[at++]=(byte)v;to[at++]=(byte)(v>>8);to[at++]=(byte)(v>>16);to[at++]=(byte)(v>>24);}
  private static int Get(byte[] from,ref int at){if(at>from.Length-4)throw new InvalidDataException("Mesh length");int v=from[at]|from[at+1]<<8|from[at+2]<<16|from[at+3]<<24;at+=4;return v;}
  private static void Put(byte[] to,ref int at,Bounds b){Put(to,ref at,b.center);Put(to,ref at,b.extents);}private static void Put(byte[] to,ref int at,Vector3 v){for(int i=0;i<3;i++){Bits x;x.U=0;x.F=v[i];Put(to,ref at,(int)x.U);}}
  private static Bounds Box(byte[] from,ref int at){var b=new Bounds();b.center=Place(from,ref at);b.extents=Place(from,ref at);return b;}private static Vector3 Place(byte[] from,ref int at){var v=new Vector3();for(int i=0;i<3;i++){Bits x;x.F=0;x.U=(uint)Get(from,ref at);v[i]=x.F;}return v;}
  internal void Store(byte[] to,ref int at)
  {
   Put(to,ref at,Group);Put(to,ref at,Count);Put(to,ref at,Parts);Put(to,ref at,VertexBytes);Put(to,ref at,IndexBytes);Put(to,ref at,Lengths.Length);Put(to,ref at,Textures.Length);foreach(float d in Density){Bits x;x.U=0;x.F=d;Put(to,ref at,(int)x.U);}Put(to,ref at,Bounds);for(int i=0;i<Lengths.Length;i++){Put(to,ref at,Lengths[i]);Put(to,ref at,PartBounds[i]);}foreach(int t in Textures)Put(to,ref at,t);
   Split(Vertices,VertexBytes,to,ref at,Stride);Split(Indices,IndexBytes,to,ref at,Wide?4:2);
  }
  internal static PackedMesh Load(byte[] from,ref int at)
  {
   var m=new PackedMesh{Group=Get(from,ref at),Count=Get(from,ref at),Parts=Get(from,ref at)};int vertices=Get(from,ref at),indices=Get(from,ref at),parts=Get(from,ref at),textures=Get(from,ref at);
   if(m.Group<0||m.Group>5||m.Count<1||m.Count>Most||m.Parts<0||m.Parts>127||vertices!=(long)m.Count*m.Stride||indices<0||parts<1||parts>4096||textures!=0&&textures!=parts||(long)at+16+24+parts*28+textures*4+vertices+indices>from.Length)throw new InvalidDataException("Mesh header");
   m.Density=new float[4];for(int i=0;i<4;i++){Bits x;x.F=0;x.U=(uint)Get(from,ref at);if(!(x.F>0)||float.IsInfinity(x.F))throw new InvalidDataException("Mesh density");m.Density[i]=x.F;}
   m.Bounds=Box(from,ref at);m.Lengths=new int[parts];m.PartBounds=new Bounds[parts];long total=0;for(int i=0;i<parts;i++){int l=Get(from,ref at);if(l<0||l%3!=0)throw new InvalidDataException("Mesh part");total+=l;m.Lengths[i]=l;m.PartBounds[i]=Box(from,ref at);}if(total*(m.Wide?4:2)!=indices)throw new InvalidDataException("Mesh parts");
   m.Textures=new int[textures];for(int i=0;i<textures;i++)m.Textures[i]=Get(from,ref at);m.VertexBytes=vertices;m.Vertices=BytePool.Rent(vertices);Join(from,ref at,m.Vertices,vertices,m.Stride);m.IndexBytes=indices;m.Indices=BytePool.Rent(indices);Join(from,ref at,m.Indices,indices,m.Wide?4:2);
   // An index outside the vertices would be read past the end by the graphics card, so every one is checked even though the file has a checksum.
   if(m.Wide){for(int i=0;i<indices;i+=4)if((uint)(m.Indices[i]|m.Indices[i+1]<<8|m.Indices[i+2]<<16|m.Indices[i+3]<<24)>=(uint)m.Count)throw new InvalidDataException("Mesh index");}else for(int i=0;i<indices;i+=2)if((m.Indices[i]|m.Indices[i+1]<<8)>=m.Count)throw new InvalidDataException("Mesh index");
   return m;
  }
 }
 internal struct NearPiece{public Mesh Mesh;public int Parts;public int Group;public int[] Textures;public Bounds Bounds;public long Triangles,Bytes;}
}
#endif
