using System;using System.Collections.Generic;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using UnityEngine;
namespace InfiniteWorld.Terrain.Experiment
{
#if IWE_TERRAIN_SERVER
 /// <summary>
 /// Body temperature of all players, calculated on the server from the same climate that plants get. The game itself has buffs for cold and heat but
 /// gives every body 70 degrees; the client only puts the value of the server in that place. Nothing here damages a player directly.
 /// </summary>
 public static class NativeBodies
 {
  private const ulong Every=40;private static ulong last;private static ClimateController known;private static readonly HashSet<int> told=new HashSet<int>();
  private static readonly FastTags<TagGroup.Global> light=FastTags<TagGroup.Global>.Parse("lightArmor"),medium=FastTags<TagGroup.Global>.Parse("mediumArmor"),heavy=FastTags<TagGroup.Global>.Parse("heavyArmor"),armour=FastTags<TagGroup.Global>.Parse("armor");
  public static void Update(ClimateController climate,ulong tick)
  {
   if(climate!=known){known=climate;told.Clear();last=tick;}if(tick>=last&&tick-last<Every)return;double seconds=tick>last?(tick-last)/20.0:0;last=tick;var world=GameManager.Instance.World;var manager=ConnectionManager.Instance;if(world==null||manager==null||manager.Clients==null)return;
   bool active=climate.SurvivalActive&&World.TemperatureSurvival&&!WeatherManager.inWeatherGracePeriod;
   foreach(var client in manager.Clients.list)
   {
    if(client==null||client.disconnecting||!client.loginDone||!IweHelloPackage.IsValidated(client))continue;var player=world.GetEntity(client.entityId) as EntityPlayer;if(player==null)continue;
    // Once after joining and once after switching off: back to the comfortable temperature of the game.
    if(!active){if(told.Add(client.entityId))Send(client,new ClimateFrame{Kind=ClimateFrame.BodyKind,Core=Body.Comfort});continue;}told.Remove(client.entityId);PeerFaults.Guard("body",client,()=>Step(climate,client,player,world,seconds));
   }
  }
  private static void Step(ClimateController climate,ClientInfo client,EntityPlayer player,World world,double seconds)
  {
   string id=client.InternalId==null?null:client.InternalId.CombinedString;if(string.IsNullOrEmpty(id))return;var body=climate.BodyOf(id);if(player.IsDead()){body.Renew();return;}ClimatePoint place;var e=Around(climate,player,world,out place);if(player.IsGodMode.Value)body.Renew();else body.Step(e,seconds);
   Send(client,new ClimateFrame{Kind=ClimateFrame.BodyKind,Active=true,Inside=place.Inside,Covered=place.Covered,Core=body.Core,Felt=body.Felt,Air=e.Air,Outside=place.Outside,Wet=body.Wet,Cold=body.Cold,Heat=body.Heat});
  }
  private static void Send(ClientInfo client,ClimateFrame f){PeerFaults.Guard("body-send",client,()=>client.SendPackage(NetPackageManager.GetPackage<IweClimatePackage>().Setup(f)));}
  /// <summary>What a living being feels at its place: air, wind, rain, water, fires near by and its clothes.</summary>
  public static Exposure Around(ClimateController climate,EntityAlive who,World world,out ClimatePoint place)
  {
   int x=(int)Math.Floor((double)who.position.x),y=(int)Math.Floor((double)who.position.y+1),z=(int)Math.Floor((double)who.position.z);place=climate.At(x,y,z,world.worldTime);var e=new Exposure{Known=place.Known,Air=place.Temperature,Inside=place.Inside||place.Underground,Covered=place.Covered,Wind=NativeWeather.WindAt(place.Biome),InWater=world.IsWater(x,y,z)||world.IsWater(x,y-1,z)};
   double rain=NativeWeather.RainAt(place.Biome);if(place.Outside>0)e.Rain=rain;else e.Snow=rain;e.Fire=climate.FireNear(x,y,z);Clothes(who,ref e.Cold,ref e.Heat);
   // Coffee, smoothies and the warmth of a campfire are effects of the game with a value of their own.
   e.Cold+=Math.Max(0,EffectManager.GetValue(PassiveEffects.HypothermalResist,null,0f,who))/4;e.Heat+=Math.Max(0,EffectManager.GetValue(PassiveEffects.HyperthermalResist,null,0f,who))/4;return e;
  }
  private static void Clothes(EntityAlive who,ref double cold,ref double heat)
  {
   var worn=who.equipment;if(worn==null)return;for(int i=0;i<worn.GetSlotCount();i++){var v=worn.GetSlotItem(i);if(v==null||v.IsEmpty()||v.ItemClass==null||!v.ItemClass.HasAnyTags(armour))continue;var c=v.ItemClass;string n=c.Name??"";Body.Wears(c.HasAnyTags(light),c.HasAnyTags(medium),c.HasAnyTags(heavy),n.IndexOf("Winter",StringComparison.Ordinal)>=0||n.IndexOf("Santa",StringComparison.Ordinal)>=0,ref cold,ref heat);}
  }
 }
#endif
#if IWE_TERRAIN_CLIENT
 /// <summary>
 /// Puts the body temperature of the server into the value the game uses for its buffs and its display, and shows a short line when the player is
 /// cold, hot or wet. Without a message for some seconds, or with the temperature switched off in the game, the body is comfortable as in the game.
 /// </summary>
 internal static class BodyView
 {
  private static ClimateFrame frame;private static bool managed,fresh;private static float received,past,before;private static double trend;private static GUIStyle style;private static string line;
  public static void Connect(){IweClimatePackage.Received=(f,sender)=>{if(sender!=null||f.Kind!=ClimateFrame.BodyKind)return;frame=f;fresh=true;received=Time.realtimeSinceStartup;};}
  public static void Update()
  {
   IweClimatePackage.Pump();var world=GameManager.Instance==null?null:GameManager.Instance.World;var player=world==null?null:world.GetPrimaryPlayer();float now=Time.realtimeSinceStartup;if(player==null||player.Buffs==null){managed=fresh=false;line=null;return;}
   if(managed&&now-received>15){managed=false;line=null;Set(player,Body.Comfort,0,0);}if(!fresh)return;fresh=false;
   if(!frame.Active){managed=false;line=null;Set(player,Body.Comfort,0,0);return;}managed=true;
   if(!World.TemperatureSurvival||!EntityStats.WeatherSurvivalEnabled||player.IsGodMode.Value||player.IsDead()){line=null;Set(player,Body.Comfort,0,0);return;}
   Set(player,frame.Core,frame.Cold,frame.Heat);if(now-past>10){trend=past==0?0:(frame.Core-before)/Math.Max(1,(now-past)/10);before=(float)frame.Core;past=now;}
   bool quiet=frame.Core>=62&&frame.Core<=78&&frame.Wet<.3&&frame.Cold<.05&&frame.Heat<.05;line=quiet?null:ClimateText.Describe(frame,trend);
  }
  private static void Set(EntityPlayerLocal p,double core,double cold,double heat){p.Buffs.SetCustomVar("_coretemp",(float)core,false);p.Buffs.SetCustomVar(".iweCold",(float)cold,false);p.Buffs.SetCustomVar(".iweHeat",(float)heat,false);}
  public static string Lamp(LampType l){var world=GameManager.Instance==null?null:GameManager.Instance.World;return l==null||world==null||Seasons.Now(world.worldTime)==null?null:l.Square?"Pflanzenlicht "+Math.Round(l.Factor*100)+" % der Sonne auf "+l.Side+" × "+l.Side+" Pflanzen\nNach unten gerichtet, 1 bis "+l.Down+" Blöcke über den Pflanzen · "+l.Watts+" W":"Pflanzenlicht "+Math.Round(l.Factor*100)+" % der Sonne"+(l.Edge<l.Factor?", am Rand "+Math.Round(l.Edge*100)+" %":"")+"\nReicht "+l.Range+" Blöcke zur Seite, "+l.Down+" nach unten"+(l.Up>0?", "+l.Up+" nach oben":"")+" · braucht Strom";}
  public static void Draw(){if(line==null)return;if(style==null)style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleLeft,wordWrap=false,padding=new RectOffset(8,8,4,4)};style.fontSize=Math.Max(12,Screen.height/80);var size=style.CalcSize(new GUIContent(line));GUI.Box(new Rect(Screen.height*.02f,Screen.height*.6f,size.x+8,size.y+4),line,style);}
 }
#endif
}
