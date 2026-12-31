using System;
using System.Collections.Generic;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Tiles near the loaded chunks contain everything, sorted by chunk. Showing or hiding a chunk is then a choice among
 /// finished triangles and not a new mesh: when the game removes a chunk its distant form is there in the same frame.
 /// </summary>
 public static class LodSwitch
 {
  /// <summary>Per chunk of the ground: its surface, then the skirts of its west, east, south and north side.</summary>
  public const int GroundParts=5;
  /// <summary>Sorts triangles by part and stores where each part starts. The order inside of a part stays.</summary>
  public static LodMesh Sort(LodMesh mesh,IList<int> partOfTriangle,int parts)
  {
   if(partOfTriangle.Count*3!=mesh.Indices.Length)throw new ArgumentException("LOD mesh parts");var starts=new int[parts+1];foreach(int p in partOfTriangle)starts[p+1]+=3;for(int i=0;i<parts;i++)starts[i+1]+=starts[i];
   var at=(int[])starts.Clone();var sorted=new int[mesh.Indices.Length];for(int t=0;t<partOfTriangle.Count;t++){int k=at[partOfTriangle[t]];at[partOfTriangle[t]]+=3;sorted[k]=mesh.Indices[t*3];sorted[k+1]=mesh.Indices[t*3+1];sorted[k+2]=mesh.Indices[t*3+2];}
   return new LodMesh(mesh.Positions,mesh.Normals,mesh.Uv,sorted,starts);
  }
  /// <summary>Triangles of the visible chunks. hidden: grid x grid, row by row. Interior skirts only beside a hidden chunk.</summary>
  public static int[] Ground(LodMesh mesh,int grid,bool[] hidden){return Pick(mesh,(chunk,part)=>ShowsGround(grid,hidden,chunk,part),GroundParts);}
  public static int[] Other(LodMesh mesh,bool[] hidden){return Pick(mesh,(chunk,part)=>!hidden[chunk],1);}
  /// <summary>
  /// The same choice, copied from the prepared index list into a buffer that is used again. Returns the number of indices. parts: LodMesh.Parts.
  /// ground: the mesh has the parts of a ground.
  /// </summary>
  public static int Copy(int[] parts,int grid,bool[] hidden,bool ground,LodUpload from,ref byte[] to)
  {
   if(to==null||to.Length<from.Indices.Length)to=new byte[from.Indices.Length];if(parts==null){Buffer.BlockCopy(from.Indices,0,to,0,from.Indices.Length);return from.IndexCount;}
   int kinds=ground?GroundParts:1,n=parts.Length-1,at=0,start=-1,size=from.IndexSize;
   for(int i=0;i<=n;i++)
   {
    bool show=i<n&&(ground?ShowsGround(grid,hidden,i/kinds,i%kinds):!hidden[i]);if(show&&start<0)start=parts[i];if(show||start<0)continue;
    int length=(parts[i]-start)*size;Buffer.BlockCopy(from.Indices,start*size,to,at,length);at+=length;start=-1;
   }
   return at/size;
  }
  private static bool ShowsGround(int grid,bool[] hidden,int chunk,int part){if(hidden[chunk])return false;if(part==0)return true;int x=chunk%grid+(part==1?-1:part==2?1:0),z=chunk/grid+(part==3?-1:part==4?1:0);return x<0||z<0||x>=grid||z>=grid||hidden[z*grid+x];}
  private static int[] Pick(LodMesh mesh,Func<int,int,bool> show,int kinds)
  {
   if(mesh.Parts==null)return mesh.Indices;int n=mesh.Parts.Length-1,count=0;var wanted=new bool[n];for(int i=0;i<n;i++)if(mesh.Parts[i+1]>mesh.Parts[i]&&show(i/kinds,i%kinds)){wanted[i]=true;count+=mesh.Parts[i+1]-mesh.Parts[i];}
   var result=new int[count];int at=0;for(int i=0;i<n;i++){if(!wanted[i])continue;int from=mesh.Parts[i],end=i+1;while(end<n&&wanted[end])end++;int length=mesh.Parts[end]-from;Array.Copy(mesh.Indices,from,result,at,length);at+=length;i=end-1;}return result;
  }
 }
}
namespace InfiniteWorld.Generation
{
 using InfiniteWorld.Core;
 /// <summary>
 /// Counts ground that vanished: a loaded chunk was removed and nothing distant stood in its place yet. A gap ends when the
 /// distant form is there or the chunk is loaded again. Times in seconds.
 /// </summary>
 public sealed class LodGapMeter
 {
  private readonly Dictionary<ChunkCoordinate,double> open=new Dictionary<ChunkCoordinate,double>();
  public long Removed{get;private set;}public long Gaps{get;private set;}public double Longest{get;private set;}public double Total{get;private set;}public int Open{get{return open.Count;}}
  public void Gone(ChunkCoordinate chunk,bool covered,double now){Removed++;if(covered||open.ContainsKey(chunk))return;Gaps++;open.Add(chunk,now);}
  /// <summary>covered: something is drawn there. wanted: still inside of the covered area.</summary>
  public void Check(Func<ChunkCoordinate,bool> covered,Func<ChunkCoordinate,bool> wanted,double now)
  {
   if(open.Count==0)return;foreach(var row in new List<KeyValuePair<ChunkCoordinate,double>>(open)){bool ended=covered(row.Key);if(ended||!wanted(row.Key)){open.Remove(row.Key);if(ended){Longest=Math.Max(Longest,now-row.Value);Total+=now-row.Value;}}else Longest=Math.Max(Longest,now-row.Value);}
  }
  public void Clear(){open.Clear();}
  public string Status{get{var c=System.Globalization.CultureInfo.InvariantCulture;return "chunksHandedToLod="+Removed+" visibleGaps="+Gaps+" openGaps="+Open+" longestGapMs="+(Longest*1000).ToString("F0",c);}}
 }
 /// <summary>
 /// How far the work runs ahead of a moving player. Only what is prepared first follows from it; what lies behind stays.
 /// transition: 0 short, 1 normal, 2 long.
 /// </summary>
 public sealed class LodLookAhead
 {
  private double since,fromX,fromZ,speedX,speedZ;private bool started;
  public double Speed{get{return Math.Sqrt(speedX*speedX+speedZ*speedZ);}}public double Distance{get;private set;}public long X{get;private set;}public long Z{get;private set;}
  public void Reset(){started=false;speedX=speedZ=0;}
  public void Update(double x,double z,double now,int transition)
  {
   if(!started||now-since>2||now<since){started=true;since=now;fromX=x;fromZ=z;}else if(now-since>=.25){double t=now-since;speedX=speedX*.5+(x-fromX)/t*.5;speedZ=speedZ*.5+(z-fromZ)/t*.5;since=now;fromX=x;fromZ=z;}
   double speed=Speed;Distance=speed<2?0:Math.Min(transition==0?150:transition==1?300:450,speed*(transition==0?3:transition==1?5:8));X=(long)(x+(speed<2?0:speedX/speed*Distance));Z=(long)(z+(speed<2?0:speedZ/speed*Distance));
  }
  /// <summary>Tiles up to here can show and hide single chunks at once.</summary>
  public int SwitchReach(int nativeChunks){return Math.Min(1280,(nativeChunks*16+160+(int)Distance/2+127)/128*128);}
 }
}
