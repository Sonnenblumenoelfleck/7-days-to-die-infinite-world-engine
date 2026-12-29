using System;using System.Collections;using System.Collections.Generic;using System.IO;using System.Linq;using InfiniteWorld.Core;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static readonly Dictionary<ClassicSlot,EquipmentSlots> classicPlaces=new Dictionary<ClassicSlot,EquipmentSlots>{{ClassicSlot.Head,EquipmentSlots.Head},{ClassicSlot.Chest,EquipmentSlots.Chest},{ClassicSlot.Hands,EquipmentSlots.Hands},{ClassicSlot.Feet,EquipmentSlots.Feet},{ClassicSlot.Eyes,EquipmentSlots.ClothingHead},{ClassicSlot.Shirt,EquipmentSlots.ClothingChest},{ClassicSlot.Overcoat,EquipmentSlots.ClothingHands},{ClassicSlot.Legs,EquipmentSlots.ClothingFeet}};
 private static float Value(PassiveEffects e,EntityAlive body,string tags=null){return EffectManager.GetValue(e,null,0,body,null,tags==null?default(FastTags<TagGroup.Global>):FastTags<TagGroup.Global>.Parse(tags));}
 private static ItemValue Make(string name,int quality){return new ItemValue(ItemClass.GetItem(name,false).type,quality,quality,false,null,1);}
 /// <summary>
 /// Equipment in the classes of the running game: does a piece protect in its place, is it stored and read again. The wearer is an entity of the
 /// server, not a player. How it looks and how the window behaves can only be seen with a client.
 /// </summary>
 private IEnumerator Equipment()
 {
  bool classic=ItemClass.GetItemClass("iweClassicIronChest",false)!=null;data["classicModule"]=classic;yield return Go(8,8,2);var body=(EntityAlive)Spawn("zombieBoe",8.5f,ChunkOf(8,8).GetTerrainHeight(8,8)+1.2f,8.5f);
  try
  {
   var worn=body.equipment;Require(worn!=null&&worn.GetSlotCount()==(int)EquipmentSlots.Count,"equipment places: "+(worn==null?-1:worn.GetSlotCount()));float bare=worn.GetTotalPhysicalArmorRating(null,null);
   // The game itself: an outfit of today, in every world.
   worn.SetSlotItem((int)EquipmentSlots.Chest,Make("armorNomadOutfit",6));float today=worn.GetTotalPhysicalArmorRating(null,null)-bare;Require(today>18&&today<24,"outfit of the game protects by "+today);worn.SetSlotItem((int)EquipmentSlots.Chest,ItemValue.None);data["gameOutfit"]=Math.Round(today,1);
   var pool=LootContainer.lootGroups["groupAllArmor"].items.Select(i=>i.item==null?null:ItemClass.GetForId(i.item.itemValue.type).GetItemName()).Where(n=>n!=null).ToArray();data["lootPool"]=pool.Length;bool pooled=pool.Any(n=>n.StartsWith("iweClassic"));Require(pooled==classic&&(!classic||pool.All(n=>n.StartsWith("iweClassic"))),"loot pool belongs to the other system");
   Require(CraftingManager.GetRecipe("armorPrimitiveOutfit")!=null,"the first challenge could not be done");Require((CraftingManager.GetRecipe("armorNomadOutfit")!=null)!=classic,"recipe of the other system");
   if(classic)Classic(body,worn,bare);
  }
  finally{World.RemoveEntity(body.entityId,EnumRemoveEntityReason.Despawned);}
 }
 private static string Mods(ItemValue v){return string.Join(",",Enumerable.Range(0,v.ModificationCount).Select(n=>{var m=v.GetModification(n);return m==null||m.IsEmpty()?"-":m.type.ToString();}).ToArray());}
 private void Classic(EntityAlive body,global::Equipment worn,float bare)
 {
  foreach(var i in ClassicCatalogue.Items.Values)
  {
   var c=ItemClass.GetItemClass(i.Id,false)as ItemClassArmor;Require(c!=null,"not loaded: "+i.Id);Require(c.EquipSlot==classicPlaces[i.Slot],i.Id+" belongs to "+c.EquipSlot);Require(Localization.Exists(i.Id,false),"no name: "+i.Id);
   Require((CraftingManager.GetRecipe(i.Id)!=null)==(i.Recipe.Count>0),"recipe: "+i.Id);
   if(i.Set==null)continue;foreach(int q in new[]{1,6})Require(Make(i.Id,q).MaxUseTimes==i.At(q).Durability,i.Id+" lasts "+Make(i.Id,q).MaxUseTimes+", planned "+i.At(q).Durability);
  }
  string result="";foreach(string set in new[]{"Padded","Leather","Military","Scrap","Iron","Steel"})
  {
   var pieces=ClassicCatalogue.Items.Values.Where(i=>i.Set==set).ToArray();double planned=0;foreach(var i in pieces){planned+=i.At(6).Armor;worn.SetSlotItem((int)classicPlaces[i.Slot],Make(i.Id,6));}
   float all=worn.GetTotalPhysicalArmorRating(null,null)-bare;Require(Math.Abs(all-planned)<.6,set+" protects by "+all+", planned "+planned);Require(worn.GetArmor().Count==5,"pieces that protect: "+worn.GetArmor().Count);
   // The leg piece sits in a clothing place and must count all the same.
   var legs=pieces.First(i=>i.Slot==ClassicSlot.Legs);worn.SetSlotItem((int)classicPlaces[ClassicSlot.Legs],ItemValue.None);float less=all-(worn.GetTotalPhysicalArmorRating(null,null)-bare);Require(Math.Abs(less-legs.At(6).Armor)<.2,set+" legs protect by "+less);result+=set+"="+all.ToString("F1")+" ";
   int armor=0,health=100;worn.CalcDamage(ref health,ref armor,FastTags<TagGroup.Global>.Parse("piercing"),null,null);Require(health<100,"damage is not reduced");
   foreach(var i in pieces)worn.SetSlotItem((int)classicPlaces[i.Slot],ItemValue.None);Require(Math.Abs(worn.GetTotalPhysicalArmorRating(null,null)-bare)<.01f,"protection remains without equipment");
  }
  data["protectionByFullSet"]=result.Trim();
  // Clothing together with armour, warmth, and the way into a file and back with quality, wear and modification.
  float cold=Value(PassiveEffects.HypothermalResist,body);worn.SetSlotItem((int)EquipmentSlots.ClothingHands,Make("iweClassicPufferCoat",6));float warm=Value(PassiveEffects.HypothermalResist,body)-cold;Require(Math.Abs(warm-26.5)<.2,"coat warms by "+warm);data["coatWarmth"]=Math.Round(warm,1);
  Require(ItemClass.GetItemClass("iweClassicPufferCoat",false).WaterProof==.45f,"coat is not waterproof");
  var chest=Make("iweClassicSteelChest",5);chest.UseTimes=77;var mod=ItemClass.GetItem("modArmorPlatingBasic",false);Require(!mod.IsEmpty()&&chest.ModificationCount>0,"no place for a modification");chest.SetModification(0,mod.Clone());data["modificationPlaces"]=chest.ModificationCount;worn.SetSlotItem((int)EquipmentSlots.Chest,chest);
  var stream=new MemoryStream();using(var w=MemoryPools.poolBinaryWriter.AllocSync(false)){w.SetBaseStream(stream);worn.Write(w,StreamModeWrite.Persistency);}stream.Position=0;global::Equipment back;using(var r=MemoryPools.poolBinaryReader.AllocSync(false)){r.SetBaseStream(stream);back=global::Equipment.Read(r,StreamModeRead.Persistency);}
  for(int s=0;s<worn.GetSlotCount();s++){var a=worn.GetSlotItem(s);var b=back.GetSlotItem(s);Require((a==null||a.IsEmpty())==(b==null||b.IsEmpty())&&(a==null||a.IsEmpty()||a.type==b.type&&a.Quality==b.Quality&&a.UseTimes==b.UseTimes&&Mods(a)==Mods(b)),"place "+s+" differs after saving");}
  data["storedBytes"]=(int)stream.Length;
 }
}
