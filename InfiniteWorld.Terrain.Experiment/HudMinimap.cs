#if IWE_TERRAIN_CLIENT
using System;using System.Collections;using System.Collections.Generic;using System.IO;using System.Linq;using System.Reflection;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Generation;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Settings of the round map. A change takes effect at once and is saved at once.</summary>
 public static class MinimapOptions
 {
  private static MinimapSettings current;private static string path;public static bool SaveFailed{get;private set;}
  public static MinimapSettings Current{get{if(current==null){path=Path.Combine(GameIO.GetUserGameDataDir(),"IWE","client-minimap.ini");string error;current=MinimapSettings.Load(path,out error);if(error!=null)GameLog.Info("IWE_MINIMAP_SETTINGS_DEFAULTS reason="+error);}return current;}}
  public static void Apply(MinimapSettings next){next.Validate();var unused=Current;current=next.Copy();try{current.Save(path);SaveFailed=false;}catch(Exception e)when(FaultPolicy.Handleable(e)){SaveFailed=true;new GameLog().Error("IWE_MINIMAP_SAVE_FAILED",e);}}
 }
 /// <summary>
 /// Symbols the game itself shows on its map: quests, traders, group, waypoints. What the game hides there does not appear here either. The
 /// members are looked up by name; if the game has others, there are no symbols and the map still works.
 /// </summary>
 internal sealed class NativeMapSymbols
 {
  public struct Symbol{public MinimapSymbols Kind;public Vector3 Position;}
  private readonly PropertyInfo instance;private readonly MemberInfo list,settings,kind,name,entity;private readonly MethodInfo position;public readonly bool Available;
  public NativeMapSymbols()
  {
   var game=typeof(GameManager).Assembly;var manager=game.GetType("NavObjectManager",false);var item=game.GetType("NavObject",false);var type=game.GetType("NavObjectClass",false);if(manager==null||item==null||type==null)return;
   instance=manager.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static);list=Member(manager,"NavObjectList");settings=Member(item,"CurrentMapSettings");kind=Member(item,"NavObjectClass");name=Member(type,"NavObjectClassName");entity=Member(item,"TrackedEntity");position=item.GetMethod("GetPosition",Type.EmptyTypes);
   Available=instance!=null&&list!=null&&settings!=null&&kind!=null&&name!=null&&position!=null&&position.ReturnType==typeof(Vector3);
  }
  private static MemberInfo Member(Type t,string n){const BindingFlags all=BindingFlags.Public|BindingFlags.Instance;return (MemberInfo)t.GetProperty(n,all)??t.GetField(n,all);}
  private static object Read(MemberInfo m,object o){var p=m as PropertyInfo;return p!=null?p.GetValue(o,null):((FieldInfo)m).GetValue(o);}
  public void Collect(List<Symbol> into,EntityPlayer self)
  {
   into.Clear();if(!Available)return;var all=Read(list,instance.GetValue(null,null))as IEnumerable;if(all==null)return;
   foreach(object o in all)
   {
    if(o==null||Read(settings,o)==null)continue;var c=Read(kind,o);if(c==null)continue;var tracked=entity==null?null:Read(entity,o);if(object.ReferenceEquals(tracked,self))continue;string text=((Read(name,c)as string)??"").ToLowerInvariant();MinimapSymbols k;
    if(tracked is EntityPlayer||text.Contains("party")||text.Contains("ally"))k=MinimapSymbols.Party;else if(text.Contains("quest")||text.Contains("return"))k=MinimapSymbols.Quests;else if(text.Contains("trader"))k=MinimapSymbols.Traders;else if(text.Contains("waypoint")||text.Contains("marker"))k=MinimapSymbols.Waypoints;else continue;
    into.Add(new Symbol{Kind=k,Position=(Vector3)position.Invoke(o,null)});if(into.Count>=128)return;
   }
  }
 }
 /// <summary>
 /// The round map at the top right. It reads the exploration record of the local player, which is also the source of the world map. The disc is
 /// drawn as triangles, which every renderer cuts off exactly at the circle; no mask shader is needed.
 /// </summary>
 public sealed class HudMinimap:MonoBehaviour
 {
  private const int Segments=96;private static HudMinimap shared;private readonly MinimapTiles<Color32> tiles=new MinimapTiles<Color32>(Convert,new Color32(17,20,19,235));private readonly List<NativeMapSymbols.Symbol> symbols=new List<NativeMapSymbols.Symbol>();private readonly List<Vector2> places=new List<Vector2>(),landmarks=new List<Vector2>();
  private NativeMapSymbols native;private Texture2D texture;private Material material;private IMapChunkDatabase database;private float nextMap,nextSymbols,nextLayout;private bool failed,visible;private double pixels;private Rect disc;private double updateMs;private GUIStyle north;
  public static string Status{get{return shared==null?"Minimap not started":"Minimap enabled="+MinimapOptions.Current.Enabled+" visible="+shared.visible+" failed="+shared.failed+" tilesWritten="+shared.tiles.Written+" tilesCompared="+shared.tiles.Compared+" symbols="+shared.symbols.Count+" updateMs="+shared.updateMs.ToString("F2");}}
  public static void Install(){if(shared!=null)return;var go=new GameObject("IWE Minimap");DontDestroyOnLoad(go);shared=go.AddComponent<HudMinimap>();}
  /// <summary>A world was left. Nothing of its map may appear in the next one.</summary>
  public static void Reset(){if(shared!=null)shared.Forget();}
  private void Forget(){tiles.Clear();symbols.Clear();places.Clear();landmarks.Clear();database=null;visible=false;nextMap=nextSymbols=nextLayout=0;failed=false;}
  private static readonly Func<ushort,Color32> nativeColor=FindColor();
  private static Func<ushort,Color32> FindColor(){var utils=typeof(GameManager).Assembly.GetType("Utils",false);var m=utils==null?null:utils.GetMethod("FromColor5To32",BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(ushort)},null);return m!=null&&m.ReturnType==typeof(Color32)?(Func<ushort,Color32>)Delegate.CreateDelegate(typeof(Func<ushort,Color32>),m):null;}
  private static Color32 Convert(ushort c){Color32 v;if(nativeColor!=null)v=nativeColor(c);else{byte r,g,b;MapColor.Decode(c,out r,out g,out b);v=new Color32(r,g,b,255);}v.a=255;return v;}
  private void Update()
  {
   visible=false;var settings=MinimapOptions.Current;if(!settings.Enabled||failed)return;
   try
   {
    var world=GameManager.Instance==null?null:GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();if(player==null||player.ChunkObserver==null||!AdvancedWorldAdapter.Enabled||!IweHelloPackage.IsValidated(null))return;var ui=LocalPlayerUI.GetUIForPrimaryPlayer();if(ui==null||ui.xui==null||!ui.xui.IsReady||!HudVisible(ui))return;
    var db=player.ChunkObserver.mapDatabase;if(db==null)return;if(!object.ReferenceEquals(db,database)){tiles.Clear();database=db;nextMap=0;}
    float now=Time.realtimeSinceStartup;var at=player.GetBlockPosition();
    if(now>=nextMap)
    {
     nextMap=now+.1f;var clock=System.Diagnostics.Stopwatch.StartNew();bool region=db is MapChunkDatabaseByRegion;
     bool changed=tiles.Update(at.x,at.z,settings.Range,c=>region?c.X>=int.MinValue/16&&c.X<int.MaxValue/16&&c.Z>=int.MinValue/16&&c.Z<int.MaxValue/16?db.GetMapColors(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z)):null:c.X>=short.MinValue&&c.X<=short.MaxValue&&c.Z>=short.MinValue&&c.Z<=short.MaxValue?db.GetMapColors(WorldChunkCache.MakeChunkKey((int)c.X,(int)c.Z)):null);
     if(texture==null){texture=new Texture2D(MinimapTiles<Color32>.Window,MinimapTiles<Color32>.Window,TextureFormat.RGBA32,false,true){name="IWE minimap",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};changed=true;}
     if(changed){texture.SetPixels32(tiles.Pixels);texture.Apply(false);}updateMs=clock.Elapsed.TotalMilliseconds;
    }
    if(now>=nextSymbols){nextSymbols=now+.25f;if(native==null){native=new NativeMapSymbols();if(!native.Available)GameLog.Info("IWE_MINIMAP_SYMBOLS_UNAVAILABLE game members differ");}native.Collect(symbols,player);Places(db,at,settings);}
    if(now>=nextLayout){nextLayout=now+.5f;Layout(ui,settings);}visible=true;
   }
   // The map is an extra. A fault switches it off until the next world and leaves the game alone.
   catch(Exception e)when(FaultPolicy.Handleable(e)){failed=true;new GameLog().Error("IWE_MINIMAP_DISABLED",e);}
  }
  private void Places(IMapChunkDatabase db,Vector3i at,MinimapSettings settings)
  {
   places.Clear();landmarks.Clear();if(!settings.Shows(MinimapSymbols.Places))return;
   // Volcano, crater, canyon and the like: shown once their middle has been explored, like every other place.
   foreach(var mark in RegionalCharacter.Landmarks(AdvancedWorldAdapter.Source.Terrain,(long)at.x-settings.Range,(long)at.z-settings.Range,(long)at.x+settings.Range,(long)at.z+settings.Range))if(db.Contains(WorldChunkCache.MakeChunkKey((int)(mark.X>>4),(int)(mark.Z>>4))))landmarks.Add(new Vector2(mark.X,mark.Z));
foreach(var row in NativePoiSync.LodInstances()){var p=row.Value;int x=p.boundingBoxPosition.x+p.boundingBoxSize.x/2,z=p.boundingBoxPosition.z+p.boundingBoxSize.z/2;if(Math.Abs((long)x-at.x)>settings.Range||Math.Abs((long)z-at.z)>settings.Range||!db.Contains(WorldChunkCache.MakeChunkKey(x>>4,z>>4)))continue;places.Add(new Vector2(x,z));if(places.Count>=64)return;}
  }
  private static MethodInfo hudEnabled;private static bool hudResolved;
  // An open window releases the mouse pointer. Then, and when the HUD itself is switched off, the map is hidden like the rest of the HUD.
  private static bool HudVisible(LocalPlayerUI ui)
  {
   if(Cursor.visible||Cursor.lockState==CursorLockMode.None)return false;if(!hudResolved){hudResolved=true;hudEnabled=ui.windowManager.GetType().GetMethod("IsHUDEnabled",Type.EmptyTypes);if(hudEnabled!=null&&hudEnabled.ReturnType!=typeof(bool))hudEnabled=null;}return hudEnabled==null||(bool)hudEnabled.Invoke(ui.windowManager,null);
  }
  private static MethodInfo bounds;private static bool boundsResolved;
  private void Layout(LocalPlayerUI ui,MinimapSettings settings)
  {
   float factor=ui.xui.GetPixelRatioFactor();double unit=factor>.01f?1/factor:Screen.height/1080.0;var safe=Screen.safeArea;var occupied=new List<MapRect>();
   if(!boundsResolved){boundsResolved=true;var math=typeof(GameManager).Assembly.GetType("NGUIMath",false);bounds=math==null?null:math.GetMethod("CalculateAbsoluteWidgetBounds",new[]{typeof(Transform)});if(bounds!=null&&bounds.ReturnType!=typeof(Bounds))bounds=null;}
   if(bounds!=null)
   {
    Camera camera=null;foreach(var c in Camera.allCameras)if((c.cullingMask&(1<<ui.xui.gameObject.layer))!=0&&c.orthographic)camera=c;
    if(camera!=null)foreach(Transform window in ui.xui.transform){if(!window.gameObject.activeInHierarchy)continue;var b=(Bounds)bounds.Invoke(null,new object[]{window});if(b.size.x<=0||b.size.y<=0)continue;var low=camera.WorldToScreenPoint(b.min);var high=camera.WorldToScreenPoint(b.max);occupied.Add(new MapRect(low.x,low.y,high.x-low.x,high.y-low.y));}
   }
   var r=MinimapGeometry.Place(new MapRect(safe.x,safe.y,safe.width,safe.height),settings.Diameter*unit,14*unit,settings.Offset*unit,occupied);disc=new Rect((float)r.X,(float)r.Y,(float)r.Width,(float)r.Height);pixels=unit;
  }
  private Material Surface()
  {
   if(material!=null)return material;Shader shader=null;foreach(string n in new[]{"UI/Default","Sprites/Default","Unlit/Transparent"}){shader=VanillaLodMaterials.InstalledShader(n);if(shader!=null&&shader.isSupported)break;}if(shader==null||!shader.isSupported)throw new InvalidOperationException("No usable interface shader");return material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
  }
  private void OnGUI()
  {
   if(!visible||Event.current.type!=EventType.Repaint||texture==null||disc.width<=0)return;
   try{Draw(MinimapOptions.Current);}catch(Exception e)when(FaultPolicy.Handleable(e)){failed=true;visible=false;new GameLog().Error("IWE_MINIMAP_DISABLED",e);}
  }
  private void Draw(MinimapSettings settings)
  {
   var player=GameManager.Instance.World.GetPrimaryPlayer();if(player==null||player.playerCamera==null)return;var pos=player.position;double heading=player.playerCamera.transform.eulerAngles.y;float radius=disc.width/2,px=(float)pixels;var center=disc.center;var m=Surface();var tint=InfiniteMapAdapter.Tint;tint.a=1;
   // The game works in linear colours, but this drawing step writes to the screen without the conversion back. The texture is therefore read without
   // conversion as well: what the exploration record holds arrives unchanged, like on the world map. Before, only the first half was done, which made
   // the round map much too dark. The tint is the one the interface of the game gives its map.
   bool write=GL.sRGBWrite;GL.sRGBWrite=false;GL.PushMatrix();
   try
   {
    GL.LoadPixelMatrix(0,Screen.width,0,Screen.height);m.mainTexture=texture;m.SetPass(0);GL.Begin(GL.TRIANGLES);GL.Color(tint);double ox=tiles.OffsetX(pos.x),oz=tiles.OffsetZ(pos.z);
    for(int i=0;i<Segments;i++){Corner(0,0,center,radius,ox,oz,heading,settings);Corner(Mathf.Cos((i+1)*2*Mathf.PI/Segments),Mathf.Sin((i+1)*2*Mathf.PI/Segments),center,radius,ox,oz,heading,settings);Corner(Mathf.Cos(i*2*Mathf.PI/Segments),Mathf.Sin(i*2*Mathf.PI/Segments),center,radius,ox,oz,heading,settings);}
    GL.End();m.mainTexture=Texture2D.whiteTexture;m.SetPass(0);GL.Begin(GL.TRIANGLES);
    var clear=new Color(0,0,0,0);var dark=new Color(.05f,.055f,.05f,.95f);var light=new Color(.47f,.45f,.39f,.9f);Ring(center,radius-3*px,radius-1.5f*px,clear,dark);Ring(center,radius-1.5f*px,radius+1.5f*px,light,light);Ring(center,radius+1.5f*px,radius+3*px,dark,dark);Ring(center,radius+3*px,radius+4.5f*px,dark,clear);
    foreach(var p in places)Mark(p.x-pos.x,p.y-pos.z,center,radius,heading,settings,false,2.6f*px,4,new Color(.82f,.82f,.78f,.95f));
    foreach(var p in landmarks)Mark(p.x-pos.x,p.y-pos.z,center,radius,heading,settings,false,5.5f*px,3,new Color(.79f,.71f,1));
    foreach(var s in symbols){if(!settings.Shows(s.Kind))continue;var c=s.Kind==MinimapSymbols.Quests?new Color(1,.82f,.2f):s.Kind==MinimapSymbols.Traders?new Color(.55f,.85f,1):s.Kind==MinimapSymbols.Party?new Color(.45f,.9f,.45f):new Color(.95f,.95f,.95f);Mark(s.Position.x-pos.x,s.Position.z-pos.z,center,radius,heading,settings,s.Kind!=MinimapSymbols.Traders,4.5f*px,s.Kind==MinimapSymbols.Party?12:s.Kind==MinimapSymbols.Quests?3:4,c);}
    Arrow(center,(float)MinimapGeometry.Arrow(heading,settings.Rotate),px);GL.End();
   }
   finally{GL.PopMatrix();GL.sRGBWrite=write;}
   if(north==null)north=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};north.fontSize=Math.Max(9,(int)(14*px));var n=MinimapGeometry.Project(0,settings.Range,settings.Range,heading,settings.Rotate);float nx=center.x+(float)n.X*(radius-11*px),ny=Screen.height-(center.y+(float)n.Y*(radius-11*px));var box=new Rect(nx-12*px,ny-12*px,24*px,24*px);
   var old=GUI.color;GUI.color=Color.black;GUI.Label(new Rect(box.x+1,box.y+1,box.width,box.height),"N",north);GUI.color=new Color(.95f,.93f,.85f);GUI.Label(box,"N",north);GUI.color=old;
  }
  private void Corner(float x,float y,Vector2 center,float radius,double ox,double oz,double heading,MinimapSettings s){var t=MinimapGeometry.Texture(x,y,ox,oz,s.Range,heading,s.Rotate,MinimapTiles<Color32>.Window);GL.TexCoord2((float)t.X,(float)t.Y);GL.Vertex3(center.x+x*radius,center.y+y*radius,0);}
  private static void Point(Vector2 p,Color c){GL.Color(c);GL.TexCoord2(.5f,.5f);GL.Vertex3(p.x,p.y,0);}
  private static void Ring(Vector2 c,float inner,float outer,Color a,Color b){for(int i=0;i<Segments;i++){var u=Turn(i*360f/Segments);var v=Turn((i+1)*360f/Segments);Point(c+u*inner,a);Point(c+v*inner,a);Point(c+v*outer,b);Point(c+u*inner,a);Point(c+v*outer,b);Point(c+u*outer,b);}}
  // Clockwise from the top.
  private static Vector2 Turn(float degrees){float a=degrees*Mathf.Deg2Rad;return new Vector2(Mathf.Sin(a),Mathf.Cos(a));}
  private static void Shape(Vector2 at,float size,int corners,Color c){for(int i=0;i<corners;i++){Point(at,c);Point(at+Turn(i*360f/corners)*size,c);Point(at+Turn((i+1)*360f/corners)*size,c);}}
  private static void Mark(double east,double northward,Vector2 center,float radius,double heading,MinimapSettings s,bool pinned,float size,int corners,Color c){var p=MinimapGeometry.Project(east,northward,s.Range,heading,s.Rotate);if(!MinimapGeometry.Symbol(ref p,pinned))return;var at=center+new Vector2((float)p.X,(float)p.Y)*radius;Shape(at,size*1.45f,corners,new Color(0,0,0,.85f));Shape(at,size,corners,c);}
  private static void Arrow(Vector2 c,float degrees,float px){for(int pass=0;pass<2;pass++){float k=(pass==0?10.5f:7.5f)*px;var color=pass==0?new Color(0,0,0,.85f):new Color(1,.97f,.85f);var tip=c+Turn(degrees)*k;var left=c+Turn(degrees+142)*k;var right=c+Turn(degrees-142)*k;var back=c+Turn(degrees+180)*(k*.35f);Point(tip,color);Point(left,color);Point(back,color);Point(tip,color);Point(back,color);Point(right,color);}}
  private void OnDestroy(){if(texture!=null)Destroy(texture);if(material!=null)Destroy(material);if(object.ReferenceEquals(shared,this))shared=null;}
 }
}
/// <summary>Tab for the round map in the video options.</summary>
public sealed class XUiC_IweMinimapSettings:XUiController
{
 private XUiC_ComboBoxBool enabled,quests,traders,places,party,waypoints;private XUiC_ComboBoxList<string> size,zoom,mode,offset;private bool loading;
 public override void Init()
 {
  base.Init();enabled=Switch("iweMapEnabled");quests=Switch("iweMapQuests");traders=Switch("iweMapTraders");places=Switch("iweMapPlaces");party=Switch("iweMapParty");waypoints=Switch("iweMapWaypoints");size=List("iweMapSize");zoom=List("iweMapZoom");mode=List("iweMapMode");offset=List("iweMapOffset");
 }
 private XUiC_ComboBoxBool Switch(string id){var c=(XUiC_ComboBoxBool)GetChildById(id);c.OnValueChanged+=(sender,before,now)=>Changed();return c;}
 private XUiC_ComboBoxList<string> List(string id){var c=(XUiC_ComboBoxList<string>)GetChildById(id);c.OnValueChanged+=(sender,before,now)=>Changed();return c;}
 public override void OnOpen()
 {
  base.OnOpen();loading=true;try{var s=InfiniteWorld.Terrain.Experiment.MinimapOptions.Current;enabled.Value=s.Enabled;quests.Value=s.Shows(InfiniteWorld.Generation.MinimapSymbols.Quests);traders.Value=s.Shows(InfiniteWorld.Generation.MinimapSymbols.Traders);places.Value=s.Shows(InfiniteWorld.Generation.MinimapSymbols.Places);party.Value=s.Shows(InfiniteWorld.Generation.MinimapSymbols.Party);waypoints.Value=s.Shows(InfiniteWorld.Generation.MinimapSymbols.Waypoints);size.SelectedIndex=s.Size;zoom.SelectedIndex=s.Zoom;mode.SelectedIndex=s.Rotate?1:0;offset.SelectedIndex=Math.Min(8,s.Offset/50);}finally{loading=false;}
 }
 private void Changed()
 {
  if(loading)return;var s=new InfiniteWorld.Generation.MinimapSettings{Enabled=enabled.Value,Size=size.SelectedIndex,Zoom=zoom.SelectedIndex,Rotate=mode.SelectedIndex==1,Offset=offset.SelectedIndex*50,Symbols=(quests.Value?InfiniteWorld.Generation.MinimapSymbols.Quests:0)|(traders.Value?InfiniteWorld.Generation.MinimapSymbols.Traders:0)|(places.Value?InfiniteWorld.Generation.MinimapSymbols.Places:0)|(party.Value?InfiniteWorld.Generation.MinimapSymbols.Party:0)|(waypoints.Value?InfiniteWorld.Generation.MinimapSymbols.Waypoints:0)};
  InfiniteWorld.Terrain.Experiment.MinimapOptions.Apply(s);IsDirty=true;
 }
 public override bool GetBindingValueInternal(ref string value,string bindingName){if(bindingName=="iweMapStatus"){value=Localization.Get(InfiniteWorld.Terrain.Experiment.MinimapOptions.SaveFailed?"iweMapSaveFailed":"iweMapNote");return true;}return base.GetBindingValueInternal(ref value,bindingName);}
}
#endif
