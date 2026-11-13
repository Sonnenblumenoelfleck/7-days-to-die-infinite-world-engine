using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Generation
{
 public static partial class VanillaPrefabCatalog
 {
  // Canonical rendezvous selection: no file-system order or mutable RNG state.
  public static VanillaPrefabDescriptor Choose(SettlementLot lot,long seed)
  {
   lock(lot){if(lot.SelectionReady&&lot.SelectionSeed==seed)return lot.Selection;double best=double.MaxValue;VanillaPrefabDescriptor selected=null;
    foreach(var p in Entries){if(!SupportsStandalonePlacement(p))continue;int rotation=(lot.Rotation+2-p.North)&3;if(p.Rotation!=rotation||p.Width>lot.Width||p.Depth>lot.Depth||lot.GroundY+p.YOffset+1<3||lot.GroundY+p.YOffset+1+p.Height>254)continue;
     int maxHeight=lot.Rural?30:lot.Kind==SettlementKind.Hamlet?25:lot.Kind==SettlementKind.Village?32:lot.Kind==SettlementKind.SmallTown?48:lot.Kind==SettlementKind.MediumTown?76:110;if(p.Height>maxHeight||lot.Kind<=SettlementKind.SmallTown&&p.Category=="Downtown")continue;
     string biome=lot.Biome==AdvancedBiome.Forest?"pine_forest":lot.Biome==AdvancedBiome.Snow?"snow":lot.Biome==AdvancedBiome.Desert?"desert":lot.Biome==AdvancedBiome.Burnt?"burnt_forest":"wasteland";
     if(!string.IsNullOrWhiteSpace(p.Biomes)&&!p.Biomes.Split(',').Select(v=>v.Trim()).Contains(biome))continue;
     if(!string.IsNullOrWhiteSpace(p.Townships)){var allowed=p.Townships.ToLowerInvariant().Split(',').Select(v=>v.Trim());string town=lot.Rural?"wilderness":lot.Kind<=SettlementKind.Village?"rural":lot.Kind==SettlementKind.SmallTown?"town":"city";if(!allowed.Contains(town)&&!allowed.Contains("any")&&!(lot.Rural&&allowed.Contains("rural")))continue;}
     if(lot.Rural&&!(p.Category=="Farm"||p.Category=="Cabin"||p.Category=="Wilderness"||p.Category=="Residential"||p.Category=="Industrial"||p.Category=="Commercial"))continue;
     if(lot.Rural&&(p.Height>30||p.Tier>4||p.Width>96||p.Depth>96||p.Category=="Residential"&&!p.Name.Contains("rural")&&!p.Tags.Contains("countryresidential")))continue;
     if(lot.Rural&&lot.PreferredCategory=="Cabin"&&p.Category!="Cabin"||lot.Rural&&lot.PreferredCategory=="Barn"&&!p.Name.StartsWith("barn")||lot.Rural&&lot.PreferredCategory=="Farmhouse"&&!p.Name.StartsWith("farm"))continue;double weight=Weight(lot,p.Category)*(p.Category=="Farm"?lot.FarmFrequency/100.0:1);if(weight<=0)continue;if(lot.Rural&&lot.PreferredCategory=="Farmhouse")weight=p.Name.StartsWith("house")||p.Name.StartsWith("farm")?16:.1;if(lot.Rural&&lot.PreferredCategory=="Barn")weight=p.Name.StartsWith("barn")?20:.1;if(weight<=0)continue;weight/=1+Math.Abs(p.Tier-(int)lot.Kind)*.35;
     if(lot.UsedNames!=null&&lot.UsedNames.Contains(p.Name))weight*=.015;
     ulong hash=AdvancedWorldGenerator.Hash(lot.X,lot.Z,seed,Stable(p.Name));double u=((hash>>11)+1.0)/9007199254740993.0;double score=-Math.Log(u)/weight;if(score<best||(score==best&&string.CompareOrdinal(p.Name,selected.Name)<0)){best=score;selected=p;}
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
