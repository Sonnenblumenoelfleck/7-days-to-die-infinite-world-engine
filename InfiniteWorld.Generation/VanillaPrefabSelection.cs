using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Generation
{
 public static partial class VanillaPrefabCatalog
 {
  // Everything about an entry that does not depend on the lot, parsed once.
  // The lists are indexed by the lot rotation the entry faces.
  private sealed class Candidate{public VanillaPrefabDescriptor Prefab;public int Biomes,Stable;public bool Wilderness,Rural,Town,City,RuralCategory;}
  private static readonly string[] biomeNames={"pine_forest","snow","desert","burnt_forest","wasteland"};
  private static readonly Lazy<Candidate[][]> candidates=new Lazy<Candidate[][]>(()=>{
   var lists=new List<Candidate>[4];for(int i=0;i<4;i++)lists[i]=new List<Candidate>();
   foreach(var p in Entries){if(!SupportsStandalonePlacement(p)||p.Rotation<0||p.Rotation>3)continue;var c=new Candidate{Prefab=p,Stable=Stable(p.Name),Biomes=31};
    if(!string.IsNullOrWhiteSpace(p.Biomes)){c.Biomes=0;foreach(string name in p.Biomes.Split(',')){int at=Array.IndexOf(biomeNames,name.Trim());if(at>=0)c.Biomes|=1<<at;}}
    if(string.IsNullOrWhiteSpace(p.Townships))c.Wilderness=c.Rural=c.Town=c.City=true;else{var allowed=p.Townships.ToLowerInvariant().Split(',').Select(v=>v.Trim()).ToArray();bool any=allowed.Contains("any"),rural=allowed.Contains("rural");c.Wilderness=any||rural||allowed.Contains("wilderness");c.Rural=any||rural;c.Town=any||allowed.Contains("town");c.City=any||allowed.Contains("city");}
    c.RuralCategory=(p.Category=="Farm"||p.Category=="Cabin"||p.Category=="Wilderness"||p.Category=="Residential"||p.Category=="Industrial"||p.Category=="Commercial")&&!(p.Height>30||p.Tier>4||p.Width>96||p.Depth>96||p.Category=="Residential"&&!p.Name.Contains("rural")&&!p.Tags.Contains("countryresidential"));
    lists[(p.Rotation+p.North+2)&3].Add(c);}
   return lists.Select(l=>l.ToArray()).ToArray();});
  // Canonical rendezvous selection: no file-system order or mutable RNG state.
  public static VanillaPrefabDescriptor Choose(SettlementLot lot,long seed)
  {
   lock(lot){if(lot.SelectionReady&&lot.SelectionSeed==seed)return lot.Selection;double best=double.MaxValue;VanillaPrefabDescriptor selected=null;
    int biome=lot.Biome==AdvancedBiome.Forest?1:lot.Biome==AdvancedBiome.Snow?2:lot.Biome==AdvancedBiome.Desert?4:lot.Biome==AdvancedBiome.Burnt?8:16;
    int maxHeight=lot.Rural?30:lot.Kind==SettlementKind.Hamlet?25:lot.Kind==SettlementKind.Village?32:lot.Kind==SettlementKind.SmallTown?48:lot.Kind==SettlementKind.MediumTown?76:110;
    foreach(var shared in candidates.Value[lot.Rotation&3]){var p=shared.Prefab;if(p.Width>lot.Width||p.Depth>lot.Depth||p.Height>maxHeight||(shared.Biomes&biome)==0||lot.GroundY+p.YOffset+1<3||lot.GroundY+p.YOffset+1+p.Height>254)continue;
     if(!(lot.Rural?shared.Wilderness&&shared.RuralCategory:lot.Kind<=SettlementKind.Village?shared.Rural:lot.Kind==SettlementKind.SmallTown?shared.Town:shared.City)||lot.Kind<=SettlementKind.SmallTown&&p.Category=="Downtown")continue;
     if(lot.Rural&&lot.PreferredCategory=="Cabin"&&p.Category!="Cabin"||lot.Rural&&lot.PreferredCategory=="Barn"&&!p.Name.StartsWith("barn",StringComparison.Ordinal)||lot.Rural&&lot.PreferredCategory=="Farmhouse"&&!p.Name.StartsWith("farm",StringComparison.Ordinal))continue;double weight=Weight(lot,p.Category)*(p.Category=="Farm"?lot.FarmFrequency/100.0:1);if(weight<=0)continue;if(lot.Rural&&lot.PreferredCategory=="Farmhouse")weight=p.Name.StartsWith("house",StringComparison.Ordinal)||p.Name.StartsWith("farm",StringComparison.Ordinal)?16:.1;if(lot.Rural&&lot.PreferredCategory=="Barn")weight=p.Name.StartsWith("barn",StringComparison.Ordinal)?20:.1;if(weight<=0)continue;weight/=1+Math.Abs(p.Tier-(int)lot.Kind)*.35;
     if(lot.Fill){double fill=p.Width*(double)p.Depth/(lot.Width*(double)lot.Depth);weight*=fill*fill;}
     if(lot.UsedNames!=null&&lot.UsedNames.Contains(p.Name))weight*=.015;
     ulong hash=AdvancedWorldGenerator.Hash(lot.X,lot.Z,seed,shared.Stable);double u=((hash>>11)+1.0)/9007199254740993.0;double score=-Math.Log(u)/weight;if(score<best||(score==best&&string.CompareOrdinal(p.Name,selected.Name)<0)){best=score;selected=p;}
    }
    lot.Selection=selected;lot.SelectionSeed=seed;lot.SelectionReady=true;return selected;
   }
  }
  // Navigation-only and modular bridge tiles require their native special planner.
  // Catalog discovery is broader than eligibility for a standalone building lot.
  public static bool SupportsStandalonePlacement(VanillaPrefabDescriptor p)
  {
   var tags=(p.Tags??"").Split(',').Select(v=>v.Trim().ToLowerInvariant());
   return !tags.Any(v=>v=="navonly"||v=="hideui"||v=="rwgonly")
    &&p.Name.IndexOf("bridge",StringComparison.OrdinalIgnoreCase)<0
    &&!p.Name.StartsWith("lot_",StringComparison.OrdinalIgnoreCase);
  }
  private static int Stable(string name){unchecked{int h=17;foreach(char c in name)h=h*31+c;return h;}}
  private static double Weight(SettlementLot l,string c){if(l.Rural){if(l.PreferredCategory!=null)return c==l.PreferredCategory?16:1;return c=="Farm"||c=="Cabin"?8:2;}
   bool mixed=l.Kind<=SettlementKind.SmallTown;string zone=l.Zone.ToString();
   if(zone=="Downtown")return c=="Downtown"?12:c=="Commercial"?8:c=="Civic"?3:1;
   if(zone=="Industrial")return c=="Industrial"?15:c=="Commercial"?2:.1;
   if(zone=="Commercial")return c=="Commercial"?12:c=="Civic"?3:c=="Residential"?(mixed?4:1):1;
   if(zone=="Civic")return c=="Civic"?15:c=="Commercial"?2:1;
   if(zone=="Outskirts")return c=="Farm"?10:c=="Cabin"?6:c=="Residential"?7:1;
   if(zone=="MixedUse")return c=="Residential"?8:c=="Commercial"?7:c=="Civic"?3:c=="Industrial"?2:1;
   return c=="Residential"?12:c=="Commercial"?(mixed?4:1):c=="Cabin"?3:c=="Industrial"?.1:1;
  }
  public static string Diagnostics{get{return "Vanilla discovered="+Discovered+" standalone="+Standalone+" eligible="+(Entries.Length/4)+" coverage="+Coverage+" metadataOnly=true";}}
 }
}
