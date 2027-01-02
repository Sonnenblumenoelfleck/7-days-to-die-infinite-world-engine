using System;using System.Globalization;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Plain German words for light, pipes, thermostats and the body. One wording for the game and the dashboard.</summary>
 public static class ClimateText
 {
  private static string Number(double v,string form){return v.ToString(form,CultureInfo.GetCultureInfo("de-DE")).Replace("-","−");}private static string Degrees(double t){string s=Number(Math.Round(t),"0");return (s=="−0"?"0":s)+" °C";}private static string Place(PlantSpot p){return p.X+" / "+p.Y+" / "+p.Z;}private static string Power(double w){return w>=950?Number(w/1000,"0.0")+" kW":Number(w,"0")+" W";}
  public static string Name(PlantKind k){switch(k){case PlantKind.Crop:return "Feldfrucht";case PlantKind.Mushroom:return "Pilz";case PlantKind.Tree:return "Baum";case PlantKind.Arid:return "Wüstenpflanze";case PlantKind.Cold:return "Kältepflanze";default:return "Wildpflanze";}}
  public static string Name(LightSource s){switch(s){case LightSource.Sun:return "Sonne";case LightSource.Lamp:return "Lampe";case LightSource.NotNeeded:return "braucht kein Licht";case LightSource.Game:return "Regel des Spiels";default:return "kein Licht";}}
  public static string Fault(NetFault f)
  {
   switch(f){case NetFault.None:return "in Betrieb";case NetFault.NoConsumer:return "kein Heizkörper oder Auslass angeschlossen";case NetFault.OpenEnd:return "offenes Rohrende, das Wasser läuft aus";case NetFault.Damaged:return "beschädigtes Rohr, das Wasser läuft aus";case NetFault.ValveClosed:return "Absperrventil ist geschlossen";case NetFault.NoSource:return "keine Wärmequelle angeschlossen";case NetFault.SourceOff:return "Wärmequelle ist aus (kein Strom oder kein Feuer)";case NetFault.NoPump:return "keine Pumpe angeschlossen";case NetFault.PumpOff:return "Pumpe ohne Strom";case NetFault.TooLarge:return "Netz ist zu groß (höchstens "+HeatNetwork.MaximumParts+" Teile)";case NetFault.Empty:return "kein Wasser mehr";default:return "ein Teil des Netzes ist nicht geladen";}
  }
  public static string Reason(NetAnswer n){return n.Air&&n.Fault==NetFault.NoPump?"kein Lüfter am Schacht":n.Air&&n.Fault==NetFault.PumpOff?"Lüfter ohne Strom":n.Air&&n.Fault==NetFault.NoSource?"weder Heizung, Kühlung noch Außenluft angeschlossen":Fault(n.Fault);}
  /// <summary>The growth formula with its parts, as the player can check it.</summary>
  public static string Formula(PlantKind kind,Growth g,PlantSpot? lamp,PlantProfile plant=null)
  {
   var best=GrowthFormula.Best(plant!=null&&plant.Kind==kind?plant:kind);return Name(kind)+" · optimal "+Number(best[0],"0")+" bis "+Number(best[1],"0")+" °C\nTemperaturfaktor "+Number(g.Warm,"0.00")+" · Lichtfaktor "+Number(g.Light,"0.00")+" ("+Name(g.Source)+(lamp.HasValue?" bei "+Place(lamp.Value):"")+") · Bewässerung "+Number(g.Water,"0.00")+"\nGesamt "+Number(g.Factor,"0.0000")+" · Wachstum "+Number(g.Factor*100,"0.##")+" %";
  }
  public static string Network(NetAnswer n)
  {
   var b=new StringBuilder();b.Append(n.Air?"Luftnetz ":"Heizkreis ").Append(n.Fault==NetFault.None?"in Betrieb":"gestört: "+Reason(n));if(n.Problem.HasValue)b.Append(" bei ").Append(Place(n.Problem.Value));
   b.Append('\n').Append(n.Parts).Append(" Teile · Quellen ").Append(n.SourcesOn).Append('/').Append(n.Sources).Append(n.Air?" · Lüfter ":" · Pumpen ").Append(n.PumpsOn).Append('/').Append(n.Pumps).Append(n.Air?" · Auslässe ":" · Heizkörper ").Append(n.Ends);if(n.Shut>0)b.Append(" · Ventile zu ").Append(n.Shut);
   if(n.Fault==NetFault.None)b.Append("\nLeistung ").Append(Power(n.Available)).Append(" · abgegeben ").Append(Power(n.Delivered)).Append(" · Leitungsverlust ").Append(Power(n.Loss));if(n.Watts>0)b.Append(" · Strom ").Append(n.Watts).Append(" W");if(n.Fuel>0)b.Append(" · Brennstoff für ").Append(Number(Math.Ceiling(n.Fuel/60),"0")).Append(" min");return b.ToString();
  }
  public static string WaterFault(NetFault f)
  {
   switch(f){case NetFault.None:return "in Betrieb";case NetFault.NoConsumer:return "kein Sprinkler angeschlossen";case NetFault.NoSource:return "weder Tank, Regenwassersammler noch Wasserentnahme angeschlossen";case NetFault.NoPump:return "keine Wasserpumpe angeschlossen";case NetFault.Empty:return "kein Wasser mehr";case NetFault.TooLarge:return "Netz ist zu groß (höchstens "+WaterNetwork.MaximumParts+" Teile)";default:return Fault(f);}
  }
  public static string Water(WaterAnswer w)
  {
   var b=new StringBuilder("Wassernetz ").Append(w.Fault==NetFault.None?"in Betrieb":"gestört: "+WaterFault(w.Fault));if(w.Problem.HasValue)b.Append(" bei ").Append(Place(w.Problem.Value));b.Append("\nInhalt ").Append(Number(w.Litres,"0")).Append(" von ").Append(Number(w.Capacity,"0")).Append(" Litern · Pumpen ").Append(w.PumpsOn).Append('/').Append(w.Pumps).Append(" · Sprinkler ").Append(w.Sprinklers).Append(" für ").Append(w.Plants).Append(" Pflanzen");if(w.Shut>0)b.Append(" · Ventile zu ").Append(w.Shut);
   return b.Append("\nVerbrauch ").Append(Number(w.Use,"0")).Append(" · Zufluss ").Append(Number(w.Inflow,"0")).Append(" Liter am Tag").ToString();
  }
  /// <summary>Hints for the keys are added by the client.</summary>
  public static string Device(FarmAnswer a)
  {
   switch(a.Device){case CellDevice.Thermostat:return "Thermostat: Ziel "+Degrees(a.Target)+(a.Room==RoomState.Closed||a.Room==RoomState.Leaking?" · Raum "+Number(a.Inside,"0.0")+" °C · "+(a.Calling?"heizt":"Heizung wartet"):" · steht in keinem geschlossenen Raum");case CellDevice.Valve:return a.DeviceOn?"Ventil offen":"Ventil geschlossen";case CellDevice.Pump:return a.DeviceOn?"Umwälzpumpe läuft":"Umwälzpumpe ohne Strom";case CellDevice.Boiler:return a.DeviceOn?"Heizkessel heizt":"Heizkessel ohne Strom";case CellDevice.WaterValve:return a.DeviceOn?"Wasserventil offen":"Wasserventil geschlossen";case CellDevice.WaterPump:return a.DeviceOn?"Wasserpumpe läuft":"Wasserpumpe ohne Strom";case CellDevice.WaterIntake:return a.DeviceOn?"Wasserentnahme: steht im Wasser":"Wasserentnahme: kein Fluss oder See berührt sie";case CellDevice.RainCollector:return a.DeviceOn?"Regenwassersammler unter freiem Himmel":"Regenwassersammler: etwas darüber hält den Regen ab";
    case CellDevice.WaterTank:case CellDevice.WaterTankLarge:return "Wassertank: "+Number(a.Target*10,"0")+" von "+(a.Device==CellDevice.WaterTank?WaterNetwork.SmallTank:WaterNetwork.LargeTank)+" Litern";case CellDevice.Exchanger:return a.DeviceOn?"Wärmetauscher: das Feuer daneben heizt den Kreis":"Wärmetauscher: daneben brennt kein Feuer und läuft kein Generator";default:return null;}
  }
  public static string Name(double core){return core<=32?"Du erfrierst":core<50?"Dir ist kalt":core<62?"Dir ist kühl":core<=78?"Angenehm":core<=85?"Dir ist warm":core<100?"Dir ist heiß":"Gefährliche Hitze";}
  /// <summary>Short text about the body. Null if nothing needs attention.</summary>
  public static string Describe(ClimateFrame f,double trend)
  {
   if(!f.Active)return null;var b=new StringBuilder();b.Append(Name(f.Core));if(trend<-.15)b.Append(", du kühlst aus");else if(trend>.15&&f.Core<62)b.Append(", du wärmst dich auf");else if(trend>.15&&f.Core>78)b.Append(", dir wird heißer");b.Append(" · gefühlt ").Append(Degrees(f.Felt)).Append(f.Inside?" · Raum ":" · Luft ").Append(Degrees(f.Air));if(f.Inside||f.Covered)b.Append(" · außen ").Append(Degrees(f.Outside));if(f.Wet>.15)b.Append(" · nass ").Append(Number(Math.Round(f.Wet*100),"0")).Append(" %");
   if(f.Cold>=1)b.Append("\nUnterkühlt: Du verlierst Gesundheit. Wärme dich sofort auf.");else if(f.Cold>=Body.Weak)b.Append("\nUnterkühlung: Du brauchst einen warmen Ort.");else if(f.Heat>=1)b.Append("\nHitzschlag: Du verlierst Gesundheit. Kühle dich sofort ab.");else if(f.Heat>=Body.Weak)b.Append("\nÜberhitzung: Du brauchst einen kühlen Ort.");return b.ToString();
  }
 }
}
