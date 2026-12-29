// Development only, see ProbeRunner.cs.
using System;using System.Collections;using System.IO;using System.Linq;using System.Reflection;using System.Text;using System.Threading;
/// <summary>If the game thread stands still for longer than three seconds, writes what every thread of the server is doing and how much it computes.</summary>
internal static class StallWatch
{
 private static long beat;private static bool started;private static volatile bool ended;
 public static void End(){ended=true;}
 public static void Beat(){Interlocked.Exchange(ref beat,DateTime.UtcNow.Ticks);if(started)return;started=true;new Thread(Watch){IsBackground=true,Name="stall watch"}.Start();}
 private static void Watch()
 {
  string path=Environment.GetEnvironmentVariable("IWE_NATIVE_PROBE_REPORT")+".stacks";var all=typeof(Thread).GetMethod("Mono_GetStackTraces",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);int left=6;
  while(left>0&&!ended)
  {
   Thread.Sleep(1000);if(ended)return;double still=(DateTime.UtcNow.Ticks-Interlocked.Read(ref beat))/1e7;if(still<3)continue;left--;
   try
   {
    var b=new StringBuilder("=== still for "+still.ToString("F1")+" s\n");long before=Cpu();Thread.Sleep(1000);b.Append("cores in use "+((Cpu()-before)/100.0).ToString("F2")+"\n");int free,io,most,min;ThreadPool.GetAvailableThreads(out free,out io);ThreadPool.GetMaxThreads(out most,out io);ThreadPool.GetMinThreads(out min,out io);b.Append("pool busy "+(most-free)+" min "+min+" max "+most+"\n");
    foreach(DictionaryEntry e in(IDictionary)all.Invoke(null,null)){var t=(Thread)e.Key;string text=e.Value.ToString();if(text.IndexOf("InfiniteWorld",StringComparison.Ordinal)<0&&!t.IsThreadPoolThread)continue;b.Append("--- thread "+t.ManagedThreadId+" "+t.Name+" pool="+t.IsThreadPoolThread+" "+t.ThreadState+"\n"+text+"\n");}
    File.AppendAllText(path,b.ToString());
   }
   catch(Exception x){File.AppendAllText(path,x+"\n");}
  }
 }
 /// <summary>Clock ticks (1/100 s) of the process so far.</summary>
 private static long Cpu(){string s=File.ReadAllText("/proc/self/stat");var f=s.Substring(s.LastIndexOf(')')+2).Split(' ');return long.Parse(f[11])+long.Parse(f[12]);}
}
