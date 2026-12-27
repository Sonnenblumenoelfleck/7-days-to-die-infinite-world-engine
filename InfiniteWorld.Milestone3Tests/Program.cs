using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Server;
using InfiniteWorld.Hosting;
using InfiniteWorld.Generation;
using InfiniteWorld.Protocol;
using InfiniteWorld.Persistence;
using Mono.Data.Sqlite;

class Program
{
    static int assertions;
    static void Check(bool value,string why){assertions++;if(!value)throw new Exception(why);}
    static async Task Fails<T>(Func<Task> work)where T:Exception{try{await work();}catch(T){assertions++;return;}throw new Exception("Expected "+typeof(T).Name);}
    static int Main(){try{Run().GetAwaiter().GetResult();return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
    static NativeWorldSnapshot Snap(long sequence,ChunkCoordinate[] chunks,params NativePlayerSample[] players){return new NativeWorldSnapshot(sequence,chunks,players);}
    static readonly ChunkCoordinate[] None=new ChunkCoordinate[0];
    static WorldConfiguration Config(int capacity=16){return new WorldConfiguration("m3-native-fixtures",42,maxResidentRegions:capacity);}
    static async Task Run()
    {
        Coordinates();await Link();await Coalesce();await StopDuringPreparation();await FailureRecovery();await Boundary();
        Console.WriteLine("PASS milestone 3 isolated tests, "+assertions+" assertions; no native boundary crossing claimed");
    }
    static void Coordinates()
    {
        var random=new Random(123);for(int i=0;i<2000;i++)
        {
            int x=random.Next(-8388608,8388608),z=random.Next(-8388608,8388608);
            Check(NativeCoordinateCodec.Unpack24(NativeCoordinateCodec.Pack24(x,z)).Equals(new ChunkCoordinate(x,z)),"Signed native 24-bit key reconstruction");
        }
        Check(!NativeCoordinateCodec.FitsOverwritePacket(new ChunkCoordinate(32768,0)),"Int16 overwrite guard");
        Check(NativeCoordinateCodec.FitsOverwritePacket(new ChunkCoordinate(-32768,32767)),"Int16 overwrite extrema");
        Check(NativeCoordinateCodec.ChunkOrigin(new ChunkCoordinate(-1,32)).Equals(new WorldPosition(-16,512)),"Native block scaling");
        bool rejected=false;try{NativeCoordinateCodec.Pack24(8388608,0);}catch(ArgumentOutOfRangeException){rejected=true;}Check(rejected,"No native key aliasing on overflow");
        var source=new[]{new ChunkCoordinate(1,0)};var snapshot=Snap(1,source);source[0]=new ChunkCoordinate(9,0);Check(snapshot.Chunks[0].X==1,"Snapshot owns values");
        Console.WriteLine("PASS native key ranges and immutable snapshot");
    }
    static async Task Link()
    {
        var store=new MemoryStore();var bus=new WorldEvents(new TestLog());var seen=new Collector();bus.Subscribe(seen);
        var config=Config();var manager=new WorldManager(config,new TestRegionGenerator(),store,bus,new TestLog());
        var tracker=new NativeRegionTracker(manager,config,bus,new TestLog(),_=>{});
        Check(tracker.RegionFor(new ChunkCoordinate(-1,-33)).Equals(new RegionCoordinate(-1,-2)),"Negative region mapping");
        await tracker.Submit(Snap(1,new[]{new ChunkCoordinate(31,0),new ChunkCoordinate(32,0)},new NativePlayerSample(7,new WorldPosition(511,0)),new NativePlayerSample(8,new WorldPosition(512,0))));
        Check(tracker.Statistics.Regions==2 && manager.ResidentCount==2,"Two adjoining native region interests");
        await tracker.Submit(Snap(2,new[]{new ChunkCoordinate(32,0)},new NativePlayerSample(7,new WorldPosition(512,0)),new NativePlayerSample(8,new WorldPosition(512,0))));
        Check(manager.GetState(new RegionCoordinate(0,0))==RegionState.Unloaded,"Unused region retired");
        Check(seen.Items.Count(e=>e.Kind==WorldEventKind.PlayerEnteredRegion && e.PlayerEntityId==7)==2,"Player boundary enter events");
        Check(seen.Items.Any(e=>e.Kind==WorldEventKind.PlayerLeftRegion && e.PlayerEntityId==7 && e.Coordinate.Equals(new RegionCoordinate(0,0))),"Player boundary leave event");
        Check(seen.Items.Any(e=>e.Kind==WorldEventKind.ChunkLoaded && e.Chunk.HasValue && e.Sampled),"Chunk events carry sampled native coordinate");
        await tracker.Submit(Snap(3,None,new NativePlayerSample(8,new WorldPosition(512,0))));
        Check(manager.GetState(new RegionCoordinate(1,0))==RegionState.Active,"Player keeps region without chunks");
        await tracker.Submit(Snap(4,None));Check(manager.ResidentCount==0,"Disconnect releases all native interest");
        await tracker.StopAsync();Check(ReferenceEquals(tracker.StopAsync(),tracker.StopAsync()),"Idempotent tracker stop");
        bool stopped=false;try{await tracker.Submit(Snap(5,None));}catch(InvalidOperationException){stopped=true;}Check(stopped,"No new snapshots during stop");
        // A distinct owner must keep a shared region alive when native interest disappears.
        var pin=await manager.AcquireAsync(new RegionCoordinate(0,0));var second=new NativeRegionTracker(manager,config,bus,new TestLog(),_=>{});
        await second.Submit(Snap(1,new[]{new ChunkCoordinate(0,0)}));await second.StopAsync();
        Check(manager.GetState(new RegionCoordinate(0,0))==RegionState.Active,"Shared external lease is protected");pin.Dispose();await manager.TryUnloadAsync(new RegionCoordinate(0,0));
        Console.WriteLine("PASS native/player region references, transitions and disconnect");
    }
    static async Task Coalesce()
    {
        var store=new MemoryStore{Block=true};var config=Config();var log=new TestLog();var events=new WorldEvents(log);var manager=new WorldManager(config,new TestRegionGenerator(),store,events,log);
        var tracker=new NativeRegionTracker(manager,config,events,log,_=>{});
        var first=tracker.Submit(Snap(1,new[]{new ChunkCoordinate(0,0)}));await store.Started.Task;
        var middle=tracker.Submit(Snap(2,new[]{new ChunkCoordinate(32,0)}));var last=tracker.Submit(Snap(3,new[]{new ChunkCoordinate(64,0)}));
        Check(ReferenceEquals(first,middle) && ReferenceEquals(middle,last),"One worker and latest pending sample");store.Continue.SetResult(true);await last;
        Check(manager.GetState(new RegionCoordinate(2,0))==RegionState.Active && manager.GetState(new RegionCoordinate(1,0))==RegionState.Unloaded,"Intermediate snapshot is explicitly coalesced");
        await tracker.StopAsync();Check(manager.ResidentCount==0,"Stop drains coalesced operations");Console.WriteLine("PASS bounded snapshot coalescing");
    }
    static async Task StopDuringPreparation()
    {
        var store=new MemoryStore{Block=true};var config=Config();var log=new TestLog();var events=new WorldEvents(log);
        var manager=new WorldManager(config,new TestRegionGenerator(),store,events,log);
        var tracker=new NativeRegionTracker(manager,config,events,log,_=>{});
        var pending=tracker.Submit(Snap(1,new[]{new ChunkCoordinate(32,0)}));await store.Started.Task;
        var stopping=tracker.StopAsync();Check(!stopping.IsCompleted,"Shutdown waits for native-link preparation");
        await Fails<InvalidOperationException>(()=>tracker.Submit(Snap(2,None)));
        store.Continue.SetResult(true);await Task.WhenAll(pending,stopping);
        Check(manager.ResidentCount==0,"In-flight native preparation drains before shutdown completes");
        Console.WriteLine("PASS shutdown during native-link preparation");
    }
    static async Task FailureRecovery()
    {
        var store=new MemoryStore();var config=Config(1);var log=new TestLog();var events=new WorldEvents(log);var manager=new WorldManager(config,new TestRegionGenerator(),store,events,log);var tracker=new NativeRegionTracker(manager,config,events,log,_=>{});
        await Fails<InvalidOperationException>(()=>tracker.Submit(Snap(1,new[]{new ChunkCoordinate(0,0),new ChunkCoordinate(32,0)})));
        await tracker.Submit(Snap(2,new[]{new ChunkCoordinate(32,0)}));Check(manager.ResidentCount==1,"Capacity pressure can recover on next sample");
        // Only changed data needs the write that fails here.
        var changed=await manager.AcquireAsync(new RegionCoordinate(1,0));manager.UpdatePayload(changed,new byte[]{9});changed.Dispose();
        store.FailSave=true;await Fails<IOException>(()=>tracker.Submit(Snap(3,None)));
        Check(manager.ResidentCount==1 && manager.GetState(new RegionCoordinate(1,0))==RegionState.Inactive,"Failed save retains region data");
        store.FailSave=false;await tracker.Submit(Snap(4,None));await tracker.StopAsync();Check(manager.ResidentCount==0 && log.Errors>=2,"Failures logged, next snapshot retries");
        Console.WriteLine("PASS capacity and persistence failure recovery");
    }
    static async Task Boundary()
    {
        var config=Config();var generator=new BoundaryHeightFixture(config);var a=new RegionCoordinate(5,0);var b=new RegionCoordinate(6,0);var watch=Stopwatch.StartNew();
        var left=await generator.GenerateAsync(a,42);var right=await generator.GenerateAsync(b,42);var l=left.GetPayload();var r=right.GetPayload();
        for(int z=0;z<=512;z++)Check(l[z*513+512]==r[z*513],"Shared height edge at global X=3072");
        Check(l.SequenceEqual((await generator.GenerateAsync(a,42)).GetPayload()),"Deterministic boundary fixture");
        foreach(long x in new[]{long.MinValue,long.MaxValue,-9007199254740993,9007199254740993})Check(BoundaryHeightFixture.Height(x,x,42)>=64,"Global integer field without float cast");
        string dir=Path.Combine(Path.GetTempPath(),"iwe-m3-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string path=Path.Combine(dir,"fixture.sqlite");
        Func<SqliteWorldPersistence> open=()=>new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+path+";Pooling=False"),config,generator.Version);
        try
        {
            using(var store=open()){await store.SaveAsync(left);await store.SaveAsync(right);}
            using(var store=open()){Check((await store.LoadAsync(a)).GetPayload().SequenceEqual(l),"Left fixture persisted");Check((await store.LoadAsync(b)).GetPayload().SequenceEqual(r),"Right fixture persisted");}
        }
        finally{SqliteConnection.ClearAllPools();Directory.Delete(dir,true);}
        watch.Stop();Console.WriteLine("PASS isolated X=3072 ghost-edge and SQLite reopen; fixtureTestMs="+watch.Elapsed.TotalMilliseconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture));
    }
    sealed class TestLog:IWorldLog{public int Errors;public void Error(string message,Exception error){Errors++;}}
    sealed class Collector:IWorldEventListener{public readonly List<WorldEvent> Items=new List<WorldEvent>();public void OnWorldEvent(WorldEvent value){Items.Add(value);}}
    sealed class MemoryStore:IWorldPersistenceProvider
    {
        readonly Dictionary<RegionCoordinate,WorldRegion> data=new Dictionary<RegionCoordinate,WorldRegion>();
        public bool FailSave,Block;public readonly TaskCompletionSource<bool> Started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),Continue=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<WorldRegion> LoadAsync(RegionCoordinate region){if(Block){Started.TrySetResult(true);await Continue.Task;}WorldRegion result;lock(data)return data.TryGetValue(region,out result)?result:null;}
        public Task SaveAsync(WorldRegion region){if(FailSave)throw new IOException("injected save failure");lock(data)data[region.Coordinate]=region;return Task.FromResult(0);}
    }
}
