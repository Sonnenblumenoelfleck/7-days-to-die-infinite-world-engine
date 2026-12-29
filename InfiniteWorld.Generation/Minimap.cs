using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 [Flags]public enum MinimapSymbols{None=0,Quests=1,Traders=2,Places=4,Party=8,Waypoints=16,Vehicles=32,Others=64,All=127}
 /// <summary>Which switch of the round map a symbol of the game belongs to. Names are the classes in nav_objects.xml.</summary>
 public static class MinimapCategory
 {
  public static MinimapSymbols Of(string name,bool player)
  {
   if(player)return MinimapSymbols.Party;switch((name??"").ToLowerInvariant())
   {
    case "player":case "ally":case "party":return MinimapSymbols.Party;
    // Own places, the quick marker and places another player has shared.
    case "waypoint":case "quick_waypoint":case "waypoint_invite":return MinimapSymbols.Waypoints;
    case "quest":case "rally":case "treasure":case "treasure_direct":case "go_to_trader":case "return_to_trader":case "clear_sleeper":case "sleeper_volume":return MinimapSymbols.Quests;
    case "trader":case "vending_machine":return MinimapSymbols.Traders;
    case "bicycle":case "minibike":case "motorcycle":case "4x4":case "gyrocopter":case "raft":case "nojunkdrone":return MinimapSymbols.Vehicles;
    default:return MinimapSymbols.Others;
   }
  }
 }
 /// <summary>Player settings of the round map in the HUD. Off by default. A damaged file gives the defaults and is left as it is until the next change.</summary>
 public sealed class MinimapSettings
 {
  public bool Enabled,Rotate=true;public int Size=1,Zoom=1,Offset;public MinimapSymbols Symbols=MinimapSymbols.All;
  /// <summary>Diameter in the units of the game's interface, so that resolution and interface scale are followed.</summary>
  public int Diameter{get{return new[]{190,250,330}[Size];}}
  /// <summary>Blocks from the centre to the edge.</summary>
  public int Range{get{return new[]{64,112,192}[Zoom];}}
  public bool Shows(MinimapSymbols s){return (Symbols&s)!=0;}
  public MinimapSettings Copy(){return (MinimapSettings)MemberwiseClone();}
  public void Validate(){if(Size<0||Size>2||Zoom<0||Zoom>2||Offset<0||Offset>400||(Symbols&~MinimapSymbols.All)!=0)throw new InvalidDataException("Minimap settings");}
  public string Canonical{get{Validate();return string.Format(CultureInfo.InvariantCulture,"IWE-MINIMAP-2\nenabled={0}\nrotate={1}\nsize={2}\nzoom={3}\noffset={4}\nsymbols={5}\n",Enabled?1:0,Rotate?1:0,Size,Zoom,Offset,(int)Symbols);}}
  public static MinimapSettings Parse(string text)
  {
   if(text==null||text.Length>1024)throw new InvalidDataException("Minimap settings");string plain=text.Replace("\r","");bool first=plain.StartsWith("IWE-MINIMAP-1\n",StringComparison.Ordinal);if(!first&&!plain.StartsWith("IWE-MINIMAP-2\n",StringComparison.Ordinal))throw new InvalidDataException("Minimap settings");var s=new MinimapSettings();
   foreach(string line in text.Replace("\r","").Split('\n').Skip(1)){int at=line.IndexOf('=');if(at<1)continue;int v;if(!int.TryParse(line.Substring(at+1),NumberStyles.None,CultureInfo.InvariantCulture,out v))throw new InvalidDataException("Minimap settings");switch(line.Substring(0,at)){case "enabled":s.Enabled=Bit(v);break;case "rotate":s.Rotate=Bit(v);break;case "size":s.Size=v;break;case "zoom":s.Zoom=v;break;case "offset":s.Offset=v;break;case "symbols":s.Symbols=(MinimapSymbols)v;break;}}
   // The first version knew five kinds. Those it did not know are shown.
   if(first){if(((int)s.Symbols&~31)!=0&&s.Symbols!=MinimapSymbols.All)throw new InvalidDataException("Minimap settings");s.Symbols|=MinimapSymbols.Vehicles|MinimapSymbols.Others;}s.Validate();return s;
  }
  private static bool Bit(int v){if(v!=0&&v!=1)throw new InvalidDataException("Minimap settings");return v==1;}
  public static MinimapSettings Load(string path,out string error){error=null;try{return File.Exists(path)?Parse(File.ReadAllText(path)):new MinimapSettings();}catch(Exception e)when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException){error=e.GetType().Name;return new MinimapSettings();}}
  public void Save(string path){AtomicFile.WriteText(path,Canonical);}
 }
 public struct MapPoint{public double X,Y;public MapPoint(double x,double y){X=x;Y=y;}}
 public struct MapRect{public double X,Y,Width,Height;public MapRect(double x,double y,double w,double h){X=x;Y=y;Width=w;Height=h;}public bool Overlaps(MapRect o){return X<o.X+o.Width&&o.X<X+Width&&Y<o.Y+o.Height&&o.Y<Y+Height;}}
 /// <summary>
 /// Geometry of the round map. It is drawn as a disc whose texture coordinates are inside the circle by construction, so nothing of the square
 /// texture can appear outside. Turning changes only these coordinates, never the map itself.
 /// </summary>
 public static class MinimapGeometry
 {
  // Exactly touching an obstacle is not an overlap, whatever the last digit says. Otherwise the map would jump back over it.
  private const double Rounding=.01;
  /// <summary>Position on the screen (y grows upwards from the bottom) for the diameter in pixels: top right, below the parts of the HUD that are
  /// already there. area: safe part of the screen.</summary>
  public static MapRect Place(MapRect area,double diameter,double margin,double offset,IEnumerable<MapRect> occupied)
  {
   diameter=Math.Max(16,Math.Min(diameter,Math.Min(area.Width,area.Height)*.6));var used=(occupied??new MapRect[0]).Where(o=>o.Width>0&&o.Height>0&&o.Width<area.Width*.75&&o.Height<area.Height*.8).ToArray();double x=area.X+area.Width-margin-diameter,top=area.Y+area.Height-margin-offset,first=Math.Max(area.Y+margin+diameter,top);top=first;
   for(int i=0;i<=used.Length;i++){var rect=new MapRect(x-margin+Rounding,top-diameter-margin+Rounding,diameter+2*(margin-Rounding),diameter+2*(margin-Rounding));var hit=used.Where(o=>o.Overlaps(rect)).ToArray();if(hit.Length==0)break;double next=hit.Min(o=>o.Y)-margin;if(next>=top||next-diameter<area.Y+area.Height*.35){top=first;break;}top=next;}
   return new MapRect(x,top-diameter,diameter,diameter);
  }
  /// <summary>East and north of the player to the right and upwards in the circle; 1 is the edge. heading: degrees clockwise from north.</summary>
  public static MapPoint Project(double east,double north,double range,double heading,bool rotate){double a=rotate?heading*Math.PI/180:0,c=Math.Cos(a),s=Math.Sin(a);return new MapPoint((east*c-north*s)/range,(east*s+north*c)/range);}
  /// <summary>Inverse of Project: blocks east and north for a point of the circle.</summary>
  public static MapPoint Unproject(double x,double y,double range,double heading,bool rotate){double a=rotate?heading*Math.PI/180:0,c=Math.Cos(a),s=Math.Sin(a);return new MapPoint((x*c+y*s)*range,(-x*s+y*c)*range);}
  /// <summary>Texture coordinate for a point of the circle. The player stands at offset blocks from the anchor, which is the middle of the texture.</summary>
  public static MapPoint Texture(double x,double y,double offsetX,double offsetZ,double range,double heading,bool rotate,int size){var b=Unproject(x,y,range,heading,rotate);return new MapPoint(.5+(offsetX+b.X)/size,.5+(offsetZ+b.Y)/size);}
  /// <summary>A symbol beyond the edge is moved to the edge if pinned; otherwise it is not shown.</summary>
  public static bool Symbol(ref MapPoint p,bool pinned,double edge=.93){double r=Math.Sqrt(p.X*p.X+p.Y*p.Y);if(double.IsNaN(r)||double.IsInfinity(r))return false;if(r<=edge)return true;if(!pinned)return false;p.X*=edge/r;p.Y*=edge/r;return true;}
  public static double Arrow(double heading,bool rotate){return rotate?0:heading;}
 }
 /// <summary>
 /// Map tiles around the player. Colours come from the exploration record of the player only, so an unexplored area stays hidden here exactly as
 /// it does on the world map. The work per call is limited, and a tile is written again only if its record has changed.
 /// </summary>
 public sealed class MinimapTiles<T>
 {
  public const int Window=Half*32;private const int Half=16;private readonly Func<ushort,T> convert;private readonly T hidden;private readonly Dictionary<ChunkCoordinate,ushort[]> known=new Dictionary<ChunkCoordinate,ushort[]>();private readonly Queue<WorldPosition> queue=new Queue<WorldPosition>();private bool placed;
  public readonly T[] Pixels=new T[Window*Window];public long TileX{get;private set;}public long TileZ{get;private set;}public long Written{get;private set;}public long Compared{get;private set;}public int Known{get{return known.Count;}}
  public MinimapTiles(Func<ushort,T> convert,T hidden){this.convert=convert;this.hidden=hidden;Clear();}
  /// <summary>Another world or another exploration record.</summary>
  public void Clear(){known.Clear();queue.Clear();placed=false;for(int i=0;i<Pixels.Length;i++)Pixels[i]=hidden;}
  public double OffsetX(double x){return x-TileX*16.0;}public double OffsetZ(double z){return z-TileZ*16.0;}
  /// <summary>colours: record of a chunk or null. Returns true if the pixels have changed.</summary>
  public bool Update(long blockX,long blockZ,int range,Func<ChunkCoordinate,ushort[]> colours,int limit=96)
  {
   long tx=CoordinateConverter.FloorDivide(blockX,16),tz=CoordinateConverter.FloorDivide(blockZ,16);bool changed=false;int slack=Math.Max(1,Half-1-(range+15)/16);
   if(!placed||Math.Abs((decimal)tx-TileX)>slack-1||Math.Abs((decimal)tz-TileZ)>slack-1)
   {
    TileX=tx;TileZ=tz;placed=true;changed=true;queue.Clear();for(int z=-Half;z<Half;z++)for(int x=-Half;x<Half;x++){ushort[] c;known.TryGetValue(new ChunkCoordinate(TileX+x,TileZ+z),out c);Write(x,z,c);}
    foreach(var far in known.Keys.Where(k=>Math.Abs((decimal)k.X-TileX)>Half*2||Math.Abs((decimal)k.Z-TileZ)>Half*2).ToArray())known.Remove(far);
   }
   if(queue.Count==0)foreach(var t in GlobalMapViewport.TileOffsets(Half))queue.Enqueue(t);
   while(limit-->0&&queue.Count>0)
   {
    var t=queue.Dequeue();var at=new ChunkCoordinate(TileX+t.X,TileZ+t.Z);var now=colours(at);if(now!=null&&now.Length!=256)now=null;ushort[] before;known.TryGetValue(at,out before);Compared++;if(MapVisualRevision.Same(now,before,0,0))continue;
    if(now==null){known.Remove(at);Write((int)t.X,(int)t.Z,null);}else{var copy=(ushort[])now.Clone();known[at]=copy;Write((int)t.X,(int)t.Z,copy);}changed=true;
   }
   return changed;
  }
  private void Write(int x,int z,ushort[] c){int row=((z+Half)*Window+x+Half)*16;for(int i=0,n=0;i<16;i++,row+=Window)for(int k=0;k<16;k++,n++)Pixels[row+k]=c==null?hidden:convert(c[n]);Written++;}
 }
}
