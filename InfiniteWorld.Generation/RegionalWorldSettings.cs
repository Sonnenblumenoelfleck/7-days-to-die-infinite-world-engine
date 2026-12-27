using System;using System.Globalization;
namespace InfiniteWorld.Generation
{
 // Persisted values only. Runtime environment variables never alter a saved plan.
 public sealed class RegionalWorldSettings
 {
  public static readonly RegionalWorldSettings Default=new RegionalWorldSettings("20,30,25,20,5",100,25,100,100);
  public readonly string SizeDistribution;public readonly int VillageFrequency,WildernessPoiDensity,UrbanPoiDensity,RoadConnectivityDensity;private readonly int[] weights;
  public RegionalWorldSettings(string sizeDistribution,int villageFrequency=100,int wildernessPoiDensity=25,int urbanPoiDensity=100,int roadConnectivityDensity=100){weights=Array.ConvertAll(sizeDistribution.Split(','),v=>int.Parse(v,CultureInfo.InvariantCulture));if(weights.Length==4)weights=new[]{weights[0],weights[1],weights[2],weights[3],0};if(weights.Length!=5||Array.Exists(weights,v=>v<0)||weights[0]+weights[1]+weights[2]+weights[3]+weights[4]!=100)throw new ArgumentException("Five nonnegative settlement size weights totaling 100 required");if(villageFrequency<0||villageFrequency>200||wildernessPoiDensity<0||wildernessPoiDensity>100||urbanPoiDensity<0||urbanPoiDensity>100||roadConnectivityDensity<0||roadConnectivityDensity>100)throw new ArgumentOutOfRangeException("regionalSettings");SizeDistribution=string.Join(",",Array.ConvertAll(weights,v=>v.ToString(CultureInfo.InvariantCulture)));VillageFrequency=villageFrequency;WildernessPoiDensity=wildernessPoiDensity;UrbanPoiDensity=urbanPoiDensity;RoadConnectivityDensity=roadConnectivityDensity;}
  public string Canonical{get{return SizeDistribution+";"+VillageFrequency+";"+WildernessPoiDensity+";"+UrbanPoiDensity+";"+RoadConnectivityDensity;}}
  public static RegionalWorldSettings Parse(string text){var v=text.Split(';');if(v.Length!=5)throw new ArgumentException("regionalSettings format: sizeWeights;villageFrequency;wildernessDensity;urbanDensity;roadConnectivity");return new RegionalWorldSettings(v[0],int.Parse(v[1]),int.Parse(v[2]),int.Parse(v[3]),int.Parse(v[4]));}
  public static RegionalWorldSettings FromProfile(string profile){foreach(var line in profile.Split('\n'))if(line.StartsWith("regionalSettings="))return Parse(line.Substring(17)).With(TraderSettings.FromProfile(profile));return Default.With(TraderSettings.FromProfile(profile));}
  /// <summary>Null in every world that was created without traders.</summary>
  public TraderSettings Traders{get;private set;}
  public RegionalWorldSettings With(TraderSettings traders){if(traders==null)return this;var copy=(RegionalWorldSettings)MemberwiseClone();copy.Traders=traders;return copy;}
  public SettlementKind Kind(ulong hash){int village=weights[1]*VillageFrequency/100,total=weights[0]+village+weights[2]+weights[3]+weights[4];if(total==0)return SettlementKind.Hamlet;int n=(int)(hash%(ulong)total);if(n<weights[0])return SettlementKind.Hamlet;n-=weights[0];if(n<village)return SettlementKind.Village;n-=village;if(n<weights[2])return SettlementKind.SmallTown;n-=weights[2];return n<weights[3]?SettlementKind.MediumTown:SettlementKind.LargeCity;}
 }
}
