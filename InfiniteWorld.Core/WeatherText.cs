using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>Names of extreme weather, by the number that goes over the net. 0 is none.</summary>
 public static class WeatherText
 {
  public const byte ColdSnap=1;private static readonly string[] names={null,"Kälteeinbruch","Hitzewelle","Dürre","Starkregen","Schneesturm","Gewitter","Dichter Nebel","Staubsturm","Giftsturm"},biomes={"Kiefernwald","Wüste","Schnee","Ödland","Verbrannter Wald"};
  public static string Name(int id){return id>0&&id<names.Length?names[id]:null;}
  public static string Biomes(int mask){var l=new List<string>();for(int i=0;i<biomes.Length;i++)if((mask>>i&1)==1)l.Add(biomes[i]);return string.Join(", ",l);}
 }
}
