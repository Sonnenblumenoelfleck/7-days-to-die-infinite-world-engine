using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Plain geometry arrays (x,y,z triples, u,v pairs), ready for one upload.</summary>
 public sealed class LodMesh
 {
  public static readonly LodMesh Empty=new LodMesh(new float[0],new float[0],new float[0],new int[0]);
  public readonly float[] Positions,Normals,Uv;public readonly int[] Indices;public int Vertices{get{return Positions.Length/3;}}public int Triangles{get{return Indices.Length/3;}}
  /// <summary>Start of every part in Indices and the end of the last one, or null. See LodSwitch.</summary>
  public readonly int[] Parts;
  public LodMesh(float[] positions,float[] normals,float[] uv,int[] indices,int[] parts=null){Positions=positions;Normals=normals;Uv=uv;Indices=indices;Parts=parts;}
 }
 /// <summary>Authoritative state of one saved or changed chunk, laid over the generated tile.</summary>
 public sealed class LodChunkEdit
 {
  /// <summary>16x16 ground heights; null while the chunk's data is still on its way.</summary>
  public float[] Heights;
  /// <summary>16x16 texture layers of the ground, or null.</summary>
  public byte[] Layers;
  /// <summary>16x16 water surface heights, NaN where dry, or null for a dry chunk.</summary>
  public float[] Water;public byte[] TreeX,TreeZ,TreeSpecies;
  /// <summary>Buildings and other structures of the chunk with absolute heights, or null.</summary>
  public LodMass Mass;
  public bool Pending{get{return Heights==null;}}
 }
 public sealed class LodMeshOptions
 {
  /// <summary>Height error in blocks at which a triangle is split. Errors of nested splits add up; the drawn surface stays within twice this value.</summary>
  public double Error=1;
  /// <summary>Chunks whose ground, water or trees are drawn by something more detailed.</summary>
  public Func<ChunkCoordinate,bool> TerrainHidden,WaterHidden,TreesHidden,BuildingsHidden;public bool AnyTerrainHidden,AnyWaterHidden,AnyTreesHidden,AnyBuildingsHidden;
  /// <summary>Draws all chunks and sorts them, so that each can be shown and hidden later. The masks are ignored then.</summary>
  public bool Switchable;
  /// <summary>Shape of a catalog prefab, or null if it has nothing to show.</summary>
  public Func<int,LodMass> MassOf;
  /// <summary>Pictures of the installed tree models, or null.</summary>
  public LodImpostorSheet Impostors;
  public IDictionary<ChunkCoordinate,LodChunkEdit> Edits;
  /// <summary>Everything outside of the covered circle is left out. Null draws the whole tile.</summary>
  public LodDisc? Disc;
  /// <summary>Texture layer per material; identity if null.</summary>
  public byte[] LayerOf;
 }
 /// <summary>Weights of up to four ground textures, RGBA per lattice point. All maps of a tile add up to one.</summary>
 public sealed class LodControlMap{public readonly int[] Layers;public readonly byte[] Pixels;public LodControlMap(int[] layers,byte[] pixels){Layers=layers;Pixels=pixels;}}
 /// <summary>Everything the client uploads for one tile.</summary>
 public sealed class LodTileMeshes
 {
  public LodMesh Terrain,Water;
  /// <summary>Trees as crossing pictures of the installed models; empty without an impostor sheet.</summary>
  public LodMesh Trees;
  /// <summary>Buildings and bridges, and simple crowns for species without a picture. Coloured by LodTone.</summary>
  public LodMesh Solids;
  /// <summary>Chunks per edge that can be shown and hidden one by one; 0 for a tile that cannot.</summary>
  public int Grid;
  public byte[] Layers,Paving,PavingLayers;public int MapSize;public float SkirtDepth;public LodControlMap[] Controls;
  /// <summary>Shade of the ground per point of the texture maps and the sun it was made for, or null.</summary>
  public byte[] Shade;public LodShade Light;
  /// <summary>Ground, water, trees and solids ready for the graphics card and the texture maps with the shade in them; null until LodUpload.Prepare.</summary>
  public LodUpload[] Uploads;public byte[][] Maps;
  /// <summary>Hidden chunks that are really cut out of this ground.</summary>
  public ChunkCoordinate[] Cut;
 }
 /// <summary>
 /// Builds the meshes of a tile without Unity and without looking at neighbours.
 /// The ground is a right-triangulated irregular network: triangles stay large
 /// where the ground is even and follow ridges, terraces and banks closely. The
 /// error bound is known, so skirts are exactly as deep as a seam can open.
 /// </summary>
 public static class LodMesher
 {
  /// <summary>Error in blocks that covers the given number of pixels at the closest distance a tile is used.</summary>
  public static double ErrorFor(ProceduralTile tile,double pixels,int viewportHeight,double verticalFov){double scale=Math.Max(240,viewportHeight)/(2*Math.Tan(Math.Max(20,Math.Min(120,verticalFov))*Math.PI/360));return Math.Max(.12,pixels*Math.Max(24,tile.Size*.75-64)/scale);}
  /// <summary>A lattice coarser than a chunk cannot be divided into chunks.</summary>
  public static bool CanSwitch(LodTile tile){return tile.Step<=16;}
  internal static int Chunk(LodTile tile,double x,double z){int grid=tile.Key.Size/16;return Math.Max(0,Math.Min(grid-1,(int)Math.Floor(z/16)))*grid+Math.Max(0,Math.Min(grid-1,(int)Math.Floor(x/16)));}
  public static LodTileMeshes Build(LodTile tile,LodMeshOptions options,CancellationToken token)
  {
   if(options.Switchable&&!CanSwitch(tile))throw new ArgumentException("LOD tile cannot be divided into chunks");
   var heights=tile.Heights;var layers=new byte[tile.Materials.Length];for(int i=0;i<layers.Length;i++)layers[i]=options.LayerOf==null?tile.Materials[i]:options.LayerOf[tile.Materials[i]];byte[] paving=tile.Paving,pavingLayers=tile.PavingMaterial;
   if(pavingLayers!=null){pavingLayers=(byte[])pavingLayers.Clone();if(options.LayerOf!=null)for(int i=0;i<pavingLayers.Length;i++)pavingLayers[i]=options.LayerOf[pavingLayers[i]];}
   if(options.Edits!=null&&options.Edits.Count>0)Overlay(tile,options,ref heights,layers,ref paving);token.ThrowIfCancellationRequested();
   var result=new LodTileMeshes{Layers=layers,Paving=paving,PavingLayers=pavingLayers,MapSize=tile.Cells+1,Grid=options.Switchable?tile.Key.Size/16:0};var ground=new Ground(tile,heights,options);result.Terrain=ground.Build(out result.SkirtDepth);result.Cut=ground.Cut(tile.Key);result.Controls=Blend(layers,paving,pavingLayers);token.ThrowIfCancellationRequested();
   result.Water=LodWaterMesh.Build(tile,heights,options);LodForestMesh.Build(tile,heights,options,out result.Trees,out result.Solids);return result;
  }
  private static LodControlMap[] Blend(byte[] layers,byte[] paving,byte[] pavingLayers)
  {
   var weight=new long[256];for(int i=0;i<layers.Length;i++){int p=paving==null?0:paving[i];weight[layers[i]]+=255-p;if(p>0)weight[pavingLayers[i]]+=p;}
   // Most common textures first: the first pass then draws nearly everything.
   var palette=new List<int>();for(int i=0;i<256;i++)if(weight[i]>0)palette.Add(i);palette.Sort((a,b)=>{int c=weight[b].CompareTo(weight[a]);return c!=0?c:a-b;});var slot=new int[256];for(int i=0;i<palette.Count;i++)slot[palette[i]]=i;
   var maps=new LodControlMap[(palette.Count+3)/4];for(int m=0;m<maps.Length;m++)maps[m]=new LodControlMap(palette.GetRange(m*4,Math.Min(4,palette.Count-m*4)).ToArray(),new byte[layers.Length*4]);
   for(int i=0;i<layers.Length;i++){int p=paving==null?0:paving[i],a=slot[layers[i]];maps[a>>2].Pixels[i*4+(a&3)]+=(byte)(255-p);if(p>0){a=slot[pavingLayers[i]];maps[a>>2].Pixels[i*4+(a&3)]+=(byte)p;}}return maps;
  }
  private static void Overlay(LodTile tile,LodMeshOptions options,ref float[] heights,byte[] layers,ref byte[] paving)
  {
   int step=tile.Step,cells=tile.Cells,width=cells+3;bool copied=false;foreach(var pair in options.Edits)
   {
    if(pair.Value==null||pair.Value.Pending)continue;long cx=pair.Key.X*16-tile.Key.OriginX,cz=pair.Key.Z*16-tile.Key.OriginZ;int x0=(int)Math.Max(-1,CoordinateConverter.FloorDivide(cx+step-1,step)),x1=(int)Math.Min(cells+1,CoordinateConverter.FloorDivide(cx+15,step)),z0=(int)Math.Max(-1,CoordinateConverter.FloorDivide(cz+step-1,step)),z1=(int)Math.Min(cells+1,CoordinateConverter.FloorDivide(cz+15,step));if(x0>x1||z0>z1)continue;
    if(!copied){copied=true;heights=(float[])heights.Clone();if(paving!=null)paving=(byte[])paving.Clone();}
    for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++){int at=(int)(z*(long)step-cz)*16+(int)(x*(long)step-cx);heights[(z+1)*width+x+1]=pair.Value.Heights[at];if(x<0||z<0||x>cells||z>cells)continue;int i=z*(cells+1)+x;if(pair.Value.Layers!=null)layers[i]=pair.Value.Layers[at];if(paving!=null)paving[i]=0;}
   }
  }
  // Vertex coordinates of the implicit triangle tree, shared by all tiles of a size.
  private static readonly Dictionary<int,ushort[]> trees=new Dictionary<int,ushort[]>();
  private static ushort[] Tree(int n)
  {
   lock(trees){ushort[] found;if(trees.TryGetValue(n,out found))return found;int count=n*n*2-2;found=new ushort[count*4];
    for(int i=0;i<count;i++){int id=i+2,ax=0,ay=0,bx=0,by=0,cx=0,cy=0;if((id&1)!=0){bx=by=cx=n;}else{ax=ay=cy=n;}while((id>>=1)>1){int mx=(ax+bx)>>1,my=(ay+by)>>1;if((id&1)!=0){bx=ax;by=ay;ax=cx;ay=cy;}else{ax=bx;ay=by;bx=cx;by=cy;}cx=mx;cy=my;}int k=i*4;found[k]=(ushort)ax;found[k+1]=(ushort)ay;found[k+2]=(ushort)bx;found[k+3]=(ushort)by;}
    trees.Add(n,found);return found;}
  }
  private sealed class Ground
  {
   private readonly float[] heights;private readonly LodMeshOptions options;private readonly int n,w,step,chunk;private readonly float[] errors;private readonly bool masked,sorted;private readonly List<int> parts=new List<int>();private readonly bool[] hidden;private readonly int chunks;private readonly bool cut;private readonly double discX,discZ,reach;private readonly int rim;
   private readonly int[] vertex,skirt;private readonly List<int> indices=new List<int>(16384);private float[] positions=new float[12288],normals=new float[12288];private int count;private float depth;
   public Ground(LodTile tile,float[] heights,LodMeshOptions options)
   {
    this.heights=heights;this.options=options;n=tile.Cells;w=n+1;step=tile.Step;errors=new float[w*w];vertex=new int[w*w];skirt=new int[w*w];chunk=step<=16?16/step:0;
    // Lattice coordinates of the circle. Its rim is cut in pieces of about 1/32 of the distance.
    if(options.Disc.HasValue&&!options.Disc.Value.Contains(tile.Key)){var q=options.Disc.Value;cut=true;discX=(q.X-tile.Key.OriginX)/(double)step;discZ=(q.Z-tile.Key.OriginZ)/(double)step;reach=q.Reach/(double)step;rim=Math.Max(1,q.Reach/32/step);}
    // Coarser lattices cannot cut out a chunk; nothing detailed is drawn there.
    if(options.Switchable){chunks=tile.Key.Size/16;hidden=new bool[chunks*chunks];masked=sorted=true;}
    else if(options.AnyTerrainHidden&&chunk>0){chunks=tile.Key.Size/16;hidden=new bool[chunks*chunks];long cx=CoordinateConverter.FloorDivide(tile.Key.OriginX,16),cz=CoordinateConverter.FloorDivide(tile.Key.OriginZ,16);for(int z=0;z<chunks;z++)for(int x=0;x<chunks;x++)if(options.TerrainHidden(new ChunkCoordinate(cx+x,cz+z))){hidden[z*chunks+x]=true;masked=true;}}
   }
   public ChunkCoordinate[] Cut(ProceduralTile key){if(!masked||sorted)return new ChunkCoordinate[0];var list=new List<ChunkCoordinate>();long cx=CoordinateConverter.FloorDivide(key.OriginX,16),cz=CoordinateConverter.FloorDivide(key.OriginZ,16);for(int i=0;i<hidden.Length;i++)if(hidden[i])list.Add(new ChunkCoordinate(cx+i%chunks,cz+i/chunks));return list.ToArray();}
   // Box of a triangle against the circle: 0 inside, 1 across the rim, 2 outside. The box of a part never leaves that of the whole.
   private int Side(int ax,int az,int bx,int bz,int cx,int cz)
   {
    double x0=Math.Min(ax,Math.Min(bx,cx))-discX,x1=Math.Max(ax,Math.Max(bx,cx))-discX,z0=Math.Min(az,Math.Min(bz,cz))-discZ,z1=Math.Max(az,Math.Max(bz,cz))-discZ,nx=x0>0?x0:x1<0?x1:0,nz=z0>0?z0:z1<0?z1:0,fx=Math.Max(Math.Abs(x0),Math.Abs(x1)),fz=Math.Max(Math.Abs(z0),Math.Abs(z1)),r=reach*reach;
    return nx*nx+nz*nz>r?2:fx*fx+fz*fz>r?1:0;
   }
   private float H(int x,int z){return heights[(z+1)*(n+3)+x+1];}
   private float SX(int x,int z){int i=(z+1)*(n+3)+x+1;return (heights[i+1]-heights[i-1])/(2*step);}
   private float SZ(int x,int z){int i=(z+1)*(n+3)+x+1;return (heights[i+n+3]-heights[i-n-3])/(2*step);}
   private void Measure()
   {
    var tree=Tree(n);int total=n*n*2-2,parents=total-n*n;int[] sum=null;if(masked&&!sorted){sum=new int[(chunks+1)*(chunks+1)];for(int z=0;z<chunks;z++)for(int x=0;x<chunks;x++)sum[(z+1)*(chunks+1)+x+1]=(hidden[z*chunks+x]?1:0)+sum[z*(chunks+1)+x+1]+sum[(z+1)*(chunks+1)+x]-sum[z*(chunks+1)+x];}
    for(int i=total-1;i>=0;i--)
    {
     int k=i*4,ax=tree[k],az=tree[k+1],bx=tree[k+2],bz=tree[k+3],mx=(ax+bx)>>1,mz=(az+bz)>>1,cx=mx+mz-az,cz=mz+ax-mx,m=mz*w+mx;float error=Math.Abs((H(ax,az)+H(bx,bz))*.5f-H(mx,mz));
     // Shading changes are visible even where the height hardly differs.
     float bend=Math.Abs((SX(ax,az)+SX(bx,bz))*.5f-SX(mx,mz))+Math.Abs((SZ(ax,az)+SZ(bx,bz))*.5f-SZ(mx,mz));error=Math.Max(error,bend*(Math.Abs(ax-bx)+Math.Abs(az-bz))*step*.05f);
     if(i<parents){error=Math.Max(error,Math.Max(errors[((az+cz)>>1)*w+((ax+cx)>>1)],errors[((bz+cz)>>1)*w+((bx+cx)>>1)]));}
     if(masked&&Math.Max(Math.Abs(ax-cx),Math.Abs(az-cz))>=chunk&&!(Math.Max(Math.Abs(ax-cx),Math.Abs(az-cz))==chunk&&(ax==cx||az==cz)))
     {
      if(sorted)error=float.MaxValue;else{int x0=Math.Min(ax,Math.Min(bx,cx))/chunk,x1=(Math.Max(ax,Math.Max(bx,cx))-1)/chunk,z0=Math.Min(az,Math.Min(bz,cz))/chunk,z1=(Math.Max(az,Math.Max(bz,cz))-1)/chunk,s=chunks+1;if(sum[(z1+1)*s+x1+1]-sum[z0*s+x1+1]-sum[(z1+1)*s+x0]+sum[z0*s+x0]>0)error=float.MaxValue;}
     }
     if(cut&&Math.Max(Math.Abs(ax-cx),Math.Abs(az-cz))>rim&&Side(ax,az,bx,bz,cx,cz)==1)error=float.MaxValue;
     if(error>errors[m])errors[m]=error;
    }
   }
   private int Vertex(int x,int z)
   {
    int i=z*w+x;if(vertex[i]!=0)return vertex[i]-1;int at=Add(x,z,H(x,z)+1);vertex[i]=at+1;return at;
   }
   private int Add(int x,int z,float y)
   {
    if(count*3+3>positions.Length){Array.Resize(ref positions,positions.Length*2);Array.Resize(ref normals,normals.Length*2);}int p=count*3;positions[p]=x*(float)step+.5f;positions[p+1]=y;positions[p+2]=z*(float)step+.5f;float sx=SX(x,z),sz=SZ(x,z),l=1/(float)Math.Sqrt(1+sx*sx+sz*sz);normals[p]=-sx*l;normals[p+1]=l;normals[p+2]=-sz*l;return count++;
   }
   private int Skirt(int x,int z){int i=z*w+x;if(skirt[i]!=0)return skirt[i]-1;int at=Add(x,z,H(x,z)+1-depth);skirt[i]=at+1;return at;}
   private void Split(int ax,int az,int bx,int bz,int cx,int cz)
   {
    int mx=(ax+bx)>>1,mz=(az+bz)>>1;if(Math.Abs(ax-cx)+Math.Abs(az-cz)>1&&errors[mz*w+mx]>options.Error){Split(cx,cz,ax,az,mx,mz);Split(bx,bz,cx,cz,mx,mz);return;}
    if(cut&&Side(ax,az,bx,bz,cx,cz)==2)return;
    if(masked){int x=Math.Min(ax,Math.Min(bx,cx))/chunk,z=Math.Min(az,Math.Min(bz,cz))/chunk;inside=z*chunks+x;if(hidden[inside])return;}
    // Winding: upward facing.
    if((bz-az)*(cx-ax)-(bx-ax)*(cz-az)<0){int t=bx;bx=cx;cx=t;t=bz;bz=cz;cz=t;}int a=Vertex(ax,az),b=Vertex(bx,bz),c=Vertex(cx,cz);indices.Add(a);indices.Add(b);indices.Add(c);if(sorted)parts.Add(inside*LodSwitch.GroundParts);Edge(ax,az,bx,bz,a,b);Edge(bx,bz,cx,cz,b,c);Edge(cx,cz,ax,az,c,a);
   }
   private int inside;
   private void Edge(int ax,int az,int bx,int bz,int a,int b)
   {
    if(sorted)
    {
     // Every chunk brings the skirts of its own sides; which of them are drawn is decided with its neighbours.
     int side;if(ax==bx&&ax%chunk==0)side=ax/chunk==inside%chunks?1:2;else if(az==bz&&az%chunk==0)side=az/chunk==inside/chunks?3:4;else return;
     int e=Skirt(ax,az),f=Skirt(bx,bz);indices.Add(b);indices.Add(a);indices.Add(e);indices.Add(b);indices.Add(e);indices.Add(f);parts.Add(inside*LodSwitch.GroundParts+side);parts.Add(inside*LodSwitch.GroundParts+side);return;
    }
    bool open;if(ax==bx){if(ax==0||ax==n)open=true;else{if(!masked||ax%chunk!=0)return;int side=bz>az?-1:0;open=hidden[Math.Min(az,bz)/chunk*chunks+ax/chunk+side]||hidden[Math.Min(az,bz)/chunk*chunks+ax/chunk-1-side];}}
    else if(az==bz){if(az==0||az==n)open=true;else{if(!masked||az%chunk!=0)return;open=hidden[az/chunk*chunks+Math.Min(ax,bx)/chunk]||hidden[(az/chunk-1)*chunks+Math.Min(ax,bx)/chunk];}}else return;
    if(!open)return;int c=Skirt(ax,az),d=Skirt(bx,bz);indices.Add(b);indices.Add(a);indices.Add(c);indices.Add(b);indices.Add(c);indices.Add(d);
   }
   // How far a coarser neighbour can deviate along the shared border.
   private float BorderDeviation()
   {
    float worst=0;foreach(int stride in new[]{2,4})for(int i=0;i<n;i+=stride)for(int k=1;k<stride;k++){float t=k/(float)stride;worst=Math.Max(worst,Math.Abs(H(i,0)*(1-t)+H(i+stride,0)*t-H(i+k,0)));worst=Math.Max(worst,Math.Abs(H(i,n)*(1-t)+H(i+stride,n)*t-H(i+k,n)));worst=Math.Max(worst,Math.Abs(H(0,i)*(1-t)+H(0,i+stride)*t-H(0,i+k)));worst=Math.Max(worst,Math.Abs(H(n,i)*(1-t)+H(n,i+stride)*t-H(n,i+k)));}return worst;
   }
   public LodMesh Build(out float skirtDepth)
   {
    // Own error, twice the error for the next coarser level, and what its lattice cannot see.
    depth=skirtDepth=(float)Math.Min(96,2+options.Error*3+BorderDeviation());Measure();Split(0,0,n,n,n,0);Split(n,n,0,0,0,n);if(count==0)return LodMesh.Empty;
    var p=new float[count*3];var q=new float[count*3];var uv=new float[count*2];Array.Copy(positions,p,p.Length);Array.Copy(normals,q,q.Length);
    // The material map has one texel per lattice point; its centre is the point.
    for(int i=0;i<count;i++){uv[i*2]=((p[i*3]-.5f)/step+.5f)/w;uv[i*2+1]=((p[i*3+2]-.5f)/step+.5f)/w;}var mesh=new LodMesh(p,q,uv,indices.ToArray());return sorted?LodSwitch.Sort(mesh,parts,chunks*chunks*LodSwitch.GroundParts):mesh;
   }
  }
 }
 internal static class LodWaterMesh
 {
  private struct V{public float X,Y,Z;public static V Mix(V a,V b,float t){return new V{X=a.X+(b.X-a.X)*t,Y=a.Y+(b.Y-a.Y)*t,Z=a.Z+(b.Z-a.Z)*t};}}
  private sealed class Sheet
  {
   public readonly List<float> P=new List<float>();public readonly List<int> I=new List<int>(),T=new List<int>();private readonly LodTile sorted;private readonly Func<ChunkCoordinate,bool> hidden;private readonly long cx,cz;private readonly bool cut;private readonly double discX,discZ,reach;
   public Sheet(LodTile tile,Func<ChunkCoordinate,bool> hidden,LodDisc? disc,bool sort){this.hidden=hidden;if(sort)sorted=tile;if(disc.HasValue&&!disc.Value.Contains(tile.Key)){cut=true;var q=disc.Value;discX=q.X-tile.Key.OriginX;discZ=q.Z-tile.Key.OriginZ;reach=q.Reach;}cx=CoordinateConverter.FloorDivide(tile.Key.OriginX,16);cz=CoordinateConverter.FloorDivide(tile.Key.OriginZ,16);}
   public void Quad(V a,V b,V c,V d){if(hidden==null&&!cut&&sorted==null){int s=P.Count/3;Put(a);Put(b);Put(c);Put(d);I.Add(s);I.Add(s+1);I.Add(s+2);I.Add(s);I.Add(s+2);I.Add(s+3);}else Cut(new List<V>(4){a,b,c,d});}
   public void Triangle(V a,V b,V c){if(hidden==null&&!cut&&sorted==null){int s=P.Count/3;Put(a);Put(b);Put(c);I.Add(s);I.Add(s+1);I.Add(s+2);}else Cut(new List<V>(3){a,b,c});}
   // Pieces outside of the circle are dropped; large ones across its rim are divided first.
   private void Cut(List<V> poly)
   {
    if(poly.Count<3)return;if(cut)
    {
     double x0=double.MaxValue,x1=double.MinValue,z0=double.MaxValue,z1=double.MinValue;foreach(var v in poly){x0=Math.Min(x0,v.X-discX);x1=Math.Max(x1,v.X-discX);z0=Math.Min(z0,v.Z-discZ);z1=Math.Max(z1,v.Z-discZ);}
     double nx=x0>0?x0:x1<0?x1:0,nz=z0>0?z0:z1<0?z1:0,fx=Math.Max(Math.Abs(x0),Math.Abs(x1)),fz=Math.Max(Math.Abs(z0),Math.Abs(z1));if(nx*nx+nz*nz>reach*reach)return;
     if(fx*fx+fz*fz>reach*reach&&Math.Max(x1-x0,z1-z0)>Math.Max(32,reach/16)){bool alongX=x1-x0>=z1-z0;float line=(float)(alongX?(x0+x1)/2+discX:(z0+z1)/2+discZ);Cut(Half(poly,alongX,line,true));Cut(Half(poly,alongX,line,false));return;}
    }
    Clip(poly);
   }
   private void Put(V v){P.Add(v.X+.5f);P.Add(v.Y);P.Add(v.Z+.5f);}
   // Cuts a polygon at chunk lines, but only where a hidden chunk is near.
   private void Clip(List<V> poly)
   {
    if(poly.Count<3)return;float x0=float.MaxValue,x1=float.MinValue,z0=float.MaxValue,z1=float.MinValue;foreach(var v in poly){x0=Math.Min(x0,v.X);x1=Math.Max(x1,v.X);z0=Math.Min(z0,v.Z);z1=Math.Max(z1,v.Z);}int ax=(int)Math.Floor(x0/16),bx=(int)Math.Floor((x1-.001f)/16),az=(int)Math.Floor(z0/16),bz=(int)Math.Floor((z1-.001f)/16);bx=Math.Max(ax,bx);bz=Math.Max(az,bz);
    bool any=false;if(hidden!=null)for(int z=az;z<=bz&&!any;z++)for(int x=ax;x<=bx&&!any;x++)any=hidden(new ChunkCoordinate(cx+x,cz+z));bool one=ax==bx&&az==bz;if(any&&one)return;
    if(any||sorted!=null&&!one){bool alongX=bx-ax>=bz-az;float line=(alongX?(ax+bx+1)/2:(az+bz+1)/2)*16f;if(alongX&&line<=x0)line+=16;if(!alongX&&line<=z0)line+=16;Clip(Half(poly,alongX,line,true));Clip(Half(poly,alongX,line,false));return;}
    int s=P.Count/3;foreach(var v in poly)Put(v);int part=sorted==null?0:LodMesher.Chunk(sorted,ax*16+8,az*16+8);for(int i=1;i<poly.Count-1;i++){I.Add(s);I.Add(s+i);I.Add(s+i+1);if(sorted!=null)T.Add(part);}
   }
   private static List<V> Half(List<V> poly,bool alongX,float line,bool lower){var result=new List<V>(poly.Count+1);var p=poly[poly.Count-1];float a=(alongX?p.X:p.Z)-line;foreach(var q in poly){float b=(alongX?q.X:q.Z)-line;if((a<0)!=(b<0))result.Add(V.Mix(p,q,a/(a-b)));if(lower?b<0:b>=0)result.Add(q);p=q;a=b;}return result;}
  }
  public static LodMesh Build(LodTile tile,float[] heights,LodMeshOptions options)
  {
   Dictionary<ChunkCoordinate,LodChunkEdit> edits=null;if(options.Edits!=null)foreach(var pair in options.Edits)if(pair.Value!=null&&!pair.Value.Pending){if(edits==null)edits=new Dictionary<ChunkCoordinate,LodChunkEdit>();edits[pair.Key]=pair.Value;}
   if(!tile.Water.Any&&edits==null)return LodMesh.Empty;bool sort=options.Switchable;Func<ChunkCoordinate,bool> native=options.AnyWaterHidden&&!sort?options.WaterHidden:null,hidden=edits==null?native:c=>edits.ContainsKey(c)||native!=null&&native(c);
   var sheet=new Sheet(tile,hidden,options.Disc,sort);int step=tile.Step;bool coarse=step>4;float lift=(float)Math.Min(12,.15+options.Error*.6);
   // On a fine lattice the channel exists and the banks cut the edge of the
   // sheet. On a coarse one the sheet rests on the simplified ground instead.
   Func<double,double,double,float> level=(x,z,y)=>coarse?(float)Math.Max(y,LodTile.Height(heights,tile.Cells,step,x,z)+1+lift):(float)y;
   // Half a pixel keeps a stream visible as a thread, wider rivers keep their width.
   double least=coarse?options.Error*.45:0,extra=coarse?0:1.5;var ends=new Dictionary<long,int>();var starts=new Dictionary<long,int>();Func<float,float,long> key=(x,z)=>((long)Math.Round(x*4)<<32)^(uint)(int)Math.Round(z*4);
   var reaches=tile.Water.Reaches;for(int i=0;i<reaches.Length;i++){ends[key(reaches[i].X1,reaches[i].Z1)]=i;starts[key(reaches[i].X0,reaches[i].Z0)]=i;}
   for(int i=0;i<reaches.Length;i++)
   {
    var r=reaches[i];double dx=r.X1-r.X0,dz=r.Z1-r.Z0,length=Math.Sqrt(dx*dx+dz*dz);if(length<1e-4)continue;dx/=length;dz/=length;int before,after;double ax=dx,az=dz,bx=dx,bz=dz;
    // Common direction at a joint: no notch on the outside of a bend.
    if(ends.TryGetValue(key(r.X0,r.Z0),out before))Join(reaches[before],ref ax,ref az);if(starts.TryGetValue(key(r.X1,r.Z1),out after))Join(reaches[after],ref bx,ref bz);
    int parts=Math.Max(1,(int)Math.Ceiling(length/Math.Max(16,step*.5)));V left=new V(),right=new V();for(int k=0;k<=parts;k++)
    {
     double t=k/(double)parts,x=r.X0+(r.X1-r.X0)*t,z=r.Z0+(r.Z1-r.Z0)*t,y=r.Y0+(r.Y1-r.Y0)*t,half=Math.Max(least,r.Half0+(r.Half1-r.Half0)*t+extra),nx=k==0?-az:k==parts?-bz:-dz,nz=k==0?ax:k==parts?bx:dx,miter=1/Math.Max(.6,nx*-dz+nz*dx);nx*=half*miter;nz*=half*miter;
     float shared=Math.Max(level(x+nx,z+nz,y),level(x-nx,z-nz,y));var a=new V{X=(float)(x+nx),Y=shared,Z=(float)(z+nz)};var b=new V{X=(float)(x-nx),Y=shared,Z=(float)(z-nz)};if(k>0)sheet.Quad(right,left,a,b);left=a;right=b;
    }
   }
   var lake=tile.Water.LakeVertices;Func<int,V> corner=i=>new V{X=lake[i*3],Y=level(lake[i*3],lake[i*3+2],lake[i*3+1]),Z=lake[i*3+2]};for(int i=0;i<tile.Water.LakeIndices.Length;i+=3)sheet.Triangle(corner(tile.Water.LakeIndices[i]),corner(tile.Water.LakeIndices[i+1]),corner(tile.Water.LakeIndices[i+2]));
   if(edits!=null)
   {
    // Saved water replaces planned water completely, also where it was drained.
    var saved=new Sheet(tile,native,options.Disc,sort);int size=Math.Max(1,Math.Min(16,step/2));foreach(var pair in edits){if(pair.Value.Water==null||native!=null&&native(pair.Key))continue;long ox=pair.Key.X*16-tile.Key.OriginX,oz=pair.Key.Z*16-tile.Key.OriginZ;if(ox<0||oz<0||ox>=tile.Key.Size||oz>=tile.Key.Size)continue;
     for(int z=0;z<16;z+=size)for(int x=0;x<16;x+=size){int wet=0;float top=0;for(int k=0;k<size*size;k++){float y=pair.Value.Water[(z+k/size)*16+x+k%size];if(float.IsNaN(y))continue;wet++;top=Math.Max(top,y);}if(wet*2<size*size||wet==0)continue;float px=ox+x-.5f,pz=oz+z-.5f,h=level(px+size*.5,pz+size*.5,top);saved.Quad(new V{X=px,Y=h,Z=pz},new V{X=px,Y=h,Z=pz+size},new V{X=px+size,Y=h,Z=pz+size},new V{X=px+size,Y=h,Z=pz});}}
    int offset=sheet.P.Count/3;sheet.P.AddRange(saved.P);foreach(int i in saved.I)sheet.I.Add(i+offset);sheet.T.AddRange(saved.T);
   }
   if(sheet.I.Count==0)return LodMesh.Empty;var p=sheet.P.ToArray();
   // A ribbon wider than its bend folds over; every piece still has to face up.
   for(int i=0;i<sheet.I.Count;i+=3){int a=sheet.I[i]*3,b=sheet.I[i+1]*3,c=sheet.I[i+2]*3;if((p[b+2]-p[a+2])*(p[c]-p[a])-(p[b]-p[a])*(p[c+2]-p[a+2])<0){int t=sheet.I[i+1];sheet.I[i+1]=sheet.I[i+2];sheet.I[i+2]=t;}}
   var normals=new float[p.Length];for(int i=1;i<normals.Length;i+=3)normals[i]=1;var mesh=new LodMesh(p,normals,new float[p.Length/3*2],sheet.I.ToArray());return sort?LodSwitch.Sort(mesh,sheet.T,tile.Key.Size/16*(tile.Key.Size/16)):mesh;
  }
  private static void Join(LodWater.Reach r,ref double dx,ref double dz){double x=r.X1-r.X0,z=r.Z1-r.Z0,l=Math.Sqrt(x*x+z*z);if(l<1e-4)return;x=dx+x/l;z=dz+z/l;l=Math.Sqrt(x*x+z*z);if(l<.4)return;dx=x/l;dz=z/l;}
 }
 /// <summary>All distant trees and structures of a tile: at most two meshes, one material each.</summary>
 public static class LodForestMesh
 {
  private static double[] Leaves(LodSpecies kind){return kind.Crown==LodCrown.Bare?(kind.Biome==AdvancedBiome.Burnt?new[]{54d,48,43}:kind.Biome==AdvancedBiome.Snow?new[]{132d,130,126}:new[]{98d,86,68}):kind.Crown==LodCrown.Column?new[]{84d,110,58}:kind.Biome==AdvancedBiome.Snow?new[]{112d,130,126}:kind.Biome==AdvancedBiome.Burnt||kind.Biome==AdvancedBiome.Wasteland?new[]{72d,66,50}:kind.Crown==LodCrown.Broadleaf?new[]{84d,104,48}:new[]{56d,80,42};}
  private sealed class Sink:LodStructureMesh.ISink
  {
   public readonly List<float> P=new List<float>(),N=new List<float>(),U=new List<float>();public readonly List<int> I=new List<int>(),T=new List<int>();private readonly int parts;public int Part{get;set;}public Sink(int parts){this.parts=parts;}
   public void Triangle(int a,int b,int c){I.Add(a);I.Add(b);I.Add(c);if(parts>0)T.Add(Part);}
   public int Put(float x,float y,float z,float nx,float ny,float nz,float u,float v){float l=1/(float)Math.Sqrt(nx*nx+ny*ny+nz*nz);P.Add(x+.5f);P.Add(y);P.Add(z+.5f);N.Add(nx*l);N.Add(ny*l);N.Add(nz*l);U.Add(u);U.Add(v);return P.Count/3-1;}
   public LodMesh Mesh{get{if(I.Count==0)return LodMesh.Empty;var mesh=new LodMesh(P.ToArray(),N.ToArray(),U.ToArray(),I.ToArray());return parts>0?LodSwitch.Sort(mesh,T,parts):mesh;}}
  }
  private sealed class Crowns
  {
   public readonly Sink Pictures,Solids;private readonly bool sort;private readonly LodTile tile;private readonly float[] heights;private readonly LodImpostorSheet sheet;
   public Crowns(LodTile tile,float[] heights,LodImpostorSheet sheet,bool sort){this.sort=sort;int parts=sort?tile.Key.Size/16*(tile.Key.Size/16):0;Pictures=new Sink(parts);Solids=new Sink(parts);this.tile=tile;this.heights=heights;this.sheet=sheet;}
   private float Floor(float x,float z){return LodTile.Height(heights,tile.Cells,tile.Step,x,z)+1;}
   public void Add(float x,float z,int species,int share,ulong hash)
   {
    if(sort)Pictures.Part=Solids.Part=LodMesher.Chunk(tile,x,z);var picture=sheet==null?null:sheet.Of(species);if(picture==null){Simple(x,z,species,share,hash);return;}
    // Size and direction are those of the model that stands here, so nothing changes when it takes over.
    if(share==0){Plane(x,z,picture.First,picture.First.DirX,picture.First.DirZ,picture.First.Left,picture.First.Right,picture.First.U0,picture.First.U1,0,hash);Plane(x,z,picture.Second,picture.Second.DirX,picture.Second.DirZ,picture.Second.Left,picture.Second.Right,picture.Second.U0,picture.Second.U1,0,hash);if(sort&&picture.Full){Plane(x,z,picture.Third,picture.Third.DirX,picture.Third.DirZ,picture.Third.Left,picture.Third.Right,picture.Third.U0,picture.Third.U1,0,hash);Plane(x,z,picture.Fourth,picture.Fourth.DirX,picture.Fourth.DirZ,picture.Fourth.Left,picture.Fourth.Right,picture.Fourth.U0,picture.Fourth.U1,0,hash);}return;}
    // Each remaining tree stands for 4^share trees: two crossing rows that cover their area.
    var g=picture.Grove;float u0=g.U0,u1=g.U1,half=(g.Right-g.Left)/2;if(share==1){float middle=(u0+u1)/2;half/=2;if((hash&1)==0)u1=middle;else u0=middle;}else half*=Math.Min(4,1<<(share-2));if((hash&2)!=0){float t=u0;u0=u1;u1=t;}
    double turn=((hash>>10)&63)*Math.PI/64;float c=(float)Math.Cos(turn),s=(float)Math.Sin(turn);Plane(x,z,g,c,s,-half,half,u0,u1,1,hash);Plane(x,z,g,-s,c,-half,half,u1,u0,1,hash);
   }
   private void Plane(float x,float z,LodImpostorView v,float dx,float dz,float left,float right,float u0,float u1,int follow,ulong hash)
   {
    float ax=x+dx*left,az=z+dz*left,bx=x+dx*right,bz=z+dz*right,middle=Floor(x,z),ga=follow==0?middle:Floor(ax,az),gb=follow==0?middle:Floor(bx,bz);
    // Light comes mostly from above, as on the ground below; the plane itself must not show.
    // Every tree leans its light a little differently, both planes of one tree the same way.
    double lean=((hash>>16)&63)*Math.PI/32;float tilt=.15f+((hash>>22)&15)*.025f,nx=(float)Math.Cos(lean)*tilt,nz=(float)Math.Sin(lean)*tilt;int a=Pictures.Put(ax,ga+v.Bottom,az,nx,1,nz,u0,v.V0),b=Pictures.Put(ax,ga+v.Top,az,nx,1,nz,u0,v.V1),c=Pictures.Put(bx,gb+v.Top,bz,nx,1,nz,u1,v.V1),d=Pictures.Put(bx,gb+v.Bottom,bz,nx,1,nz,u1,v.V0);
    Pictures.Triangle(a,b,c);Pictures.Triangle(a,c,d);if(!sheet.TwoSided){Pictures.Triangle(a,c,b);Pictures.Triangle(a,d,c);}
   }
   // Cone or dome in the colour of its biome: only for species the installed game has no picture of.
   private void Simple(float x,float z,int species,int share,ulong hash)
   {
    var kind=LodSpecies.All[species];float size=.88f+(hash&255)/255f*.24f,height=kind.Height*size,radius=kind.Width*size*.5f*(1<<share);int sides=share==0&&kind.Crown!=LodCrown.Conifer&&kind.Crown!=LodCrown.Broadleaf?3:share==0?5:6;int tint=(int)((hash>>8)&3),turn=(int)((hash>>10)&63);
    var color=Leaves(kind);double f=.86+tint*.10,warm=1+(tint-1.5)*.04;ushort shade=LodTone.Pack((int)(color[0]*f*.62*warm),(int)(color[1]*f*.62),(int)(color[2]*f*.62)),light=LodTone.Pack((int)(color[0]*f*warm),(int)(color[1]*f),(int)(color[2]*f));float ground=Floor(x,z);bool dome=kind.Crown==LodCrown.Broadleaf||share>0&&kind.Crown!=LodCrown.Conifer;float ring=dome&&share==0?.45f:.04f;
    var at=new float[sides*3];for(int i=0;i<sides;i++){float a=(i+turn/64f)*(float)(Math.PI*2/sides);at[i*3]=x+(float)Math.Cos(a)*radius;at[i*3+2]=z+(float)Math.Sin(a)*radius;at[i*3+1]=(share==0?ground:Floor(at[i*3],at[i*3+2]))+height*ring;}
    // The tone texture is not filtered: a face has one tone.
    for(int i=0;i<sides;i++){int k=(i+1)%sides;Face(i%2==0?light:LodTone.Pack((int)(color[0]*f*.86*warm),(int)(color[1]*f*.86),(int)(color[2]*f*.86)),dome?.55f:.45f,x,z,at,i,k,ground+height,true);if(ring>.1f)Face(shade,-.2f,x,z,at,i,k,ground,false);}
   }
   private void Face(ushort tone,float up,float x,float z,float[] at,int i,int k,float tip,bool top)
   {
    float u=LodTone.U(tone),v=LodTone.V(tone),mx=(at[i*3]+at[k*3])/2-x,mz=(at[i*3+2]+at[k*3+2])/2-z,l=(float)Math.Sqrt(mx*mx+mz*mz);if(l<1e-4f)return;mx/=l;mz/=l;int a=Solids.Put(at[i*3],at[i*3+1],at[i*3+2],mx,up,mz,u,v),b=Solids.Put(at[k*3],at[k*3+1],at[k*3+2],mx,up,mz,u,v),c=Solids.Put(x,tip,z,mx,top?1.2f:-.4f,mz,u,v);if(top)Solids.Triangle(a,c,b);else Solids.Triangle(a,b,c);
   }
  }
  private static void Structures(LodTile tile,LodMeshOptions options,Sink sink,bool cut,LodDisc disc)
  {
   long ox=tile.Key.OriginX,oz=tile.Key.OriginZ;var edits=options.Edits!=null&&options.Edits.Count>0?options.Edits:null;var hidden=options.AnyBuildingsHidden&&!options.Switchable?options.BuildingsHidden:null;Func<double,double,bool> gone=null;if(hidden!=null||edits!=null)gone=(x,z)=>{var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(ox+(long)Math.Floor(x),16),CoordinateConverter.FloorDivide(oz+(long)Math.Floor(z),16));return hidden!=null&&hidden(c)||edits!=null&&edits.ContainsKey(c);};
   int cell=1;while(cell<8&&cell<options.Error*1.5)cell*=2;
   if(options.MassOf!=null)foreach(var s in tile.Structures.Sites){if(cut&&!disc.Contains(ox+s.X,oz+s.Z))continue;var mass=options.MassOf(s.Prefab);if(mass==null)continue;double ground=LodTile.Height(tile.Heights,tile.Cells,tile.Step,s.X+mass.Width/2,s.Z+mass.Depth/2)-options.Error-3;LodStructureMesh.Mass(sink,mass,s.X-.5f,s.Y,s.Z-.5f,(float)ground,cell,gone==null?(Func<int,int,bool>)null:(x,z)=>gone(s.X+x,s.Z+z),options.Switchable?(x,z)=>LodMesher.Chunk(tile,s.X+x,s.Z+z):(Func<int,int,int>)null);}
   foreach(var d in tile.Structures.Decks){double x=(d.X0+d.X1)/2,z=(d.Z0+d.Z1)/2;if(gone!=null&&gone(x,z)||cut&&!disc.Contains(ox+(long)x,oz+(long)z))continue;if(options.Switchable)sink.Part=LodMesher.Chunk(tile,x,z);LodStructureMesh.Deck(sink,d);}
   if(edits!=null)foreach(var pair in edits){var e=pair.Value;if(e==null||e.Pending||e.Mass==null||hidden!=null&&hidden(pair.Key))continue;long cx=pair.Key.X*16-ox,cz=pair.Key.Z*16-oz;if(cx<0||cz<0||cx>=tile.Key.Size||cz>=tile.Key.Size)continue;float floor=float.MaxValue;foreach(float h in e.Heights)floor=Math.Min(floor,h);int own=options.Switchable?LodMesher.Chunk(tile,cx+8,cz+8):0;LodStructureMesh.Mass(sink,e.Mass,cx-.5f,0,cz-.5f,floor-2,cell,null,(x,z)=>own);}
  }
  public static void Build(LodTile tile,float[] heights,LodMeshOptions options,out LodMesh trees,out LodMesh solids)
  {
   var forest=tile.Forest;var crowns=new Crowns(tile,heights,options.Impostors,options.Switchable);long ox=tile.Key.OriginX,oz=tile.Key.OriginZ;var hidden=options.AnyTreesHidden&&!options.Switchable?options.TreesHidden:null;bool edited=options.Edits!=null&&options.Edits.Count>0;
   bool cut=options.Disc.HasValue&&!options.Disc.Value.Contains(tile.Key);var disc=options.Disc.GetValueOrDefault();
   for(int i=0;i<forest.Count;i++){long x=ox+forest.X[i],z=oz+forest.Z[i];if(cut&&!disc.Contains(x,z))continue;if(hidden!=null||edited){var c=new ChunkCoordinate(CoordinateConverter.FloorDivide(x,16),CoordinateConverter.FloorDivide(z,16));if(hidden!=null&&hidden(c)||edited&&options.Edits.ContainsKey(c))continue;}crowns.Add(forest.X[i],forest.Z[i],forest.Species[i],forest.Share,AdvancedWorldGenerator.Hash(x,z,0,9200));}
   // A changed chunk shows exactly the trees that were saved, or none until they are known.
   if(edited){ulong mask=forest.Share==0?0UL:(1UL<<(forest.Share*2))-1;foreach(var pair in options.Edits){var e=pair.Value;if(e==null||e.Pending||e.TreeX==null||hidden!=null&&hidden(pair.Key))continue;long cx=pair.Key.X*16-ox,cz=pair.Key.Z*16-oz;if(cx<0||cz<0||cx>=tile.Key.Size||cz>=tile.Key.Size)continue;for(int i=0;i<e.TreeX.Length;i++){ulong h=AdvancedWorldGenerator.Hash(cx+ox+e.TreeX[i],cz+oz+e.TreeZ[i],0,9200);if(((h>>20)&mask)==0)crowns.Add(cx+e.TreeX[i],cz+e.TreeZ[i],e.TreeSpecies[i],forest.Share,h);}}}
   Structures(tile,options,crowns.Solids,cut,disc);trees=crowns.Pictures.Mesh;solids=crowns.Solids.Mesh;
  }
 }
}
