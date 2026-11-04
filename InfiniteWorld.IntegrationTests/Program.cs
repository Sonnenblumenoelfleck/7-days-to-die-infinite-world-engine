using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using InfiniteWorld.Core;
using InfiniteWorld.Hosting;
using InfiniteWorld.Persistence;
using InfiniteWorld.Protocol;
using Mono.Data.Sqlite;

class Program
{
    static int checks;
    static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){checks++;return;}throw new Exception("Expected "+typeof(T).Name);}
    static int Main(){try{Run().GetAwaiter().GetResult();return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
    static async Task Run()
    {
        var inbox=new HandshakeInbox(8);
        var identity=new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v1","world");
        var accepted=await Task.WhenAll(Enumerable.Range(0,64).Select(i=>Task.Run(()=>inbox.Enqueue(identity,true,i))));
        Check(accepted.Count(v=>v)==8,"Concurrent inbox admission is bounded");
        int received=0;Check(inbox.Drain((peer,reply,context)=>{Check(ReferenceEquals(peer,identity) && reply && context is int,"Immutable message handoff");received++;},4)==4,"Per-frame inbox budget");
        Check(inbox.Drain((peer,reply,context)=>received++)==4 && received==8,"Remaining messages drained");
        Check(inbox.Enqueue(identity,false,null),"Inbox capacity reused");inbox.Clear();Check(inbox.Drain((peer,reply,context)=>received++)==0,"World-end inbox cleanup");
        Codec();Console.WriteLine("PASS bounded handshake payload codec (no game transport)");
        string folder=Path.Combine(Path.GetTempPath(),"iwe-hosting-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            var config=new WorldConfiguration("Navezgane/IWE_Integration",123);
            var messages=new List<string>();var log=new TestLog();string file=Path.Combine(folder,"state.sqlite");
            Func<IWorldPersistenceProvider> open=()=>new SqliteWorldPersistence(()=>new SqliteConnection("Data Source="+file+";Pooling=False"),config,"fixture-v1");
            var session=new ServerWorldSession(config,open,log,messages.Add);
            var start=session.StartAsync();Check(ReferenceEquals(start,session.StartAsync()),"Shared startup task");await start;
            Check(session.Manager.ResidentCount==2 && session.CurrentRun==1,"Real manager initialized two fixtures");
            Check(session.CommittedRunAtStart==0,"Initial world has no previous session");
            var stop=session.StopAsync();Check(ReferenceEquals(stop,session.StopAsync()),"Shared shutdown task");await stop;
            Check(session.Manager.ResidentCount==0,"Shutdown drains every owned lease and region");
            Throws<InvalidOperationException>(()=>session.StartAsync());
            var restarted=new ServerWorldSession(config,open,log,messages.Add);await restarted.StartAsync();
            Check(restarted.CommittedRunAtStart==1 && restarted.CurrentRun==2,"Lifecycle commit survived provider restart");await restarted.StopAsync();
            Check(messages.Any(m=>m.Contains("SESSION_SAVED committedRun=2")),"Second shutdown confirmed commit");
            var raced=new ServerWorldSession(config,open,log,messages.Add);var pending=raced.StartAsync();var stopping=raced.StopAsync();await Task.WhenAll(pending,stopping);
            Check(raced.Manager.ResidentCount==0 && raced.CurrentRun==3,"Shutdown waits for in-flight startup/persistence");
            int opens=0;var empty=new ServerWorldSession(config,()=>{opens++;return open();},log,messages.Add);await empty.StopAsync();
            Check(opens==0,"No database is opened when shutdown precedes world start");
            var failed=new ServerWorldSession(config,()=>{throw new IOException("injected open error");},log,messages.Add);
            try{await failed.StartAsync();throw new Exception("Expected open failure");}catch(IOException){checks++;}
            await failed.StopAsync();Check(log.Errors==1,"Failed initialization is logged and shutdown drains safely");
            var failingStore=new FailingStore();var failedSave=new ServerWorldSession(config,()=>failingStore,log,messages.Add);await failedSave.StartAsync();failingStore.Fail=true;
            try{await failedSave.StopAsync();throw new Exception("Expected failed shutdown save");}catch(IOException){checks++;}
            Check(failingStore.Disposed,"Failed shutdown save disposes database without claiming success");
            Console.WriteLine("PASS session startup, shutdown, restart, races and failure cleanup");
        }
        finally{SqliteConnection.ClearAllPools();Directory.Delete(folder,true);}
        Console.WriteLine("PASS integration unit tests, "+checks+" assertions; game/network tests are separate");
    }
    static void Codec()
    {
        var local=new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v1","world");
        foreach(bool reply in new[]{false,true})using(var stream=new MemoryStream())
        {
            HandshakeCodec.Write(new BinaryWriter(stream),local,reply);Check(stream.Length<128,"Small bounded packet");stream.Position=0;
            bool response;var decoded=HandshakeCodec.Read(new BinaryReader(stream),out response);local.RequireCompatible(decoded);
            Check(response==reply && decoded.WorldId=="world" && stream.Position==stream.Length,"Identity payload roundtrip");
        }
        foreach(byte length in new byte[]{0,129,255})
            Throws<InvalidDataException>(()=>{using(var stream=new MemoryStream(new byte[]{0,1,0,0,0,length})){bool response;HandshakeCodec.Read(new BinaryReader(stream),out response);}});
        Throws<EndOfStreamException>(()=>{using(var stream=new MemoryStream(new byte[]{0,1,0,0,0,5,65})){bool response;HandshakeCodec.Read(new BinaryReader(stream),out response);}});
        Throws<DecoderFallbackException>(()=>{using(var stream=new MemoryStream(new byte[]{0,1,0,0,0,1,255})){bool response;HandshakeCodec.Read(new BinaryReader(stream),out response);}});
        Throws<InvalidDataException>(()=>{using(var stream=new MemoryStream())HandshakeCodec.Write(new BinaryWriter(stream),new CompatibilityIdentity("3.4.0","0.1.0",1,"fixture-v1",new string('a',129)),false);});
    }
    sealed class TestLog:IWorldLog{public int Errors;public void Error(string message,Exception error){Errors++;}}
    sealed class FailingStore:IWorldPersistenceProvider,IDisposable
    {
        public bool Fail,Disposed;
        public Task<WorldRegion> LoadAsync(RegionCoordinate region){return Task.FromResult<WorldRegion>(null);}
        public Task SaveAsync(WorldRegion region){if(Fail)throw new IOException("injected save failure");return Task.FromResult(0);}
        public void Dispose(){Disposed=true;}
    }
}
