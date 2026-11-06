using System;using System.IO;using System.Linq;using System.Collections.Generic;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class Preview4Tests
{
 public static int Run()
 {
  int count=0;Action<bool,string> check=(ok,message)=>{count++;if(!ok)throw new Exception("PP4: "+message);};
  var terrain=new CoherentTerrainProvider(new CoherentProfile(414141));var planner=new IweSettlementPlanner(terrain);var plans=new List<SettlementPlan>();
  for(int z=-6;z<=6;z++)for(int x=-6;x<=6;x++){var p=planner.Plan(x,z);if(p.Accepted)plans.Add(p);check(planner.CachedPlans<=128,"bounded settlement cache");}
  check(plans.Count>0,"real terrain admits settlements");check(plans.Select(p=>p.Kind).Distinct().Count()==5,"five real settlement sizes");
  check(AdvancedWorldProfile.Fingerprint(terrain.Profile,true,100)!=AdvancedWorldProfile.Fingerprint(terrain.Profile,true,65),"explicit development density versions world fingerprint");check(AdvancedWorldProfile.CityDensity(AdvancedWorldProfile.Canonical(terrain.Profile,true,100))==100,"density survives public profile serialization");
  var source=new AdvancedWorldGenerator(terrain,true);
  foreach(var p in plans.Take(12)){
   var repeat=new IweSettlementPlanner(terrain).Plan(p.CellX,p.CellZ);check(repeat.X==p.X&&repeat.Z==p.Z&&repeat.Lots.Length==p.Lots.Length&&repeat.ReferenceHeight==p.ReferenceHeight,"deterministic lazy region layout");
   check(Math.Abs(p.SlopeX)<=.025&&Math.Abs(p.SlopeZ)<=.025,"bounded shared road plane grades");
   for(int i=-p.HalfSize;i<=p.HalfSize;i+=p.Spacing){long roadX=p.Orientation==0?p.X+i:p.X,roadZ=p.Orientation==0?p.Z:p.Z+i;var a=source.Settlements.Sample(roadX,roadZ);check(a.Road&&a.Reserved,"arterial intersection is asphalt and reserved");check(Math.Abs(source.Sample(roadX,roadZ).Height-p.Plane(roadX,roadZ))<.001,"native/LOD shared final road plane");}
   foreach(var lot in p.Lots.Where(l=>l.Occupied)){var d=VanillaPrefabCatalog.Choose(lot,terrain.Profile.Seed);check(d.Width<=lot.Width&&d.Depth<=lot.Depth,"original prefab fits reserved lot");check(((lot.Rotation+2-d.North)&3)==d.Rotation,"entrance-facing descriptor uses native audited rotation");long x=lot.X-d.Width/2,z=lot.Z-d.Depth/2;
    for(int zi=0;zi<d.Depth;zi+=Math.Max(1,d.Depth/5))for(int xi=0;xi<d.Width;xi+=Math.Max(1,d.Width/5)){var c=source.Column(x+xi,z+zi);check(c.Height==lot.GroundY+d.YOffset+1+d.TerrainOffset(xi,zi),"original prefab terrain height participates in sampler");check(c.Surface==(d.Surface(xi,zi)??AdvancedWorldGenerator.PlotGround(c.Biome)),"original prefab material participates in sampler");check(source.Settlements.Sample(x+xi,z+zi).Reserved,"no vegetation in original footprint");}
   }
   long edge=p.X+(long)Math.Ceiling(p.HalfSize*1.415)+IweSettlementPlanner.BlendWidth;long offAxis=p.Z+p.HalfSize/2;float outside=source.Sample(edge,offAxis).Height;check(outside==terrain.Sample(edge,offAxis).Height||source.Infrastructure.Sample(edge,offAxis).Weight>0||source.RegionalRoads.Sample(edge,offAxis).Weight>0,"blend reaches unchanged natural terrain continuously");
  }
  var far=planner.Plan(1L<<30,-(1L<<30));check(far.CellX==1L<<30&&far.CellZ==-(1L<<30),"global Int64 settlement identity");
  string root=Path.Combine(Path.GetTempPath(),"iwe-pp4-poi-index-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   var index=new PoiSpatialIndex(root,"profile-a",2);
   for(int i=0;i<10;i++)index.Put(new GlobalPoiRecord{Id="poi:"+i,Prefab="original",Tags=i%2==0?"residential, tested":"industrial",QuestTags="clear",X=-1024+i*1024,Z=-1,Y=80,Width=42,Height=21,Depth=42,Tier=(byte)(i%3),NativeId=i});
   check(index.CachedRegions<=2,"bounded disk metadata cache");var restored=new PoiSpatialIndex(root,"profile-a",2);var found=restored.Within(-1024,-1,1500,null,"residential");check(found.Length==1&&found[0].Id=="poi:0","negative region/tag queries after process-style restore");check(restored.Within(-1024,-1,1500,1).Single().Id=="poi:1","tier query uses regional index");var copy=restored.Find("poi:0",-1024,-1);copy.Id="mutated";check(restored.Find("poi:0",-1024,-1).Id=="poi:0","readers do not mutate index snapshots");
   try{new PoiSpatialIndex(root,"profile-b").Within(-1024,-1,1);throw new Exception("wrong profile accepted");}catch(InvalidDataException){count++;}
   try{restored.Within(0,0,8193);throw new Exception("unbounded query accepted");}catch(ArgumentOutOfRangeException){count++;}
   var p=restored.Find("poi:0",-1024,-1);p.Prefab="changed";try{restored.Put(p);throw new Exception("changed identity accepted");}catch(InvalidDataException){count++;}
  }finally{Directory.Delete(root,true);}
  var frame=new PoiMetadataFrame{Id="global:123",Prefab="house_old_modular_01",Tags="countryresidential",QuestTags="clear, fetch",X=1L<<45,Z=-(1L<<45),Y=80,Width=42,Height=21,Depth=42,Tier=1,Rotation=2};using(var stream=new MemoryStream()){frame.Write(new BinaryWriter(stream));stream.Position=0;var read=PoiMetadataFrame.Read(new BinaryReader(stream));check(read.X==frame.X&&read.Z==frame.Z&&read.Tier==1&&read.QuestTags==frame.QuestTags,"public metadata wire preserves actual identity/Int64/tier/tags");}
  using(var stream=new MemoryStream(new byte[]{1,255,255})){try{PoiMetadataFrame.Read(new BinaryReader(stream));throw new Exception("oversized wire string accepted");}catch(InvalidDataException){count++;}}
  Console.WriteLine("PASS PP4 city/parcel/native-catalog/spatial-index/wire: "+count+" checks; clientGameplayTested=false");return count;
 }
}
