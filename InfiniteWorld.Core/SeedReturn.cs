using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>What the configuration of the game says about one growing block.</summary>
 public sealed class PlantStage
 {
  public readonly string Name,Next,Drop,Tag;public readonly bool Harvest,Placeable;
  /// <summary>drop: item of the event Destroy. harvest: has products of its own. placeable: players can have it as an item. tag: property IWE_Seed.</summary>
  public PlantStage(string name,string next,string drop,bool harvest,bool placeable,string tag=null){Name=name;Next=next;Drop=drop;Harvest=harvest;Placeable=placeable;Tag=tag;}
 }
 /// <summary>
 /// Which seed a growing plant goes back to when a player destroys it: the first stage of its own chain, so the block that was planted. No list of names.
 /// Left to the game: ripe plants and everything else with a harvest, wild plants, and blocks that give no seed anyway.
 /// </summary>
 public static class SeedReturn
 {
  /// <summary>Stage to seed. IWE_Seed on a stage counts for it and all later ones: the name of another seed, or "none".</summary>
  public static Dictionary<string,string> Map(IEnumerable<PlantStage> stages)
  {
   var all=new Dictionary<string,PlantStage>(StringComparer.Ordinal);foreach(var s in stages)if(!string.IsNullOrEmpty(s.Name)&&!string.IsNullOrEmpty(s.Next)&&s.Next!="air")all[s.Name]=s;
   var later=new HashSet<string>(all.Values.Where(s=>s.Next!=s.Name).Select(s=>s.Next),StringComparer.Ordinal);var map=new Dictionary<string,string>(StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);
   foreach(var root in all.Values.Where(s=>!later.Contains(s.Name)).OrderByDescending(s=>s.Placeable).ThenBy(s=>s.Name,StringComparer.Ordinal))
   {
    string tag=null;var s=root;
    while(s!=null&&seen.Add(s.Name))
    {
     if(!string.IsNullOrEmpty(s.Tag))tag=s.Tag;string seed=null;
     if(tag!=null)seed=tag=="none"?null:tag;else if(!s.Harvest&&!string.IsNullOrEmpty(s.Drop)&&(root.Placeable||root.Drop==root.Name))seed=root.Name;
     if(seed!=null)map[s.Name]=seed;PlantStage next;s=all.TryGetValue(s.Next,out next)?next:null;
    }
   }
   return map;
  }
 }
}
