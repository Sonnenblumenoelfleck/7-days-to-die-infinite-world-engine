using System;
using System.Collections.Generic;
using System.Globalization;
namespace InfiniteWorld.Core
{
 public enum WorldAvailability { WaitingForData,NativeReady,ClientReady,RequiresNativeMapping }
 /// <summary>Checked address translation, independent of bootstrap dimensions. No engine origin is moved by this type.</summary>
 public sealed class NativeCoordinateWindow
 {
  public const int MinimumNativeBlock=short.MinValue*16,NativeBlockLimit=(short.MaxValue+1)*16;
  public readonly ChunkCoordinate GlobalOrigin;public readonly long Epoch;
  public NativeCoordinateWindow(ChunkCoordinate origin,long epoch){if(epoch<1)throw new ArgumentOutOfRangeException("epoch");GlobalOrigin=origin;Epoch=epoch;}
  public bool TryProject(ChunkCoordinate global,out int x,out int z){decimal dx=(decimal)global.X-GlobalOrigin.X,dz=(decimal)global.Z-GlobalOrigin.Z;x=z=0;if(dx<short.MinValue||dx>short.MaxValue||dz<short.MinValue||dz>short.MaxValue)return false;x=(int)dx;z=(int)dz;return true;}
  public ChunkCoordinate Restore(int x,int z,long epoch){if(epoch!=Epoch||x<short.MinValue||x>short.MaxValue||z<short.MinValue||z>short.MaxValue)throw new ArgumentException("Unknown mapping epoch or native coordinate.");return new ChunkCoordinate(checked((long)((decimal)GlobalOrigin.X+x)),checked((long)((decimal)GlobalOrigin.Z+z)));}
  public bool DirectNativePersistence{get{return GlobalOrigin.X==0&&GlobalOrigin.Z==0;}}
 }
 public sealed class IweInfiniteWorld
 {
  public const string Configuration="IWE-INFINITE-1\nchunkSize=16\nregionSize=512\ninterestRadius=3\nmaxDesiredChunks=1024\nmaxClients=16\nnativeMapping=identity-int16\n";
  public const string GeneratorIdentity="m6-native-v1";
  // Configuration is stored in every world and names the values of its first version; it is an identity and must not change.
  // These limits are the ones in force. They bound memory and work, not the world. The game itself allows fewer players.
  public const int MaximumActors=64,MaximumDesiredChunks=MaximumActors*49;
  private sealed class Actor{public ChunkCoordinate Chunk;public int HeadingX,HeadingZ;}
  private sealed class Peer{public Guid Token=Guid.NewGuid();public int Sequence;public ChunkCoordinate Center;public long Until;}
  private readonly object gate=new object();private readonly Dictionary<string,Actor> actors=new Dictionary<string,Actor>();private readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>();
  private readonly Dictionary<ChunkCoordinate,int> desired=new Dictionary<ChunkCoordinate,int>();private readonly HashSet<ChunkCoordinate> ready=new HashSet<ChunkCoordinate>();private bool stopped,failed;
  public readonly string WorldId,Profile;public readonly long Seed;public readonly NativeCoordinateWindow NativeWindow;public readonly IInfiniteTerrainSource Terrain;
  public IweInfiniteWorld(string worldId,long seed,string profile,NativeCoordinateWindow window=null,IInfiniteTerrainSource terrain=null){if(!System.Text.RegularExpressions.Regex.IsMatch(worldId??"","^[A-Za-z0-9_-]{1,128}$")||string.IsNullOrWhiteSpace(profile))throw new ArgumentException("World identity required.");if(terrain!=null&&(terrain.Seed!=seed||terrain.Fingerprint!=profile))throw new ArgumentException("Terrain identity mismatch.");WorldId=worldId;Seed=seed;Profile=profile;Terrain=terrain;NativeWindow=window??new NativeCoordinateWindow(new ChunkCoordinate(0,0),1);}
  public bool IsValid(WorldPosition position){return true;}
  /// <summary>The source asks the game, which has locks of its own. It is therefore called without holding ours.</summary>
  public WorldAvailability NativeAvailability(WorldPosition p,Func<ChunkCoordinate,bool> source)
  {
   if(source==null)throw new ArgumentNullException("source");lock(gate)if(stopped||failed)return WorldAvailability.WaitingForData;
   var center=ChunkAt(p);for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++){var c=new ChunkCoordinate(checked(center.X+x),checked(center.Z+z));int nx,nz;if(!NativeWindow.TryProject(c,out nx,out nz))return WorldAvailability.RequiresNativeMapping;if(!source(c))return WorldAvailability.WaitingForData;}
   lock(gate)return stopped||failed?WorldAvailability.WaitingForData:WorldAvailability.NativeReady;
  }

  public static ChunkCoordinate ChunkAt(WorldPosition p){return new ChunkCoordinate(CoordinateConverter.FloorDivide(p.X,16),CoordinateConverter.FloorDivide(p.Z,16));}
  public static RegionCoordinate RegionAt(ChunkCoordinate c){return new RegionCoordinate(CoordinateConverter.FloorDivide(c.X,32),CoordinateConverter.FloorDivide(c.Z,32));}
  public string PersistenceAddress(ChunkCoordinate c){var r=RegionAt(c);return WorldId+"/"+r.X.ToString(CultureInfo.InvariantCulture)+"/"+r.Z.ToString(CultureInfo.InvariantCulture)+"/"+CoordinateConverter.PositiveRemainder(c.X,32).ToString(CultureInfo.InvariantCulture)+"/"+CoordinateConverter.PositiveRemainder(c.Z,32).ToString(CultureInfo.InvariantCulture);}
  public void SetActor(string id,WorldPosition position,int headingX=0,int headingZ=0)
  {
   if(string.IsNullOrWhiteSpace(id)||Math.Abs((long)headingX)>1||Math.Abs((long)headingZ)>1)throw new ArgumentException("Invalid actor.");
   lock(gate)
   {
    if(stopped)throw new InvalidOperationException("World stopped.");Actor old;bool known=actors.TryGetValue(id,out old);if(!known&&actors.Count>=MaximumActors)throw new InvalidOperationException("Actor budget reached.");var chunk=ChunkAt(position);
    if(known&&old.Chunk.Equals(chunk)){if(old.HeadingX!=headingX||old.HeadingZ!=headingZ){old.HeadingX=headingX;old.HeadingZ=headingZ;ordered=null;}return;}
    Place(id,new Actor{Chunk=chunk,HeadingX=headingX,HeadingZ=headingZ});
   }
  }
  // Counts only the surroundings of the player who moved. Null removes the player. Caller holds the lock.
  private void Place(string id,Actor next){Actor old;if(actors.TryGetValue(id,out old)){if(ReferenceEquals(old,next))return;Refer(old.Chunk,-1);actors.Remove(id);}if(next!=null){actors.Add(id,next);Refer(next.Chunk,1);}ordered=null;}
  private static readonly long firstChunk=CoordinateConverter.FloorDivide(long.MinValue,16),lastChunk=CoordinateConverter.FloorDivide(long.MaxValue,16);
  private void Refer(ChunkCoordinate center,int change)
  {
   for(int z=-3;z<=3;z++)for(int x=-3;x<=3;x++)
   {
    long cx=center.X+x,cz=center.Z+z;if(cx<firstChunk||cx>lastChunk||cz<firstChunk||cz>lastChunk)continue;
    var c=new ChunkCoordinate(cx,cz);int refs;desired.TryGetValue(c,out refs);refs+=change;if(refs>0)desired[c]=refs;else{desired.Remove(c);ready.Remove(c);}
   }
  }
  public void RemoveActor(string id){lock(gate){Place(id,null);peers.Remove(id);}}
  public int DesiredCount{get{lock(gate)return desired.Count;}}public int ReadyCount{get{lock(gate)return ready.Count;}}
  public int References(ChunkCoordinate c){lock(gate){int n;return desired.TryGetValue(c,out n)?n:0;}}
  // Asked several times per second; only movement changes the answer.
  private ChunkCoordinate[] ordered;
  public ChunkCoordinate[] Desired(){lock(gate){if(ordered==null){var list=new List<KeyValuePair<long,ChunkCoordinate>>(desired.Count);foreach(var c in desired.Keys)list.Add(new KeyValuePair<long,ChunkCoordinate>(Priority(c),c));list.Sort((a,b)=>{int p=a.Key.CompareTo(b.Key);if(p!=0)return p;p=a.Value.X.CompareTo(b.Value.X);return p!=0?p:a.Value.Z.CompareTo(b.Value.Z);});ordered=new ChunkCoordinate[list.Count];for(int i=0;i<ordered.Length;i++)ordered[i]=list[i].Value;}return (ChunkCoordinate[])ordered.Clone();}}
  // Chunk coordinates lie within 2^60, so the sums below cannot overflow.
  private long Priority(ChunkCoordinate c){long best=long.MaxValue;foreach(var a in actors.Values){long x=c.X-a.Chunk.X,z=c.Z-a.Chunk.Z;ulong far=(ulong)Math.Abs(x)+(ulong)Math.Abs(z);if(far>=(1UL<<60))continue;long d=(long)far*4-Math.Sign(x)*a.HeadingX-Math.Sign(z)*a.HeadingZ;if(d<best)best=d;}return best;}
  public void Observe(ChunkCoordinate c,bool available){lock(gate){if(!desired.ContainsKey(c))return;if(available)ready.Add(c);else ready.Remove(c);}}
  public bool NeighborhoodReady(ChunkCoordinate c,int radius=1){lock(gate){if(stopped||failed||radius<0||radius>3)return false;for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++){decimal cx=(decimal)c.X+x,cz=(decimal)c.Z+z;if(cx<long.MinValue||cx>long.MaxValue||cz<long.MinValue||cz>long.MaxValue||!ready.Contains(new ChunkCoordinate((long)cx,(long)cz)))return false;}return true;}}
  public WorldAvailability Availability(WorldPosition p){int x,z;if(!NativeWindow.TryProject(ChunkAt(p),out x,out z))return WorldAvailability.RequiresNativeMapping;return NeighborhoodReady(ChunkAt(p))?WorldAvailability.NativeReady:WorldAvailability.WaitingForData;}
  public Guid ConnectActor(string id,WorldPosition position,string world,string profile)
  {lock(gate){if(stopped||failed||world!=WorldId||profile!=Profile)throw new InvalidOperationException("Unmatched actor/world/profile.");Actor previous;bool existed=actors.TryGetValue(id,out previous);try{SetActor(id,position);return Connect(id,world,profile);}catch{if(id!=null)Place(id,existed?previous:null);throw;}}}
  public Guid Connect(string id,string world,string profile){lock(gate){if(stopped||failed||world!=WorldId||profile!=Profile||!actors.ContainsKey(id))throw new InvalidOperationException("Unmatched actor/world/profile.");Peer p;if(peers.TryGetValue(id,out p))return p.Token;if(peers.Count>=MaximumActors)throw new InvalidOperationException("Peer budget reached.");p=new Peer();peers.Add(id,p);return p.Token;}}
  public bool Confirm(string id,Guid token,int revision,int sequence,ChunkCoordinate center,bool collisionReady,long now){lock(gate){Peer p;Actor a;if(!peers.TryGetValue(id,out p)||!actors.TryGetValue(id,out a)||p.Token!=token||revision!=NativeWindow.Epoch||sequence<=p.Sequence)return false;p.Sequence=sequence;p.Until=0;if(!collisionReady||now<0||now>long.MaxValue-2000||Math.Abs((decimal)a.Chunk.X-center.X)>2||Math.Abs((decimal)a.Chunk.Z-center.Z)>2||!NeighborhoodReady(center,2))return false;p.Center=center;p.Until=now+2000;return true;}}
  public bool Allows(string id,WorldPosition position,long now){lock(gate){Peer p;if(now<0||!peers.TryGetValue(id,out p)||now>=p.Until)return false;var c=ChunkAt(position);return Math.Abs((decimal)c.X-p.Center.X)<=1&&Math.Abs((decimal)c.Z-p.Center.Z)<=1&&NeighborhoodReady(c);}}
  public void Fail(){lock(gate){failed=true;foreach(var p in peers.Values)p.Until=0;}}
  public void Stop(){lock(gate){stopped=true;actors.Clear();peers.Clear();desired.Clear();ready.Clear();ordered=null;}}
 }
}
