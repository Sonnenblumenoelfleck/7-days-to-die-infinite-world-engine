#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// Experimental and off unless the player switches it on (foliage=1 in IWE/client-seasons.ini, or Ctrl+F6): autumn colours and bare crowns of the
 /// broad-leaved trees. The trees of the game, the near LOD and the distant forest show the same step: the first two share the materials and
 /// models of the installed game, and the texture of the last one is painted from the same picture. No chunk and no LOD mesh is built again. If one
 /// of the three cannot follow, none changes. Everything lives in memory and is put back on switching off, on leaving the world and on any error.
 /// </summary>
 internal sealed class SeasonFoliage
 {
  private sealed class Model{public Mesh Mesh;public int[] Triangles,Groups;}
  private sealed class Board{public TreeImpostors.Origin Origin;public LodImpostorSource Source;public byte[][] Next;public Texture2D Shown;public List<LodImpostorPatch> Patches;}
  private sealed class Result{public SeasonLook Look;public List<int[]> Meshes=new List<int[]>();public List<Board> Boards=new List<Board>();}
  private static bool? wanted;private static string path;public static string Status="foliage off";
  private readonly Dictionary<Material,Color> originals=new Dictionary<Material,Color>();private readonly List<Model> models=new List<Model>();private readonly List<Board> boards=new List<Board>();private readonly Queue<KeyValuePair<Material,Mesh>> unread=new Queue<KeyValuePair<Material,Mesh>>();private readonly Queue<Action> steps=new Queue<Action>();
  private CancellationTokenSource cancel;private Task<Result> work;private SeasonLook shown;private bool found,broken;private float next;private int changes;private double longest;
  public static bool Wanted
  {
   get{if(!wanted.HasValue){path=Path.Combine(GameIO.GetUserGameDataDir(),"IWE/client-seasons.ini");try{wanted=File.Exists(path)&&File.ReadAllText(path).Contains("foliage=1");}catch(Exception e)when(FaultPolicy.Handleable(e)){wanted=false;}}return wanted.Value;}
  }
  private static void Toggle(){bool on=!Wanted;wanted=on;try{Directory.CreateDirectory(Path.GetDirectoryName(path));AtomicFile.WriteText(path,"foliage="+(on?1:0)+"\n");}catch(Exception e)when(FaultPolicy.Handleable(e)){GameLog.Info("IWE_FOLIAGE_SETTINGS "+e.GetType().Name);}}
  /// <summary>Once per frame. Most frames only compare two numbers once a second; a change is spread over many frames.</summary>
  public void Update(World world,StaticObjectLod objects,TreeImpostors impostors)
  {
   if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&Input.GetKeyDown(KeyCode.F6)){Toggle();broken=false;next=0;}if(broken)return;
   try
   {
    if(!Wanted){if(!shown.Neutral||work!=null||steps.Count>0)Restore(objects,impostors);Status="foliage off";return;}
    if(!impostors.CanRepaint){Status="foliage unavailable: the distant forest has no pictures";return;}
    var clock=System.Diagnostics.Stopwatch.StartNew();
    if(steps.Count>0){while(steps.Count>0&&clock.Elapsed.TotalMilliseconds<.7)steps.Dequeue()();longest=Math.Max(longest,clock.Elapsed.TotalMilliseconds);return;}
    if(unread.Count>0){Read(unread.Dequeue());longest=Math.Max(longest,clock.Elapsed.TotalMilliseconds);return;}
    if(work!=null){if(!work.IsCompleted)return;var done=work;work=null;if(done.IsFaulted)throw done.Exception.GetBaseException();if(!done.IsCanceled)Show(done.Result,objects,impostors);return;}
    float now=Time.realtimeSinceStartup;if(now<next)return;next=now+1;var look=SeasonLook.Of(Seasons.Now(world.worldTime));if(look.Equals(shown))return;
    if(!found){Find(impostors);found=true;next=0;return;}
    // One picture per frame comes back from the graphics card, once; the few megabytes stay while the trees are coloured.
    var bare=boards.FirstOrDefault(b=>b.Source==null);if(bare!=null){bare.Source=impostors.Copy(bare.Origin);next=0;longest=Math.Max(longest,clock.Elapsed.TotalMilliseconds);return;}Begin(look,impostors);
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){broken=true;Status="foliage stopped: "+e.Message;GameLog.Info("IWE_FOLIAGE_STOPPED "+e.GetType().Name+" "+e.Message);Restore(objects,impostors);}
  }
  private static bool Broad(string name){if(!name.StartsWith("tree",StringComparison.Ordinal)||name.Contains("Dead")||name.Contains("Burnt"))return false;if(name.StartsWith("treePlantedOak",StringComparison.Ordinal))return true;int i=LodSpecies.Find(name);return i>=0&&LodSpecies.All[i].Crown==LodCrown.Broadleaf;}
  // Materials that only broad-leaved trees use, and the models with readable leaves.
  private void Find(TreeImpostors impostors)
  {
   var broad=new HashSet<Material>();var other=new HashSet<Material>();var meshes=new Dictionary<Mesh,Material>();
   foreach(var b in Block.list)
   {
    var shape=b==null||!(b is BlockPlant)?null:b.shape as BlockShapeModelEntity;if(shape==null)continue;string name=b.GetBlockName();bool tree=name.StartsWith("tree",StringComparison.Ordinal)||name.StartsWith("IWE_tree",StringComparison.Ordinal);if(!tree)continue;if(name.StartsWith("IWE_",StringComparison.Ordinal))name=name.Substring(4);
    // Helpers stand for a choice of other trees and share their materials.
    if(name.Contains("Helper")||name.Contains("Master"))continue;var root=shape.getPrefab();if(root==null)continue;bool mine=Broad(name);
    foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)){var filter=r.GetComponent<MeshFilter>();foreach(var m in r.sharedMaterials){if(m==null||m.shader==null||!m.HasProperty("_Color")||!m.shader.name.StartsWith("Game/SpeedTree",StringComparison.Ordinal))continue;if(!mine){other.Add(m);continue;}if(m.shader.name=="Game/SpeedTree"&&!m.IsKeywordEnabled("GEOM_TYPE_LEAF")&&!m.IsKeywordEnabled("GEOM_TYPE_FROND"))continue;broad.Add(m);if(filter!=null&&filter.sharedMesh!=null&&m.shader.name=="Game/SpeedTree8"&&!m.IsKeywordEnabled("EFFECT_BILLBOARD"))meshes[filter.sharedMesh]=m;}}
   }
   broad.ExceptWith(other);foreach(var m in broad)originals[m]=m.GetColor("_Color");foreach(var m in meshes.OrderBy(m=>m.Value.GetInstanceID()))if(m.Key.isReadable&&m.Key.subMeshCount==1)unread.Enqueue(new KeyValuePair<Material,Mesh>(m.Value,m.Key));
   foreach(var o in impostors.Origins)if(o.Broad&&originals.ContainsKey(o.Native))boards.Add(new Board{Origin=o});if(originals.Count==0||boards.Count==0)throw new InvalidOperationException("no broad-leaved trees recognised");
   GameLog.Info("IWE_FOLIAGE_FOUND materials="+originals.Count+" models="+unread.Count+" pictures="+boards.Count);
  }
  // Leaves are told from wood by the texture of the tree; it is read once per material and given back after the last model.
  private Material pictured;private byte[] picture;
  private void Read(KeyValuePair<Material,Mesh> item)
  {
   var mesh=item.Value;var uv=new List<Vector2>();if(mesh!=null)mesh.GetUVs(0,uv);if(mesh!=null&&uv.Count==mesh.vertexCount)
   {
    if(pictured!=item.Key){var texture=item.Key.GetTexture("_MainTex");if(texture==null)return;picture=TreeImpostors.Read(texture);pictured=item.Key;}var flat=new float[uv.Count*2];for(int i=0;i<uv.Count;i++){flat[i*2]=uv[i].x;flat[i*2+1]=uv[i].y;}
    var triangles=mesh.GetTriangles(0);var groups=SeasonLook.Groups(triangles,flat,picture,TreeImpostors.Capture,TreeImpostors.Capture);int leaves=groups.Count(g=>g>=0);GameLog.Info("IWE_FOLIAGE_MODEL "+mesh.name+" triangles="+groups.Length+" leaves="+leaves);if(leaves>0&&leaves<groups.Length)models.Add(new Model{Mesh=mesh,Triangles=triangles,Groups=groups});
   }
   if(unread.Count==0){picture=null;pictured=null;}
  }
  private void Begin(SeasonLook look,TreeImpostors impostors)
  {
   if(cancel==null)cancel=new CancellationTokenSource();var token=cancel.Token;var sheet=impostors.Sheet;bool bare=look.Bare!=shown.Bare;
   work=LodWorkers.Shared.Run(()=>
   {
    var r=new Result{Look=look};if(bare)foreach(var m in models){token.ThrowIfCancellationRequested();r.Meshes.Add(look.Thin(m.Triangles,m.Groups));}
    for(int i=0;i<boards.Count;i++)
    {
     token.ThrowIfCancellationRequested();var o=boards[i].Source;var b=new Board{Origin=boards[i].Origin};if(bare&&look.Bare>0){var near=(byte[])o.Rgba.Clone();look.Paint(near,o.Width,false);b.Next=Mips(near,o.Width);}
     var far=(byte[])o.Rgba.Clone();look.Paint(far,o.Width);b.Patches=sheet.Repaint(b.Origin.Model,new LodImpostorSource(o.Width,o.Height,far,o.Positions,o.Uv),token);if(b.Patches==null)throw new InvalidOperationException("picture of the distant forest does not fit");r.Boards.Add(b);
    }
    return r;
   },token);
  }
  private static byte[][] Mips(byte[] top,int size)
  {
   var all=new List<byte[]>{top};while(size>1){var from=all[all.Count-1];int n=size/2;var to=new byte[n*n*4];for(int y=0;y<n;y++)for(int x=0;x<n;x++){int r=0,g=0,b=0,a=0;for(int k=0;k<4;k++){int i=((y*2+k/2)*size+x*2+(k&1))*4,w=from[i+3];r+=from[i]*w;g+=from[i+1]*w;b+=from[i+2]*w;a+=w;}int o=(y*n+x)*4;if(a>0){to[o]=(byte)(r/a);to[o+1]=(byte)(g/a);to[o+2]=(byte)(b/a);to[o+3]=(byte)Math.Min(255,a*1.15/4);}}all.Add(to);size=n;}return all.ToArray();
  }
  private void Show(Result r,StaticObjectLod objects,TreeImpostors impostors)
  {
   for(int i=0;i<r.Meshes.Count;i++){var m=models[i];var t=r.Meshes[i];steps.Enqueue(()=>{if(m.Mesh!=null)m.Mesh.SetTriangles(t,0,false);});}
   for(int i=0;i<r.Boards.Count;i++)
   {
    var b=boards[i];var n=r.Boards[i];foreach(var p in n.Patches){var part=p;steps.Enqueue(()=>impostors.Apply(part));}
    if(n.Next!=null)steps.Enqueue(()=>{int size=(int)Math.Sqrt(n.Next[0].Length/4);var t=new Texture2D(size,size,TextureFormat.RGBA32,n.Next.Length,false){name="IWE bare tree",anisoLevel=1,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,hideFlags=HideFlags.HideAndDontSave};for(int l=0;l<n.Next.Length;l++)t.SetPixelData(n.Next[l],l);t.Apply(false,true);b.Origin.Native.SetTexture("_MainTex",t);Drop(b);b.Shown=t;});
    else if(r.Look.Bare==0&&b.Shown!=null)steps.Enqueue(()=>{b.Origin.Native.SetTexture("_MainTex",b.Origin.Picture);Drop(b);});
   }
   steps.Enqueue(()=>{shown=r.Look;changes++;Recolour(objects,shown);Status="foliage "+shown+" materials="+originals.Count+" models="+models.Count+" pictures="+boards.Count+" changes="+changes+" longestStepMs="+longest.ToString("F2");GameLog.Info("IWE_FOLIAGE_SHOWN "+Status);});
  }
  private static void Drop(Board b){if(b.Shown!=null)UnityEngine.Object.Destroy(b.Shown);b.Shown=null;}
  // Copies that the near LOD makes later take the present colour from their originals.
  private void Recolour(StaticObjectLod objects,SeasonLook look)
  {
   double r,g,b;look.Tint(out r,out g,out b);var colours=originals.Where(o=>o.Key!=null).ToDictionary(o=>o.Key,o=>new Color((float)(o.Value.r*r),(float)(o.Value.g*g),(float)(o.Value.b*b),o.Value.a));foreach(var c in colours)c.Key.SetColor("_Color",c.Value);if(objects!=null)objects.Recolour(colours);
  }
  /// <summary>Everything as the game made it, at once.</summary>
  public void Restore(StaticObjectLod objects,TreeImpostors impostors)
  {
   if(cancel!=null){cancel.Cancel();cancel.Dispose();cancel=null;}var running=work;work=null;if(running!=null)running.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);steps.Clear();
   foreach(var m in models)try{if(m.Mesh!=null)m.Mesh.SetTriangles(m.Triangles,0,false);}catch(Exception e)when(FaultPolicy.Handleable(e)){GameLog.Info("IWE_FOLIAGE_RESTORE "+e.GetType().Name);}
   foreach(var b in boards){if(b.Origin.Native!=null&&b.Shown!=null)b.Origin.Native.SetTexture("_MainTex",b.Origin.Picture);Drop(b);}if(originals.Count>0)Recolour(objects,new SeasonLook());
   if(impostors!=null&&impostors.CanRepaint&&boards.Count>0)
   {
    // The painted parts of the distant forest return to the original pictures. A job that still runs must not write into the sheet at the same time.
    if(running!=null)try{running.Wait();}catch(AggregateException){/* cancelled or already reported */}foreach(var b in boards){if(b.Source==null)continue;var patches=impostors.Sheet.Repaint(b.Origin.Model,b.Source,CancellationToken.None);b.Source=null;if(patches!=null)foreach(var p in patches)impostors.Apply(p);}
   }
   shown=new SeasonLook();next=0;
  }
 }
}
#endif
