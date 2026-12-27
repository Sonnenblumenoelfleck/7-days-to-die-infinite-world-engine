using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Server;
using InfiniteWorld.Persistence;
using Mono.Data.Sqlite;

internal static class Program
{
    private static int assertions;
    private static WorldConfiguration Config(string id = "test-world", long seed = 42, int capacity = 16, int parallel = 2)
    { return new WorldConfiguration(id, seed, maxResidentRegions: capacity, maxParallelPreparations: parallel); }
    private static void Check(bool condition, string message)
    { Interlocked.Increment(ref assertions); if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception
    { try { action(); } catch (T) { Interlocked.Increment(ref assertions); return; } throw new Exception("Expected " + typeof(T).Name); }
    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    { try { await action(); } catch (T) { Interlocked.Increment(ref assertions); return; } throw new Exception("Expected " + typeof(T).Name); }
    private static SqliteWorldPersistence Open(string path, WorldConfiguration config = null, string generator = "fixture-v1")
    { return new SqliteWorldPersistence(() => new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()), config ?? Config(), generator); }
    private static WorldManager Manager(IWorldPersistenceProvider store, IWorldGenerator generator = null, WorldConfiguration config = null, IWorldEvents events = null)
    { return new WorldManager(config ?? Config(), generator ?? new TestRegionGenerator(), store, events ?? new WorldEvents(new Log()), new Log()); }
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0) { Child(args).GetAwaiter().GetResult(); return 0; }
            Run().GetAwaiter().GetResult(); PlayableAuthorityTests.Run(); M6WorldTests.Run(); ClientBindingTests(); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static void ClientBindingTests()
    {
        var world=new object(); var anotherWorld=new object();
        Check(!ClientWorldBinding.MayAttach(null,null,false,false,false,null,"iwe"),"early GameStartDone has no world");
        Check(ClientWorldBinding.MayAttach(null,world,true,true,true,"iwe","iwe"),"late verified native world attaches");
        Check(!ClientWorldBinding.MayAttach(world,anotherWorld,true,true,true,"iwe","iwe"),"world replacement requires lifecycle reset");
        Check(!ClientWorldBinding.MayAttach(null,world,false,true,true,"iwe","iwe"),"no native cache");
        Check(!ClientWorldBinding.MayAttach(null,world,true,false,true,"iwe","iwe"),"terrain profile not bound");
        Check(!ClientWorldBinding.MayAttach(null,world,true,true,false,"iwe","iwe"),"unvalidated peer");
        Check(!ClientWorldBinding.MayAttach(null,world,true,true,true,"vanilla","iwe"),"different world");
        Check(!ClientWorldBinding.MayAttach(null,world,true,true,true,null,"iwe"),"missing peer identity");
        Check(!ClientWorldBinding.MayAttach(null,world,true,true,true,"",""),"missing expected identity");
        Check(!ClientWorldBinding.MayAttach(null,world,true,true,true,"IWE","iwe"),"exact identity required");
        Check(ClientWorldBinding.MayAttach(null,anotherWorld,true,true,true,"iwe","iwe"),"reconnect can attach after reset");
        Console.WriteLine("PASS client deferred world binding (11 assertions; simulated lifecycle, no multiplayer claim)");
    }
    private static async Task Run()
    {
        var tests = new KeyValuePair<string, Func<Task>>[] {
            Test("coordinate boundaries and randomized reconstruction", Coordinates),
            Test("floating origin and precision rejection", FloatingOrigin),
            Test("exact compatibility identity", Compatibility),
            Test("deterministic fixture bytes and immutable snapshots", Determinism),
            Test("event isolation and unsubscribe", Events),
            Test("concurrent shared loads and lease ownership", SharedLoads),
            Test("bounded parallel preparation and resident admission", Limits),
            Test("failed preparation retry and failed unload retention", Failures),
            Test("SQLite neighbors, updates, unload and process restart", Restart),
            Test("SQLite compatibility, checksum and transaction rollback", DatabaseValidation),
            Test("SQLite process kill during uncommitted transaction", CrashRecovery)
        };
        foreach (var test in tests) { await test.Value(); Console.WriteLine("PASS " + test.Key); }
        Console.WriteLine("PASS " + tests.Length + " groups, " + assertions + " assertions");
    }
    private static KeyValuePair<string, Func<Task>> Test(string name, Func<Task> test) { return new KeyValuePair<string, Func<Task>>(name, test); }
    private static Task Coordinates()
    {
        foreach (int size in new[] {16,48,512})
        {
            var c = new CoordinateConverter(new WorldConfiguration("coordinates", 1, regionSize:size));
            long[] edges = {long.MinValue,long.MinValue+1,-9007199254740993,-513,-512,-511,-17,-16,-15,-1,0,1,15,16,17,511,512,513,9007199254740993,long.MaxValue-1,long.MaxValue};
            foreach (long x in edges)
            {
                var p = new WorldPosition(x, x); var r = c.ToRegion(p); var k = c.ToChunk(p);
                int offset = CoordinateConverter.PositiveRemainder(x,size);
                Check(c.FromRegion(r,offset,offset).Equals(p), "Region reconstruction " + x);
                Check((decimal)k.X * 16 + CoordinateConverter.PositiveRemainder(x,16) == x, "Chunk reconstruction " + x);
                Check(offset >= 0 && offset < size, "Remainder range");
            }
            var random = new Random(147);
            for (int i=0;i<1000;i++)
            {
                long x = ((long)random.Next() << 32) | (uint)random.Next(); if (i%2==0) x = -x;
                var p = new WorldPosition(x,-x); var r = c.ToRegion(p);
                Check(c.FromRegion(r,CoordinateConverter.PositiveRemainder(p.X,size),CoordinateConverter.PositiveRemainder(p.Z,size)).Equals(p), "Random region reconstruction");
            }
        }
        var converter = new CoordinateConverter(Config());
        Check(converter.ToRegion(new WorldPosition(-1,0)).Equals(new RegionCoordinate(-1,0)), "Negative boundary");
        Check(converter.ToRegion(new WorldPosition(511,0)).Equals(new RegionCoordinate(0,0)), "Before edge");
        Check(converter.ToRegion(new WorldPosition(512,0)).Equals(new RegionCoordinate(1,0)), "After edge");
        var left = converter.Bounds(new RegionCoordinate(0,0)); var right = converter.Bounds(new RegionCoordinate(1,0));
        Check(left.MaxExclusive.X == right.Min.X && !left.Contains(right.Min) && right.Contains(right.Min), "Half-open adjacent bounds");
        Throws<OverflowException>(() => converter.Bounds(new RegionCoordinate(long.MaxValue,0)));
        Throws<OverflowException>(() => converter.Bounds(converter.ToRegion(new WorldPosition(long.MaxValue,0))));
        Throws<ArgumentOutOfRangeException>(() => converter.FromRegion(new RegionCoordinate(),512,0));
        Throws<ArgumentOutOfRangeException>(() => CoordinateConverter.FloorDivide(1,0));
        Throws<ArgumentException>(() => new WorldConfiguration("bad",0,regionSize:17));
        Throws<ArgumentException>(() => new WorldBounds(new WorldPosition(1,1),new WorldPosition(0,0)));
        return Task.FromResult(0);
    }
    private static Task FloatingOrigin()
    {
        var c = new CoordinateConverter(Config());
        foreach (long basis in new[] {long.MinValue+8192,-9007199254740993,0,9007199254740993,long.MaxValue-8192})
        {
            var origin = new WorldPosition(basis,basis);
            foreach (int delta in new[] {-8192,-1,0,1,8192})
            {
                var p = new WorldPosition(basis+delta,basis-delta);
                Check(c.ToGlobal(c.ToLocal(p,origin),origin).Equals(p), "Loss of integer precision at " + basis);
            }
        }
        Check(c.ToGlobal(new LocalWorldPosition(-0.01f,0.999f),new WorldPosition(100,100)).Equals(new WorldPosition(99,100)), "Floor negative fractions");
        Check(c.ToGlobal(new LocalWorldPosition(-float.Epsilon,float.Epsilon),new WorldPosition()).Equals(new WorldPosition(-1,0)), "Subnormal rounding");
        Throws<ArgumentOutOfRangeException>(() => c.ToLocal(new WorldPosition(8193,0),new WorldPosition()));
        Throws<ArgumentOutOfRangeException>(() => c.ToGlobal(new LocalWorldPosition(float.NaN,0),new WorldPosition()));
        Throws<ArgumentOutOfRangeException>(() => c.ToGlobal(new LocalWorldPosition(0,float.PositiveInfinity),new WorldPosition()));
        Throws<OverflowException>(() => c.ToLocal(new WorldPosition(long.MaxValue,0),new WorldPosition(long.MinValue,0)));
        Throws<OverflowException>(() => c.ToGlobal(new LocalWorldPosition(1,0),new WorldPosition(long.MaxValue,0)));
        return Task.FromResult(0);
    }
    private static Task Compatibility()
    {
        var local = new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v1","world"); local.RequireCompatible(local);
        var peers = new[] {
            new CompatibilityIdentity("3.3.0","0.1.0",1,"fixture-v1","world"),
            new CompatibilityIdentity("3.4.0","0.2.0",1,"fixture-v1","world"),
            new CompatibilityIdentity("3.4.0","0.1.0",2,"fixture-v1","world"),
            new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v2","world"),
            new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v1","other"), null };
        foreach (var peer in peers) Throws<InvalidOperationException>(() => local.RequireCompatible(peer));
        Throws<InvalidOperationException>(() => new CompatibilityIdentity("unknown","0.1.0",1,"fixture-v1","world").RequireCompatible(local));
        Throws<InvalidOperationException>(() => new CompatibilityIdentity("3.4.0","0.1.0",1,null,null).RequireCompatible(local));
        return Task.FromResult(0);
    }
    private static async Task Determinism()
    {
        var generator = new TestRegionGenerator(); var r = new RegionCoordinate(-1,0);
        var a = await generator.GenerateAsync(r,42); var b = await generator.GenerateAsync(r,42);
        Check(a.GetPayload().SequenceEqual(b.GetPayload()), "Repeat generation");
        Check(!a.GetPayload().SequenceEqual((await generator.GenerateAsync(new RegionCoordinate(0,0),42)).GetPayload()), "Neighbor distinct");
        Check(!a.GetPayload().SequenceEqual((await generator.GenerateAsync(r,43)).GetPayload()), "Seed distinct");
        Check(BitConverter.ToString(a.GetPayload()) == "2A-00-00-00-00-00-00-00-FF-FF-FF-FF-FF-FF-FF-FF-00-00-00-00-00-00-00-00-27-A0-AE-55-F8-98-63-81", "Fixture golden bytes");
        byte[] external = a.GetPayload(); external[0]=0; Check(a.GetPayload()[0]==42, "Immutable returned payload");
        byte[] input={1,2}; var data=new WorldRegion(r,42,generator.Version,input); input[0]=9; Check(data.GetPayload()[0]==1,"Immutable constructor payload");
    }
    private static Task Events()
    {
        var log=new Log(); var bus=new WorldEvents(log); var broken=new Listener(e=>{throw new Exception("observer");}); int calls=0;
        using(bus.Subscribe(broken)) using(bus.Subscribe(new Listener(e=>calls++))) bus.Publish(new WorldEvent(WorldEventKind.RegionLoaded,new RegionCoordinate()));
        bus.Publish(new WorldEvent(WorldEventKind.RegionLoaded,new RegionCoordinate()));
        Check(calls==1 && log.Errors==1,"Observer exceptions isolated, subscriptions removed"); return Task.FromResult(0);
    }
    private static async Task SharedLoads()
    {
        var generator=new BlockingGenerator(); var store=new MemoryStore(); var bus=new WorldEvents(new Log());
        var loaded=new TaskCompletionSource<bool>();
        using(bus.Subscribe(new Listener(e=>{if(e.Kind==WorldEventKind.RegionLoaded)loaded.TrySetResult(true);})))
        {
            var manager=Manager(store,generator,events:bus); var r=new RegionCoordinate(0,0);
            var requests=Enumerable.Range(0,64).Select(_=>manager.AcquireAsync(r)).ToArray();
            await generator.Started.Task; Check(generator.Calls==1,"One shared preparation");
            Check(manager.GetStatus(r).State==RegionState.Preparing && !manager.GetStatus(r).Loaded,"Preparation differs from loading");
            Check(!await manager.TryUnloadAsync(r),"Pending requests prevent unload"); generator.Proceed.TrySetResult(true);
            var leases=await Task.WhenAll(requests); await loaded.Task;
            Check(store.Saves==1 && manager.ResidentCount==1,"One initial commit");
            var status=manager.GetStatus(r); Check(status.Generated && status.Prepared && status.Loaded && status.Active && status.Saved,"Independent region lifecycle flags");
            Check(!await manager.TryUnloadAsync(r),"Active references prevent unload");
            for(int i=0;i<leases.Length-1;i++) {leases[i].Dispose();leases[i].Dispose();}
            Check(!await manager.TryUnloadAsync(r),"Last lease still protects");
            manager.UpdatePayload(leases[63],new byte[]{9}); Check(leases[63].Region.GetPayload()[0]==9,"Lease reads latest snapshot");
            Check(!manager.GetStatus(r).Saved,"Updated snapshot is dirty");
            Throws<InvalidOperationException>(()=>manager.UpdatePayload(leases[0],new byte[]{0}));
            leases[63].Dispose(); Check(manager.GetState(r)==RegionState.Inactive,"Released becomes inactive");
            Check(await manager.TryUnloadAsync(r) && manager.ResidentCount==0,"Unused region unloaded");
            Throws<ObjectDisposedException>(()=>{var ignored=leases[63].Region;});
            using(var restored=await manager.AcquireAsync(r)) Check(restored.Region.GetPayload()[0]==9 && generator.Calls==1,"Saved region restored, not regenerated");
            Check(await manager.TryUnloadAsync(r),"Restored release");
        }
    }
    private static async Task Limits()
    {
        var generator=new BlockingGenerator(); var manager=Manager(new MemoryStore(),generator,Config(capacity:2,parallel:1));
        var a=manager.AcquireAsync(new RegionCoordinate(0,0)); await generator.Started.Task;
        var b=manager.AcquireAsync(new RegionCoordinate(1,0));
        await ThrowsAsync<InvalidOperationException>(async()=>{await manager.AcquireAsync(new RegionCoordinate(2,0));});
        Check(generator.Calls==1,"Preparation semaphore holds second region"); generator.Proceed.SetResult(true);
        var leases=await Task.WhenAll(a,b); Check(generator.Calls==2 && manager.ResidentCount==2,"Both admitted regions load");
        foreach(var lease in leases)lease.Dispose();
        Check(await manager.TryUnloadAsync(new RegionCoordinate(0,0)),"Release capacity");
        using(var third=await manager.AcquireAsync(new RegionCoordinate(2,0)))Check(third.Region!=null,"Capacity reused");
        await manager.TryUnloadAsync(new RegionCoordinate(1,0)); await manager.TryUnloadAsync(new RegionCoordinate(2,0));
    }
    private static async Task Failures()
    {
        var store=new MemoryStore(); var generator=new FlakyGenerator(); var manager=Manager(store,generator,Config(capacity:1)); var r=new RegionCoordinate();
        await ThrowsAsync<InvalidOperationException>(async()=>{await manager.AcquireAsync(r);}); Check(manager.ResidentCount==0,"Failed entry evicted");
        // Unchanged data is already stored: releasing it needs no write.
        var clean=await manager.AcquireAsync(r); clean.Dispose(); store.FailSave=true;
        Check(await manager.TryUnloadAsync(r) && manager.ResidentCount==0,"Unchanged region unloads without a write"); store.FailSave=false;
        var lease=await manager.AcquireAsync(r); manager.UpdatePayload(lease,new byte[]{4,5}); lease.Dispose(); store.FailSave=true;
        await ThrowsAsync<IOException>(async()=>{await manager.TryUnloadAsync(r);});
        Check(manager.ResidentCount==1 && manager.GetState(r)==RegionState.Inactive,"Failed save retains resident data");
        store.FailSave=false;
        using(var reacquired=await manager.AcquireAsync(r)) Check(manager.GetState(r)==RegionState.Active && reacquired.Region.GetPayload().SequenceEqual(new byte[]{4,5}),"Reacquired region is active again with its change");
        Check(await manager.TryUnloadAsync(r),"Retry unload succeeds");
    }
    private static async Task Restart()
    {
        await WithDatabase(async path=>
        {
            RunChild("write",path);
            RunChild("read",path);
            using(var store=Open(path))
            {
                var manager=Manager(store); using(var a=await manager.AcquireAsync(new RegionCoordinate(0,0)))
                using(var b=await manager.AcquireAsync(new RegionCoordinate(1,0)))
                {
                    Check(a.Region.GetPayload().SequenceEqual(new byte[]{7,8,9}),"Updated payload survived process restart");
                    Check(b.Region.GetPayload().Length==32,"Neighbor fixture survived");
                    Check(!await manager.TryUnloadAsync(a.Coordinate),"Loaded persistence has active ownership");
                }
                Check(await manager.TryUnloadAsync(new RegionCoordinate(0,0)),"Unload first neighbor");
                Check(await manager.TryUnloadAsync(new RegionCoordinate(1,0)),"Unload second neighbor");
            }
        });
    }
    private static async Task DatabaseValidation()
    {
        await WithDatabase(async path=>
        {
            var r=new RegionCoordinate(long.MinValue,long.MaxValue); var data=await new TestRegionGenerator().GenerateAsync(r,42);
            using(var store=Open(path)){await store.SaveAsync(data);Check((await store.LoadAsync(r)).GetPayload().SequenceEqual(data.GetPayload()),"Int64 DB keys");}
            Throws<InvalidOperationException>(()=>{using(var store=Open(path,Config(seed:43))) { }});
            Throws<InvalidOperationException>(()=>{using(var store=Open(path,Config("another"))) { }});
            Throws<InvalidOperationException>(()=>{using(var store=Open(path,generator:"fixture-v2")) { }});
            Throws<InvalidOperationException>(()=>{using(var store=Open(path,new WorldConfiguration("test-world",42,regionSize:1024))) { }});
            using(var connection=new SqliteConnection("Data Source="+path+";Pooling=False"))
            {
                connection.Open();
                using(var tx=connection.BeginTransaction()) using(var command=connection.CreateCommand())
                {command.Transaction=tx;command.CommandText="UPDATE iwe_region SET payload=X'00'";command.ExecuteNonQuery();tx.Rollback();}
            }
            using(var store=Open(path))Check((await store.LoadAsync(r)).GetPayload().SequenceEqual(data.GetPayload()),"Rolled-back data unchanged");
            Sql(path,"UPDATE iwe_region SET payload=X'00'");
            using(var store=Open(path))await ThrowsAsync<InvalidOperationException>(async()=>{await store.LoadAsync(r);});
            Sql(path,"UPDATE iwe_world SET schema_version=999");
            Throws<InvalidOperationException>(()=>{using(var store=Open(path)) { }});
            Sql(path,"UPDATE iwe_world SET schema_version=1; DROP TABLE iwe_region");
            Throws<InvalidOperationException>(()=>{using(var store=Open(path)) { }});
        });
    }
    private static async Task CrashRecovery()
    {
        await WithDatabase(async path=>
        {
            var data=await new TestRegionGenerator().GenerateAsync(new RegionCoordinate(0,0),42);
            using(var store=Open(path))await store.SaveAsync(data);
            using(var process=StartChild("crash",path))
            {
                var signal=process.StandardOutput.ReadLineAsync();
                if(await Task.WhenAny(signal,Task.Delay(10000))!=signal){process.Kill();throw new Exception("Child transaction did not start");}
                Check(await signal=="TRANSACTION_OPEN","Kill occurs during open transaction");
                process.Kill();Check(process.WaitForExit(10000),"Killed child exited");
            }
            using(var store=Open(path))Check((await store.LoadAsync(new RegionCoordinate())).GetPayload().SequenceEqual(data.GetPayload()),"SQLite recovers prior committed bytes after process kill");
        });
    }
    private static void Sql(string path,string sql)
    {using(var connection=new SqliteConnection("Data Source="+path+";Pooling=False")){connection.Open();using(var command=connection.CreateCommand()){command.CommandText=sql;command.ExecuteNonQuery();}}}
    private static async Task WithDatabase(Func<string,Task> test)
    {
        string dir=Path.Combine(Path.GetTempPath(),"iwe-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{await test(Path.Combine(dir,"world.sqlite"));}finally{SqliteConnection.ClearAllPools();Directory.Delete(dir,true);}
    }
    private static Process StartChild(string mode,string path)
    {
        var info=new ProcessStartInfo("mono",Quote(Assembly.GetExecutingAssembly().Location)+" "+mode+" "+Quote(path)) {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        return Process.Start(info);
    }
    private static string Quote(string value) {return "\""+value.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
    private static void RunChild(string mode,string path)
    {
        using(var process=StartChild(mode,path))
        {
            if(!process.WaitForExit(10000)){process.Kill();throw new Exception("Restart child timeout");}
            Check(process.ExitCode==0,"Child "+mode+": "+process.StandardError.ReadToEnd());
        }
    }
    private static async Task Child(string[] args)
    {
        string mode=args[0], path=args[1];
        if(mode=="crash")
        {
            using(var connection=new SqliteConnection("Data Source="+path+";Pooling=False"))
            {
                connection.Open();using(var tx=connection.BeginTransaction())using(var command=connection.CreateCommand())
                {command.Transaction=tx;command.CommandText="UPDATE iwe_region SET payload=X'00'";command.ExecuteNonQuery();Console.WriteLine("TRANSACTION_OPEN");Console.Out.Flush();await Task.Delay(30000);tx.Rollback();}
            }
            throw new Exception("Expected process kill");
        }
        using(var store=Open(path))
        {
            var manager=Manager(store,mode=="read"?(IWorldGenerator)new RejectGenerator():new TestRegionGenerator());
            using(var a=await manager.AcquireAsync(new RegionCoordinate(0,0)))using(var b=await manager.AcquireAsync(new RegionCoordinate(1,0)))
            {
                if(mode=="write")manager.UpdatePayload(a,new byte[]{7,8,9});
                else{Check(a.Region.GetPayload().SequenceEqual(new byte[]{7,8,9}),"Restored payload");Check(b.Region.GetPayload().Length==32,"Restored adjacent fixture");}
            }
            Check(await manager.TryUnloadAsync(new RegionCoordinate(0,0)),"Child unload a");Check(await manager.TryUnloadAsync(new RegionCoordinate(1,0)),"Child unload b");
        }
    }
    private sealed class Log:IWorldLog{public int Errors;public void Error(string message,Exception error){Interlocked.Increment(ref Errors);}}
    private sealed class Listener:IWorldEventListener{private readonly Action<WorldEvent> handler;public Listener(Action<WorldEvent> handler){this.handler=handler;}public void OnWorldEvent(WorldEvent message){handler(message);}}
    private sealed class MemoryStore:IWorldPersistenceProvider
    {
        private readonly Dictionary<RegionCoordinate,WorldRegion> data=new Dictionary<RegionCoordinate,WorldRegion>();public int Saves;public bool FailSave;
        public Task<WorldRegion> LoadAsync(RegionCoordinate region){lock(data){WorldRegion found;return Task.FromResult(data.TryGetValue(region,out found)?found:null);}}
        public Task SaveAsync(WorldRegion region){lock(data){if(FailSave)throw new IOException("injected save failure");data[region.Coordinate]=region;Saves++;return Task.FromResult(0);}}
    }
    private sealed class BlockingGenerator:IWorldGenerator
    {
        public readonly TaskCompletionSource<bool> Started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously),Proceed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);public int Calls;
        public string Version{get{return "fixture-v1";}}
        public async Task<WorldRegion> GenerateAsync(RegionCoordinate region,long seed){Interlocked.Increment(ref Calls);Started.TrySetResult(true);await Proceed.Task;return await new TestRegionGenerator().GenerateAsync(region,seed);}
    }
    private sealed class FlakyGenerator:IWorldGenerator
    {
        private int calls;public string Version{get{return "fixture-v1";}}
        public Task<WorldRegion> GenerateAsync(RegionCoordinate region,long seed){if(Interlocked.Increment(ref calls)==1)throw new InvalidOperationException("injected generation failure");return new TestRegionGenerator().GenerateAsync(region,seed);}
    }
    private sealed class RejectGenerator:IWorldGenerator
    {public string Version{get{return "fixture-v1";}}public Task<WorldRegion> GenerateAsync(RegionCoordinate region,long seed){throw new Exception("Unexpected regeneration on restart");}}
}
