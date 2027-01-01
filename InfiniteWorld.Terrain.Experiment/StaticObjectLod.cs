#if IWE_TERRAIN_CLIENT
using System;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 // Real models close to the player. Everything further away belongs to the tile
 // meshes of LodForestMesh; a chunk changes hands as a whole (OwnedTrees).
 // No Instantiate/CloneModel: only shared static MeshFilter assets, never scripts, AI or physics.
 internal sealed class StaticObjectLod
 {
  public static int DiagnosticMode=0;private readonly Dictionary<Material,Material> individualMaterials=new Dictionary<Material,Material>();private string shaderInventory="not loaded";private float nextInventory;
  private struct SourceKey:IEquatable<SourceKey>{public ChunkCoordinate Chunk;public int Span;public SourceKey(ChunkCoordinate c,int span){Chunk=c;Span=span;}public bool Equals(SourceKey b){return Span==b.Span&&Chunk.Equals(b.Chunk);}public override bool Equals(object b){return b is SourceKey&&Equals((SourceKey)b);}public override int GetHashCode(){unchecked{return Chunk.GetHashCode()*397^Span;}}}
  internal struct Root{public int X,Y,Z;public uint Raw;public int Kind;}
  private sealed class Cell
  {
   public Root[] Roots;public long Revision;
   // Triangles of the trees and of everything else per level, -1 while a model is missing. They count only as long as no model was thrown out.
   private readonly long[] trees={-1,-1,-1,-1},others={-1,-1,-1,-1};private int version=-1;
   public long Known(int level,bool tree,int now){if(version!=now){for(int i=0;i<4;i++)trees[i]=others[i]=-1;version=now;}return (tree?trees:others)[level];}
   public void Remember(int level,bool tree,long triangles){(tree?trees:others)[level]=triangles;}
  }
  private struct RootPose{public Quaternion Rotation;public Vector3 Offset;}private readonly Dictionary<uint,RootPose> rootPoses=new Dictionary<uint,RootPose>();private long poseHits,poseMisses;
  private struct PartPose{public Matrix4x4 Matrix;public Bounds Bounds;}
  private sealed class Part{public readonly Dictionary<uint,PartPose> Poses=new Dictionary<uint,PartPose>();public Mesh Mesh;public Material Material;public Matrix4x4 Local;public Bounds Bounds;public int Sub;public long Triangles;public string BatchKey;}
  private readonly Dictionary<SourceKey,Cell> cells=new Dictionary<SourceKey,Cell>();private readonly Dictionary<int,int> assetUse=new Dictionary<int,int>();private readonly Dictionary<int,Part[]> assets=new Dictionary<int,Part[]>();private readonly Dictionary<KeyValuePair<Material,Color>,Material> materials=new Dictionary<KeyValuePair<Material,Color>,Material>();private readonly HashSet<SourceKey> changed=new HashSet<SourceKey>();
  private sealed class ObjectWork{public Task<KeyValuePair<SourceKey,Cell>[]> Task;public int Epoch;public SourceKey[] Keys;public readonly HashSet<SourceKey> Changed=new HashSet<SourceKey>();}
  private readonly List<ObjectWork> works=new List<ObjectWork>();private readonly LodStageTimings timings=new LodStageTimings();private System.Diagnostics.Stopwatch assetClock;private CancellationTokenSource cancel=new CancellationTokenSource();private int epoch,settingsRevision=-1,frame;private long lastX,lastZ;private bool positioned;private float nextSelection;private SourceKey[] selected=new SourceKey[0];private long referencedMeshBytes,reads,failures,sourceWaits,stale;private float readAfter;private readonly HashSet<SourceKey> manual=new HashSet<SourceKey>();private readonly LodRebuildTracker<SourceKey> rebuild=new LodRebuildTracker<SourceKey>();public int ManualRetired{get{return rebuild.Retired;}}public int ManualTotal{get;private set;}public int ManualPending{get{return manual.Count;}}
  public void Regenerate(){epoch++;cancel.Cancel();cancel.Dispose();cancel=new CancellationTokenSource();manual.Clear();manual.UnionWith(selected);rebuild.Begin(selected);ManualTotal=manual.Count;changed.UnionWith(selected);lookAgain=ownAgain=true;
   // Keep current roots and shared proxies visible until each replacement is ready.
   // Source regeneration refreshes derived snapshots, never native vegetation.
   nextSelection=readAfter=0;}
  private readonly Matrix4x4[] drawBuffer=new Matrix4x4[1023];private readonly Dictionary<SourceKey,float> sourceRetry=new Dictionary<SourceKey,float>();private long cacheMisses;private int drawn,drawnOthers,drawnCalls,shadowClusters,lastRadius;private long drawnTriangles;private bool disabled;
  /// <summary>Numbers of the last picture. Put together only when somebody reads them.</summary>
  public string Status{get{return disabled?"Static objects disabled":"Static objects poseCacheHits="+poseHits+" poseCacheMisses="+poseMisses+" stageTimings="+timings.Summary+" diagnosticMode="+DiagnosticMode+" clusters="+clusters.Count+" clusterBuilds="+clusterBuilds+" shadowClusters="+shadowClusters+" shaderInventory="+shaderInventory+" trees="+drawn+" bushesAndProps="+drawnOthers+" drawCalls="+drawnCalls+" triangles="+drawnTriangles+" nearCells="+cells.Keys.Count(k=>k.Span==1)+" ownedTreeChunks="+owned.Count+" ownedTreeTriangles="+ownedTriangles+" ringTreeChunks="+ringTrees+" ringTreeChunksOverBudget="+ringMissing+" ringTreeTriangles="+ringTriangles+" cells="+cells.Count+" selected="+selected.Length+" sourceReads="+reads+" sourceWaits="+sourceWaits+" failed="+failures+" stale="+stale+" job="+works.Count+" assetTypes="+assets.Count+" referencedMeshBytes="+referencedMeshBytes+" objectInstanceMatrixBytes="+clusters.Values.Sum(k=>k.Batches.Sum(v=>v.Matrices.Length*64L))+" rootPayloadBytes="+cells.Values.Sum(c=>c.Roots.Length*20)+" nearRadius="+lastRadius+" emptyAssetTypes="+assets.Values.Count(v=>v.Length==0)+" cellCacheHits="+selected.Count(c=>cells.ContainsKey(c)&&!changed.Contains(c))+" cellCacheMisses="+cacheMisses+" horizonCoverage=tile-forest-meshes";}}
  public StaticObjectLod(){StaticBlockLodService.ChangedChunk+=Changed;}
  public int PendingJobs{get{return works.Count;}}
  public bool WantsSlot{get{float now=Time.realtimeSinceStartup;return works.Count<4&&now>=readAfter&&AnyOpen(now);}}
  // Looked through again only after something changed: a finished job, another selection, a changed chunk, or a wait that is over.
  private bool lookAgain=true,anyOpen;
  private bool AnyOpen(float now)
  {
   if(!lookAgain&&sourceRetry.Count==0)return anyOpen;lookAgain=false;foreach(var c in selected)if(Wanted(c,now))return anyOpen=true;return anyOpen=false;
  }
  private bool Wanted(SourceKey c,float now){float until;return (!cells.ContainsKey(c)||changed.Contains(c))&&(!sourceRetry.TryGetValue(c,out until)||now>=until);}
  private void Changed(ChunkCoordinate c){var near=new SourceKey(c,1);changed.Add(near);lookAgain=true;ownAgain=true;foreach(var job in works)job.Changed.Add(near);}
  internal static int Classify(BlockValue b){if(b.isair||b.ischild||b.isTerrain||b.Block.IsSleeperBlock)return 0;string name=b.Block.GetBlockName().ToLowerInvariant();if(b.Block.shape is BlockShapeModelEntity){if(name.Contains("stump"))return 3;if(name.Contains("grass")||name.Contains("shrub")||name.Contains("bush")||name.Contains("flower"))return 2;if(name.Contains("tree")||name.Contains("cactus"))return 1;if(name.Contains("shrub")||name.Contains("bush"))return 2;return 3;}return 0;}
  internal static Root[] Extract(StaticBlockSnapshot state)
  {
   var kinds=new int[state.Kinds];bool any=false;for(int k=0;k<kinds.Length;k++)any|=(kinds[k]=Classify(new BlockValue{rawData=state.Voxel(k).Raw}))!=0;var result=new List<Root>();if(!any)return result.ToArray();
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)for(int y=1;y<255;y++){int k=state.Kind(x,y,z);if(kinds[k]!=0&&result.Count<512)result.Add(new Root{X=x,Y=y,Z=z,Raw=state.Voxel(k).Raw,Kind=kinds[k]});}return result.ToArray();
  }
  private static long Solid(LOD level){long n=0;foreach(var r in level.renderers){var filter=r==null?null:r.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;for(int i=0;i<filter.sharedMesh.subMeshCount;i++)n+=(long)filter.sharedMesh.GetIndexCount(i)/3;}return n;}
  private Part[] Asset(BlockValue block,int level,ref int loads)
  {
   int key=block.type*4+level;Part[] parts;if(assets.TryGetValue(key,out parts)){assetUse[key]=frame;return parts;}if(loads>=4||loads>0&&assetClock!=null&&assetClock.Elapsed.TotalMilliseconds>=2)return new Part[0];
   if(assets.Count>=384){var old=assetUse.OrderBy(v=>v.Value).First();if(old.Value>=frame-60)return new Part[0];assets.Remove(old.Key);assetUse.Remove(old.Key);assetVersion++;var retained=new HashSet<Material>(assets.Values.SelectMany(a=>a).Select(a=>a.Material));foreach(var pair in materials.ToArray())if(!retained.Contains(pair.Value)){UnityEngine.Object.Destroy(pair.Value);materials.Remove(pair.Key);}}
   assetUse[key]=frame;loads++;
   var shape=block.Block.shape as BlockShapeModelEntity;if(shape==null)return new Part[0];var root=shape.getPrefab();if(root==null){assets[key]=new Part[0];return assets[key];}
   var groups=root.GetComponentsInChildren<LODGroup>(true);var excluded=new HashSet<Renderer>();var included=new HashSet<Renderer>();foreach(var group in groups){var levels=group.GetLODs();if(levels.Length==0)continue;int choice=level>=3?levels.Length-1:Math.Min(levels.Length-1,level);while(choice>0&&!levels[choice].renderers.Any(r=>r is MeshRenderer&&r.GetComponent<MeshFilter>()!=null))choice--;
    // Levels 0 to 2 are solid trees. Where the game has fewer models, its picture must not take their place.
    if(level<3&&Classify(block)==1)while(choice>0&&Solid(levels[choice])<=64)choice--;foreach(var l in levels)foreach(var r in l.renderers)if(r!=null)excluded.Add(r);foreach(var r in levels[choice].renderers)if(r!=null)included.Add(r);}
   var tint=block.Block.tintColor.a>0?block.Block.tintColor:block.Block.defaultTintColor;var list=new List<Part>();foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null||filter.sharedMesh==null||excluded.Contains(renderer)&&!included.Contains(renderer))continue;var mesh=filter.sharedMesh;if(mesh.vertexCount>80000)continue;var mats=renderer.sharedMaterials;for(int sub=0;sub<Math.Min(mesh.subMeshCount,mats.Length);sub++){if(mats[sub]==null)continue;Material material;var look=new KeyValuePair<Material,Color>(mats[sub],tint.a>0?tint:Color.clear);if(!materials.TryGetValue(look,out material)){if(materials.Count>=512)continue;material=new Material(mats[sub]);material.enableInstancing=true;// The game paints cars, containers and furniture in the colour of their block.
     if(tint.a>0&&material.HasProperty("_Color"))material.SetColor("_Color",tint);materials.Add(look,material);}list.Add(new Part{Mesh=mesh,Material=material,Sub=sub,Local=Matrix4x4.Scale(root.localScale)*root.worldToLocalMatrix*filter.transform.localToWorldMatrix,Bounds=mesh.bounds});}}
   parts=list.ToArray();foreach(var part in parts){part.Triangles=(long)part.Mesh.GetIndexCount(part.Sub)/3;part.BatchKey=part.Mesh.GetInstanceID()+":"+part.Material.GetInstanceID()+":"+part.Sub;}assets[key]=parts;referencedMeshBytes=assets.Values.SelectMany(a=>a).Select(a=>a.Mesh).Distinct().Sum(m=>(long)UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m));return parts;
  }
  // The chunks whose trees are drawn here, nearest first, as many as the triangle budget holds in all directions. The
  // choice does not depend on the camera, so turning around never swaps a tree. The rest stays in the distant forest.
  // Loaded chunks close to their edge belong to it already: their trees are ready when the game removes them.
  private HashSet<ChunkCoordinate> owned=new HashSet<ChunkCoordinate>();private readonly Dictionary<ChunkCoordinate,float> leaving=new Dictionary<ChunkCoordinate,float>();private float nextOwned;private long ownedTriangles,ringTriangles;private int loads,ringTrees,ringMissing;private HashSet<ChunkCoordinate> ring=new HashSet<ChunkCoordinate>();public HashSet<ChunkCoordinate> OwnedTrees(){return owned;}
  // Trees that go back to the tile mesh stay until that mesh had time to arrive.
  private bool Leaving(ChunkCoordinate c,float now){float until;return leaving.TryGetValue(c,out until)&&now<until;}
  private static int DetailLevel(double distance,LodGraphicsSettings settings,int nearRadius){return distance<128?Math.Max(0,3-settings.Objects):distance<384?1:distance<nearRadius?2:3;}
  private Part[] Parts(BlockValue block,int level){var parts=Asset(block,level,ref loads);if(assets.ContainsKey(block.type*4+level))return parts;for(int other=3;other>=0;other--){Part[] loaded;if(assets.TryGetValue(block.type*4+other,out loaded))return loaded;}return parts;}
  private int assetVersion;
  // Triangles of one kind of models in a cell. ready: every model is there; otherwise others stand in for the missing ones.
  private long Triangles(Cell cell,int level,bool tree,out bool ready)
  {
   // Close to the limit of loaded models every use has to be seen, or a used one would be thrown out.
   bool remember=assets.Count<360;ready=true;if(remember){long known=cell.Known(level,tree,assetVersion);if(known>=0)return known;}
   long sum=0;foreach(var root in cell.Roots){if(root.Kind==1!=tree)continue;var block=new BlockValue{rawData=root.Raw};foreach(var part in Parts(block,level))sum+=part.Triangles;ready&=assets.ContainsKey(block.type*4+level);}
   if(ready&&remember&&assets.Count<360){cell.Known(level,tree,assetVersion);cell.Remember(level,tree,sum);}return sum;
  }
  private static double Away(ChunkCoordinate c,long x,long z){return Math.Max(Math.Abs((double)c.X*16+8-x),Math.Abs((double)c.Z*16+8-z));}
  // The selected cells that are read already, nearest first, then by place. Sorted by one number each instead of by objects.
  private long[] rowKeys=new long[0];private int[] rowIndex;private Cell[] rowCells;private ChunkCoordinate[] rowChunks;private HashSet<ChunkCoordinate> spareOwned;private Dictionary<ChunkCoordinate,int> spareLook=new Dictionary<ChunkCoordinate,int>();
  private int Nearest(long x,long z)
  {
   if(rowKeys.Length<selected.Length){int size=selected.Length+256;rowKeys=new long[size];rowIndex=new int[size];rowCells=new Cell[size];rowChunks=new ChunkCoordinate[size];}
   long cx=CoordinateConverter.FloorDivide(x,16),cz=CoordinateConverter.FloorDivide(z,16);int n=0;for(int i=0;i<selected.Length;i++){var c=selected[i].Chunk;if(!cells.ContainsKey(selected[i]))continue;long away=Math.Max(Math.Abs(c.X*16+8-x),Math.Abs(c.Z*16+8-z));rowKeys[n]=(away<<24)+((c.X-cx+2048)<<12)+(c.Z-cz+2048);rowIndex[n++]=i;}
   Array.Sort(rowKeys,rowIndex,0,n);for(int i=0;i<n;i++){var key=selected[rowIndex[i]];rowChunks[i]=key.Chunk;rowCells[i]=cells[key];}return n;
  }
  // Per chunk: model level of its trees plus one, and 8 when bushes and small objects are drawn as well.
  private Dictionary<ChunkCoordinate,int> look=new Dictionary<ChunkCoordinate,int>();private HashSet<ChunkCoordinate> lookNative;private bool ownAgain=true;private long ownX,ownZ;
  private void Own(long x,long z,LodGraphicsSettings settings,int nearRadius,HashSet<ChunkCoordinate> native,float now)
  {
   ownAgain|=loads>0;loads=0;if(now<nextOwned&&object.ReferenceEquals(lookNative,native))return;
   // Standing still with everything loaded gives the same answer again. Not relied upon when models may be thrown out for others.
   if(!ownAgain&&leaving.Count==0&&x==ownX&&z==ownZ&&object.ReferenceEquals(lookNative,native)&&assets.Count<384){nextOwned=now+.25f;return;}ownAgain=false;ownX=x;ownZ=z;nextOwned=now+.25f;lookNative=native;long budget=settings.Objects==1?150000:settings.Objects==2?400000:settings.Objects==3?1000000:2500000,extra=settings.Objects==1?50000:settings.Objects==2?100000:settings.Objects==3?200000:400000,used=0,small=0;var next=spareOwned??new HashSet<ChunkCoordinate>();spareOwned=null;next.Clear();var state=spareLook;state.Clear();bool full=false;
   // The ring behind the loaded chunks comes first and has budgets of its own: all of its trees are solid models, and doors, furniture,
   // cars and bushes stand there too.
   int count=Nearest(x,z),finest=NearRing.FinestTree(settings);var first=new List<Cell>();var places=new List<ChunkCoordinate>();var costs=new List<long[]>();bool there;
   for(int i=0;i<count;i++)
   {
    var chunk=rowChunks[i];if(!ring.Contains(chunk))continue;var cell=rowCells[i];var cost=new long[3];bool ready=true;for(int l=finest;l<3;l++){cost[l]=Triangles(cell,l,true,out there);ready&=there;}
    if(!ready)continue;first.Add(cell);places.Add(chunk);costs.Add(native.Contains(chunk)?new long[3]:cost);
   }
   var levels=NearRing.TreeLevels(costs,finest,NearRing.TreeTriangles(settings));long things=0,thingLimit=NearRing.ObjectTriangles(settings);ringTrees=ringMissing=0;ringTriangles=0;
   for(int i=0;i<places.Count;i++)
   {
    var chunk=places[i];if(levels[i]<0){ringMissing++;continue;}next.Add(chunk);if(native.Contains(chunk))continue;ringTrees++;ringTriangles+=costs[i][levels[i]];int value=levels[i]+1;long other=Triangles(first[i],levels[i],false,out there);if(things+other<=thingLimit){things+=other;value|=8;}state[chunk]=value;
   }
   for(int i=0;i<count;i++)
   {
    var chunk=rowChunks[i];if(ring.Contains(chunk))continue;bool loaded=native.Contains(chunk),ready;double distance=Away(chunk,x,z);int level=Math.Max(finest,DetailLevel(distance,settings,nearRadius));
    // Models of further chunks are asked for even when the budget is used up, so that they are there when it is not.
    long cost=Triangles(rowCells[i],level,true,out ready),other=distance>nearRadius/2?0:Triangles(rowCells[i],level,false,out there);
    if(!ready||full)continue;if(!loaded){if(used+cost>budget){full=true;continue;}used+=cost;}next.Add(chunk);int value=level+1;if(!loaded&&distance<=nearRadius/2&&small+other<=extra){small+=other;value|=8;}if(!loaded)state[chunk]=value;
   }
   foreach(var c in owned)if(!next.Contains(c))leaving[c]=now+1;foreach(var c in leaving.Where(r=>r.Value<=now||next.Contains(r.Key)).Select(r=>r.Key).ToArray())leaving.Remove(c);ownAgain|=loads>0;ownedTriangles=used;if(!owned.SetEquals(next))owned=next;else spareOwned=next;
   foreach(var c in leaving.Keys){int old;if(!native.Contains(c)&&look.TryGetValue(c,out old))state[c]=old;}
   foreach(var row in state){int old;if(!look.TryGetValue(row.Key,out old)||old!=row.Value)Touch(row.Key);}foreach(var c in look.Keys)if(!state.ContainsKey(c))Touch(c);spareLook=look;look=state;
  }
  // Finished instance lists for areas of 8 x 8 chunks. They change only with their content, not with the camera.
  private sealed class Batch{public Part Part;public Matrix4x4[] Matrices;}
  private sealed class Cluster{public Batch[] Batches=new Batch[0];public Bounds Bounds;public Vector3 Origin;public bool Dirty=true;public int Trees,Others;public long Triangles;}
  private readonly Dictionary<ChunkCoordinate,Cluster> clusters=new Dictionary<ChunkCoordinate,Cluster>();private long clusterBuilds;private readonly List<ChunkCoordinate> empty=new List<ChunkCoordinate>();
  private static ChunkCoordinate Area(ChunkCoordinate c){return new ChunkCoordinate(CoordinateConverter.FloorDivide(c.X,8),CoordinateConverter.FloorDivide(c.Z,8));}
  private void Touch(ChunkCoordinate c){var at=Area(c);Cluster k;if(!clusters.TryGetValue(at,out k))clusters.Add(at,k=new Cluster());k.Dirty=true;}
  private RootPose Pose(BlockValue b){RootPose pose;if(rootPoses.TryGetValue(b.rawData,out pose))return pose;var shape=(BlockShapeModelEntity)b.Block.shape;pose=new RootPose{Rotation=shape.GetRotation(b)};pose.Offset=shape.GetRotatedOffset(b.Block,pose.Rotation)+new Vector3(0,-.5f,0);if(rootPoses.Count<512)rootPoses[b.rawData]=pose;return pose;}
  private void Fill(ChunkCoordinate area,Cluster k)
  {
   k.Dirty=false;k.Origin=Origin.position;k.Trees=k.Others=0;k.Triangles=0;clusterBuilds++;var lists=new Dictionary<string,List<Matrix4x4>>();var parts=new Dictionary<string,Part>();bool any=false;
   for(int j=0;j<8;j++)for(int i=0;i<8;i++)
   {
    var chunk=new ChunkCoordinate(area.X*8+i,area.Z*8+j);int state;Cell cell;if(!look.TryGetValue(chunk,out state)||!cells.TryGetValue(new SourceKey(chunk,1),out cell))continue;int level=(state&7)-1;var corner=new Vector3((float)((decimal)chunk.X*16-(decimal)k.Origin.x),-k.Origin.y,(float)((decimal)chunk.Z*16-(decimal)k.Origin.z));
    foreach(var item in cell.Roots)
    {
     if(item.Kind!=1&&(state&8)==0)continue;var b=new BlockValue{rawData=item.Raw};var root=Pose(b);var position=corner+new Vector3(item.X+.5f,item.Y+.5f,item.Z+.5f)+root.Offset;var chosen=Parts(b,level);if(chosen.Length==0){int key=b.type*4+level;Part[] known;if(!assets.TryGetValue(key,out known))k.Dirty=true;continue;}
     foreach(var part in chosen)
     {
      PartPose pose;if(!part.Poses.TryGetValue(b.rawData,out pose)){poseMisses++;pose.Matrix=Matrix4x4.TRS(Vector3.zero,root.Rotation,Vector3.one)*part.Local;pose.Bounds=ConservativeBounds(part,pose.Matrix);if(part.Poses.Count<16)part.Poses[b.rawData]=pose;}else poseHits++;
      var matrix=pose.Matrix;matrix.m03+=position.x;matrix.m13+=position.y;matrix.m23+=position.z;var bounds=pose.Bounds;bounds.center+=position;if(any)k.Bounds.Encapsulate(bounds);else k.Bounds=bounds;any=true;List<Matrix4x4> list;if(!lists.TryGetValue(part.BatchKey,out list)){lists.Add(part.BatchKey,list=new List<Matrix4x4>());parts.Add(part.BatchKey,part);}list.Add(matrix);k.Triangles+=part.Triangles;
     }
     if(item.Kind==1)k.Trees++;else k.Others++;
    }
   }
   k.Batches=lists.Select(row=>new Batch{Part=parts[row.Key],Matrices=row.Value.ToArray()}).ToArray();
  }
  // The place of everything in a finished area after the game has moved its origin.
  private static void Shift(Cluster k)
  {
   var by=k.Origin-Origin.position;k.Origin=Origin.position;
   // Adding large numbers costs digits; after a long jump the area is also worked out again.
   if(by.sqrMagnitude>4096f*4096f)k.Dirty=true;
   k.Bounds.center+=by;foreach(var batch in k.Batches){var m=batch.Matrices;for(int i=0;i<m.Length;i++){m[i].m03+=by.x;m[i].m13+=by.y;m[i].m23+=by.z;}}
  }
  private int measured;
  /// <summary>Hands the size of every installed tree model to the distant forest. A few milliseconds per frame, true when done.</summary>
  /// <summary>The own copies of materials of the game take the colour of their originals. Returns how many.</summary>
  public int Recolour(Dictionary<Material,Color> colours)
  {
   int n=0;foreach(var pair in materials){Color c;if(pair.Key.Key!=null&&pair.Value!=null&&pair.Key.Value.a<=0&&colours.TryGetValue(pair.Key.Key,out c)&&pair.Value.HasProperty("_Color")){pair.Value.SetColor("_Color",c);if(pair.Key.Key.HasProperty("_MainTex"))pair.Value.SetTexture("_MainTex",pair.Key.Key.GetTexture("_MainTex"));n++;}}return n;
  }
  public bool MeasureTrees()
  {
   var clock=System.Diagnostics.Stopwatch.StartNew();while(measured<LodSpecies.All.Length&&clock.Elapsed.TotalMilliseconds<4)
   {
    var kind=LodSpecies.All[measured++];try{var block=Block.GetBlockValue("IWE_"+kind.BlockName,false);if(block.isair)block=Block.GetBlockValue(kind.BlockName,false);if(block.isair)continue;var shape=block.Block.shape as BlockShapeModelEntity;var root=shape==null?null:shape.getPrefab();if(root==null)continue;float top=0,side=0;
     foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){if(filter.sharedMesh==null||filter.GetComponent<MeshRenderer>()==null)continue;var matrix=Matrix4x4.Scale(root.localScale)*root.worldToLocalMatrix*filter.transform.localToWorldMatrix;var b=filter.sharedMesh.bounds;for(int i=0;i<8;i++){var v=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));top=Math.Max(top,v.y);side=Math.Max(side,Math.Max(Math.Abs(v.x),Math.Abs(v.z)));}}
     kind.Measure(top,side*2);}catch(Exception error){InfiniteWorld.Bridge.GameLog.Info("IWE_LOD_TREE_SIZE_UNAVAILABLE "+kind.BlockName+" "+error.Message);}
   }
   return measured>=LodSpecies.All.Length;
  }
  // Conservative managed AABB/plane test avoids a native interop call per instance.
  // One-centimetre tolerance only expands visibility near numerical boundaries.
  public static bool FrustumVisible(Plane[] planes,Bounds bounds){var c=bounds.center;var e=bounds.extents;for(int i=0;i<planes.Length;i++){var n=planes[i].normal;float distance=n.x*c.x+n.y*c.y+n.z*c.z+planes[i].distance;float radius=Math.Abs(n.x)*e.x+Math.Abs(n.y)*e.y+Math.Abs(n.z)*e.z;if(distance+radius<-.01f)return false;}return true;}
  private static Bounds ConservativeBounds(Part part,Matrix4x4 matrix){var e=part.Bounds.extents;var extents=new Vector3(Mathf.Abs(matrix.m00)*e.x+Mathf.Abs(matrix.m01)*e.y+Mathf.Abs(matrix.m02)*e.z,Mathf.Abs(matrix.m10)*e.x+Mathf.Abs(matrix.m11)*e.y+Mathf.Abs(matrix.m12)*e.z,Mathf.Abs(matrix.m20)*e.x+Mathf.Abs(matrix.m21)*e.y+Mathf.Abs(matrix.m22)*e.z);var pivot=matrix.MultiplyPoint3x4(Vector3.zero);float radius=extents.magnitude+(matrix.MultiplyPoint3x4(part.Bounds.center)-pivot).magnitude+2;return new Bounds(pivot,Vector3.one*(radius*2));}
  private Material Individual(Material source){Material result;if(individualMaterials.TryGetValue(source,out result))return result;if(individualMaterials.Count>=256){var old=individualMaterials.First();UnityEngine.Object.Destroy(old.Value);individualMaterials.Remove(old.Key);}result=new Material(source){enableInstancing=false};individualMaterials[source]=result;return result;}
  public void Update(Vector3i p,HashSet<ChunkCoordinate> native,Camera camera,Plane[] planes,LodGraphicsSettings settings,int busy)
  {
   frame=Time.frameCount;if(!AdvancedWorldAdapter.Enabled||!AdvancedWorldAdapter.Source.Features||settings.Objects==0){if(settingsRevision!=LodClientSettings.SourceRevision){epoch++;cancel.Cancel();cancel.Dispose();cancel=new CancellationTokenSource();cells.Clear();clusters.Clear();look.Clear();owned=new HashSet<ChunkCoordinate>();selected=new SourceKey[0];settingsRevision=LodClientSettings.SourceRevision;manual.Clear();ManualTotal=0;}disabled=true;return;}bool reset=settingsRevision!=LodClientSettings.SourceRevision||positioned&&LodCoverage.Discontinuity(p.x,p.z,lastX,lastZ,256);if(reset){lookAgain=ownAgain=true;manual.Clear();ManualTotal=0;epoch++;cancel.Cancel();cancel.Dispose();cancel=new CancellationTokenSource();selected=new SourceKey[0];nextSelection=0;}settingsRevision=LodClientSettings.SourceRevision;positioned=true;lastX=p.x;lastZ=p.z;
   for(int w=works.Count-1;w>=0;w--){var job=works[w];var done=job.Task;if(!done.IsCompleted)continue;works.RemoveAt(w);lookAgain=ownAgain=true;if(done.IsFaulted){var reason=done.Exception.GetBaseException();if(reason is StaticLodPendingException)sourceWaits++;else failures++;readAfter=Time.realtimeSinceStartup+(reason is StaticLodPendingException?1:2);}else if(!done.IsCanceled&&job.Epoch==epoch){foreach(var row in done.Result){if(job.Changed.Contains(row.Key)){stale++;continue;}if(row.Value==null){sourceWaits++;sourceRetry[row.Key]=Time.realtimeSinceStartup+1;continue;}sourceRetry.Remove(row.Key);cells[row.Key]=row.Value;Touch(row.Key.Chunk);changed.Remove(row.Key);manual.Remove(row.Key);rebuild.Complete(row.Key);reads++;}}else stale++;}
   int loadedReach=GameUtils.GetViewDistance()*16,edge=Math.Max(0,loadedReach-NearRing.Prepared(settings)*16),nearRadius=Math.Max(settings.Objects==1?256:settings.Objects==2?512:settings.Objects==3?768:1024,loadedReach+NearRing.Width(settings)*16+64),budget=settings.Objects==1?128:settings.Objects==2?384:settings.Objects==3?768:1536;float now=Time.realtimeSinceStartup;
   if(now>=nextSelection){nextSelection=now+1;lookAgain=ownAgain=true;int r=(nearRadius+15)/16;long cx=CoordinateConverter.FloorDivide(p.x,16),cz=CoordinateConverter.FloorDivide(p.z,16);var around=NearRing.Select(new ChunkCoordinate(cx,cz),loadedReach/16,settings,native,ring);ring=new HashSet<ChunkCoordinate>(around);var candidates=new List<ChunkCoordinate>();for(int z=-r;z<=r;z++)for(int x=-r;x<=r;x++){var c=new ChunkCoordinate(cx+x,cz+z);if((!native.Contains(c)||Away(c,p.x,p.z)>=edge)&&x*x+z*z<=r*r&&!ring.Contains(c))candidates.Add(c);}var near=candidates.OrderBy(c=>Math.Abs(c.X-cx)+Math.Abs(c.Z-cz)).ThenBy(c=>c.X).ThenBy(c=>c.Z).Take(budget).Select(c=>new SourceKey(c,1));selected=around.Select(c=>new SourceKey(c,1)).Concat(near).ToArray();var retain=new HashSet<SourceKey>(selected);// Keep old authoritative proxies until the replacement selection has source data.
    // Retention is bounded independently of draw/triangle budgets.
    if(selected.All(c=>cells.ContainsKey(c)&&!changed.Contains(c)))foreach(var c in cells.Keys.ToArray())if(!retain.Contains(c)&&!Leaving(c.Chunk,now))cells.Remove(c);
    int retainedBudget=Math.Max(128,selected.Length*2);foreach(var c in cells.Keys.Where(c=>!retain.Contains(c)).OrderByDescending(c=>Math.Abs((decimal)c.Chunk.X*16-p.x)+Math.Abs((decimal)c.Chunk.Z*16-p.z)).ToArray()){if(cells.Count<=retainedBudget)break;cells.Remove(c);}foreach(var c in sourceRetry.Keys.ToArray())if(!retain.Contains(c))sourceRetry.Remove(c);changed.RemoveWhere(c=>!retain.Contains(c));manual.RemoveWhere(c=>!retain.Contains(c));rebuild.Retain(retain);}
   int slots=Math.Max(0,settings.Workers-busy-works.Count);
   int objectLimit=Math.Max(1,Math.Min(4,(settings.Workers+2)/3));
   while(slots-->0&&works.Count<objectLimit&&settings.BackgroundGenerationAllowed&&now>=readAfter&&AnyOpen(now)){
    var inflight=new HashSet<SourceKey>(works.SelectMany(j=>j.Keys));
    var eligible=selected.Where(c=>!inflight.Contains(c)&&Wanted(c,now));
    var keys=eligible.Take(4).ToArray();
    if(keys.Length==0)break;cacheMisses+=keys.Length;
    var source=AdvancedWorldAdapter.Source;var token=cancel.Token;
    var job=new ObjectWork{Epoch=epoch,Keys=keys};
    job.Task=timings.Run("vegetation-source",()=>{bool previous=StaticBlockLodService.BackgroundReads;StaticBlockLodService.BackgroundReads=true;try{return keys.Select(c=>{token.ThrowIfCancellationRequested();try{var state=StaticBlockSource.Read(c.Chunk,source,token);return new KeyValuePair<SourceKey,Cell>(c,new Cell{Roots=Extract(state),Revision=state.Revision});}catch(StaticLodPendingException){return new KeyValuePair<SourceKey,Cell>(c,null);}}).ToArray();}finally{StaticBlockLodService.BackgroundReads=previous;}},token);
    works.Add(job);
   }
   assetClock=System.Diagnostics.Stopwatch.StartNew();
   Own(p.x,p.z,settings,nearRadius,native,now);int trees=0,others=0,calls=0,rebuilt=0,casting=0;long triangles=0;float shadowReach=settings.Shadows>=4?QualitySettings.shadowDistance:0;var eye=camera.transform.position;
   empty.Clear();foreach(var row in clusters)
   {
    var k=row.Value;if(k.Origin!=Origin.position)Shift(k);if(k.Dirty&&rebuilt<6){rebuilt++;Fill(row.Key,k);if(k.Batches.Length==0&&!k.Dirty){empty.Add(row.Key);continue;}}
    if(k.Batches.Length==0||DiagnosticMode!=2&&!FrustumVisible(planes,k.Bounds)&&(shadowReach<=0||(k.Bounds.ClosestPoint(eye)-eye).magnitude>64))continue;trees+=k.Trees;others+=k.Others;triangles+=k.Triangles;
    // Real shadows where the game draws shadows at all; further away the shade is part of the distant ground.
    bool cast=shadowReach>0&&(k.Bounds.ClosestPoint(eye)-eye).magnitude<shadowReach;var mode=cast?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;if(cast)casting++;
    foreach(var batch in k.Batches)
    {
     var part=batch.Part;if(part.Mesh==null||part.Material==null){k.Dirty=true;continue;}
     if(!SystemInfo.supportsInstancing||DiagnosticMode==1){foreach(var matrix in batch.Matrices){Graphics.DrawMesh(part.Mesh,matrix,DiagnosticMode==1?Individual(part.Material):part.Material,0,camera,part.Sub,null,mode,cast);calls++;}continue;}
     for(int first=0;first<batch.Matrices.Length;first+=1023){int count=Math.Min(1023,batch.Matrices.Length-first);var source=batch.Matrices;if(first>0||count<source.Length){Array.Copy(source,first,drawBuffer,0,count);source=drawBuffer;}Graphics.DrawMeshInstanced(part.Mesh,part.Sub,part.Material,source,count,null,mode,cast,0,camera);calls++;}
    }
   }
   foreach(var area in empty)clusters.Remove(area);
   if(Time.realtimeSinceStartup>=nextInventory){nextInventory=Time.realtimeSinceStartup+2;shaderInventory=string.Join(";",assets.Values.SelectMany(parts=>parts).Select(part=>part.Material.shader.name+"["+string.Join(",",part.Material.shaderKeywords)+"]").Distinct().Take(8).ToArray());}
   drawn=trees;drawnOthers=others;drawnCalls=calls;drawnTriangles=triangles;shadowClusters=casting;lastRadius=nearRadius;disabled=false;
  }
  public void Stop(){foreach(var work in works)work.Task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);StaticBlockLodService.ChangedChunk-=Changed;cancel.Cancel();foreach(var material in individualMaterials.Values)UnityEngine.Object.Destroy(material);individualMaterials.Clear();foreach(var material in materials.Values)UnityEngine.Object.Destroy(material);materials.Clear();assets.Clear();assetUse.Clear();rootPoses.Clear();cells.Clear();clusters.Clear();look.Clear();}
 }
}
#endif
