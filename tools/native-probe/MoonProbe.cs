// Development only, see ProbeRunner.cs. Plan of the blood moon with the real AI director and the real clock of the game. No client, and no horde without players.
using System;using System.Collections;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static AIDirectorBloodMoonComponent Director{get{return World.aiDirector.BloodMoonComponent;}}
 private static ulong Clock(int day,int hour,int minute=0){return GameUtils.DayTimeToWorldTime(day,hour,minute);}
 private static IEnumerator Until(Func<bool> done,string what){var end=DateTime.UtcNow.AddSeconds(8);while(!done()){Require(DateTime.UtcNow<end,what+": day "+Moon.Day(World)+" hour "+GameUtils.WorldTimeToHours(World.worldTime)+" native "+Director.bmDay+" running "+Director.isBloodMoon+" plan "+Moon.Plan.Record.Next);yield return .02;}}
 private static void Plan(MoonRules r){Moon.Plan.Configure(r,Moon.Plan.Record.Revision,Moon.Day(World),Moon.Open(World),Director.isBloodMoon);}
 private static bool Same(){int n=Moon.Plan.Record.Next;return Director.bmDay==n&&GameStats.GetInt(EnumGameStats.BloodMoonDay)==n;}
 private IEnumerator MoonProbe()
 {
  Require(Moon.Connected&&Moon.Plan!=null,"not connected");string memory=Path.Combine(root,"native-moon-probe.txt");var c=Director;
  if(File.Exists(memory))
  {
   string[] l=File.ReadAllLines(memory);File.Delete(memory);var r=Moon.Plan.Record;data["restart"]="mode "+r.Rules.Mode+" next "+r.Next+" held "+r.Held+" native "+c.bmDay+" running "+c.isBloodMoon;
   if(l[0]!="running"){yield break;}
   Require(r.Rules.Mode==MoonMode.Random&&r.Rules.Minimum==4&&r.Rules.Maximum==10&&r.Rules.Break==3&&r.Held==int.Parse(l[1],CultureInfo.InvariantCulture)&&r.Seed.ToString(CultureInfo.InvariantCulture)==l[2],"plan after the restart: "+data["restart"]+" before "+string.Join("/",l));
   yield return Until(()=>c.isBloodMoon,"the blood moon goes on after the restart");Require(c.bmDay==r.Held,"another night runs");World.SetTimeJump(Clock(r.Held+1,5));yield return Until(()=>!c.isBloodMoon&&Same()&&c.bmDay>r.Held,"end after the restart");int gap=c.bmDay-r.Held;Require(gap>=4&&gap<=10,"distance after the restart "+gap);data["afterRestart"]="ended, next "+c.bmDay+" (+"+gap+")";
   Plan(new MoonRules());World.SetTimeJump(Clock(Moon.Day(World)+1,9));yield break;
  }
  // An earlier run that was broken off may have left its plan. Given back to the game, the world has to behave like one that never had any.
  if(Moon.Plan.Managed){Plan(new MoonRules());World.SetTimeJump(Clock(Moon.Day(World)+1,9));yield return .5;data["takenBack"]=true;}
  ulong began=World.worldTime;int today=Moon.Day(World);data["game"]="day "+today+", native next "+c.bmDay+", frequency "+AIDirectorBloodMoonComponent.BloodMoonFrequency+"+"+AIDirectorBloodMoonComponent.BloodMoonRange+", warning "+World.BloodMoonWarningHour+", "+c.duskHour+"-"+c.dawnHour+", enemies "+AIDirectorBloodMoonComponent.BloodMoonEnemyCount;
  Require(!Moon.Plan.Managed,"a world without a plan must belong to the game");int vanilla=c.bmDay;yield return .3;Require(c.bmDay==vanilla,"IWE changed the day without a plan");
  // Fixed distance: the game adopts the day; evening and morning are its own.
  World.SetTimeJump(Clock(today+1,9));yield return .1;today++;Plan(new MoonRules(MoonMode.Fixed,3));yield return Until(Same,"fixed plan");int first=c.bmDay;Require(first>=today&&first<=today+3,"first "+first);
  World.SetTimeJump(Clock(first,c.duskHour-1,50));yield return .3;Require(!c.isBloodMoon,"too early");World.SetTimeJump(Clock(first,c.duskHour,1));yield return Until(()=>c.isBloodMoon,"begin");yield return Until(()=>Moon.Plan.Record.Held==first,"noted");
  // New rules during the night: it goes on.
  Plan(new MoonRules(MoonMode.Fixed,5));yield return .5;Require(c.isBloodMoon&&c.bmDay==first&&Moon.Plan.Record.Waiting,"a change stopped the night");World.SetTimeJump(Clock(first+1,1));yield return .5;Require(c.isBloodMoon&&c.bmDay==first,"after midnight");
  World.SetTimeJump(Clock(first+1,c.dawnHour,1));yield return Until(()=>!c.isBloodMoon&&Same()&&!Moon.Plan.Record.Waiting,"end");Require(c.bmDay==first+5,"new distance "+c.bmDay+" after "+first);data["fixed"]="3 days: day "+first+", changed to 5 during the night: day "+c.bmDay;
  // Off.
  Plan(new MoonRules(MoonMode.Off));yield return Until(()=>c.bmDay==0&&GameStats.GetInt(EnumGameStats.BloodMoonDay)==0,"off");int d=first+5;World.SetTimeJump(Clock(d,23));yield return .4;Require(!c.isBloodMoon&&c.bmDay==0,"blood moon although switched off");World.SetTimeJump(Clock(d+1,9));
  // Somebody else sets a day: the plan wins, unless it is for today.
  yield return .1;c.SetDay(d+4);yield return Until(()=>c.bmDay==0,"a second plan stays");d++;Require(c.SetForToday(false),"for today");yield return .3;Require(c.bmDay==d,"a night for today was taken away");World.SetTimeJump(Clock(d,c.duskHour,1));yield return Until(()=>c.isBloodMoon,"ordered night");World.SetTimeJump(Clock(d+1,c.dawnHour,1));yield return Until(()=>!c.isBloodMoon&&c.bmDay==0,"off after the ordered night");Require(Moon.Plan.Record.Held==d,"ordered night not noted");d++;
  // Random: 25 nights in a row with the clock of the game.
  World.SetTimeJump(Clock(d,9));yield return .1;Plan(new MoonRules(MoonMode.Random,7,4,10,3));yield return Until(Same,"random plan");var gaps=new List<int>();int last=Moon.Plan.Record.Held;
  for(int i=0;i<25;i++){int n=c.bmDay;if(last>0)gaps.Add(n-last);World.SetTimeJump(Clock(n,c.duskHour,1));yield return Until(()=>c.isBloodMoon&&Moon.Plan.Record.Held==n,"random night");World.SetTimeJump(Clock(n+1,c.dawnHour,1));yield return Until(()=>!c.isBloodMoon&&Same()&&c.bmDay>n,"random end");last=n;}
  data["random"]="distances "+string.Join(" ",gaps.Select(g=>g.ToString()).ToArray());Require(gaps.All(g=>g>=4&&g<=10)&&gaps.Distinct().Count()>=3,(string)data["random"]);
  // Days pass without a night: nothing is caught up at once.
  int missed=c.bmDay;World.SetTimeJump(Clock(missed+2,12));yield return Until(()=>Same()&&c.bmDay>missed+2,"missed night");Require(!c.isBloodMoon,"caught up");
  // Left in the middle of a blood moon for the restart.
  int night=c.bmDay;World.SetTimeJump(Clock(night,23));yield return Until(()=>c.isBloodMoon&&Moon.Plan.Record.Held==night,"night before the restart");File.WriteAllLines(memory,new[]{"running",night.ToString(CultureInfo.InvariantCulture),Moon.Plan.Record.Seed.ToString(CultureInfo.InvariantCulture)});data["left"]="blood moon of day "+night+" is running";
 }
}
