using System;using System.IO;using System.Linq;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;
static class LodStreamingTests
{
 public static int Run(){int n=0;Action<bool,string> check=(ok,message)=>{n++;if(!ok)throw new Exception(message);};
 var source=new CoherentTerrainProvider(new CoherentProfile(414141));var near=new ProceduralTile(0,0,0);var far=new ProceduralTile(40,0,0);var cache=new ProceduralLodCache(4);
 cache.Put(new ProceduralLodData(source,near,CancellationToken.None));cache.Put(new ProceduralLodData(source,far,CancellationToken.None));cache.Invalidate(new ChunkCoordinate(0,0));ProceduralLodData value;
 check(!cache.TryGet(near,out value),"local edit invalidates nearby data");check(cache.TryGet(far,out value),"unrelated streamed chunks preserve distant data");
 check(LodStreamingPolicy.Touches(near,new ChunkCoordinate(8,0)),"shared vertex invalidates adjacent tile");check(!LodStreamingPolicy.Overlaps(near,new ProceduralTile(1,0,0)),"adjacent tiles do not overlap");check(LodStreamingPolicy.Overlaps(near,new ProceduralTile(0,0,1)),"parent/child overlap");
 string path=Path.Combine(Path.GetTempPath(),"iwe-lod-stream-"+Guid.NewGuid().ToString("N"));try{var store=new LodSurfaceStore(path,"world","profile");var c=new ChunkCoordinate(-200,300);var h=Enumerable.Repeat(84.25f,256).ToArray();store.Save(c,h);check(store.Revision==1&&store.DrainChanges().Single().Equals(c),"changed chunk delivered");store.Save(c,h);check(store.Revision==1&&store.DrainChanges().Length==0,"unchanged summary cannot starve streaming");h[17]++;store.Save(c,h);check(store.Revision==2&&store.DrainChanges().Length==1,"real edit invalidates once");store.Remove(c);check(store.DrainChanges().Length==1&&store.Height(c.X*16,c.Z*16)==null,"restored terrain invalidates locally");}finally{if(Directory.Exists(path))Directory.Delete(path,true);}
 var low=LodQualitySettings.FromGraphics(LodGraphicsSettings.Preset("Performance"));var medium=LodQualitySettings.FromGraphics(LodGraphicsSettings.Preset("Balanced"));var high=LodQualitySettings.FromGraphics(LodGraphicsSettings.Preset("Quality"));check(low.MaxCells<medium.MaxCells&&medium.MaxCells<high.MaxCells,"quality caps differ even when terrain error is high");return n;
 }
}
