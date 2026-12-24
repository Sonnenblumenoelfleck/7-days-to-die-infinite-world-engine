using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace InfiniteWorld.Admin.Core
{
    /// <summary>Filesystem/HMAC transport only. Native actions run exclusively in the caller's Pump method.</summary>
    public sealed class AdminMailbox : IDisposable
    {
        private readonly string root,instance;
        private readonly byte[] key;
        private readonly object gate=new object();
        private Snapshot latest;
        private readonly ConcurrentQueue<Command> queue=new ConcurrentQueue<Command>();
        private readonly ConcurrentQueue<CommandResult> results=new ConcurrentQueue<CommandResult>();
        private readonly Dictionary<string,long> seen=new Dictionary<string,long>();
        private readonly Task worker;
        private volatile bool stopping;
        private int queued;
        public long InvalidCommands,IoFailures;
        public AdminMailbox(string root,string instance)
        {this.root=root;this.instance=instance;key=AdminSecurity.Key(root);worker=Task.Run((Action)Work);}
        public void Publish(Snapshot snapshot){lock(gate)latest=snapshot;}
        public int Pending{get{return Volatile.Read(ref queued);}}
        public int Pump(Func<Command,CommandResult> execute)
        {
            int count=0;Command command;
            while(count<2 && queue.TryDequeue(out command))
            {
                Interlocked.Decrement(ref queued);count++;CommandResult result;
                try{AdminPolicy.Validate(command,instance,AdminSecurity.NowMs);result=execute(command);}
                catch(Exception ex){result=new CommandResult{Success=false,Status="rejected",Message=ex.Message};}
                result.Id=command.Id;result.Instance=instance;result.UtcMs=AdminSecurity.NowMs;results.Enqueue(result);
            }
            return count;
        }
        private void Work()
        {
            while(!stopping)
            {try{Cycle(true);}catch{Interlocked.Increment(ref IoFailures);}Thread.Sleep(100);}
            // No pending mutation executes after shutdown. Final offline snapshot/results can still be published.
            try{Cycle(false);}catch{Interlocked.Increment(ref IoFailures);}
        }
        private void Cycle(bool accept)
        {
            // One failed file must not cost the others. The final offline state and unanswered results are offered again in the next cycle.
            Snapshot current;lock(gate){current=latest;latest=null;}
            if(current!=null&&!Attempt(()=>AdminSecurity.AtomicWrite(Path.Combine(root,"snapshot.json"),AdminSecurity.Sign(current,key))))lock(gate)if(latest==null)latest=current;
            CommandResult result;while(results.TryPeek(out result)){var ready=result;if(!Attempt(()=>AdminSecurity.AtomicWrite(Path.Combine(root,"result-"+ready.Id+".json"),AdminSecurity.Sign(ready,key)))&&results.Count<=128)break;results.TryDequeue(out result);}
            if(!accept)return;
            long now=AdminSecurity.NowMs;
            foreach(var id in new List<string>(seen.Keys))if(seen[id]<now)seen.Remove(id);
            int read=0;
            foreach(var path in Directory.EnumerateFiles(root,"request-*.json"))
            {
                if(read++>=32 || Pending>=32)break;
                try
                {
                    var command=AdminSecurity.Verify<Command>(AdminSecurity.ReadBounded(path),key);AdminPolicy.Validate(command,instance,now);
                    if(Path.GetFileName(path)!="request-"+command.Id+".json" || seen.ContainsKey(command.Id) || seen.Count>=2048)throw new UnauthorizedAccessException("Duplicate or invalid command ID.");
                    seen.Add(command.Id,command.ExpiresUtcMs);Interlocked.Increment(ref queued);queue.Enqueue(command);
                }
                catch{Interlocked.Increment(ref InvalidCommands);}
                finally{Attempt(()=>File.Delete(path));}
            }
            // Bound result retention even if no dashboard consumes replies.
            int retained=0;
            foreach(var path in Directory.EnumerateFiles(root,"result-*.json"))
                if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddMinutes(-5) || retained++>=128)Attempt(()=>File.Delete(path));
        }
        private bool Attempt(Action work)
        {try{work();return true;}catch(IOException){}catch(UnauthorizedAccessException){}Interlocked.Increment(ref IoFailures);return false;}
        public void Dispose()
        {stopping=true;if(!worker.Wait(3000))throw new TimeoutException("Admin bridge worker did not finish.");}
    }
}
