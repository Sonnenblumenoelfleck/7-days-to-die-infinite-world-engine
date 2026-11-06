using System;using System.Collections.Generic;using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
 // Server-to-client public metadata only. No client requests or gameplay mutations.
 public sealed class IwePoiPackage:NetPackage
 {
  public PoiMetadataFrame Frame;public static Func<PoiMetadataFrame,bool> Received;
  private static readonly object gate=new object();private static readonly Queue<PoiMetadataFrame> inbox=new Queue<PoiMetadataFrame>();
  public static long Dropped,Applied;public static DateTime LastAppliedUtc;public static int Pending{get{lock(gate)return inbox.Count;}}
  public IwePoiPackage Setup(PoiMetadataFrame frame){frame.Validate();Frame=frame;return this;}
  public override void read(PooledBinaryReader r){Frame=PoiMetadataFrame.Read(r);}
  public override void write(PooledBinaryWriter w){base.write(w);Frame.Write(w);}
  public override void ProcessPackage(World world,GameManager callbacks){if(RuntimeGuard.Current==null||RuntimeGuard.Current.Role!="client"||Sender!=null||!IweHelloPackage.IsValidated(null)||Received==null)return;lock(gate){if(inbox.Count>=128){Dropped++;return;}inbox.Enqueue(Frame);}}
  public static void Pump(){for(int i=0;i<4;i++){PoiMetadataFrame frame;lock(gate){if(inbox.Count==0)return;frame=inbox.Peek();}var handler=Received;if(handler==null)return;bool accepted,failed=false;try{accepted=handler(frame);}catch(Exception e){Dropped++;accepted=true;failed=true;Log.Error("[IWE] POI_METADATA_FAILED "+e.GetType().Name+": "+e.Message);}if(!accepted)return;lock(gate){if(inbox.Count>0&&object.ReferenceEquals(inbox.Peek(),frame))inbox.Dequeue();}if(!failed){Applied++;LastAppliedUtc=DateTime.UtcNow;}}}
  public static void Clear(){lock(gate)inbox.Clear();}
 }
}
