using System;
using System.Collections.Generic;
namespace InfiniteWorld.Core
{
 public enum PlayableAreaState { Unknown,Planned,Preparing,Ready,Playable,Releasing }
 /// <summary>Finite corridor admission. A region remains partial until all 1024 native chunks are certified.</summary>
 public sealed class PlayableAreaAuthority
 {
  public const string Configuration="IWE-PLAYABLE-1\nminX=1888\nmaxX=2112\nminZ=-64\nmaxZ=64\nhaloChunks=1\n";
  public const string Identity="m5b-corridor-v1";
  public const int MinX=1888,MaxX=2112,MinZ=-64,MaxZ=64,RequiredChunks=160;
  private sealed class Peer{public Guid Token=Guid.NewGuid();public int LastSequence;public int X,Z;public long Until;}
  private readonly object gate=new object();private readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>(StringComparer.Ordinal);private HashSet<ChunkCoordinate> ready=new HashSet<ChunkCoordinate>();
  private readonly bool enabled;private readonly string world,profile;private bool failed,stopped,planned;private int revision=1;
  public PlayableAreaAuthority(bool enabled,string world,string profile){if(string.IsNullOrEmpty(world)||string.IsNullOrEmpty(profile))throw new ArgumentException("World and profile required.");this.enabled=enabled;this.world=world;this.profile=profile;}
  public static bool Contains(long x,long z){return x>=MinX&&x<MaxX&&z>=MinZ&&z<MaxZ;}
  public static bool Required(long x,long z){return x>=117&&x<=132&&z>=-5&&z<=4;}
  public int Revision{get{lock(gate)return revision;}}
  public int ReadyChunks{get{lock(gate)return ready.Count;}}
  public void Plan(){lock(gate){if(enabled&&!stopped)planned=true;}}
  public void Observe(IEnumerable<ChunkCoordinate> chunks,bool fatal)
  {lock(gate){var next=new HashSet<ChunkCoordinate>();foreach(var c in chunks){if(!Required(c.X,c.Z))throw new ArgumentException("Unexpected native chunk.");next.Add(c);}if(ready.Count==RequiredChunks&&next.Count!=RequiredChunks||fatal&&!failed){revision=checked(revision+1);foreach(var p in peers.Values){p.Until=0;p.LastSequence=0;}}ready=next;failed|=fatal;}}
  public Guid Connect(string client,string worldId,string fingerprint)
  {lock(gate){if(!enabled||stopped||worldId!=world||fingerprint!=profile||string.IsNullOrEmpty(client))throw new InvalidOperationException("Admission identity mismatch or disabled.");if(peers.ContainsKey(client))return peers[client].Token;if(peers.Count>=16)throw new InvalidOperationException("Admission peer budget.");var p=new Peer();peers.Add(client,p);return p.Token;}}
  public bool Confirm(string client,Guid token,int version,int sequence,long cx,long cz,bool collisionReady,long now)
  {lock(gate){Peer p;if(!peers.TryGetValue(client,out p)||p.Token!=token||version!=revision||sequence<=p.LastSequence)return false;p.LastSequence=sequence;p.Until=0;if(!collisionReady||!IsReady()||cx<118||cx>131||cz< -4||cz>3||now<0||now>long.MaxValue-2000)return false;p.X=(int)cx;p.Z=(int)cz;p.Until=now+2000;return true;}}
  private bool IsReady(){return enabled&&planned&&!stopped&&!failed&&ready.Count==RequiredChunks;}
  public bool Allows(string client,long x,long z,long now)
  {lock(gate){if(!Contains(x,z)||!IsReady()||now<0)return false;Peer p;if(!peers.TryGetValue(client,out p)||p.Until<=now)return false;long cx=x/16,cz=CoordinateConverter.FloorDivide(z,16);return Math.Abs(cx-p.X)<=1&&Math.Abs(cz-p.Z)<=1;}}
  public bool AnyAllows(long x,long z,long now){lock(gate){foreach(var id in peers.Keys)if(Allows(id,x,z,now))return true;return false;}}
  public PlayableAreaState State(long now){lock(gate){if(stopped)return PlayableAreaState.Releasing;if(!enabled||!planned)return PlayableAreaState.Unknown;if(!IsReady())return ready.Count==0?PlayableAreaState.Planned:PlayableAreaState.Preparing;foreach(var p in peers.Values)if(p.Until>now)return PlayableAreaState.Playable;return PlayableAreaState.Ready;}}
  public int PlayableChunks(long now){lock(gate){var chunks=new HashSet<ChunkCoordinate>();if(IsReady())foreach(var p in peers.Values)if(p.Until>now)for(int z=p.Z-1;z<=p.Z+1;z++)for(int x=p.X-1;x<=p.X+1;x++)if(x>=118&&x<=131&&z>=-4&&z<=3)chunks.Add(new ChunkCoordinate(x,z));return chunks.Count;}}
  public int RegionReadyChunks(long rx,long rz){lock(gate){int n=0;foreach(var c in ready)if(CoordinateConverter.FloorDivide(c.X,32)==rx&&CoordinateConverter.FloorDivide(c.Z,32)==rz)n++;return n;}}
  public void Disconnect(string client){lock(gate)peers.Remove(client);}
  public void Stop(){lock(gate){stopped=true;peers.Clear();ready.Clear();}}
 }
}
