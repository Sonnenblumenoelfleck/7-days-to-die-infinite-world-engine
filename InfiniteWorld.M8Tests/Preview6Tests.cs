using System;using System.IO;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class Preview6Tests
{
 static int checks;static void Check(bool value,string reason){checks++;if(!value)throw new Exception("PP6: "+reason);}
 public static int Run(){
  var names=VanillaPrefabCatalog.Entries.GroupBy(p=>p.Name).ToArray();Check(names.Length>=500,"complete audited catalog coverage");Check(names.Select(g=>g.Key).SequenceEqual(names.Select(g=>g.Key).OrderBy(n=>n,StringComparer.Ordinal)),"canonical names");foreach(var group in names){Check(group.Count()==4&&group.Select(p=>p.Rotation).Distinct().Count()==4,"four audited native variants");Check(group.All(p=>p.Width>=8&&p.Depth>=8&&p.YOffset>=-16&&p.YOffset<=0&&p.Height<=110),"standalone physical restrictions");Check(!group.Key.StartsWith("trader_"),"traders require special placement");}
  foreach(bool removed in new[]{false,true}){var frame=new PoiMetadataFrame{Id="stable:-9000000000",Revision=123,RegistryVersion=45,Removed=removed,Prefab="cabin_01",Tags="wilderness",QuestTags="",X=-9000000000L,Z=9000000000L,Y=60,Width=20,Depth=30,Height=20,Tier=1,Rotation=3};using(var stream=new MemoryStream()){frame.Write(new BinaryWriter(stream));stream.Position=0;var copy=PoiMetadataFrame.Read(new BinaryReader(stream));Check(copy.Id==frame.Id&&copy.Revision==123&&copy.RegistryVersion==45&&copy.Removed==removed,"incremental wire version");if(!removed){Check(copy.X==frame.X&&copy.Z==frame.Z,"Int64 serialization");Check(copy.ContentKey==frame.ContentKey,"correction signature");copy.Tier++;Check(copy.ContentKey!=frame.ContentKey,"same-ID metadata correction");}}}
  var source=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141)),true,100);var kinds=new System.Collections.Generic.HashSet<SettlementKind>();var zones=new System.Collections.Generic.HashSet<SettlementZone>();int occupied=0;
  for(int z=-3;z<=3;z++)for(int x=-3;x<=3;x++){var city=source.Settlements.Plan(x,z);if(!city.Accepted)continue;kinds.Add(city.Kind);foreach(var lot in city.Lots.Where(l=>l.Occupied)){var p=VanillaPrefabCatalog.Choose(lot,414141);zones.Add(lot.Zone);occupied++;Check(p.Width<=lot.Width&&p.Depth<=lot.Depth,"actual rotated footprint fits");Check(p==VanillaPrefabCatalog.Choose(lot,414141),"stable lot selection");if(city.Kind<=SettlementKind.Village)Check(p.Height<=32&&p.Category!="Downtown","no village skyscrapers");}}
  Check(kinds.Count==5&&zones.Contains(SettlementZone.MixedUse)&&zones.Contains(SettlementZone.Industrial)&&occupied>100,"size hierarchy and mixed zones");
  // Since PP15 a rural building needs the audited road exit of its prefab ("rural-access-v3-native-road-exits"). Seed 414141 without world
  // options has none left in this area, in the release too. Real worlds always carry options, so they are checked; seed 7 covers the old profile.
  int rural=0,connected=0,isolated=0;foreach(bool real in new[]{true,false})
  {
   long seed=real?414141:7;var sparse=new AdvancedWorldGenerator(new CoherentTerrainProvider(real?new CoherentProfile(seed,-512,-512,512,512,"balanced-v2",24,new WorldgenOptions("")):new CoherentProfile(seed)),true,100,new RegionalWorldSettings("20,30,25,20,5",100,30,75,0));int found=0;
   for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++)foreach(var p in sparse.RuralPois.Plan(x,z))
   {
    rural++;found++;Check(p.Grade<=.10&&p.Earthwork<=12,"bounded rural construction");var prefab=VanillaPrefabCatalog.Choose(p.Lot,seed);Check(prefab.Height<=30,"rural height restriction");
    if(!p.HasAccess){isolated++;Check(PrefabAccess.AllowsIsolated(prefab),"only suitable buildings stand without a road");continue;}
    connected++;Check(!p.RoadId.EndsWith(":N")||sparse.RegionalRoads.HasNorthEdge(x,z),"rural access starts on enabled graph edge");var sampled=sparse.RuralPois.Sample(p.JunctionX,p.JunctionZ);Check(sampled.Road,"dirt junction exists in sampler");
   }
   Check(found>0,"rural candidates exist, seed "+seed);
  }
  Check(connected>0&&isolated>0,"connected and remote rural places");Console.WriteLine("PASS PP6 catalog/delta/zoning/rural: "+checks+" checks; nativeUiTested=false");return checks;
 }
}
