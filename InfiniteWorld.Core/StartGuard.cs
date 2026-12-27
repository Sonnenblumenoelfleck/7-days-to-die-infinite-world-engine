using System;
using System.Collections.Generic;
using System.IO;
namespace InfiniteWorld.Core
{
 /// <summary>The game may load the same mod twice, for example from a copied folder. Patches and event handlers must exist once.</summary>
 public sealed class StartGuard
 {
  private readonly Dictionary<string,string> started;
  public StartGuard(Dictionary<string,string> started=null){this.started=started??new Dictionary<string,string>(StringComparer.Ordinal);}
  /// <summary>One table per process. A second copy of the mod has its own static fields, therefore the table belongs to the domain.</summary>
  public static StartGuard Process
  {
   get
   {
    const string name="IWE.Started";var domain=AppDomain.CurrentDomain;
    lock(domain){var table=domain.GetData(name)as Dictionary<string,string>;if(table==null)domain.SetData(name,table=new Dictionary<string,string>(StringComparer.Ordinal));return new StartGuard(table);}
   }
  }
  /// <summary>True for the first start. False for a repeated call from the same folder, which is ignored.
  /// Throws for a second copy, because it cannot be known which of both is the intended one.</summary>
  public bool Enter(string component,string folder)
  {
   if(string.IsNullOrWhiteSpace(component))throw new ArgumentException("Component required.");
   string path=string.IsNullOrEmpty(folder)?"":Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
   lock(started)
   {
    string first;if(!started.TryGetValue(component,out first)){started.Add(component,path);return true;}
    if(first==path)return false;throw new InvalidOperationException("IWE is installed twice: "+component+" in "+first+" and "+path+". Remove one of the folders.");
   }
  }
 }
 public enum SessionPhase{Stopped,Starting,Ready,Failed}
 /// <summary>Availability of the IWE world on the server. One lock decides: a start that finishes late can neither revive a world
 /// that is ending nor one that has been put into the safe state.</summary>
 public sealed class SessionGate
 {
  private readonly object gate=new object();private volatile SessionPhase phase=SessionPhase.Stopped;private object owner;
  public SessionPhase Phase{get{return phase;}}
  public void Starting(object session){if(session==null)throw new ArgumentNullException("session");lock(gate){owner=session;phase=SessionPhase.Starting;}}
  /// <summary>False when this session is no longer the starting one.</summary>
  public bool TryReady(object session){lock(gate){if(phase!=SessionPhase.Starting||!ReferenceEquals(owner,session))return false;phase=SessionPhase.Ready;return true;}}
  /// <summary>Final until the next start. The end of a world is not a failure and stays an end.</summary>
  public void Fail(){lock(gate)if(phase!=SessionPhase.Stopped)phase=SessionPhase.Failed;}
  public void Stop(){lock(gate){phase=SessionPhase.Stopped;owner=null;}}
 }
}
