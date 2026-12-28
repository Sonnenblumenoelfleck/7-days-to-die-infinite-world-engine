using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;using System.Xml;using InfiniteWorld.Core;
/// <summary>
/// ClassicEquipmentMod GAME_FOLDER NEW_MOD_FOLDER: writes classic-equipment-v1 as a mod of settings only, checked against the installed game.
/// The mod belongs into the server of one world. The game sends its settings to the players; the files of the installation are never changed.
/// Every name it refers to must exist in that installation, otherwise nothing is written.
/// </summary>
static class ClassicEquipmentMod
{
 // Places of the game for the places of the classic system. The badges and the backpack keep theirs.
 private static readonly Dictionary<ClassicSlot,string> Places=new Dictionary<ClassicSlot,string>{{ClassicSlot.Head,"Head"},{ClassicSlot.Chest,"Chest"},{ClassicSlot.Hands,"Hands"},{ClassicSlot.Feet,"Feet"},{ClassicSlot.Eyes,"ClothingHead"},{ClassicSlot.Shirt,"ClothingChest"},{ClassicSlot.Overcoat,"ClothingHands"},{ClassicSlot.Legs,"ClothingFeet"}};
 // militaryArmorParts, steelArmorParts and militaryFiber no longer exist. The armour kit and leather of the game take their place.
 private static readonly Dictionary<string,string> Materials=new Dictionary<string,string>{{"clothFragment","resourceCloth"},{"ductTape","resourceDuctTape"},{"leather","resourceLeather"},{"sewingKit","resourceSewingKit"},{"militaryArmorParts","resourceArmorCraftingKit"},{"steelArmorParts","resourceArmorCraftingKit"},{"militaryFiber","resourceLeather"},{"scrapPolymers","resourceScrapPolymers"},{"iron","resourceScrapIron"},{"forgedIron","resourceForgedIron"},{"forgedSteel","resourceForgedSteel"},{"repairKit","resourceRepairKit"}};
 // Pictures and worn models are references to files that every installation already has. Without a fitting model a piece is not visible on the body.
 private static readonly Dictionary<string,string> Look=new Dictionary<string,string>{{"Padded","Primitive"},{"Leather","Biker"},{"Military","Commando"},{"Scrap","Scavenger"},{"Iron","Raider"},{"Steel","Nomad"}};
 private static string F(double v){return Math.Round(v,4).ToString("0.####",CultureInfo.InvariantCulture);}
 private static XmlDocument Load(string game,string file){var d=new XmlDocument();d.PreserveWhitespace=false;d.Load(Path.Combine(game,"Data/Config",file));return d;}
 private static XmlElement Item(XmlDocument items,string name){var e=items.SelectSingleNode("/items/item[@name='"+name+"']")as XmlElement;if(e==null)throw new InvalidDataException("The installed game has no item "+name);return e;}
 private static string Tier(double low,double high){return "value=\""+F(low)+","+F(high)+"\" tier=\"1,6\"";}
 private static string Critical;
 private static string ItemXml(ClassicItem i,XmlDocument items)
 {
  var a=i.At(1);var b=i.At(6);string part=i.Slot==ClassicSlot.Head?"Helmet":i.Slot==ClassicSlot.Chest?"Outfit":i.Slot==ClassicSlot.Hands?"Gloves":"Boots",weight=i.Weight==ClassicWeight.Heavy?"heavy":"light";var x=new StringBuilder();
  Action<string,string> p=(n,v)=>x.Append("  <property name=\"").Append(n).Append("\" value=\"").Append(v).Append("\"/>\n");Action<string,string,string,string> effect=(n,op,v,tags)=>x.Append("   <passive_effect name=\"").Append(n).Append("\" operation=\"").Append(op).Append("\" ").Append(v).Append(tags==null?"":" tags=\""+tags+"\"").Append("/>\n");
  x.Append(" <item name=\"").Append(i.Id).Append("\">\n");
  if(i.Set!=null)
  {
   string like="armor"+Look[i.Set]+part;Item(items,like);p("Extends","armorPrimitiveMaster");p("CustomIcon",like);p("DescriptionKey",i.Id+"Desc");p("DisplayType",weight=="heavy"?"armorHeavy":"armorLight");
   string body=i.Slot==ClassicSlot.Head?"head":i.Slot==ClassicSlot.Chest?"upperbody,chest":i.Slot==ClassicSlot.Hands?"hands":i.Slot==ClassicSlot.Legs?"legs":"feet",place=i.Slot==ClassicSlot.Head?"armorHead":i.Slot==ClassicSlot.Chest?"armorChest":i.Slot==ClassicSlot.Hands?"armorHands":i.Slot==ClassicSlot.Legs?"armorLegs":"armorFeet";
   p("Tags",body+",armor,"+place+","+weight+"Armor,"+weight+"ArmorDeg"+(weight=="heavy"?",armorHeavySkill":""));p("EquipSlot",Places[i.Slot]);p("ArmorGroup","iweClassic"+i.Set);p("UnlockedBy","");p("SellableToTrader","true");p("EconomicValue",F(200+60*b.Armor));p("RepairTools",Materials[i.RepairedWith]);
   x.Append("  <effect_group name=\"").Append(i.Id).Append("\">\n");effect("ModSlots","base_set","value=\"1,1,2,2,3,4\" tier=\"1,2,3,4,5,6\"",null);effect("PhysicalDamageResist","base_add",Tier(a.Armor,b.Armor),null);effect("ElementalDamageResist","base_add",Tier(a.Armor/2,b.Armor/2),"heat,electrical");
   effect("BuffResistance","base_add",Tier(a.Critical/100,b.Critical/100),Critical);effect("DegradationMax","base_set",Tier(a.Durability,b.Durability),null);effect("DegradationPerUse","base_set","value=\"1\"",weight+"ArmorDeg");
   if(a.Mobility!=0)effect("Mobility","perc_add","value=\""+F(a.Mobility/100)+"\"",null);if(a.Stamina!=0){effect("StaminaChangeOT","perc_add","value=\""+F(a.Stamina/200)+"\"","walking");effect("StaminaChangeOT","perc_add","value=\""+F(a.Stamina/100)+"\"","running");}if(a.Noise!=0)effect("NoiseMultiplier","perc_add","value=\""+F(a.Noise/100)+"\"",null);
   x.Append("  </effect_group>\n");var worn=Item(items,like).SelectSingleNode("property[@class='SDCS']");if(worn!=null&&i.Slot!=ClassicSlot.Legs)x.Append("  ").Append(worn.OuterXml).Append('\n');
  }
  else
  {
   string like=i.Slot==ClassicSlot.Head||i.Slot==ClassicSlot.Eyes?"clothingHeadT1":"clothingOutfitT1";Item(items,like);p("Extends","clothingMaster");p("CustomIcon",like);p("DescriptionKey",i.Id+"Desc");p("EquipSlot",Places[i.Slot]);p("Tags","iweClassicClothing");if(b.Waterproof>0)p("Waterproof",F(b.Waterproof));
   x.Append("  <effect_group name=\"").Append(i.Id).Append("\">\n");if(b.Cold>0)effect("HypothermalResist","base_add",Tier(a.Cold,b.Cold),null);if(b.Heat>0)effect("HyperthermalResist","base_add",Tier(a.Heat,b.Heat),null);x.Append("  </effect_group>\n");
  }
  return x.Append(" </item>\n").ToString();
 }
 /// <summary>Amounts by quality, in the same form as the recipes of the game: the amount for quality 1, then what each higher quality adds to it.</summary>
 private static string RecipeXml(ClassicItem i,XmlDocument items)
 {
  var need=new Dictionary<string,int[]>();foreach(var r in i.Recipe){string m=Materials[r.Key];Item(items,m);int[] sum;if(!need.TryGetValue(m,out sum))need[m]=sum=new int[6];for(int q=1;q<=6;q++)sum[q-1]+=i.Needs(r.Key,q);}
  var x=new StringBuilder(" <recipe name=\""+i.Id+"\" count=\"1\""+(i.Set=="Padded"?"":" craft_area=\"workbench\"")+">\n");foreach(var n in need)x.Append("  <ingredient name=\"").Append(n.Key).Append("\" count=\"").Append(n.Value[0]).Append("\"/>\n");
  x.Append("  <effect_group>\n");foreach(var n in need)if(n.Value[5]!=n.Value[0])x.Append("   <passive_effect name=\"CraftingIngredientCount\" level=\"2,3,4,5,6\" operation=\"base_add\" value=\"").Append(string.Join(",",n.Value.Skip(1).Select(v=>(v-n.Value[0]).ToString()).ToArray())).Append("\" tags=\"").Append(n.Key).Append("\"/>\n");return x.Append("  </effect_group>\n </recipe>\n").ToString();
 }
 private static readonly Dictionary<string,string[]> Words=new Dictionary<string,string[]>{{"Padded",new[]{"Padded","Gepolstert"}},{"Leather",new[]{"Leather","Leder"}},{"Military",new[]{"Military","Militär"}},{"Scrap",new[]{"Scrap","Schrott"}},{"Iron",new[]{"Iron","Eisen"}},{"Steel",new[]{"Steel","Stahl"}},{"Helmet",new[]{"Helmet","Helm"}},{"Chest",new[]{"Chest Armor","Brustpanzer"}},{"Gloves",new[]{"Gloves","Handschuhe"}},{"Legs",new[]{"Leg Armor","Beinschutz"}},{"Boots",new[]{"Boots","Stiefel"}},
  {"PufferCoat",new[]{"Puffer Coat","Daunenmantel"}},{"LeatherDuster",new[]{"Leather Duster","Ledermantel"}},{"CowboyHat",new[]{"Cowboy Hat","Cowboyhut"}},{"FootballHelmet",new[]{"Football Helmet","Footballhelm"}},{"SkiGoggles",new[]{"Ski Goggles","Skibrille"}},{"AviatorGoggles",new[]{"Aviator Goggles","Fliegerbrille"}},{"PlantFiberShirt",new[]{"Plant Fiber Shirt","Pflanzenfaserhemd"}}};
 private static string Name(ClassicItem i,int language){string n=i.Id.Substring("iweClassic".Length);return i.Set==null?Words[n][language]:Words[i.Set][language]+(language==0?" ":"-")+Words[n.Substring(i.Set.Length)][language];}
 private static int Main(string[] args)
 {
  if(args.Length!=2){Console.Error.WriteLine("ClassicEquipmentMod GAME_FOLDER NEW_MOD_FOLDER");return 2;}string game=args[0],target=args[1];
  try
  {
   if(Directory.Exists(target)||File.Exists(target))throw new IOException("The target exists: "+target);var items=Load(game,"items.xml");Critical=((XmlElement)Item(items,"armorCommandoOutfit").SelectSingleNode("effect_group/passive_effect[@name='BuffResistance']")).GetAttribute("tags");
   var all=ClassicCatalogue.Items.Values.OrderBy(i=>i.Id,StringComparer.Ordinal).ToArray();foreach(var i in all)if(items.SelectSingleNode("/items/item[@name='"+i.Id+"']")!=null)throw new InvalidDataException("The installed game already has "+i.Id);
   var loot=Load(game,"loot.xml").SelectNodes("/lootcontainers/lootgroup[@name='groupAllArmor']/item");if(loot.Count==0)throw new InvalidDataException("Loot group groupAllArmor is missing");
   var outfits=items.SelectNodes("/items/item[starts-with(@name,'armor')][property[@name='EquipSlot' and (@value='Head' or @value='Chest' or @value='Hands' or @value='Feet')]]").Cast<XmlElement>().Select(e=>e.GetAttribute("name")).ToArray();var recipes=Load(game,"recipes.xml").SelectNodes("/recipes/recipe").Cast<XmlElement>().Select(e=>e.GetAttribute("name")).Where(n=>outfits.Contains(n)&&!n.StartsWith("armorPrimitive")).Distinct().ToArray();
   // Trader groups that sell outfits, whatever their names are. Heavy pieces go where the game sells heavy outfits.
   var sale=Load(game,"traders.xml").SelectNodes("//trader_item_group[@name]").Cast<XmlElement>().Select(g=>new{Name=g.GetAttribute("name"),Sold=g.SelectNodes("item").Cast<XmlElement>().Select(e=>e.GetAttribute("name")).Where(n=>outfits.Contains(n)).ToArray()}).Where(g=>g.Sold.Length>0).ToArray();
   var heavyPlace=sale.FirstOrDefault(g=>g.Sold.Contains("armorNomadOutfit"));var lightPlace=sale.FirstOrDefault(g=>g.Sold.Contains("armorLumberjackOutfit"));if(heavyPlace==null||lightPlace==null)throw new InvalidDataException("Trader groups of the outfits not found");
   string temporary=target+".new-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(Path.Combine(temporary,"Config"));Action<string,string> write=(name,text)=>File.WriteAllText(Path.Combine(temporary,name),text,new UTF8Encoding(false));
   write("ModInfo.xml","<xml>\n <Name value=\""+WorldEquipment.Module+"\"/>\n <DisplayName value=\"IWE classic equipment\"/>\n <Description value=\"Settings only. For one world that was created with classic equipment.\"/>\n <Author value=\"IWE\"/>\n <Version value=\"1.0.0\"/>\n</xml>\n");
   write("Config/items.xml","<iwe>\n<append xpath=\"/items\">\n"+string.Concat(all.Select(i=>ItemXml(i,items)).ToArray())+"</append>\n</iwe>\n");
   // The outfits stay known to the game, so that nothing that refers to them breaks. They are only no longer made, found or sold in this world.
   // The primitive outfit can still be made: the first challenges of the game ask for it.
   write("Config/recipes.xml","<iwe>\n"+string.Concat(recipes.Select(n=>"<remove xpath=\"/recipes/recipe[@name='"+n+"']\"/>\n").ToArray())+"<append xpath=\"/recipes\">\n"+string.Concat(all.Where(i=>i.Recipe.Count>0).Select(i=>RecipeXml(i,items)).ToArray())+"</append>\n</iwe>\n");
   string found=string.Concat(all.Select(i=>" <item name=\""+i.Id+"\"/>\n").ToArray());Func<bool,string> sold=heavy=>string.Concat(all.Where(i=>i.Weight==ClassicWeight.Heavy==heavy).Select(i=>" <item name=\""+i.Id+"\" quality=\"1,6\"/>\n").ToArray());
   write("Config/loot.xml","<iwe>\n<remove xpath=\"/lootcontainers/lootgroup[@name='groupAllArmor']/item\"/>\n<append xpath=\"/lootcontainers/lootgroup[@name='groupAllArmor']\">\n"+found+"</append>\n</iwe>\n");
   write("Config/traders.xml","<iwe>\n"+string.Concat(sale.SelectMany(g=>g.Sold.Select(n=>"<remove xpath=\"//trader_item_group[@name='"+g.Name+"']/item[@name='"+n+"']\"/>\n")).ToArray())+"<append xpath=\"//trader_item_group[@name='"+lightPlace.Name+"']\">\n"+sold(false)+"</append>\n<append xpath=\"//trader_item_group[@name='"+heavyPlace.Name+"']\">\n"+sold(true)+"</append>\n</iwe>\n");
   write("Config/Localization.csv","Key,File,Type,english,german\n"+string.Concat(all.Select(i=>i.Id+",items,Armor,"+Name(i,0)+","+Name(i,1)+"\n"+i.Id+"Desc,items,Armor,Classic equipment by IWE.,Klassische Ausrüstung von IWE.\n").ToArray()));
   foreach(string f in Directory.GetFiles(Path.Combine(temporary,"Config"),"*.xml"))new XmlDocument().Load(f);write(WorldEquipment.SealFile,WorldEquipment.Seal(temporary));Directory.Move(temporary,target);Console.WriteLine("items="+all.Length+" recipes="+all.Count(i=>i.Recipe.Count>0)+" removedRecipes="+recipes.Length+" lootEntries="+loot.Count+" traderGroups="+string.Join(",",sale.Select(g=>g.Name+":"+g.Sold.Length).ToArray()));return 0;
  }
  catch(Exception e)when(e is IOException||e is InvalidDataException||e is XmlException||e is KeyNotFoundException||e is UnauthorizedAccessException){Console.Error.WriteLine("Not written: "+e.Message);return 1;}
 }
}
