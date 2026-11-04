using System;
namespace InfiniteWorld.Core
{
 public struct InfiniteTerrainPoint
 {public readonly float Height;public readonly byte Biome;public readonly string Material;public InfiniteTerrainPoint(float height,byte biome,string material){Height=height;Biome=biome;Material=material;}}
 public interface IInfiniteTerrainSource
 {long Seed{get;}string Fingerprint{get;}InfiniteTerrainPoint Sample(WorldPosition position);sbyte Density(WorldPosition position,int y,bool terrain);}
 /// <summary>A client render projection, deliberately separate from server simulation/chunk addressing.</summary>
 public sealed class ClientRenderView
 {
  public readonly string ClientId;public readonly WorldPosition Origin;public readonly long Epoch;private readonly CoordinateConverter coordinates;
  public ClientRenderView(string clientId,WorldConfiguration world,WorldPosition origin,long epoch){if(string.IsNullOrEmpty(clientId)||epoch<1)throw new ArgumentException("Client identity/epoch required.");ClientId=clientId;Origin=origin;Epoch=epoch;coordinates=new CoordinateConverter(world);}
  public LocalWorldPosition Project(WorldPosition global){return coordinates.ToLocal(global,Origin);}
  public WorldPosition Restore(LocalWorldPosition local,long epoch){if(epoch!=Epoch)throw new ArgumentException("Stale render origin.");return coordinates.ToGlobal(local,Origin);}
 }
}
