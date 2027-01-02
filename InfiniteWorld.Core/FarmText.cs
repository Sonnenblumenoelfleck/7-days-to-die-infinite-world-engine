using System;using System.Globalization;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Plain German words for a place where something grows. One wording for the game and the dashboard.</summary>
 public static class FarmText
 {
  public static string Name(Season s){return s==Season.Spring?"Frühling":s==Season.Summer?"Sommer":s==Season.Autumn?"Herbst":"Winter";}
  public static string Reason(GrowthCause c)
  {
   switch(c)
   {
    case GrowthCause.None:return "wächst normal";case GrowthCause.Winter:return "Winterruhe: im Freien wächst jetzt nichts";case GrowthCause.Cold:return "zu kalt";case GrowthCause.Frost:return "Frost";case GrowthCause.Heat:return "zu heiß";case GrowthCause.Biome:return "wächst in diesem Biom nur im Gewächshaus";
    case GrowthCause.FrostDamage:return "erholt sich von Frostschaden";case GrowthCause.Leaking:return "Gewächshaus ist nicht geschlossen";case GrowthCause.NoRoom:return "Raum ist zu groß für ein Gewächshaus";case GrowthCause.NoPower:return "Gerät ohne Strom";case GrowthCause.NoHeating:return "zu kalt, keine Heizung im Raum";case GrowthCause.NoCooling:return "zu heiß, keine Kühlung oder Lüftung im Raum";
    case GrowthCause.Dark:return "zu dunkel oder kein Platz darüber";case GrowthCause.Night:return "nachts ohne Lampe wächst nichts";case GrowthCause.LampOnly:return "nur Lampenlicht, mit Sonne oder Pflanzenlampe ginge es schneller";case GrowthCause.Dead:return "erfroren, sie wächst nicht mehr. Schlage sie ab";case GrowthCause.LampOff:return "Lampe ist aus oder ohne Strom";case GrowthCause.HeatDamage:return "erholt sich von Hitzeschaden";case GrowthCause.Dry:return "Boden trocknet aus, es fehlt Regen";case GrowthCause.NoWater:return "Boden ist zu trocken, unter einem Dach braucht sie Bewässerung";case GrowthCause.DryStress:return "erholt sich von Trockenheit";default:return "Raum wird geprüft";
   }
  }
  /// <summary>Species by their name in the table of plants.</summary>
  public static string Species(string n)
  {
   switch(n){case "corn":return "Mais";case "gracecorn":return "Super-Mais";case "potato":return "Kartoffel";case "pumpkin":return "Kürbis";case "coffee":return "Kaffee";case "cotton":return "Baumwolle";case "blueberr":return "Blaubeere";case "hop":return "Hopfen";case "goldenrod":return "Goldrute";case "chrysanthemum":return "Chrysantheme";case "mushroom":return "Pilz";case "aloe":return "Aloe Vera";case "cactus":return "Kaktus";case "yucca":return "Yucca";case "snowberry":return "Schneebeere";default:return n;}
  }
  /// <summary>Few words for the short display. Null: nothing to add.</summary>
  public static string Brief(Growth g)
  {
   switch(g.Cause)
   {
    case GrowthCause.None:return g.Source==LightSource.Lamp?"Künstliches Licht":null;case GrowthCause.LampOnly:return "Künstliches Licht";case GrowthCause.Night:return "Kein Licht";case GrowthCause.LampOff:return "Lampe ohne Strom oder aus";case GrowthCause.Dark:return "Nicht genügend Licht";
    case GrowthCause.Winter:return "Winterruhe";case GrowthCause.Cold:case GrowthCause.Frost:return "Zu kalt";case GrowthCause.Heat:return "Zu heiß";case GrowthCause.Biome:return "Ungeeignetes Biom";case GrowthCause.Leaking:return "Gewächshaus undicht";case GrowthCause.NoRoom:return "Gewächshaus zu groß";
    case GrowthCause.NoPower:return "Kein Strom";case GrowthCause.NoHeating:return "Zu kalt, keine Heizung";case GrowthCause.NoCooling:return "Zu heiß, keine Kühlung";case GrowthCause.FrostDamage:return "Froststress";case GrowthCause.HeatDamage:return "Hitzestress";case GrowthCause.Dead:return "Erfroren";case GrowthCause.Dry:return "Boden trocknet aus";case GrowthCause.NoWater:return "Boden zu trocken";case GrowthCause.DryStress:return "Trockenstress";default:return "Wird geprüft";
   }
  }
  /// <summary>The optional short display for a plant somebody planted. name: as the game calls its seed.</summary>
  public static string Progress(string name,FarmAnswer a)
  {
   var b=new StringBuilder(Plain(name)).Append("\nWachstumsfortschritt: ").Append(PlantCourse.Percent(a.Total)).Append(" %");if(a.Total>=1)return b.Append("\nPflanzenstatus: reif").ToString();
   if(a.Growth.Watered)return Factors(b,a).ToString();var g=a.Growth;string why=Brief(g);b.Append("\nWachstumsfaktor: ").Append(g.Factor.ToString("0.00",CultureInfo.GetCultureInfo("de-DE"))).Append('×');if(why!=null)b.Append(" (").Append(why).Append(')');
   if(a.Damage>=1||g.Cause==GrowthCause.Dead)b.Append("\nPflanzenstatus: erfroren – Pflanze ist tot");else if(g.Cause==GrowthCause.Frost||g.Factor<=0&&g.Temperature<0&&g.Cause!=GrowthCause.Waiting&&g.Source!=LightSource.Game||a.Damage>.05)b.Append("\nPflanzenstatus: ").Append(g.Scorched?"Hitzestress":"Froststress").Append(" – Pflanze lebt");return b.ToString();
  }
  /// <summary>With the rule for water: every factor, so that the product can be checked, and the one reason that matters most.</summary>
  private static StringBuilder Factors(StringBuilder b,FarmAnswer a)
  {
   var g=a.Growth;Func<double,string> times=v=>v.ToString("0.00",CultureInfo.GetCultureInfo("de-DE"))+"×";if(g.Source!=LightSource.Game)b.Append("\nTemperaturfaktor: ").Append(times(g.Warm)).Append("\nLichtfaktor: ").Append(times(g.Light));
   b.Append("\nWasserfaktor: ").Append(times(g.Water)).Append("\nGesamtwachstum: ").Append(g.Factor.ToString("0.00###",CultureInfo.GetCultureInfo("de-DE"))).Append('×').Append('\n').Append(Water(a));string e=WeatherText.Name(a.Event);if(e!=null)b.Append("\nWetterereignis: ").Append(e);return b.Append("\nStatus: ").Append(Status(a));
  }
  public static string Status(FarmAnswer a)
  {
   var g=a.Growth;if(a.Thirst>=1)return "vertrocknet – Pflanze ist tot";if(a.Damage>=1||g.Cause==GrowthCause.Dead)return "erfroren – Pflanze ist tot";if(g.Cause==GrowthCause.Frost||g.Cause==GrowthCause.Cold||g.Cause==GrowthCause.FrostDamage||g.Cause==GrowthCause.NoHeating)return a.Event==WeatherText.ColdSnap||g.Cause==GrowthCause.Frost||g.Cause==GrowthCause.FrostDamage?"Kältestress":Brief(g);
   if(g.Scorched||g.Cause==GrowthCause.HeatDamage)return "Hitzestress";if(a.Thirst>.05&&g.Water<.75)return "Trockenstress";string why=Brief(g);if(why!=null)return why;return a.Thirst>.05||a.Damage>.05?"erholt sich":"wächst normal";
  }
  /// <summary>Where the water of a plant comes from.</summary>
  public static string Water(FarmAnswer a)
  {
   string ground=a.Moisture<0?"":" · Boden "+Percent(a.Moisture)+" feucht";if(a.From==WaterSource.Sprinkler)return "Bewässerung: Sprinkler"+ground+(a.Water.HasValue&&a.Water.Value.Fault!=NetFault.None?"\nWassernetz: "+ClimateText.WaterFault(a.Water.Value.Fault):"");if(a.From==WaterSource.Soil)return "Kein Regen unter dem Dach"+ground;
   return a.Raining?"Es regnet":"Letzter Regen: "+(a.RainDays<1?"vor weniger als einem Tag":a.RainDays<2?"vor einem Tag":"vor "+(int)a.RainDays+" Tagen");
  }
  /// <summary>"Kartoffel (Saat)" is the seed, "Kartoffel" the plant.</summary>
  public static string Plain(string name){name=(name??"").Trim();int i=name.LastIndexOf(" (",StringComparison.Ordinal);return i>0&&name.EndsWith(")",StringComparison.Ordinal)?name.Substring(0,i):name;}
  private static string Degrees(double t){return Math.Round(t).ToString("0",CultureInfo.InvariantCulture).Replace("-0","0").Replace("-","−")+" °C";}
  private static string Percent(double v){return Math.Round(v*100).ToString("0",CultureInfo.InvariantCulture)+" %";}
  public static string Room(FarmAnswer a)
  {
   if(!a.Room.HasValue)return null;switch(a.Room.Value){case RoomState.Closed:return "Gewächshaus dicht";case RoomState.Leaking:return "Gewächshaus mit "+a.Openings+(a.Openings==1?" Öffnung":" Öffnungen");case RoomState.TooLarge:return "Raum zu groß (höchstens "+InfiniteWorld.Core.Room.MaximumCells+" Blöcke, "+InfiniteWorld.Core.Room.MaximumSpan+" lang)";
    case RoomState.Open:return "Nicht geschlossen"+(a.Opening.HasValue?", offen bei "+a.Opening.Value.X+" / "+a.Opening.Value.Y+" / "+a.Opening.Value.Z:"");default:return "Raum noch nicht geladen";}
  }
  public static string Devices(RoomPower p)
  {
   var b=new StringBuilder();Action<string,int,int> add=(n,on,all)=>{if(all>0)b.Append(b.Length>0?" · ":"").Append(n).Append(' ').Append(on).Append('/').Append(all).Append(" in Betrieb");};add("Heizung",p.HeatersOn,p.Heaters);add("Kühlung",p.CoolersOn,p.Coolers);add("Lüfter",p.FansOn,p.Fans);if(p.Radiators>0)b.Append(b.Length>0?" · ":"").Append("Heizkörper ").Append(p.Radiators);if(p.Outlets>0)b.Append(b.Length>0?" · ":"").Append("Luftauslässe ").Append(p.Outlets);if(p.NetHeat>0)b.Append(" · Netz heizt");if(p.NetCool>0)b.Append(" · Netz kühlt");if(p.Target>0)b.Append(b.Length>0?" · ":"").Append("Thermostat ").Append(Degrees(p.Target));if(p.Fire>0)b.Append(b.Length>0?" · ":"").Append("Feuer brennt");return b.Length==0?null:b.ToString();
  }
  public static string Describe(SeasonRecord s,FarmAnswer a,PlantProfile plant=null)
  {
   var b=new StringBuilder();b.Append(Name(s.Season)).Append(", Tag ").Append(s.DayOfCycle).Append(" von ").Append(s.CycleDays).Append(" · außen ").Append(Degrees(a.Outside));bool house=a.Room==RoomState.Closed||a.Room==RoomState.Leaking;if(house)b.Append(" · hier ").Append(Degrees(a.Inside));
   if(a.Kind!=PlantKind.Free){b.Append('\n');if(a.Growth.Source!=LightSource.Game)b.Append(ClimateText.Formula(a.Kind,a.Growth,a.Lamp,plant));else if(a.Growth.Factor>0)b.Append("Wachstum ").Append(Percent(a.Growth.Factor));else b.Append("Wächst nicht");if(a.Growth.Cause!=GrowthCause.None)b.Append(": ").Append(Reason(a.Growth.Cause));b.Append("\nStufe zu ").Append(Percent(a.Grown)).Append(" gewachsen");if(a.Damage>=1)b.Append(" · Pflanze ist tot");else if(a.Damage>.05)b.Append(a.Growth.Scorched?" · Hitzeschaden ":" · Frostschaden ").Append(Percent(a.Damage));if(a.Growth.Watered){if(a.Growth.Source==LightSource.Game)b.Append("\nWasserfaktor ").Append(Percent(a.Growth.Water));b.Append('\n').Append(Water(a));if(a.Thirst>=1)b.Append(" · vertrocknet");else if(a.Thirst>.05)b.Append(" · Trockenstress ").Append(Percent(a.Thirst));}}
   string device=ClimateText.Device(a);if(device!=null)b.Append('\n').Append(device);if(a.Water.HasValue&&a.Kind==PlantKind.Free)b.Append('\n').Append(ClimateText.Water(a.Water.Value));if(a.Network.HasValue)b.Append('\n').Append(ClimateText.Network(a.Network.Value));string room=Room(a),devices=Devices(a.Power);if(room!=null)b.Append('\n').Append(room);if(devices!=null)b.Append('\n').Append(devices);return b.ToString();
  }
 }
}
