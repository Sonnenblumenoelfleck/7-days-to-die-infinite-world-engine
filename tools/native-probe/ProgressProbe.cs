// Development only, see ProbeRunner.cs. What the client shows about a planted plant, asked from the real server part at real plants.
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using InfiniteWorld.Bridge;using InfiniteWorld.Core;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static double Shown(Vector3i p){var c=FarmBlocks.Course(World.GetBlock(p).Block);Require(c!=null,"no way for "+NameAt(p)+" at "+p);return c.Ripe?1:Look(p).Total;}
 private static string Lines(Vector3i p){var c=FarmBlocks.Course(World.GetBlock(p).Block);return FarmText.Progress(Block.list[c.Seed].GetLocalizedBlockName(),c.Ripe?new FarmAnswer{Total=1}:Look(p)).Replace("\n"," | ");}
 private IEnumerator Plants(string what,params Vector3i[] at){for(int n=0;n<8;n++){var open=at.Where(p=>NameAt(p)!=what).ToArray();if(open.Length==0)yield break;foreach(var p in open)Put(p,Named(what));yield return .15;}Require(false,"cannot plant "+what);}
 private IEnumerator GrowProgress()
 {
  string memory=Path.Combine(root,"native-progress-probe.txt");if(File.Exists(memory))
  {
   yield return FarmReadyAgain();var l=File.ReadAllLines(memory).Select(s=>double.Parse(s,CultureInfo.InvariantCulture)).ToArray();File.Delete(memory);var was=new Vector3i((int)l[0],(int)l[1],(int)l[2]);yield return Go(was.x,was.z,2);double now=Shown(was),then=l[3];ulong passed=World.worldTime-(ulong)l[4];data["restart"]=F(then*100)+" % > "+F(now*100)+" %, world time between "+passed;Require(now>=then-1e-6&&now<=then+passed*3/(2.0*75600)*1.3+1e-3,"progress after the restart: "+data["restart"]);yield break;
  }
  var ways=Block.list.Where(b=>b!=null&&FarmBlocks.Course(b)!=null).GroupBy(b=>FarmBlocks.Course(b).Seed).ToArray();data["ways"]=ways.Length+" plants, "+ways.Sum(g=>g.Count())+" blocks: "+string.Join(", ",ways.Select(g=>FarmText.Plain(Block.list[g.Key].GetLocalizedBlockName())+" "+g.Count()).ToArray());
  Require(ways.All(g=>g.Count(b=>FarmBlocks.Course(b).Ripe)==1&&FarmBlocks.Course(Block.list[g.Key]).Before==0)&&FarmBlocks.Course(Named("mushroomBiome1").Block)==null&&FarmBlocks.Course(Named("plantedCorn3Harvest").Block)==null,"ways: "+data["ways"]);
  yield return ClimateReady();Vector3i c;Require(Find(SeasonBiome.Forest,out c,13),"no forest");yield return Go(c.x,c.z,3);yield return Light(new Vector3(c.x,60,c.z),1);yield return Ground(c,9);int y=fieldY;yield return .5;
  // In the open, summer: from the seed to ripe, over nights, compared with the sum of the factors shown.
  yield return Until(Season.Summer,2);yield return Hour(9);var p=new Vector3i(c.x-7,y,c.z-7);yield return Plants("plantedPotato1",p);double last=Shown(p),first=last,sum=last,worst=0,rate=Look(p).Growth.Factor,nightFrom=-1,nightTo=-1;ulong at=GameTimer.Instance.ticks;string stages="";int looks=0;var words=new List<string>();
  for(int i=0;i<700&&!FarmBlocks.Course(World.GetBlock(p).Block).Ripe;i++)
  {
   yield return Pass(.01,720,.005);ulong tick=GameTimer.Instance.ticks;if(FarmBlocks.Course(World.GetBlock(p).Block).Ripe)break;var a=Look(p);double t=Shown(p);looks++;Require(t>=last-1e-9&&t<1,"back from "+last+" to "+t+" at "+NameAt(p));sum+=(tick-at)*(rate+a.Growth.Factor)/2/(2.0*75600);at=tick;rate=a.Growth.Factor;worst=Math.Max(worst,Math.Abs(sum-t));
   double hour=World.worldTime%24000/1000.0;if(hour>23||hour<3){if(nightFrom<0){nightFrom=t;words.Add(Lines(p));}nightTo=t;Require(a.Growth.Factor==0&&a.Growth.Cause==GrowthCause.Night,"night in the open: "+Say(a));}else if(nightTo>=0&&nightFrom>=0&&hour>4&&hour<22&&words.Count<2)words.Add(Lines(p));if(!stages.Contains(NameAt(p)))stages+=NameAt(p)+" from "+PlantCourse.Percent(t)+" %, ";last=t;
  }
  Require(FarmBlocks.Course(World.GetBlock(p).Block).Ripe&&PlantCourse.Percent(Shown(p))==100,"not ripe: "+NameAt(p));words.Add(Lines(p));data["open"]="from "+F(first*100)+" %, "+stages+NameAt(p)+" 100 %, last before "+F(last*100)+" %, "+looks+" looks, largest difference to the sum of the factors "+F(worst*100)+" points";data["words"]=string.Join(" || ",words.ToArray());Require(first<.01&&last>.97&&worst<.02,"from seed to ripe: "+data["open"]);
  // In a dark house at night: lamp on, lamp without power.
  var wall=Named("cobblestoneShapes:cube");House(new Vector3i(c.x+2,y,c.z+2),7,5,wall,wall);var q=new Vector3i(c.x+2,y,c.z+2);var lamp=new Vector3i(c.x+2,y+4,c.z+2);generator=new Vector3i(c.x-3,y,c.z-3);Put(generator,Named("IWE_powerGenerator"));yield return .5;var source=Current(generator,true);yield return Hour(21.5);Put(lamp,Down("IWE_growLight3"));yield return .3;Wire(lamp,source);Current(generator,true);yield return Plants("plantedCorn1",q);yield return Hour(22.5);
  double l0=Shown(q);yield return Pass(.1,600,.01);double l1=Shown(q);string lit=Lines(q);Current(generator,false);yield return Pass(.005,360,.01);double d0=Shown(q);yield return Pass(.08,600,.01);double d1=Shown(q);string dark=Lines(q);data["night"]="lamp "+F(l0*100)+" > "+F(l1*100)+" % ("+lit+"), off "+F(d0*100)+" > "+F(d1*100)+" % ("+dark+")";Require(Math.Abs((l1-l0)-.1*72000*1.25/(2*75600))<.003&&d1==d0,"house at night: "+data["night"]);
  // Winter in the open: stands still, nothing is lost.
  var w=new Vector3i(c.x-7,y,c.z+7);yield return Until(Season.Autumn,5.6);yield return Hour(9);yield return Plants("plantedBlueberry1",w);yield return Pass(.3,1200,.01);double b0=Shown(w);yield return Until(Season.Winter,3);double b1=Shown(w);string winter=Lines(w);yield return Pass(1,1200,.01);double b2=Shown(w);data["winter"]=F(b0*100)+" % in autumn, "+F(b1*100)+" > "+F(b2*100)+" % in winter: "+winter;Require(b0>0&&b1>=b0&&b2==b1&&b1<1,"winter: "+data["winter"]);
  // Rules off: the game grows alone, the display reads its schedule. Rules on again, seasons off.
  yield return Until(Season.Spring,4);yield return Hour(9);var r=Seasons.Farm.Rules;Rules(new FarmRules(false));var hop=new Vector3i(c.x-7,y,c.z);yield return Plants("plantedHop1",hop);double g0=Shown(hop);yield return Pass(.25,1200,.01);double g1=Shown(hop);string alone=Lines(hop);Seasons.Server.Configure(false,28,Seasons.Server.Record.Revision,World.worldTime);double g2=Shown(hop);data["gameAlone"]=F(g0*100)+" > "+F(g1*100)+" %, seasons off "+F(g2*100)+" % ("+alone+")";Require(g0<.01&&Math.Abs(g1-g0-.25*72000/(2*75600))<.003&&g2==g1,"schedule of the game: "+data["gameAlone"]);
  Seasons.Server.Configure(true,28,Seasons.Server.Record.Revision,World.worldTime);Rules(new FarmRules(true));double g3=Shown(hop);Require(Math.Abs(g3-g1)<.003,"rules on again "+g3);
  // Not for other blocks, and cheap.
  Require(Look(new Vector3i(c.x,y-1,c.z)).Total<0,"progress of a farm plot");var clock=Stopwatch.StartNew();for(int i=0;i<2000;i++)Look(i%2==0?q:w);data["costPerQuestion"]=F(clock.Elapsed.TotalMilliseconds*1000/2000)+" us";Require(clock.Elapsed.TotalMilliseconds<2000,"cost "+data["costPerQuestion"]);
  File.WriteAllLines(memory,new double[]{hop.x,hop.y,hop.z,Shown(hop),World.worldTime}.Select(v=>v.ToString("R",CultureInfo.InvariantCulture)).ToArray());FarmResult();
 }
 private IEnumerator FarmReadyAgain(){for(int i=0;i<40&&(Seasons.Farm==null||!Seasons.Farm.Active);i++)yield return .25;Require(Seasons.Farm!=null&&Seasons.Farm.Active,"farming not active after the restart");}
}
