using System;
using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 /// <summary>Correlated, expiring client view. Offers alone never grant passage.</summary>
 public sealed class InfiniteClientLease
 {
  private sealed class Request {public int Sequence,X,Z;public long Time;}
  private readonly Queue<Request> requests=new Queue<Request>();private Guid token;private int revision,sequence,accepted,x,z;private long until;
  public Guid Token{get{return token;}}public int Revision{get{return revision;}}
  public void Offer(Guid value,int version){if(value==Guid.Empty||version<1)throw new ArgumentException("Invalid offer.");if(token==value&&revision==version)return;token=value;revision=version;sequence=accepted=0;until=0;requests.Clear();}
  public int RequestReady(int cx,int cz,long now){if(token==Guid.Empty||now<0||sequence==int.MaxValue)throw new InvalidOperationException("No valid offer or sequence exhausted.");var r=new Request{Sequence=++sequence,X=cx,Z=cz,Time=now};if(requests.Count==4)requests.Dequeue();requests.Enqueue(r);return sequence;}
  public bool Grant(Guid value,int version,int seq,int cx,int cz,long now)
  {if(token!=value||revision!=version||seq<=accepted)return false;foreach(var r in requests)if(r.Sequence==seq&&r.X==cx&&r.Z==cz&&now>=r.Time&&now-r.Time<1000&&r.Time<=long.MaxValue-1500){accepted=seq;x=cx;z=cz;until=r.Time+1500;return true;}return false;}
  public bool Allows(long bx,long bz,long now){return token!=Guid.Empty&&now>=0&&now<until&&Math.Abs((decimal)CoordinateConverter.FloorDivide(bx,16)-x)<=1&&Math.Abs((decimal)CoordinateConverter.FloorDivide(bz,16)-z)<=1;}
  public void Revoke(){until=0;requests.Clear();}
  public void Clear(){Revoke();token=Guid.Empty;revision=sequence=accepted=0;}
 }
}
