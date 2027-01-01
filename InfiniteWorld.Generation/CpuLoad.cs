using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// What the processor did during the last moment, as shares of time. A low frame rate alone does not say whether background work is the reason: the
 /// graphics card may be, or the game itself. NaN stands for a number this system does not tell.
 /// </summary>
 public sealed class CpuLoad
 {
  /// <summary>The main thread could have run, but every core was taken. This is the harm background work does.</summary>
  public double Waited=double.NaN;
  /// <summary>The main thread was on a core. Far below 1 it waits for the graphics card, VSync or the limiter.</summary>
  public double Working=double.NaN;
  /// <summary>Of all logical cores, used by this program.</summary>
  public double Machine=double.NaN;
  public bool Known{get{return !double.IsNaN(Waited)||!double.IsNaN(Machine);}}
  /// <summary>Background work takes cores that the main thread needs.</summary>
  public bool Crowded{get{return double.IsNaN(Waited)?Machine>.85:Waited>.04;}}
  /// <summary>The main thread spends a good part of every picture waiting for something other than a core.</summary>
  public bool Idle{get{return Working<.75;}}
  [StructLayout(LayoutKind.Sequential)]private struct Spec{public long Seconds,Nano;}
  [DllImport("libc")]private static extern int clock_gettime(int which,out Spec time);
  private const int OfProcess=2,OfThread=3;private readonly bool linux;private bool failed,begun;private double at,cpu,queue,process;private double every=.5;
  public CpuLoad(){linux=Environment.OSVersion.Platform==PlatformID.Unix&&IntPtr.Size==8&&File.Exists("/proc/thread-self/schedstat");}
  /// <summary>Always from the same thread, the one to be watched. Looks twice a second, otherwise returns at once.</summary>
  public void Sample(double now)
  {
   if(failed||begun&&now-at<every&&now>=at)return;
   try
   {
    double c=double.NaN,q=double.NaN,p;if(linux){c=Clock(OfThread);p=Clock(OfProcess);q=long.Parse(File.ReadAllText("/proc/thread-self/schedstat").Split(' ')[1],CultureInfo.InvariantCulture)/1e9;}else using(var me=Process.GetCurrentProcess())p=me.TotalProcessorTime.TotalSeconds;
    double span=now-at;if(begun&&span>0&&span<5){Working=Share(c-cpu,span);Waited=Share(q-queue,span);Machine=Share(p-process,span*Environment.ProcessorCount);}
    begun=true;at=now;cpu=c;queue=q;process=p;
   }
   // Without numbers the budget decides by the frame time alone, as before.
   catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is FormatException||e is IndexOutOfRangeException||e is DllNotFoundException||e is EntryPointNotFoundException||e is NotSupportedException||e is InvalidOperationException||e is System.ComponentModel.Win32Exception){failed=true;Waited=Working=Machine=double.NaN;}
  }
  private static double Share(double used,double span){return double.IsNaN(used)?used:Math.Max(0,Math.Min(1,used/span));}
  private static double Clock(int which){Spec t;if(clock_gettime(which,out t)!=0)throw new NotSupportedException();return t.Seconds+t.Nano/1e9;}
  public override string ToString(){Func<double,string> f=v=>double.IsNaN(v)?"?":v.ToString("F2",CultureInfo.InvariantCulture);return "mainWorking="+f(Working)+" mainWaitsForCore="+f(Waited)+" coresUsed="+f(Machine);}
 }
}
