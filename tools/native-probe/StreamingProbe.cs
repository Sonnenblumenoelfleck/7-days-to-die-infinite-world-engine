using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private struct Site{public string Kind;public long X,Z;}
 /// <summary>Places of the world itself, chosen from its plan and equal for every run of the same world.</summary>
 private List<Site> Sites()
 {
  var found=new Dictionary<string,Site>();Action<string,long,long> add=(k,x,z)=>{if(!found.ContainsKey(k))found[k]=new Site{Kind=k,X=x,Z=z};};
  add("origin",8,8);add("region-border",512,-512);
  for(int ring=1;ring<48;ring++)for(int i=-ring;i<=ring;i++)foreach(var p in new[]{new[]{i,-ring},new[]{i,ring},new[]{-ring,i},new[]{ring,i}})
  {
   long x=p[0]*96,z=p[1]*96;var w=Source.Hydrology.Sample(x,z);if(w.Wet)add((w.ReachId??"").IndexOf("lake",StringComparison.OrdinalIgnoreCase)>=0?"lake":"river",x,z);
   if(ring%2!=0)continue;var c=Source.Column(x,z);if(c.Height>=150)add("mountain",x,z);add("biome-"+c.Biome,x,z);if(Source.Settlements!=null&&Source.Settlements.Sample(x,z).Settlement!=null){add("city",x,z);var lot=Source.Settlements.Sample(x,z).Lot;if(lot!=null&&lot.Occupied)add("building",lot.X,lot.Z);}if(ring>24&&found.Count>=8)goto done;
  }
  done:add("negative",-20008,-30008);add("large",300008,200008);add("large-negative",-500008,-499992);return found.Values.ToList();
 }
 /// <summary>Every column of a finished chunk against the plan: height, biome, ground, water.</summary>
 private static int[] Compare(Site s)
 {
  var chunk=ChunkOf(s.X,s.Z);Require(chunk!=null&&!chunk.NeedsDecoration,"no finished chunk at "+s.Kind);var biomes=World.ChunkCache.ChunkProvider.GetBiomeProvider();int building=0,wet=0,planned=0;
  for(int z=0;z<16;z++)for(int x=0;x<16;x++)
  {
   long gx=(long)chunk.X*16+x,gz=(long)chunk.Z*16+z;var p=Source.Column(gx,gz);
   Require(chunk.GetBiomeId(x,z)==biomes.GetBiomeAt((int)gx,(int)gz).m_Id,"biome differs at "+gx+","+gz);
   if(World.GetPOIAtPosition(new Vector3(gx,p.Height,gz),null,null)!=null){building++;continue;}
   string at=chunk.GetBlock(x,p.Height,z).Block.GetBlockName(),want=AdvancedWorldGenerator.BlockNames[(int)p.At(p.Height)];Require(chunk.GetTerrainHeight(x,z)==p.Height&&at==want,"ground differs at "+gx+","+gz+" "+s.Kind+": "+at+" y="+chunk.GetTerrainHeight(x,z)+", planned "+want+" y="+p.Height);
   var w=Source.Hydrology.Sample(gx,gz);if(w.Wet&&w.WaterHeight>p.Height+1){planned++;for(int y=p.Height+1;y<=(int)w.WaterHeight;y++)if(chunk.GetWater(x,y,z).HasMass()){wet++;break;}}
  }
  return new[]{building,wet,planned};
 }
 /// <summary>The blocks of an original building against its file. Containers and random parts are replaced by the game, therefore not all are equal.</summary>
 private void Built(Site s)
 {
  var poi=World.GetPOIAtPosition(new Vector3(s.X,World.GetHeight((int)s.X,(int)s.Z),s.Z),null,null);Require(poi!=null,"no building registered at "+s.X+","+s.Z);var chunk=ChunkOf(s.X,s.Z);int same=0,all=0;
  for(int z=0;z<16;z++)for(int x=0;x<16;x++)for(int y=0;y<poi.boundingBoxSize.y;y++)
  {
   var at=new Vector3i(chunk.X*16+x,poi.boundingBoxPosition.y+y,chunk.Z*16+z)-poi.boundingBoxPosition;if(at.x<0||at.z<0||at.x>=poi.boundingBoxSize.x||at.z>=poi.boundingBoxSize.z)continue;var want=poi.prefab.GetBlock(at.x,at.y,at.z);if(want.isair||want.isTerrain||want.ischild||want.Block.IsSleeperBlock)continue;
   all++;if(chunk.GetBlock(x,poi.boundingBoxPosition.y+y,z).type==want.type)same++;
  }
  data["buildingBlocks"]=poi.prefab.PrefabName+" "+same+"/"+all;Require(all>50&&same>=all*.8,"building differs from its file: "+same+" of "+all+" blocks");
 }
 private static bool Mark(Site s){var c=ChunkOf(s.X,s.Z);var at=new Vector3i(c.X*16+1,20,c.Z*16+1);bool there=c.GetBlock(1,20,1).isair;if(!there)World.SetBlocksRPC(new List<BlockChangeInfo>{new BlockChangeInfo(new BlockValueRef(at),BlockValue.Air,MarchingCubes.DensityAir)});Require(c.GetBlock(1,20,1).isair,"block change not applied");return there;}
 private IEnumerator Streaming()
 {
  // Planning on a worker, as in the engine. On the game thread it would count as a stall of the server.
  var search=System.Threading.Tasks.Task.Run(()=>Sites());while(!search.IsCompleted)yield return .05;var sites=search.Result;data["sites"]=string.Join(" ",sites.Select(s=>s.Kind+"="+s.X+","+s.Z).ToArray());int restored=0,buildings=0,wet=0,planned=0;var times=new List<double>();
  foreach(var s in sites)
  {
   var t=Stopwatch.StartNew();yield return Go(s.X,s.Z);times.Add(t.Elapsed.TotalMilliseconds);yield return Known(s.X,s.Z);var r=Compare(s);if(s.Kind=="building")Built(s);buildings+=r[0];wet+=r[1];planned+=r[2];
   Require(World.IsPositionInBounds(new Vector3(s.X,60,s.Z)),"place counts as outside the world: "+s.Kind);if(Mark(s))restored++;
  }
  Require(restored==0||restored==sites.Count,"only "+restored+" of "+sites.Count+" changed blocks are still there");Require(wet>=planned*9/10,"water missing: "+wet+" of "+planned+" columns");
  // The first place must have left memory by now or leave it soon, and must come back with its change.
  var first=sites[0];var end=DateTime.UtcNow.AddSeconds(60);while(ChunkOf(first.X,first.Z)!=null&&DateTime.UtcNow<end)yield return .1;data["unloaded"]=ChunkOf(first.X,first.Z)==null;var again=new List<double>();
  for(int round=0;round<2;round++)foreach(var s in sites.Take(3)){var t=Stopwatch.StartNew();yield return Go(s.X,s.Z);again.Add(t.Elapsed.TotalMilliseconds);yield return Known(s.X,s.Z);Compare(s);Require(Mark(s),"change lost after unloading at "+s.Kind);}
  data["restoredFromSave"]=restored==sites.Count;data["columns"]=(sites.Count+6)*256;data["buildingColumns"]=buildings;data["waterColumns"]=wet+"/"+planned;data["firstMs"]=string.Join(" ",times.Select(v=>v.ToString("F0")).ToArray());data["againMs"]=string.Join(" ",again.Select(v=>v.ToString("F0")).ToArray());
 }
 /// <summary>Reads stored chunks on three threads while the game loads, unloads and saves chunks. The bytes must equal those of the game's own reader.</summary>
 private IEnumerator Storage()
 {
  var provider=(ChunkProviderGenerateWorld)World.ChunkCache.ChunkProvider;var manager=provider.m_RegionFileManager;var util=(ChunkSnapshotUtil)manager.snapshotUtil;var access=(RegionFileAccessMultipleChunks)util.regionFileAccess;string folder=manager.saveDirectory;
  // Travel first, so that there is something to store.
  var tour=new[]{new[]{8L,8L},new[]{1208L,8L},new[]{8L,1208L}};foreach(var p in tour)yield return Go(p[0],p[1]);provider.SaveAll();yield return 5.0;
  Func<long[]> stored=()=>{lock(manager.chunksInSaveDir)return manager.chunksInSaveDir.Keys.ToArray();};var keys=stored();Require(keys.Length>=20,"only "+keys.Length+" chunks are stored");
  // A second reader of the game on the same files, while nothing is written.
  var other=new ChunkSnapshotUtil((RegionFileAccessAbstract)Activator.CreateInstance(access.GetType()));int same=0,built=0;
  foreach(long key in keys.Take(60)){int x=WorldChunkCache.extractX(key),z=WorldChunkCache.extractZ(key);uint a,b;var mine=StaticBlockLodService.ReadStored(access,folder,new ChunkCoordinate(x,z),out a);if(mine==null||!manager.isChunkInSaveDir(key))continue;var native=other.chunkReader.readIntoLoadStream(folder,x,z,"7rg",out b);Require(native!=null&&a==b&&mine.SequenceEqual(other.chunkReader.loadChunkMemoryStream.ToArray()),"stored bytes differ at chunk "+x+","+z);same++;if(same%20==0)yield return .01;}
  other.Cleanup();Require(same>=20,"only "+same+" stored chunks compared");
  bool stop=false;int reads=0,gone=0;long slowest=0;var wrong=new List<string>();
  var readers=Enumerable.Range(0,3).Select(n=>System.Threading.Tasks.Task.Run(()=>{int i=n*7;while(!System.Threading.Volatile.Read(ref stop)){var list=stored();if(list.Length==0){System.Threading.Thread.Sleep(5);continue;}long key=list[i++%list.Length];var c=new ChunkCoordinate(WorldChunkCache.extractX(key),WorldChunkCache.extractZ(key));var t=Stopwatch.StartNew();
   try{if(StaticBlockLodService.ReadDiskReadonly(util,folder,c,1)==null)System.Threading.Interlocked.Increment(ref gone);else System.Threading.Interlocked.Increment(ref reads);}catch(Exception e){lock(wrong)if(wrong.Count<5)wrong.Add(c.X+","+c.Z+" "+e.GetType().Name+": "+e.Message);}lock(wrong)slowest=Math.Max(slowest,t.ElapsedMilliseconds);System.Threading.Thread.Sleep(2);}})).ToArray();
  var end=DateTime.UtcNow.AddSeconds(40);int round=0;while(DateTime.UtcNow<end){var p=tour[round++%3];yield return Go(p[0],p[1]);provider.SaveAll();yield return .5;}
  System.Threading.Volatile.Write(ref stop,true);while(readers.Any(r=>!r.IsCompleted))yield return .02;built=reads;
  data["storedChunks"]=keys.Length;data["comparedBytes"]=same;data["parallelReads"]=built;data["removedMeanwhile"]=gone;data["slowestReadMs"]=slowest;data["journeys"]=round;Require(wrong.Count==0,"parallel reading failed: "+string.Join(" | ",wrong.ToArray()));Require(built>=100,"only "+built+" parallel reads");
 }
 /// <summary>Fast travel over new ground: how many chunks per second, and how long single frames take meanwhile.</summary>
 private IEnumerator Load()
 {
  int wanted;if(!int.TryParse(Environment.GetEnvironmentVariable("IWE_NATIVE_LOAD_SECONDS"),out wanted))wanted=30;var next=new System.Random(Environment.TickCount);int steps=0,chunks=0,saves=0,held=0;var memory=new List<long>();var slow=new List<double>();var t=Stopwatch.StartNew();
  long x=40000+next.Next(1000)*64,z=-40000;double nextSave=60;
  while(t.Elapsed.TotalSeconds<wanted)
  {
   var s=Stopwatch.StartNew();yield return Go(x,z);slow.Add(s.Elapsed.TotalMilliseconds);steps++;chunks+=25;held=Math.Max(held,World.ChunkCache.Count());
   // Every eighth journey goes to a region far away, every fifth back to where it came from.
   if(steps%8==0){x=next.Next(-400000,400000);z=next.Next(-400000,400000);}else if(steps%5==0)x-=224;else x+=112;
   if(t.Elapsed.TotalSeconds>nextSave){World.ChunkCache.ChunkProvider.SaveAll();saves++;nextSave+=60;memory.Add(GC.GetTotalMemory(true)>>20);}
  }
  slow.Sort();data["seconds"]=(int)t.Elapsed.TotalSeconds;data["journeys"]=steps;data["finishedChunksPerSecond"]=Math.Round(chunks/t.Elapsed.TotalSeconds,1);data["journeyMsP50"]=(int)slow[slow.Count/2];data["journeyMsMax"]=(int)slow[slow.Count-1];data["saves"]=saves;data["mostChunksInMemory"]=held;data["managedMBEachMinute"]=string.Join(" ",memory.Select(m=>m.ToString()).ToArray());
  Require(held<1200,"chunks pile up: "+held);
 }
}
