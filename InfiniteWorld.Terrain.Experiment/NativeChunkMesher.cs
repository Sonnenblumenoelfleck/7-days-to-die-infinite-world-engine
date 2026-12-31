#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Meshes of a chunk exactly as the game builds them, for chunks the game has not loaded. The block data goes into chunk objects that belong to no
 /// world, the light processor and the mesh generator of the game do the rest: ground, block faces, decorations of blocks, water, plants, colours, light.
 /// One instance belongs to one worker. Nothing here touches loaded chunks or objects of Unity.
 /// </summary>
 public sealed class NativeChunkMesher:IChunkAccess
 {
  public const int Layers=16;
  private readonly Dictionary<ChunkCoordinate,ChunkFill> chunks=new Dictionary<ChunkCoordinate,ChunkFill>();private readonly Stack<ChunkFill> spare=new Stack<ChunkFill>();private readonly List<ChunkFill> used=new List<ChunkFill>();
  private readonly ChunkCacheNeighborChunks near;private readonly ChunkCacheNeighborBlocks blocks;private readonly MeshGeneratorMC2 generator;private readonly MeshGenerator faces;private readonly ChunkFill[] around=new ChunkFill[9];private readonly ulong[] busy=new ulong[1024];private readonly LightProcessor light;private readonly MeshTangents tangents=new MeshTangents();private readonly ChunkFill.Tools tools=new ChunkFill.Tools();private VoxelMesh[] work;
  /// <summary>Milliseconds of the last call: block data, light, meshes.</summary>
  public double FillMs,LightMs,MeshMs;
  public NativeChunkMesher(){near=new ChunkCacheNeighborChunks(this);blocks=new ChunkCacheNeighborBlocks(near);generator=new MeshGeneratorMC2(blocks,near);faces=new MeshGenerator(blocks);light=new LightProcessor(this);}
  /// <summary>
  /// Builds width x depth chunks. They share one border of neighbours, which are needed for hidden faces, for the ground at the seam and for light that
  /// comes in from the side; light reaches at most 15 blocks, so one border is exact. The meshes handed to "done" are used again for the next chunk.
  /// </summary>
  public void Build(ChunkCoordinate first,int width,int depth,Func<ChunkCoordinate,StaticBlockSnapshot> read,CancellationToken token,Func<ChunkCoordinate,bool> wanted,Action<ChunkCoordinate,VoxelMesh[]> done)
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();
   try
   {
    for(int z=-1;z<=depth;z++)for(int x=-1;x<=width;x++){token.ThrowIfCancellationRequested();var at=new ChunkCoordinate(first.X+x,first.Z+z);var fill=spare.Count>0?spare.Pop():new ChunkFill();used.Add(fill);fill.Take(read(at),tools);chunks.Add(at,fill);}
    FillMs=clock.Elapsed.TotalMilliseconds;foreach(var c in chunks.Values){token.ThrowIfCancellationRequested();light.LightChunk(c.Chunk);}LightMs=clock.Elapsed.TotalMilliseconds-FillMs;MeshMs=0;
    for(int z=0;z<depth;z++)for(int x=0;x<width;x++)
    {
     token.ThrowIfCancellationRequested();var at=new ChunkCoordinate(first.X+x,first.Z+z);if(wanted!=null&&!wanted(at))continue;double start=clock.Elapsed.TotalMilliseconds;
     if(work==null)work=Create();foreach(var m in work)m.ClearMesh();Shape(at,token);MeshMs+=clock.Elapsed.TotalMilliseconds-start;done(at,work);
    }
   }
   catch{work=null;throw;}
   finally{near.Clear();blocks.Clear();Array.Clear(around,0,9);chunks.Clear();foreach(var f in used)spare.Push(f);used.Clear();}
  }
  private static VoxelMesh[] Create(){var meshes=new VoxelMesh[MeshDescription.meshes.Length];for(int i=0;i<meshes.Length;i++)meshes[i]=VoxelMesh.Create(i,MeshDescription.meshes[i].meshType,0);return meshes;}
  // The game goes through every block of a layer and gathers the light around it before it asks whether anything is drawn there. Air and plain ground
  // draw nothing themselves; only places next to something else can. These are found first, and the generator of the game gets nothing but them, in
  // its own order. The result is the same, vertex by vertex (tools/native-probe, "meshes" and "performance").
  private void Shape(ChunkCoordinate at,CancellationToken token)
  {
   for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++){var f=chunks[new ChunkCoordinate(at.X+x,at.Z+z)];around[(z+1)*3+x+1]=f;near[x,z]=f.Chunk;}
   var own=around[4];var west=around[3];var east=around[5];var south=around[1];var north=around[7];int wet=own.Wet|west.Wet|east.Wet|south.Wet|north.Wet;wet|=wet<<1|wet>>1;uint any=0;
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)
   {
    int i=(z*16+x)*4;ulong b0=own.Busy[i],b1=own.Busy[i+1],b2=own.Busy[i+2],b3=own.Busy[i+3];
    busy[i]=b0|b0<<1|b0>>1|b1<<63;busy[i+1]=b1|b1<<1|b1>>1|b0>>63|b2<<63;busy[i+2]=b2|b2<<1|b2>>1|b1>>63|b3<<63;busy[i+3]=b3|b3<<1|b3>>1|b2>>63;
    Join(i,x>0?own:west,x>0?i-4:i+60);Join(i,x<15?own:east,x<15?i+4:i-60);Join(i,z>0?own:south,z>0?i-64:i+960);Join(i,z<15?own:north,z<15?i+64:i-960);
    for(int l=0;l<16;l++)if((busy[i+(l>>2)]>>((l&3)*16)&0xFFFF)!=0)any|=1u<<l;
   }
   int solid=256,air=0;for(int z=0;z<17;z++)for(int x=0;x<17;x++){var f=around[(z>>4)*3+3+(x>>4)+1];int i=(z&15)*16+(x&15);solid=Math.Min(solid,f.SolidTo[i]);air=Math.Max(air,f.AirFrom[i]);}
   int height=0;for(int z=-1;z<=16;z++)for(int x=-1;x<=16;x++)height=Math.Max(height,around[((z+16)>>4)*3+((x+16)>>4)].Chunk.m_HeightMap[(z&15)*16+(x&15)]);bool cached=false;var world=new Vector3i(own.Chunk.X<<4,0,own.Chunk.Z<<4);
   for(int layer=0;layer<Layers;layer++)
   {
    token.ThrowIfCancellationRequested();int bottom=layer*16;
    if((any&1u<<layer)!=0)for(int x=0;x<16;x++)for(int z=0;z<16;z++)
    {
     int bits=(int)(busy[(z*16+x)*4+(layer>>2)]>>((layer&3)*16)&0xFFFF);if(bits==0)continue;bool whole=(wet&1<<layer)!=0;int high=15;
     while(high>=0)
     {
      while(high>=0&&(bits&1<<high)==0)high--;if(high<0)break;int low=high;if(whole){low=0;while((bits&1<<low)==0)low++;}else for(int y=high-1;y>=0&&y>=low-3;y--)if((bits&1<<y)!=0)low=y;
      faces.CreateMesh(world,UnityEngine.Vector3.zero,new Vector3i(x,bottom+low,z),new Vector3i(x,bottom+high,z),work,true,false);high=low-1;
     }
    }
    // Rows of the ground in which all corners are earth, or all are air, have no surface.
    int from=Math.Max(bottom,solid-1),to=Math.Min(Math.Min(bottom+15,254),air-1);if(from>to||height<bottom)continue;
    if(!cached){cached=true;for(int z=-1;z<=17;z++)for(int x=-1;x<=17;x++)generator.chunksCache[x+1+(z+1)*19]=around[((z+16)>>4)*3+((x+16)>>4)].Chunk;}
    generator.build(MeshGeneratorMC2.cVectorAdd,new Vector3i(0,from,0),new Vector3i(15,to,15),work[5],world);
   }
   if(cached)Array.Clear(generator.chunksCache,0,generator.chunksCache.Length);Complete(work,tangents);
  }
  private void Join(int to,ChunkFill from,int at){var b=from.Busy;busy[to]|=b[at];busy[to+1]|=b[at+1];busy[to+2]|=b[at+2];busy[to+3]|=b[at+3];}
  /// <summary>The meshes of a chunk that exists already, all by the generator of the game; for comparisons.</summary>
  public static VoxelMesh[] Mesh(Func<int,int,Chunk> chunk,MeshGeneratorMC2 generator,ChunkCacheNeighborChunks near,CancellationToken token)
  {
   var meshes=Create();var center=chunk(0,0);for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)near[x,z]=chunk(x,z);
   for(int layer=0;layer<Layers;layer++)
   {
    token.ThrowIfCancellationRequested();if(generator.IsLayerEmpty(layer))continue;
    generator.CreateMesh(new Vector3i(center.X<<4,0,center.Z<<4),UnityEngine.Vector3.zero,new Vector3i(0,layer*16,0),new Vector3i(15,layer*16+15,15),meshes,true,false);
   }
   Complete(meshes,new MeshTangents());return meshes;
  }
  private static void Complete(VoxelMesh[] meshes,MeshTangents tangents)
  {
   for(int i=0;i<meshes.Length;i++){var m=meshes[i];m.Finished();if(m.m_Uvs.Count>0&&m.m_Normals.Count>0&&m.m_Tangents.Count==0)tangents.Add(m,i==5);}
  }
  private Chunk Find(int x,int z){ChunkFill c;return chunks.TryGetValue(new ChunkCoordinate(x,z),out c)?c.Chunk:null;}
  IChunk IChunkAccess.GetChunkSync(int x,int z){return Find(x,z);}
  IChunk IChunkAccess.GetChunkSync(int x,int y,int z){return Find(x,z);}
  IChunk IChunkAccess.GetChunkSync(long key){return Find(WorldChunkCache.extractX(key),WorldChunkCache.extractZ(key));}
  IChunk IChunkAccess.GetChunkSync(Vector2i at){return Find(at.x,at.y);}
  IChunk IChunkAccess.GetChunkSync(PropRef prop){return Find(prop.ChunkPos.x,prop.ChunkPos.y);}
  IChunk IChunkAccess.GetChunkSync(BlockValueRef block){return Find(block.BlockPosition.x>>4,block.BlockPosition.z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(int x,int z){return Find(x>>4,z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(int x,int y,int z){return Find(x>>4,z>>4);}
  IChunk IChunkAccess.GetChunkFromWorldPos(Vector3i at){return Find(at.x>>4,at.z>>4);}
  bool IChunkAccess.GetChunkFromWorldPos(int x,int z,ref IChunk c){c=Find(x>>4,z>>4);return c!=null;}
  bool IChunkAccess.GetChunkFromWorldPos(Vector3i at,ref IChunk c){c=Find(at.x>>4,at.z>>4);return c!=null;}
 }
 /// <summary>
 /// Utils.CalculateMeshTangents with buffers of its own. The game keeps them in static fields, because it builds meshes on one thread only: two threads at
 /// once would spoil each other's tangents, and those of loaded chunks as well.
 /// </summary>
 internal sealed class MeshTangents
 {
  private UnityEngine.Vector3[] first=new UnityEngine.Vector3[4096],second=new UnityEngine.Vector3[4096];
  public void Add(VoxelMesh mesh,bool ignoreUvs)
  {
   int count=mesh.m_Vertices.Count,indices=mesh.m_Indices.Count;if(count>786432)return;if(first.Length<count){int size=Math.Max(count,first.Length*2);first=new UnityEngine.Vector3[size];second=new UnityEngine.Vector3[size];}else{Array.Clear(first,0,count);Array.Clear(second,0,count);}
   var list=mesh.m_Indices.Items;var points=mesh.m_Vertices.Items;var uvs=mesh.m_Uvs.Items;var a=UnityEngine.Vector2.zero;var b=a;var c=a;
   for(int i=0;i<indices;i+=3)
   {
    int i0=list[i],i1=list[i+1],i2=list[i+2];var p0=points[i0];var p1=points[i1];var p2=points[i2];if(!ignoreUvs){a=uvs[i0];b=uvs[i1];c=uvs[i2];}
    float x1=p1.x-p0.x,x2=p2.x-p0.x,y1=p1.y-p0.y,y2=p2.y-p0.y,z1=p1.z-p0.z,z2=p2.z-p0.z,s1=b.x-a.x,s2=c.x-a.x,t1=b.y-a.y,t2=c.y-a.y,area=s1*t2-s2*t1,r=area==0f?0f:1f/area;
    float ux=(t2*x1-t1*x2)*r,uy=(t2*y1-t1*y2)*r,uz=(t2*z1-t1*z2)*r,vx=(s1*x2-s2*x1)*r,vy=(s1*y2-s2*y1)*r,vz=(s1*z2-s2*z1)*r;
    Sum(first,i0,ux,uy,uz);Sum(first,i1,ux,uy,uz);Sum(first,i2,ux,uy,uz);Sum(second,i0,vx,vy,vz);Sum(second,i1,vx,vy,vz);Sum(second,i2,vx,vy,vz);
   }
   var normals=mesh.m_Normals.Items;int at=mesh.m_Tangents.Alloc(count);var result=mesh.m_Tangents.Items;
   for(int i=0;i<count;i++){var n=normals[i];var t=first[i];UnityEngine.Vector3.OrthoNormalize(ref n,ref t);result[at++]=new UnityEngine.Vector4(t.x,t.y,t.z,UnityEngine.Vector3.Dot(UnityEngine.Vector3.Cross(n,t),second[i])<0f?-1f:1f);}
  }
  private static void Sum(UnityEngine.Vector3[] to,int i,float x,float y,float z){to[i].x+=x;to[i].y+=y;to[i].z+=z;}
 }
 /// <summary>
 /// A chunk object for the mesh generator, filled again and again. It is in no cache, has no entities and is never saved. The blocks are written straight
 /// into the layers of the game (4 blocks high, x+z*16+(y&amp;3)*256), with the result that SetBlockRaw, SetDensity, SetWaterRaw, RecalcHeights, OnDecorated and
 /// RefreshSunlight would have; uniform layers stay uniform, because the mesh generator skips them.
 /// </summary>
 internal sealed class ChunkFill
 {
  // One set per worker: what is known about each different voxel, and the voxels in the order of the layers.
  internal sealed class Tools
  {
   public struct Kind{public byte B0,B1,B2,B3,Density,Opacity;public bool Air,Terrain,Solid,Odd,Quiet;public int Damage,Water;public long Textures;}
   public Kind[] Kinds=new Kind[256];public readonly ushort[] Cells=new ushort[65536];public readonly byte[] Light=new byte[65536];public readonly Stack<CBCLayer> Layers=new Stack<CBCLayer>();public readonly Stack<ChunkBlockLayer> Blocks=new Stack<ChunkBlockLayer>();
   public CBCLayer Layer(){return Layers.Count>0?Layers.Pop():new CBCLayer();}
  }
  public readonly Chunk Chunk=new Chunk();
  /// <summary>256 bits per column: places that are neither empty air nor plain ground.</summary>
  public readonly ulong[] Busy=new ulong[1024];/// <summary>One bit per 16 layers that hold water.</summary>
  public int Wet;/// <summary>Per column: all below is earth, all from here on is air.</summary>
  public readonly short[] SolidTo=new short[256],AirFrom=new short[256];
  public void Take(StaticBlockSnapshot s,Tools t)
  {
   var c=Chunk;c.X=checked((int)s.Chunk.X);c.Z=checked((int)s.Chunk.Z);if(t.Kinds.Length<s.Kinds)t.Kinds=new Tools.Kind[Math.Max(s.Kinds,t.Kinds.Length*2)];var kinds=t.Kinds;for(int k=0;k<s.Kinds;k++)kinds[k]=Read(s.Voxel(k));
   // Above "top" all voxels are number 0. Normally that is air; anything else is spread out like the rest.
   int top=s.Top;bool open=kinds[0].Air&&!kinds[0].Odd&&kinds[0].Opacity==0&&kinds[0].Density==(byte)MarchingCubes.DensityAir;int high=open?(top+3)&~3:256;var from=s.Cells;var cells=t.Cells;var light=t.Light;Array.Clear(Busy,0,1024);Wet=0;
   for(int i=0;i<256;i++)
   {
    int at=i*top,y;for(y=0;y<top;y++)cells[y*256+i]=from[at+y];for(;y<high;y++)cells[y*256+i]=0;if(high==256&&!kinds[cells[255*256+i]].Air)cells[255*256+i]=checked((ushort)Uncovered(s,t,cells[255*256+i]));kinds=t.Kinds;
    int run=0;while(run<high&&kinds[cells[run*256+i]].Density>127)run++;SolidTo[i]=(short)run;run=high;while(run>0&&kinds[cells[(run-1)*256+i]].Density<128)run--;AirFrom[i]=(short)run;
    for(y=0;y<high;y++){ref var k=ref kinds[cells[y*256+i]];if(k.Quiet)continue;Busy[i*4+(y>>6)]|=1UL<<(y&63);if(k.Water!=0)Wet|=1<<(y>>4);}
    int ground=0,height=0;for(y=high-1;y>=0;y--){ref var k=ref kinds[cells[y*256+i]];if(height==0&&(!k.Air||k.Water>195))height=y;if(k.Terrain){ground=y;break;}}
    c.m_HeightMap[i]=(byte)height;c.m_TerrainHeight[i]=(byte)ground;
    // Chunk.RefreshSunlight. A block that ends the light keeps the full value itself, ground excepted.
    int sun=15;for(y=high-1;y>=0;y--){ref var k=ref kinds[cells[y*256+i]];if(k.Opacity==0){light[y*256+i]=(byte)sun;continue;}if(k.Terrain){light[y*256+i]=(byte)sun;sun-=k.Opacity;if(sun<=0)break;}else{sun-=k.Opacity;if(sun<=0){light[y*256+i]=15;break;}light[y*256+i]=(byte)sun;}}
    for(y--;y>=0;y--)light[y*256+i]=0;
   }
   Buffer.BlockCopy(s.Biomes,0,c.m_Biomes,0,256);
   // Every column of an IWE world carries this bit: its materials are the blocks, not the picture of a finite world.
   for(int i=0;i<c.m_bTopSoilBroken.Length;i++)c.m_bTopSoilBroken[i]=255;
   for(int layer=0;layer<64;layer++){if(layer*4<high)Layer(c,layer,cells,kinds,light,t);else Empty(c,layer,kinds[0],t);}
   // The blue vertex colour carries the stability of a block; standing blocks have 14 or 15 of 15.
   c.chnStability.Clear(15);c.bEmptyDirty=true;
  }
  // The highest layer of a chunk takes no blocks, only density, texture and water.
  private static int Uncovered(StaticBlockSnapshot s,Tools t,int kind){int k=s.Kinds+kind;if(t.Kinds.Length<=k)Array.Resize(ref t.Kinds,Math.Max(k+1,s.Kinds*2));var v=s.Voxel(kind);v.Raw=0;v.Damage=0;t.Kinds[k]=Read(v);return k;}
  private static Tools.Kind Read(StaticVoxel v)
  {
   var b=new BlockValue{rawData=v.Raw,damage=v.Damage};var block=v.Raw==0?null:b.Block;var k=new Tools.Kind{Density=(byte)v.Density,Textures=v.Textures,Water=v.WaterMass};
   if(block!=null&&b.isWater){block=null;if(k.Water==0)k.Water=WaterValue.Full.GetMass();}
   if(block==null)k.Air=true;else{k.B0=(byte)v.Raw;k.B1=(byte)(v.Raw>>8);k.B2=(byte)(v.Raw>>16);k.B3=(byte)(v.Raw>>24);k.Air=b.isair;k.Terrain=b.isTerrain;k.Opacity=(byte)block.lightOpacity;k.Damage=b.ischild?0:(ushort)v.Damage;if(!WaterUtils.CanWaterFlowThrough(b))k.Water=0;}
   k.Solid=!k.Air;k.Odd=k.Damage!=0||k.Water!=0||k.Textures!=0;k.Quiet=k.Water==0&&(block==null||k.Air||k.Terrain&&block.shape is BlockShapeTerrain&&!b.hasdecal);return k;
  }
  private static void Free(ChunkBlockChannel channel,int layer,Tools t){for(int i=layer*channel.bytesPerVal;i<(layer+1)*channel.bytesPerVal;i++){var old=channel.layers[i];if(old==null)continue;channel.layers[i]=null;if(t.Layers.Count<8192)t.Layers.Push(old);}}
  private static void Same(ChunkBlockChannel channel,int layer,long value,Tools t){Free(channel,layer,t);channel.setSameValue(layer*channel.bytesPerVal,value);}
  private static void Empty(Chunk c,int layer,Tools.Kind k,Tools t)
  {
   Drop(c,layer,t);Same(c.chnDensity,layer,k.Density,t);Same(c.chnLight,layer,15,t);Same(c.chnDamage,layer,k.Damage,t);Same(c.chnWater,layer,k.Water,t);Same(c.chnTextures[0],layer,k.Textures,t);
  }
  private static void Drop(Chunk c,int layer,Tools t){var old=c.m_BlockLayers[layer];if(old==null)return;c.m_BlockLayers[layer]=null;old.Reset();if(t.Blocks.Count<4096)t.Blocks.Push(old);}
  private static void Layer(Chunk c,int layer,ushort[] cells,Tools.Kind[] kinds,byte[] light,Tools t)
  {
   int start=layer*1024,first=cells[start],n=1;while(n<1024&&cells[start+n]==first)n++;ref var f=ref kinds[first];
   if(n==1024){Empty(c,layer,f,t);if(f.Solid)Solid(c,layer,t).Fill((uint)(f.B0|f.B1<<8|f.B2<<16|f.B3<<24));}
   else
   {
    Drop(c,layer,t);var density=Data(c.chnDensity,layer,0,t);byte[] low=null,up=null;ChunkBlockLayer blocks=null;bool odd=false,equal=true,ground=true;byte value=f.Density;
    for(int i=0;i<1024;i++)
    {
     ref var k=ref kinds[cells[start+i]];density[i]=k.Density;equal&=k.Density==value;odd|=k.Odd;if(!k.Solid)continue;
     if(blocks==null){blocks=Solid(c,layer,t);low=blocks.m_Lower8Bits=blocks.allocArray8Bit(true,0);}low[i]=k.B0;ground&=k.Terrain;blocks.blockRefCount++;
     if((k.B1|k.B2|k.B3)!=0){if(up==null)up=blocks.m_Upper24Bits=blocks.allocArray24Bit(true);up[i*3]=k.B1;up[i*3+1]=k.B2;up[i*3+2]=k.B3;}
    }
    if(equal)Same(c.chnDensity,layer,value,t);if(blocks!=null)blocks.bOnlyTerrain=ground&&blocks.blockRefCount==1024;
    if(!odd){Same(c.chnDamage,layer,0,t);Same(c.chnWater,layer,0,t);Same(c.chnTextures[0],layer,0,t);}
    else
    {
     bool damage=false,water=false,textures=false;for(int i=0;i<1024;i++){ref var k=ref kinds[cells[start+i]];damage|=k.Damage!=0;water|=k.Water!=0;textures|=k.Textures!=0;}
     Spread(c.chnDamage,damage,layer,cells,start,kinds,0,t);Spread(c.chnWater,water,layer,cells,start,kinds,1,t);Spread(c.chnTextures[0],textures,layer,cells,start,kinds,2,t);
    }
   }
   byte sun=light[start];n=1;while(n<1024&&light[start+n]==sun)n++;if(n==1024)Same(c.chnLight,layer,sun,t);else Buffer.BlockCopy(light,start,Data(c.chnLight,layer,0,t),0,1024);
  }
  private static void Spread(ChunkBlockChannel channel,bool any,int layer,ushort[] cells,int start,Tools.Kind[] kinds,int what,Tools t)
  {
   if(!any){Same(channel,layer,0,t);return;}
   for(int part=0;part<channel.bytesPerVal;part++){var data=Data(channel,layer,part,t);int shift=part*8;for(int i=0;i<1024;i++){ref var k=ref kinds[cells[start+i]];data[i]=(byte)((what==0?k.Damage:what==1?k.Water:k.Textures)>>shift);}}
  }
  private static byte[] Data(ChunkBlockChannel channel,int layer,int part,Tools t){int i=layer*channel.bytesPerVal+part;return (channel.layers[i]??(channel.layers[i]=t.Layer())).data;}
  private static ChunkBlockLayer Solid(Chunk c,int layer,Tools t){var l=t.Blocks.Count>0?t.Blocks.Pop():new ChunkBlockLayer();l.lower8BitSameValue=0;l.bOnlyTerrain=false;return c.m_BlockLayers[layer]=l;}
 }
}
#endif
