using System;using System.Collections.Generic;using System.Globalization;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// What one species needs. One table for everything that grows: temperature, biomes in the open, frost, water and light. Another mod gives its plant
 /// own values with the block property IWE_Crop, for example "biomes=Forest+Desert;range=5,14,34,44,0.1;best=20,27;frost=-2,72;water=1.5".
 /// A kind can be used wherever a profile is expected; it stands for the values of an unknown plant of that kind.
 /// </summary>
 public sealed class PlantProfile
 {
  public readonly string Name;public readonly PlantKind Kind;
  /// <summary>Nothing grows below the first value, full speed between the second and third, and above the fourth only the remainder is left.</summary>
  internal readonly double[] Range,Ideal;
  /// <summary>Water use; 1 empties a full soil in six days at 20 °C.</summary>
  public readonly double Water;public readonly bool NeedsLight;/// <summary>Factor on the growing time of the block.</summary>
  public readonly double Speed;public readonly FrostRule Frost;/// <summary>Grows in a closed greenhouse.</summary>
  public readonly bool Greenhouse;private readonly int home;
  private PlantProfile(string name,PlantKind kind,double[] range,double[] best,FrostRule frost,double water,bool light,double speed,int home,bool greenhouse=true){Greenhouse=greenhouse;Name=name;Kind=kind;Range=range;Ideal=best;Frost=frost;Water=water;NeedsLight=light;Speed=speed;this.home=home;}
  public bool Grows(SeasonBiome b){return (home&1<<(int)b)!=0;}
  public IEnumerable<SeasonBiome> Biomes{get{return Enumerable.Range(0,5).Select(i=>(SeasonBiome)i).Where(Grows);}}
  private const int F=1<<(int)SeasonBiome.Forest,D=1<<(int)SeasonBiome.Desert,S=1<<(int)SeasonBiome.Snow,W=1<<(int)SeasonBiome.Wasteland,B=1<<(int)SeasonBiome.Burnt;
  private static double[] R(params double[] v){return v;}
  // In the open: ordinary crops only in the pine forest, in the desert only cacti and aloe, nothing in the snow, and only mushrooms on burnt and waste land.
  private static readonly PlantProfile[] kinds=
  {
   new PlantProfile("free",PlantKind.Free,null,null,null,0,false,1,31),
   new PlantProfile("crop",PlantKind.Crop,R(4,13,32,42,.15),R(19,25),FrostRule.Of(null,PlantKind.Crop),1,true,1,F),
   new PlantProfile("mushroom",PlantKind.Mushroom,R(1,9,26,38,0),R(14,20),FrostRule.Of(null,PlantKind.Mushroom),.6,false,1,F|W|B),
   new PlantProfile("tree",PlantKind.Tree,R(2,10,36,48,.3),R(18,26),FrostRule.Of(null,PlantKind.Tree),.5,true,1,F|S|W|B),
   new PlantProfile("arid",PlantKind.Arid,R(7,18,44,54,.2),R(27,34),FrostRule.Of(null,PlantKind.Arid),.4,true,1,F|D),
   new PlantProfile("cold",PlantKind.Cold,R(-10,-3,16,28,0),R(4,10),FrostRule.Of(null,PlantKind.Cold),.8,true,1,F)
  };
  // Part of the block name; the longer name first where one contains the other.
  private static readonly PlantProfile[] species=
  {
   Of("gracecorn",PlantKind.Crop,R(3,12,33,43,.15),R(19,26),1.1,F),Of("corn",PlantKind.Crop,R(6,15,34,44,.15),R(21,27),1.3,F),Of("potato",PlantKind.Crop,R(3,11,29,39,.1),R(16,22),1,F),Of("pumpkin",PlantKind.Crop,R(6,14,33,43,.1),R(20,26),1.4,F),
   Of("coffee",PlantKind.Crop,R(8,16,31,40,.1),R(20,25),1.2,F),Of("cotton",PlantKind.Crop,R(7,16,36,46,.2),R(23,29),1.2,F),Of("blueberr",PlantKind.Crop,R(1,9,28,38,.1),R(15,21),1,F),Of("hop",PlantKind.Crop,R(3,11,29,39,.1),R(16,22),1.1,F),
   Of("goldenrod",PlantKind.Crop,R(2,10,32,42,.15),R(17,24),.8,F),Of("chrysanthemum",PlantKind.Crop,R(3,11,30,40,.1),R(17,23),.9,F),Of("mushroom",PlantKind.Mushroom,R(1,9,26,38,0),R(14,20),.6,F|W|B),
   Of("aloe",PlantKind.Arid,R(7,18,44,54,.2),R(26,33),.3,F|D),Of("cactus",PlantKind.Arid,R(5,17,46,56,.3),R(28,36),.2,F|D),Of("yucca",PlantKind.Arid,R(6,16,42,52,.2),R(25,32),.4,F),Of("snowberry",PlantKind.Cold,R(-10,-3,16,28,0),R(4,10),.8,F)
  };
  private static PlantProfile Of(string name,PlantKind kind,double[] range,double[] best,double water,int home){return new PlantProfile(name,kind,range,best,FrostRule.Of(name,kind),water,kind!=PlantKind.Mushroom,1,home);}
  public static IEnumerable<PlantProfile> Species{get{return species;}}
  public static implicit operator PlantProfile(PlantKind k){return kinds[(int)k];}
  /// <summary>Values of a block. tag: property IWE_Crop, frost: older property IWE_Frost. What cannot be read in them is left as it was.</summary>
  public static PlantProfile Of(string block,PlantKind kind,string tag=null,string frost=null)
  {
   PlantProfile p=kind;if(kind==PlantKind.Free)return p;string n=(block??"").ToLowerInvariant();if(kind!=PlantKind.Tree)foreach(var s in species)if(s.Kind==kind&&n.Contains(s.Name)){p=s;break;}
   if(!string.IsNullOrEmpty(frost))p=new PlantProfile(p.Name,kind,p.Range,p.Ideal,FrostRule.Of(block,kind,frost),p.Water,p.NeedsLight,p.Speed,p.home,p.Greenhouse);
   if(string.IsNullOrEmpty(tag))return p;double[] range=p.Range,best=p.Ideal;double water=p.Water,speed=p.Speed;bool light=p.NeedsLight,house=p.Greenhouse;int home=p.home;var rule=p.Frost;
   foreach(string part in tag.Split(';'))
   {
    int e=part.IndexOf('=');if(e<=0)continue;string key=part.Substring(0,e).Trim().ToLowerInvariant(),value=part.Substring(e+1).Trim();double[] v;
    switch(key)
    {
     case "biomes":int mask=0;bool good=true;foreach(string name in value.Split('+')){SeasonBiome b;if(name.Trim().Length==0)continue;if(Enum.TryParse(name.Trim(),true,out b)&&Enum.IsDefined(typeof(SeasonBiome),b))mask|=1<<(int)b;else good=false;}if(good)home=mask;break;
     case "range":v=Numbers(value);if(v!=null&&v.Length==5&&v[0]<v[1]&&v[1]<v[2]&&v[2]<v[3]&&v[4]>=0&&v[4]<1&&v[0]>=-60&&v[3]<=90)range=v;break;
     case "best":v=Numbers(value);if(v!=null&&v.Length==2&&v[0]<=v[1])best=v;break;
     case "frost":rule=FrostRule.Of(block,kind,value);break;case "water":v=Numbers(value);if(v!=null&&v.Length==1&&v[0]>=0&&v[0]<=5)water=v[0];break;
     case "speed":v=Numbers(value);if(v!=null&&v.Length==1&&v[0]>=.1&&v[0]<=10)speed=v[0];break;case "light":if(value=="0"||value=="1")light=value=="1";break;case "greenhouse":if(value=="0"||value=="1")house=value=="1";break;
    }
   }
   // The best temperature lies inside the range of full speed, whatever was written.
   best=new[]{Math.Max(range[1],Math.Min(range[2],best[0])),Math.Max(range[1],Math.Min(range[2],best[1]))};return new PlantProfile(p.Name,kind,range,best,rule,water,light,speed,home,house);
  }
  private static double[] Numbers(string s){var p=s.Split(',');var v=new double[p.Length];for(int i=0;i<p.Length;i++)if(!double.TryParse(p[i].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])||double.IsNaN(v[i]))return null;return v;}
 }
}
