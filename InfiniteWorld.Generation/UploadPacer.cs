using System;
namespace InfiniteWorld.Generation
{
 /// <summary>
 /// Decides how many meshes the main thread hands over in one picture. It learns from the measured times what a mesh of a given size costs on this
 /// computer and starts none that would not fit any more. One per picture always passes, so that nothing waits for ever.
 /// </summary>
 public sealed class UploadPacer
 {
  private const double Fade=.98;private double n,x,y,xx,xy,budget,spent;private int done;
  public double Spent{get{return spent;}}public double Budget{get{return budget;}}
  public void Begin(double milliseconds){if(double.IsNaN(milliseconds)||milliseconds<0)throw new ArgumentOutOfRangeException("milliseconds");budget=milliseconds;spent=0;done=0;}
  /// <summary>Expected milliseconds: a fixed part and one per byte, fitted to the last measurements, older ones counting less.</summary>
  public double Expected(long bytes)
  {
   if(n<=0)return 0;double spread=n*xx-x*x,mean=y/n;if(spread<=1e-9*Math.Max(1,n*xx))return mean;double each=(n*xy-x*y)/spread;if(each<0)return mean;double once=(y-each*x)/n;if(once<0){once=0;each=x>0?y/x:0;}return once+each*(bytes/1024.0);
  }
  public bool Next(long bytes){return done==0||spent+Expected(bytes)<=budget;}
  public void Done(long bytes,double milliseconds)
  {
   if(double.IsNaN(milliseconds)||milliseconds<0)return;done++;spent+=milliseconds;double k=bytes/1024.0;n=n*Fade+1;x=x*Fade+k;y=y*Fade+milliseconds;xx=xx*Fade+k*k;xy=xy*Fade+k*milliseconds;
  }
  /// <summary>Work of this picture that belongs to no mesh.</summary>
  public void Also(double milliseconds){spent+=Math.Max(0,milliseconds);}
 }
}
