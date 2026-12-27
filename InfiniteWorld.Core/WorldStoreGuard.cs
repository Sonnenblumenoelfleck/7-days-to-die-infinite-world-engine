using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>New: nothing of this world exists yet. Creating: the first start was interrupted before any world data was accepted.
 /// Existing: the database is there. Missing: the world has run, its database is gone. Unclear: neither can be shown.</summary>
 public enum WorldStoreState{New,Creating,Existing,Missing,Unclear}
 public sealed class WorldStoreDecision
 {
  public WorldStoreState State;public bool Authorized;public string World,Folder,Database;public string[] Evidence;
  /// <summary>Only a new or never completed world, or an operator's written order, may start with an empty database.</summary>
  public bool MayCreate{get{return State==WorldStoreState.New||State==WorldStoreState.Creating||Authorized;}}
  public bool MayOpen{get{return MayCreate||State==WorldStoreState.Existing;}}
  public string Line(){return "IWE_WORLD_STORE state="+State+" world="+FaultLog.Value(World)+" mayCreate="+MayCreate+" mayOpen="+MayOpen+" authorized="+Authorized+" evidence="+FaultLog.Value(Evidence.Length==0?"none":string.Join(",",Evidence))+" database="+FaultLog.Value(Database);}
  public string Recovery(){return "World "+World+": the IWE database is "+(State==WorldStoreState.Missing?"missing although the world has run before":"in a state that cannot be identified")+". Nothing was created, changed or deleted. 1. Stop the server. 2. Restore "+Database+" from the backup; move leftover "+WorldStoreGuard.DatabaseName+"-wal and -shm files away first, they belong to the lost file. "+
   "3. Only if there is no backup and the loss of the IWE world data is accepted: write the single line \""+WorldStoreGuard.Order(World)+"\" into "+Path.Combine(Folder,WorldStoreGuard.OrderName)+". Evidence: "+(Evidence.Length==0?"none":string.Join(", ",Evidence))+".";}
 }
 public sealed class WorldStoreException:Exception{public readonly WorldStoreDecision Decision;public WorldStoreException(WorldStoreDecision decision):base(decision.Recovery()){Decision=decision;}}
 /// <summary>Decides whether the database of a world may be created. A journal file next to it is written before the first creation and
 /// completed before the world accepts data, so an interrupted first start can be told from a lost database. Reads only, unless said otherwise.</summary>
 public static class WorldStoreGuard
 {
  public const string DatabaseName="world.sqlite",JournalName="world.state",OrderName="recover-world-database.txt";
  private const string Header="IWE-WORLD-STATE-1";
  public static string Order(string world){return "create-empty-database "+world;}
  private static void RequireWorld(string world){if(string.IsNullOrWhiteSpace(world)||world.IndexOfAny(new[]{'\n','\r'})>=0)throw new ArgumentException("World identity required.");}
  /// <summary>traces: further places that prove an earlier run, name to finding. A place that cannot be read counts as unclear, never as empty.</summary>
  public static WorldStoreDecision Inspect(string folder,string world,IEnumerable<KeyValuePair<string,Func<bool>>> traces=null)
  {
   RequireWorld(world);string database=Path.Combine(folder,DatabaseName),journal=Path.Combine(folder,JournalName);var evidence=new List<string>();bool unclear=false,creating=false;
   Action<string,Func<bool>> trace=(name,find)=>{try{if(find())evidence.Add(name);}catch(Exception e)when(FaultPolicy.Handleable(e)){unclear=true;evidence.Add(name+"-unreadable");}};
   try
   {
    if(File.Exists(journal))
    {
     var lines=File.ReadAllLines(journal);if(lines.Length<3||lines[0]!=Header||lines[1]!="creating"&&lines[1]!="ready"){unclear=true;evidence.Add("journal-damaged");}
     else if(lines[2]!=world){unclear=true;evidence.Add("journal-of-another-world");}else if(lines[1]=="ready")evidence.Add("journal-ready");else creating=true;
    }
   }
   catch(Exception e)when(FaultPolicy.Handleable(e)){unclear=true;evidence.Add("journal-unreadable");}
   bool present=File.Exists(database),blank=present&&new FileInfo(database).Length==0;
   trace("write-ahead-log",()=>File.Exists(database+"-wal")||File.Exists(database+"-shm"));
   trace("run-history",()=>{string file=Path.Combine(folder,"game-versions.log");if(!File.Exists(file))return false;if(!File.ReadAllLines(file).Any(l=>l.Split('\t').Length==4))throw new InvalidDataException("no complete entry");return true;});
   if(traces!=null)foreach(var t in traces)trace(t.Key,t.Value);
   bool log=evidence.Contains("write-ahead-log");var decision=new WorldStoreDecision{World=world,Folder=folder,Database=database,Evidence=evidence.ToArray()};
   // The journal says "creating" until the database is complete, and no world data is accepted before. Whatever else exists then came from the interrupted start.
   if(creating&&!unclear&&(present||!log))decision.State=WorldStoreState.Creating;
   else if(present&&!blank)decision.State=WorldStoreState.Existing;// other files cannot make a readable database worthless; its own identity is checked when it is opened
   else if(unclear||blank&&evidence.Count==0)decision.State=WorldStoreState.Unclear;
   else decision.State=evidence.Count>0?WorldStoreState.Missing:WorldStoreState.New;
   // Leftovers of a lost database would be mixed into a new one, therefore the order does not cover them.
   if((decision.State==WorldStoreState.Missing||decision.State==WorldStoreState.Unclear)&&!log)decision.Authorized=Ordered(folder,world);
   return decision;
  }
  private static bool Ordered(string folder,string world){try{string file=Path.Combine(folder,OrderName);return File.Exists(file)&&new FileInfo(file).Length<4096&&File.ReadAllText(file).Trim()==Order(world);}catch(Exception e)when(FaultPolicy.Handleable(e)){return false;}}
  /// <summary>Durable note before the first creation. An order is used up first: it can never act a second time.</summary>
  public static void Begin(WorldStoreDecision decision)
  {
   if(!decision.MayCreate)throw new WorldStoreException(decision);Directory.CreateDirectory(decision.Folder);
   if(decision.Authorized)File.Move(Path.Combine(decision.Folder,OrderName),Path.Combine(decision.Folder,OrderName+".used-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff",CultureInfo.InvariantCulture)));
   Write(decision,"creating");
  }
  /// <summary>The database exists and is complete. From now on its absence is a loss. Also adds the journal to worlds from before it existed.</summary>
  public static void Complete(WorldStoreDecision decision)
  {
   string file=Path.Combine(decision.Folder,JournalName);if(File.Exists(file)){var l=File.ReadAllLines(file);if(l.Length>2&&l[0]==Header&&l[1]=="ready"&&l[2]==decision.World)return;}Write(decision,"ready");
  }
  private static void Write(WorldStoreDecision d,string phase){RequireWorld(d.World);AtomicFile.WriteText(Path.Combine(d.Folder,JournalName),string.Join("\n",Header,phase,d.World,DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture))+"\n");}
  /// <summary>Opens or creates as decided. open(true) may set up an empty database, open(false) must refuse one.</summary>
  public static T Open<T>(WorldStoreDecision decision,Func<bool,T> open,Action<Exception> journalFailed=null)where T:class
  {
   if(!decision.MayOpen)throw new WorldStoreException(decision);if(decision.MayCreate)Begin(decision);var store=open(decision.MayCreate);
   try{Complete(decision);}
   catch(Exception e)when(FaultPolicy.Handleable(e)){if(!decision.MayCreate){if(journalFailed!=null)journalFailed(e);return store;}var d=store as IDisposable;if(d!=null)d.Dispose();throw;}
   return store;
  }
 }
}
