using System;using System.Collections.Generic;using System.Globalization;
namespace InfiniteWorld.Core
{
 public enum LightSource:byte{/// <summary>The formula is not in use; the light rule of the game applies.</summary>
  Game,None,Sun,Lamp,NotNeeded}
 /// <summary>
 /// What an electric lamp gives to plants. Range: blocks to the side; Down and Up: blocks below and above the lamp. The factor is full up to Full
 /// blocks and falls to Edge at the end of the range. Cone: half angle in degrees around the direction of the lamp, 180 in all directions.
 /// Grow lights instead light a square of plants below them: Half blocks to each side of the block of the lamp, from the block below it down to
 /// Down blocks. Every place of the square gets the whole factor, every other place nothing. They work only when they shine straight down.
 /// </summary>
 public sealed class LampType
 {
  /// <summary>The light of ordinary lamps, a quarter of sunlight.</summary>
  public const double Ordinary=.25;public const int MaximumRange=12;
  public readonly string Name;public readonly double Range,Down,Up,Factor,Full,Edge,Cone;public readonly int Watts;/// <summary>-1 for a lamp with a round range.</summary>
  public readonly int Half=-1;public bool Square{get{return Half>=0;}}/// <summary>Plants along one side of the lit square.</summary>
  public int Side{get{return Half*2+1;}}
  public LampType(string name,double range,double down,double up,double factor=Ordinary,double full=0,double edge=0,double cone=180,int watts=5)
  {
   if(!(range>0&&range<=MaximumRange&&down>=0&&down<=MaximumRange&&up>=0&&up<=MaximumRange&&factor>0&&factor<=1&&full>=0&&edge>=0&&edge<=factor&&cone>0&&cone<=180))throw new ArgumentException("Lamp "+name);Name=name;Range=range;Down=down;Up=up;Factor=factor;Full=full<=0?Reach(range,down,up):full;Edge=full<=0?factor:edge;Cone=cone;Watts=watts;
  }
  private LampType(int half,int down,string name,double factor,int watts):this(name,Math.Max(1,half),down,0,factor,watts:watts){if(half<0||half>7||down<1)throw new ArgumentException("Lamp "+name);Half=half;}
  /// <summary>Lamp for a square of side*side plants, hung one to five blocks above them.</summary>
  public static LampType Grow(string name,int side,double factor,int watts,int down=GrowDown){if(side%2!=1)throw new ArgumentException("Lamp "+name);return new LampType(side/2,down,name,factor,watts);}
  public const int GrowDown=5;
  private static double Reach(double range,double down,double up){double y=Math.Max(down,up);return Math.Sqrt(range*range+y*y);}
  /// <summary>The electric lamps a player can build in V3.4. Candles, torches, screens and the many lamps of ruins are decoration and no plant light.</summary>
  public static readonly LampType[] Known={new LampType("ceilingLight01_player",5,7,1),new LampType("ceilingLight07_player",6,8,1,watts:10),new LampType("industrialLight01_player",4,4,2,watts:7),new LampType("industrialLight02_player",7,9,1),
   // The first grow light of Seasons 3.0. It is no longer made, but lamps that hang in a world keep working as they did.
   new LampType("IWE_growLight",7,7,0,.8,4,.4,watts:25),Grow("IWE_growLight1",3,.5,200),Grow("IWE_growLight2",5,.75,400),Grow("IWE_growLight3",5,1,800),Grow("IWE_growLight4",7,.75,600)};
  /// <summary>tag: value of the optional block property IWE_Light, "range,down,up,factor[,full,edge[,cone]]", or "square,side,down,factor" for a grow light. Off: no plant light.</summary>
  public static LampType Of(string block,string tag=null)
  {
   if(!string.IsNullOrEmpty(tag)){var p=tag.Split(',');if(p.Length==4&&p[0].Trim()=="square"){int side,down;double f;if(int.TryParse(p[1],out side)&&int.TryParse(p[2],out down)&&double.TryParse(p[3].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out f))try{return Grow(block,side,f,0,down);}catch(ArgumentException){/* not a lamp */}return null;}var v=new double[p.Length];if(p.Length>=4&&p.Length<=7){bool ok=true;for(int i=0;i<p.Length;i++)ok&=double.TryParse(p[i].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out v[i]);if(ok)try{return new LampType(block,v[0],v[1],v[2],v[3],p.Length>5?v[4]:0,p.Length>5?v[5]:0,p.Length>6?v[6]:180);}catch(ArgumentException){/* not a lamp */}}return null;}
   foreach(var l in Known)if(l.Name==block)return l;return null;
  }
  /// <summary>Light at a place relative to the lamp, without walls. direction: 0 to 5 in the order of the block faces; only for lamps with a cone.</summary>
  public double At(int dx,int dy,int dz,int direction)
  {
   if(Square)return direction==1&&dy<0&&-dy<=Down&&Math.Abs(dx)<=Half&&Math.Abs(dz)<=Half?Factor:0;if(dy>Up||-dy>Down)return 0;double side=dx*dx+dz*dz;if(side>Range*Range)return 0;double d=Math.Sqrt(side+dy*dy);if(Cone<180&&d>0){double along=direction==0?dy:direction==1?-dy:direction==2?dz:direction==3?-dx:direction==4?-dz:dx;if(along/d<Math.Cos(Cone*Math.PI/180)-1e-9)return 0;}
   if(d<=Full)return Factor;double end=Reach(Range,Down,Up);return end<=Full?Factor:Math.Max(Edge,Factor-(Factor-Edge)*(d-Full)/(end-Full));
  }
 }
 public struct Lamp{public PlantSpot At;public LampType Type;public byte Direction;}
 /// <summary>
 /// growth = base speed * temperature * light * water. Exactly 1.25 for the optimal temperature; 1 for sunlight, a quarter for an ordinary lamp; 1
 /// for water until there is irrigation.
 /// </summary>
 public static class GrowthFormula
 {
  public const double BestTemperature=1.25;
  // Between these two values a kind grows best. They lie inside the range of full speed in FarmClimate.
  private static readonly double[][] best={null,new double[]{19,25},new double[]{14,20},new double[]{18,26},new double[]{27,34},new double[]{4,10}};
  public static double[] Best(PlantKind kind){var b=best[(int)kind];return b==null?null:(double[])b.Clone();}
  /// <summary>0 to 1.25. Below and above the good range the same values as without the formula; inside it rises smoothly to the optimum.</summary>
  public static double Temperature(PlantKind kind,double t)
  {
   var b=best[(int)kind];if(b==null)return 1;double w=FarmClimate.Warmth(kind,t);if(w<1)return w;double low,high;FarmClimate.Good(kind,out low,out high);double x=t<b[0]?(t-low)/(b[0]-low):t>b[1]?(high-t)/(high-b[1]):1;x=Math.Max(0,Math.Min(1,x));return 1+(BestTemperature-1)*x*x*(3-2*x);
  }
  /// <summary>Above this temperature a plant takes damage.</summary>
  public static double Scorching(PlantKind kind){double hot=FarmClimate.Hot(kind);return hot+4;}
  /// <summary>Light of the sky as the game stores it, 0 to 15. Glass roofs and places a few steps behind a window still count as sunlight.</summary>
  public static double Sky(int level){return level>=11?1:level<=4?0:(level-4)/7.0;}
  /// <summary>Daylight by the hour, with the day of the game: the whole factor from dawn to dusk, nothing at night.</summary>
  public static double Day(double hour,double dawn=4,double dusk=22){return hour>=dawn&&hour<dusk?1:0;}
  /// <summary>World time of the next dawn or dusk after a moment.</summary>
  public static ulong NextTurn(ulong world,double dawn,double dusk)
  {
   ulong day=world/24000*24000;for(int i=0;i<2;i++,day+=24000)foreach(double h in new[]{Math.Min(dawn,dusk),Math.Max(dawn,dusk)}){ulong t=day+(ulong)Math.Round(h*1000);if(t>world)return t;}return ulong.MaxValue;
  }
  /// <summary>Mushrooms grow in the dark.</summary>
  public static bool NeedsLight(PlantKind kind){return kind!=PlantKind.Mushroom&&kind!=PlantKind.Free;}
 }
 /// <summary>Does light pass between two blocks? Walks through all blocks on the straight line. Glass and open faces let it pass, closed faces do not.</summary>
 public static class LightRay
 {
  /// <summary>Null if a block on the way is not loaded.</summary>
  public static bool? Passes(IClimateBlocks world,PlantSpot from,double fx,double fy,double fz,PlantSpot to,double tx,double ty,double tz)
  {
   int x=from.X,y=from.Y,z=from.Z;double ox=x+fx,oy=y+fy,oz=z+fz,dx=to.X+tx-ox,dy=to.Y+ty-oy,dz=to.Z+tz-oz;int sx=Math.Sign(dx),sy=Math.Sign(dy),sz=Math.Sign(dz);
   Func<double,double,int,int,double> first=(o,d,s,c)=>s==0?double.MaxValue:((s>0?c+1:c)-o)/d;double ax=first(ox,dx,sx,x),ay=first(oy,dy,sy,y),az=first(oz,dz,sz,z),stepX=sx==0?0:Math.Abs(1/dx),stepY=sy==0?0:Math.Abs(1/dy),stepZ=sz==0?0:Math.Abs(1/dz);
   ClimateCell here=new ClimateCell();bool start=true;
   for(int n=0;n<64;n++)
   {
    if(x==to.X&&y==to.Y&&z==to.Z)return true;int face;if(ax<=ay&&ax<=az){x+=sx;ax+=stepX;face=sx>0?5:3;}else if(ay<=az){y+=sy;ay+=stepY;face=sy>0?0:1;}else{z+=sz;az+=stepZ;face=sz>0?2:4;}
    if(!world.Loaded(x,z))return null;if(!start&&Dark(here,face))return false;start=false;if(x==to.X&&y==to.Y&&z==to.Z)return true;here=world.Cell(x,y,z);if(Dark(here,Back(face)))return false;
   }
   return false;
  }
  private static int Back(int f){return f==0?1:f==1?0:f==2?4:f==4?2:f==3?5:3;}private static bool Dark(ClimateCell c,int face){return c.Hull!=CellHull.Glass&&(c.Blocked&(1<<face))!=0;}
 }
}
