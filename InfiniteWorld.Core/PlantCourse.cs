using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>One growing block as the configuration of the game has it. Ticks: its time until the next stage. Placeable: players can have it as an item.</summary>
 public struct CourseStage{public int Block,Next;public double Ticks;public bool Placeable;}
 /// <summary>
 /// Place of one stage between seed and ripe plant. The way starts at a block that players can plant and ends at the first block that does not grow any
 /// more; each stage counts by the time the game gives it. Wild plants are not part of any course.
 /// </summary>
 public sealed class PlantCourse
 {
  /// <summary>The seed, and the share of the way before and within this stage, 0 to 1.</summary>
  public int Seed;public double Before,Share;public bool Ripe{get{return Share<=0;}}
  /// <summary>Progress from the seed to the ripe plant. stage: progress within the stage. Below 1 until the plant is ripe.</summary>
  public double Total(double stage){return Ripe?1:Math.Min(Before+Share*Math.Max(0,Math.Min(1,stage)),.999999);}
  /// <summary>Whole percent, rounded down: 100 is ripe and nothing else.</summary>
  public static int Percent(double total){return total>=1?100:Math.Max(0,Math.Min(99,(int)Math.Floor(total*100+1e-6)));}
  public static Dictionary<int,PlantCourse> Map(IEnumerable<CourseStage> stages)
  {
   var all=new Dictionary<int,CourseStage>();foreach(var s in stages)if(s.Ticks>0&&s.Next!=0&&s.Next!=s.Block)all[s.Block]=s;var later=new HashSet<int>(all.Values.Select(s=>s.Next));var map=new Dictionary<int,PlantCourse>();
   foreach(var root in all.Values.Where(s=>s.Placeable&&!later.Contains(s.Block)).OrderBy(s=>s.Block))
   {
    var way=new List<CourseStage>();var seen=new HashSet<int>();var at=root;bool ends=false;while(seen.Add(at.Block)){way.Add(at);if(!all.ContainsKey(at.Next)){ends=true;break;}at=all[at.Next];}if(!ends)continue;
    double sum=way.Sum(s=>s.Ticks),before=0;foreach(var s in way){if(!map.ContainsKey(s.Block))map[s.Block]=new PlantCourse{Seed=root.Block,Before=before/sum,Share=s.Ticks/sum};before+=s.Ticks;}int ripe=way[way.Count-1].Next;if(!map.ContainsKey(ripe))map[ripe]=new PlantCourse{Seed=root.Block,Before=1};
   }
   return map;
  }
 }
 /// <summary>What this player wants to see about plants. Display only; stored on the client.</summary>
 public sealed class FarmViewSettings
 {
  /// <summary>Hint: the long diagnosis of Ctrl+F7. Progress: the short lines about a planted plant, off unless switched on.</summary>
  public bool Hint=true,Progress;
  public static FarmViewSettings Parse(string text){var s=new FarmViewSettings();foreach(string line in (text??"").Split('\n')){string l=line.Trim();if(l=="farmHint=0")s.Hint=false;else if(l=="farmHint=1")s.Hint=true;else if(l=="plantProgress=1")s.Progress=true;else if(l=="plantProgress=0")s.Progress=false;}return s;}
  public string Text(){return "farmHint="+(Hint?1:0)+"\nplantProgress="+(Progress?1:0)+"\n";}
 }
}
