using System;using System.Collections.Generic;using System.Linq;using System.Threading;using System.Threading.Tasks;using System.IO;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class M7Tests
{
 static int n;static void Check(bool c,string m){n++;if(!c)throw new Exception(m);}static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){n++;return;}throw new Exception("Expected "+typeof(T).Name);}
 static int Main(){try{Run();n+=WorldgenOptionsTests.Run();n+=GlobalMapTests.Run();n+=BuildingOwnershipTests.Run();n+=LodV2Tests.Run();n+=LodGraphicsTests.Run();n+=LodStreamingTests.Run();n+=Preview2Tests.Run();Console.WriteLine("PASS M7 procedural LOD/summary contracts: "+n+" assertions (CPU data only; no Vulkan/rejoin claim)");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
 static void Run(){var source=new CoherentTerrainProvider(new CoherentProfile(414141));
 foreach(long center in new[]{0L,2050L,3000L,6144L,-6144L,1L<<54}){
  var plan=ProceduralLodPlanner.Plan(center,0,2048);Check(plan.Length<=256,"bounded plan");Check(plan.Select(t=>t.Level).Distinct().Count()>1,"multi-level");
  for(int z=-1900;z<=1900;z+=127)for(int x=-1900;x<=1900;x+=127){if(x*x+z*z>2048*2048)continue;long px=center+x;int hits=plan.Count(t=>px>=t.OriginX&&px<t.OriginX+t.Size&&z>=t.OriginZ&&z<t.OriginZ+t.Size);Check(hits==1,"exact nonoverlapping quadtree coverage");}
 }
 foreach(int radius in new[]{256,512,1024,2048,4096,8192})Check(ProceduralLodPlanner.Plan(-15000,3000,radius).Length<=256,"radius budget");
 Throws<OverflowException>(()=>ProceduralLodPlanner.Plan(long.MaxValue,0,2048));Throws<ArgumentOutOfRangeException>(()=>ProceduralLodPlanner.Plan(0,0,16385));
 foreach(int level in new[]{0,1,3,5})foreach(long x in new[]{-40L,0L,1L<<35}){var a=new ProceduralLodData(source,new ProceduralTile(x,-5,level),CancellationToken.None);var b=new ProceduralLodData(source,new ProceduralTile(x+1,-5,level),CancellationToken.None);for(int z=0;z<17;z++){Check(a.Heights[z*17+16]==b.Heights[z*17],"tile seam");Check(a.Heights[z*17+16]==source.Sample(a.Tile.OriginX+a.Tile.Size,a.Tile.OriginZ+z*a.Tile.Size/16).Height,"shared source");}}
 var cancelled=new CancellationToken(true);Throws<OperationCanceledException>(()=>new ProceduralLodData(source,new ProceduralTile(0,0,0),cancelled));
 var cache=new ProceduralLodCache(2);var d0=new ProceduralLodData(source,new ProceduralTile(0,0,0),CancellationToken.None);var d1=new ProceduralLodData(source,new ProceduralTile(1,0,0),CancellationToken.None);var d2=new ProceduralLodData(source,new ProceduralTile(2,0,0),CancellationToken.None);cache.Put(d0);cache.Put(d1);ProceduralLodData data;cache.TryGet(d0.Tile,out data);cache.Put(d2);Check(!cache.TryGet(d1.Tile,out data)&&cache.Count==2&&cache.Evictions==1,"LRU eviction");
 Parallel.For(0,100,i=>{cache.Put(i%2==0?d0:d1);ProceduralLodData found;cache.TryGet(d0.Tile,out found);});Check(cache.Count<=2,"concurrent bounded cache");
 string path=Path.Combine(Path.GetTempPath(),"iwe-m7-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);try{
  var store=new LodSurfaceStore(path,"world","profile",1);var heights=Enumerable.Repeat(100.25f,256).ToArray();var key=new ChunkCoordinate(-1,0);store.Save(key,heights);store.Save(new ChunkCoordinate(1,0),heights);Check(store.Count==1,"summary cache bounded");Check(store.Height(-1,0)==100.25f,"negative floor and disk recovery after eviction");var reopened=new LodSurfaceStore(path,"world","profile");Check(reopened.Height(-1,0)==100.25f,"summary restart");Throws<InvalidDataException>(()=>new LodSurfaceStore(path,"wrong-world","profile").Height(-1,0));Throws<InvalidDataException>(()=>new LodSurfaceStore(path,"world","wrong-profile").Height(-1,0));
  var overlay=new ProceduralLodData(source,new ProceduralTile(-1,0,0),CancellationToken.None,reopened.Height);Check(overlay.Heights[15]==100.25f,"native summary overrides generator");reopened.Remove(key);Check(reopened.Height(-1,0)==null,"restored procedural terrain removes summary");
  store.Save(key,heights);var file=Path.Combine(path,"-1_0.lod1");var bytes=File.ReadAllBytes(file);bytes[20]^=1;File.WriteAllBytes(file,bytes);Throws<InvalidDataException>(()=>new LodSurfaceStore(path,"world","profile").Height(-1,0));Throws<ArgumentException>(()=>store.Save(key,new float[2]));
 }finally{Directory.Delete(path,true);}
 }
}
