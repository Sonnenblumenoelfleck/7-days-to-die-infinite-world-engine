using System;using System.IO;
namespace InfiniteWorld.Core
{
 /// <summary>What a body feels at one moment. Insulation in degrees Celsius; wind and rain 0 to 1.</summary>
 public struct Exposure{public double Air;public bool Inside,Covered,InWater,Known;public double Wind,Rain,Snow,Fire,Cold,Heat;}
 /// <summary>
 /// Temperature of a player on the scale of the game: 70 is comfortable, below 50 cold, 32 and less freezing, above 85 hot, 100 and more sweltering
 /// (degrees Fahrenheit, as the buffs of the game expect). It follows the surroundings slowly, so a door, a change of season or a new session never
 /// makes it jump. Long extreme cold or heat builds up strain: first the player weakens, much later health falls slowly.
 /// </summary>
 public sealed class Body
 {
  public const double Comfort=70,Coldest=-10,Hottest=130,ColdAt=18,HotAt=27;/// <summary>Seconds until the difference has fallen to a third: cooling, warming.</summary>
  public const double Cooling=300,Warming=120;/// <summary>Seconds of extreme cold until the strain is full, at 26 degrees and below; recovery when warm.</summary>
  public const double Strain=900,Recovery=240;public const double Weak=.5;
  public double Core=Comfort,Wet,Cold,Heat;/// <summary>Felt temperature in degrees Celsius.</summary>
  public double Felt=20;
  /// <summary>Temperature it feels like, with wind, wet clothes, a fire near by and clothing.</summary>
  public static double Feels(Exposure e,double wet)
  {
   double t=e.Air;if(!e.Inside)t-=6*Math.Max(0,Math.Min(1,e.Wind))*(e.Covered?.4:1)*(t<25?1:.5);t-=(t<22?9:5)*wet;if(e.InWater)t-=t<22?6:10;t+=e.Fire;
   if(t<ColdAt)t=Math.Min(ColdAt,t+Math.Max(0,e.Cold));else if(t>HotAt)t=t+Math.Max(-Math.Max(0,t-HotAt),-e.Heat);return t;
  }
  /// <summary>Temperature on the scale of the game that a body reaches in the end.</summary>
  public static double Settles(double felt){double c=felt<ColdAt?Comfort-(ColdAt-felt)*1.6:felt>HotAt?Comfort+(felt-HotAt)*1.5:Comfort;return Math.Max(Coldest,Math.Min(Hottest,c));}
  /// <summary>seconds: time of the game since the last step. Long gaps, such as a player who was away, count as a few seconds.</summary>
  public void Step(Exposure e,double seconds)
  {
   if(!e.Known||!(seconds>0))return;seconds=Math.Min(seconds,10);
   if(e.InWater)Wet=Math.Min(1,Wet+seconds/5);else{double rain=e.Covered||e.Inside?0:e.Rain+e.Snow*.3;if(rain>0)Wet=Math.Min(1,Wet+rain*seconds/120);double dry=Math.Max(.3,1+(e.Air-10)/12+e.Fire/5);if(rain<=0)Wet=Math.Max(0,Wet-dry*seconds/600);}
   Felt=Feels(e,Wet);double to=Settles(Felt);bool away=Math.Abs(to-Comfort)>Math.Abs(Core-Comfort)||(to-Comfort)*(Core-Comfort)<0;double speed=seconds/(away?Cooling/(1+.5*Wet):Warming);Core+=(to-Core)*(1-Math.Exp(-speed));
   Cold=Core<=26?Math.Min(1,Cold+seconds/Strain*(1+Math.Max(0,26-Core)/20)):Core>32?Math.Max(0,Cold-seconds/Recovery):Cold;Heat=Core>=106?Math.Min(1,Heat+seconds/Strain*(1+Math.Max(0,Core-106)/20)):Core<100?Math.Max(0,Heat-seconds/Recovery):Heat;
  }
  /// <summary>After a death the body starts again.</summary>
  public void Renew(){Core=Comfort;Wet=Cold=Heat=0;Felt=20;}
  public void Write(BinaryWriter w){w.Write((float)Core);w.Write((float)Wet);w.Write((float)Cold);w.Write((float)Heat);}
  public static Body Read(BinaryReader r){Func<float,float,double> v=(low,high)=>{float f=r.ReadSingle();if(!(f>=low&&f<=high))throw new InvalidDataException("Body temperature");return f;};return new Body{Core=v((float)Coldest-1,(float)Hottest+1),Wet=v(0,1),Cold=v(0,1),Heat=v(0,1)};}
  /// <summary>Warmth of one piece of armour or clothing by the tags of the game: against cold, and how much it makes a hot day worse.</summary>
  public static void Wears(bool light,bool medium,bool heavy,bool winter,ref double cold,ref double heat){cold+=winter?5:heavy?4:medium?3:2;heat-=winter?1.5:heavy?1:medium?.5:0;}
 }
 /// <summary>Climate messages. Body: server to one player. Operate: a player turns a thermostat or valve. Fixed size each.</summary>
 public struct ClimateFrame
 {
  public const byte BodyKind=1,OperateKind=2;public byte Kind;public bool Active,Inside,Covered;public double Core,Felt,Air,Outside,Wet,Cold,Heat;public int X,Y,Z,Step;
  public void Write(BinaryWriter w){w.Write(Kind);if(Kind==OperateKind){w.Write(X);w.Write(Y);w.Write(Z);w.Write((sbyte)Step);return;}w.Write((byte)((Active?1:0)|(Inside?2:0)|(Covered?4:0)));foreach(double v in new[]{Core,Felt,Air,Outside,Wet,Cold,Heat})w.Write((float)v);}
  public static ClimateFrame Read(BinaryReader r)
  {
   var f=new ClimateFrame{Kind=r.ReadByte()};if(f.Kind==OperateKind){f.X=r.ReadInt32();f.Y=r.ReadInt32();f.Z=r.ReadInt32();f.Step=r.ReadSByte();if(f.Step!=1&&f.Step!=-1||f.Y<0||f.Y>255)throw new InvalidDataException("Climate message");return f;}if(f.Kind!=BodyKind)throw new InvalidDataException("Climate message");
   byte b=r.ReadByte();if(b>7)throw new InvalidDataException("Climate message");f.Active=(b&1)!=0;f.Inside=(b&2)!=0;f.Covered=(b&4)!=0;Func<double,double,double> v=(low,high)=>{float x=r.ReadSingle();if(!(x>=low&&x<=high))throw new InvalidDataException("Climate message");return x;};f.Core=v(-20,140);f.Felt=v(-200,200);f.Air=v(-200,200);f.Outside=v(-200,200);f.Wet=v(0,1);f.Cold=v(0,1);f.Heat=v(0,1);return f;
  }
 }
}
