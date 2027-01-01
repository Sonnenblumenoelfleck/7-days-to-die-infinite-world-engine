using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// The first level of the distant view: a ring right behind the loaded chunks that uses the meshes, materials and models of the game itself.
 /// Its size counts from the edge of the loaded chunks, not from the player, and its budgets count only chunks that are not loaded. A larger
 /// native view distance therefore never eats the ring up.
 /// </summary>
 public static class NearRing
 {
  public static readonly string[] Names={"Performance","Balanced","Quality","Near Native"};
  private static readonly int[] width={2,4,7,11},chunks={256,512,1024,1600};private static readonly long[] trees={1500000,4000000,10000000,25000000},things={400000,1200000,3000000,8000000};
  /// <summary>Chunks behind the last loaded one.</summary>
  public static int Width(LodGraphicsSettings s){return width[s.NearDetail];}
  /// <summary>Most chunks of the ring. The row right behind the loaded chunks is always complete, however many that takes.</summary>
  public static int Chunks(LodGraphicsSettings s){return chunks[s.NearDetail];}
  /// <summary>Triangles of all real trees, and of doors, furniture, bushes and the like, in the ring in every direction. About a third is in the picture.</summary>
  public static long TreeTriangles(LodGraphicsSettings s){return trees[s.NearDetail];}
  public static long ObjectTriangles(LodGraphicsSettings s){return things[s.NearDetail];}
  /// <summary>Loaded chunks are prepared this far in front of their edge, so that the ring stands there when the game removes one.</summary>
  public static int Prepared(LodGraphicsSettings s){return s.Transition==0?2:s.Transition==1?3:5;}
  /// <summary>
  /// Model level of the trees of every chunk, nearest first: 0 is the finest model of the game, 2 its last solid one. First all chunks get level 2,
  /// then the nearest are refined as long as the budget lasts. -1: even level 2 does not fit, the chunk stays in the distant forest.
  /// </summary>
  /// <param name="costs">Triangles of the trees of a chunk in levels 0, 1 and 2.</param>
  public static int[] TreeLevels(IList<long[]> costs,int finest,long budget)
  {
   var levels=new int[costs.Count];long used=0;bool full=false;for(int i=0;i<levels.Length;i++){if(full||used+costs[i][2]>budget){full=true;levels[i]=-1;continue;}levels[i]=2;used+=costs[i][2];}
   for(int step=1;step>=finest;step--)for(int i=0;i<levels.Length;i++){if(levels[i]!=step+1)continue;long more=costs[i][step]-costs[i][step+1];if(used+more>budget)break;used+=more;levels[i]=step;}
   return levels;
  }
  /// <summary>Finest tree model of the ring.</summary>
  public static int FinestTree(LodGraphicsSettings s){return s.NearDetail==0?2:s.NearDetail==3?0:1;}
  /// <summary>Distance in chunks, counted the way the game loads them: a square around the chunk of the player.</summary>
  public static long Away(ChunkCoordinate c,ChunkCoordinate player){return Math.Max(Math.Abs(c.X-player.X),Math.Abs(c.Z-player.Z));}
  /// <summary>
  /// The chunks of the ring, nearest first: everything not loaded within the width, and the loaded ones near the edge. Chunks of the last choice
  /// may stay one chunk longer, so that walking to and fro on a border changes nothing.
  /// </summary>
  public static List<ChunkCoordinate> Select(ChunkCoordinate player,int loadedChunks,LodGraphicsSettings s,ICollection<ChunkCoordinate> native,ICollection<ChunkCoordinate> before)
  {
   int outer=loadedChunks+Width(s),inner=Math.Max(0,loadedChunks-Prepared(s)+1);var found=new List<KeyValuePair<long,ChunkCoordinate>>();
   for(int z=-outer-1;z<=outer+1;z++)for(int x=-outer-1;x<=outer+1;x++)
   {
    var c=new ChunkCoordinate(player.X+x,player.Z+z);long d=Math.Max(Math.Abs(x),Math.Abs(z));bool loaded=native.Contains(c);if(loaded&&d<inner||d>outer&&(before==null||!before.Contains(c)))continue;
    found.Add(new KeyValuePair<long,ChunkCoordinate>(d*100000+x*x+z*z,c));
   }
   found.Sort((a,b)=>{int o=a.Key.CompareTo(b.Key);if(o!=0)return o;o=a.Value.X.CompareTo(b.Value.X);return o!=0?o:a.Value.Z.CompareTo(b.Value.Z);});
   var result=new List<ChunkCoordinate>();int open=0,limit=Math.Max(Chunks(s),8*(loadedChunks+1));foreach(var row in found){if(!native.Contains(row.Value)){if(open>=limit)continue;open++;}result.Add(row.Value);}return result;
  }
  /// <summary>Most chunks prepared ahead of the ring, and how far ahead.</summary>
  public const int EarlyChunks=256,EarlyReach=10;
  /// <summary>
  /// Chunks that join the ring within the next moments if the player keeps moving, those needed first in front. They are prepared and not drawn, so a
  /// fast vehicle finds them ready and the graphics card has no more to do than before.
  /// </summary>
  public static List<ChunkCoordinate> Early(ChunkCoordinate player,ChunkCoordinate ahead,int loadedChunks,LodGraphicsSettings s,ICollection<ChunkCoordinate> native,ICollection<ChunkCoordinate> ring)
  {
   var result=new List<ChunkCoordinate>();long dx=ahead.X-player.X,dz=ahead.Z-player.Z,steps=Math.Max(Math.Abs(dx),Math.Abs(dz));if(steps==0)return result;if(steps>EarlyReach){dx=dx*EarlyReach/steps;dz=dz*EarlyReach/steps;steps=Math.Max(1,Math.Max(Math.Abs(dx),Math.Abs(dz)));}
   int outer=loadedChunks+Width(s);var seen=new HashSet<ChunkCoordinate>();
   for(long k=1;k<=steps;k++)
   {
    // Only the edge of each further ring is new.
    long px=player.X+dx*k/steps,pz=player.Z+dz*k/steps;var row=new List<KeyValuePair<long,ChunkCoordinate>>();
    for(int i=-outer;i<=outer;i++)for(int side=0;side<4;side++){var c=side==0?new ChunkCoordinate(px+i,pz-outer):side==1?new ChunkCoordinate(px+i,pz+outer):side==2?new ChunkCoordinate(px-outer,pz+i):new ChunkCoordinate(px+outer,pz+i);if(native.Contains(c)||ring.Contains(c)||!seen.Add(c))continue;row.Add(new KeyValuePair<long,ChunkCoordinate>(((long)Math.Abs(i)<<32)+((c.X-player.X+4096)<<16)+c.Z-player.Z+4096,c));}
    row.Sort((a,b)=>a.Key.CompareTo(b.Key));foreach(var r in row){if(result.Count>=EarlyChunks)return result;result.Add(r.Value);}
   }
   return result;
  }
 }
 /// <summary>
 /// Which blocks of a building can be seen from outside. The second level of the distant view keeps their real shapes and leaves out rooms:
 /// floors, inner walls and furniture behind closed walls.
 /// </summary>
 public sealed class BuildingHull
 {
  private readonly bool[] outside;private readonly int width,height,depth;
  /// <param name="open">True where light passes: air, water, plants. Everything beyond the border and above counts as open air.</param>
  public BuildingHull(int width,int height,int depth,Func<int,int,int,bool> open)
  {
   this.width=width;this.height=height;this.depth=depth;outside=new bool[width*height*depth];var free=new bool[outside.Length];for(int z=0;z<depth;z++)for(int x=0;x<width;x++)for(int y=0;y<height;y++)free[At(x,y,z)]=open(x,y,z);
   var next=new Stack<int>();Action<int,int,int> enter=(x,y,z)=>{int i=At(x,y,z);if(free[i]&&!outside[i]){outside[i]=true;next.Push(i);}};
   // From the sky only: the border cuts through buildings of the neighbourhood, and what lies behind it is not known to be open.
   for(int z=0;z<depth;z++)for(int x=0;x<width;x++)enter(x,height-1,z);
   while(next.Count>0){int i=next.Pop(),y=i%height,x=i/height%width,z=i/height/width;if(x>0)enter(x-1,y,z);if(x<width-1)enter(x+1,y,z);if(z>0)enter(x,y,z-1);if(z<depth-1)enter(x,y,z+1);if(y>0)enter(x,y-1,z);if(y<height-1)enter(x,y+1,z);}
  }
  private int At(int x,int y,int z){return (z*width+x)*height+y;}
  /// <summary>The block touches the open air at a side, an edge or a corner.</summary>
  public bool Visible(int x,int y,int z)
  {
   for(int k=-1;k<=1;k++)for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++){int a=x+i,b=y+j,c=z+k;if(b>=height)return true;if(a<0||b<0||c<0||a>=width||c>=depth)continue;if(outside[At(a,b,c)])return true;}return false;
  }
 }
}
