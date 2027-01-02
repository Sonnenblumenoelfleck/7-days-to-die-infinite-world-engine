using System;using System.Collections.Generic;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>The parts of IWE that touch the game. Critical ones decide whether an IWE world may run at all;
 /// the others are switched off one by one.</summary>
 public enum GameCapability
 {
  ModRuntime,NetworkSync,TerrainGeneration,WorldCoordinates,ChunkAccess,PrefabPlacement,
  DistantView,ViewDistance,TerrainRendering,WorldMap,Minimap,PoiMenu,Gameplay,Seasons,FuelStill,SeedReturn,BloodMoon,Fullscreen,ServerAdministration,Diagnostics
 }
 /// <summary>One native method IWE attaches to. Strict: IWE relies on what the original body does, or replaces it, so changed code
 /// needs a review. Otherwise only the call, its arguments and its result matter.</summary>
 public sealed class GamePatch
 {
  public readonly GameCapability Capability;public readonly bool Strict,Recorded;public readonly string Roles,Signature;
  /// <summary>recorded: the native code was reviewed and its fingerprint is part of the profile of the reviewed game versions.</summary>
  public GamePatch(GameCapability capability,bool strict,string roles,string signature,bool recorded=true){Recorded=recorded;Capability=capability;Strict=strict;Roles=roles;Signature=signature;}
  public bool For(string role){return Roles=="both"||Roles==role;}
 }
 /// <summary>A value the compiler copied from the game into the mod. It is wrong without any error if the game renumbers it.</summary>
 public sealed class InlinedValue
 {
  public readonly GameCapability Capability;public readonly string Type,Name;public readonly long Value;
  public InlinedValue(GameCapability capability,string type,string name,long value){Capability=capability;Type=type;Name=name;Value=value;}
 }
 public static class GameCapabilities
 {
  /// <summary>Raised whenever the meaning of the checks or the catalogue changes.</summary>
  public const int AdapterVersion=3;
  /// <summary>Always used by the bridge. Without a single comparison for them the check itself has failed.</summary>
  public static readonly GameCapability[] Evidence={GameCapability.NetworkSync,GameCapability.ChunkAccess};
  public static bool Critical(GameCapability c){return c<GameCapability.DistantView;}
  public static string Requirement(GameCapability c)
  {
   switch(c)
   {
    case GameCapability.ModRuntime:return "mod loader, lifecycle events, preferences and paths";
    case GameCapability.NetworkSync:return "package base class, discovery and sending";
    case GameCapability.TerrainGeneration:return "native generation calls IWE for height, biome, density and surface; decoration writes the planned blocks";
    case GameCapability.WorldCoordinates:return "bounds, spawn and movement checks ask IWE outside the finite world";
    case GameCapability.ChunkAccess:return "chunk identity, loaded chunks and block access";
    case GameCapability.PrefabPlacement:return "prefab loading, placement and point of interest records";
    case GameCapability.DistantView:return "distant terrain, buildings and changed blocks beyond the loaded chunks";
    case GameCapability.ViewDistance:return "loaded chunk distances above 12: spawn negotiation and chunk rings";
    case GameCapability.TerrainRendering:return "near terrain colours outside the finite splat map";
    case GameCapability.WorldMap:return "map window outside the finite world";
    case GameCapability.Minimap:return "round map in the HUD";
    case GameCapability.Gameplay:return "hordes, animals, vehicles and water outside the finite world";
    case GameCapability.Seasons:return "optional seasons: temperature, weather, animal activity, farming, heating and body temperature";
    case GameCapability.FuelStill:return "fire, work and contents of the fuel still";
    case GameCapability.SeedReturn:return "seed of a growing plant that a player destroys";
    case GameCapability.BloodMoon:return "day of the next blood moon";
    case GameCapability.PoiMenu:return "list and teleport entry of IWE places";
    case GameCapability.Fullscreen:return "Linux window mode";
    case GameCapability.ServerAdministration:return "dashboard bridge";
    default:return "HUD, probes and logs";
   }
  }
  private static readonly Dictionary<string,GameCapability> owners=Owners();
  private static Dictionary<string,GameCapability> Owners()
  {
   var map=new Dictionary<string,GameCapability>(StringComparer.Ordinal);
   Action<GameCapability,string> add=(c,names)=>{foreach(string name in names.Split(' '))map.Add(name,c);};
   add(GameCapability.ModRuntime,"RuntimeGuard GameLog StandaloneWorldIntegration ServerMod ClientMod InlinedGameValues");
   add(GameCapability.NetworkSync,"IweHelloPackage IwePlayablePackage IwePoiPackage IweStaticBlocksPackage IweViewDistancePackage PeerFaults NativePoiSync");
   add(GameCapability.TerrainGeneration,"CoherentTerrainMod AdvancedWorldAdapter NativeBiomeConsistency NativeHydrology NativeFeatureDecorator NativeFeatures MapRoadColors");
   add(GameCapability.WorldCoordinates,"InfiniteNativeWorldAdapter PlayableCorridorAdapter MultiplayerClientContext");
   add(GameCapability.ChunkAccess,"NativeWorldObserver");
   add(GameCapability.PrefabPlacement,"CityPoiRegistry NativeVanillaPoi NativePrefabs NativeTraders");
   add(GameCapability.DistantView,"StaticBlockLodService StaticLodPendingException StaticBlockSource BuildingTones StaticObjectLod StaticBlockProxies StaticMeshCache NativeChunkMesher ChunkFill MeshTangents NearMesh PackedMesh NearGround NearPiece VanillaLodMaterials DistantWater TreeImpostors ProceduralDistantRenderer CoherentDistantAdapter DistantViewCamera RadialFog BuildingLodOwnership LodClientSettings LodGraphicsController XUiC_IweLodSettings NativeViewOption XUiC_IweNativeViewOption");
   add(GameCapability.ViewDistance,"NativeChunkStreaming NativeViewChange");
   add(GameCapability.TerrainRendering,"NativeTerrainRendering NativeTerrainMaskBinding");
   add(GameCapability.WorldMap,"InfiniteMapAdapter VanillaTerrainMap");
   add(GameCapability.Minimap,"HudMinimap NativeMapSymbols MinimapOptions XUiC_IweMinimapSettings");
   add(GameCapability.Gameplay,"NativeGameplay");
   add(GameCapability.Seasons,"Seasons IweSeasonPackage IweFarmPackage IweClimatePackage SeasonServer WeatherServer NativeSeasons NativeWeather NativeFarming NativeFarmWorld FarmBlocks NativeBodies BodyView SeasonView SeasonFoliage FarmHud FarmViewOptions XUiC_IweFarmSettings");
   add(GameCapability.FuelStill,"NativeStill");
   add(GameCapability.SeedReturn,"SeedOffice IweSeedPackage NativeSeeds");
   add(GameCapability.BloodMoon,"Moon MoonServer NativeMoon");
   add(GameCapability.Fullscreen,"LinuxFullscreenCoordinator");
   add(GameCapability.ServerAdministration,"GameAdmin");
   add(GameCapability.Diagnostics,"IweDebugHud IweDebugHudMod DamageDiagnostics PlayerPositionDiagnostics BoundaryDiagnostics TerrainMod LodUiProbe");
   return map;
  }
  /// <summary>Capability of an IWE class, by its outermost type. Null for an unlisted one, which is then treated as critical.</summary>
  public static GameCapability? Owner(string type)
  {
   GameCapability c;string name=type.Substring(type.LastIndexOf('.')+1);int nested=name.IndexOfAny(new[]{'/','+'});if(nested>=0)name=name.Substring(0,nested);
   if(owners.TryGetValue(name,out c))return c;if(name.EndsWith("Probe",StringComparison.Ordinal))return GameCapability.Diagnostics;return null;
  }
  private static GamePatch P(GameCapability c,bool strict,string roles,string signature){return new GamePatch(c,strict,roles,signature);}
  // New: found by its exact signature, but its native code has not been reviewed yet. Never for a critical capability.
  private static GamePatch N(GameCapability c,string roles,string signature){return new GamePatch(c,false,roles,signature,false);}
  /// <summary>Every native method IWE may attach to. RuntimeGuard refuses all others.</summary>
  public static readonly GamePatch[] Patches=
  {
   P(GameCapability.TerrainGeneration,true,"both","System.Void ChunkProviderGenerateWorld::generateTerrain(World,Chunk,GameRandom)"),
   P(GameCapability.TerrainGeneration,true,"both","System.Void ChunkProviderGenerateWorld::generateTerrain(World,Chunk,GameRandom,Vector3i,Vector3i,System.Boolean,System.Boolean)"),
   P(GameCapability.TerrainGeneration,true,"both","System.Single ChunkProviderGenerateWorldFromRaw::GetHeight(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,false,"both","System.Void TerrainFromRaw::Init(HeightMap,IBiomeProvider,System.Int32)"),
   P(GameCapability.TerrainGeneration,true,"both","System.Void TerrainFromRaw::fillDensityInBlock(Chunk,System.Int32,System.Int32,System.Int32,BlockValue)"),
   P(GameCapability.TerrainGeneration,true,"both","System.SByte TerrainFromRaw::GetDensityAt(System.Int32,System.Int32,System.Int32,BiomeDefinition,System.Single)"),
   P(GameCapability.TerrainGeneration,true,"both","System.Byte TerrainFromRaw::GetTerrainHeightByteAt(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,true,"both","System.Single TerrainFromRaw::GetTerrainHeightAt(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,false,"both","System.Void WorldBiomeProviderFromImage::.ctor(System.String,System.String,WorldBiomes,System.Int32)"),
   P(GameCapability.TerrainGeneration,false,"both","System.Void WorldBiomeProviderFromImage::Init(System.Int32,System.String,WorldBiomes,System.String,System.String)"),
   P(GameCapability.TerrainGeneration,true,"both","BiomeDefinition WorldBiomeProviderFromImage::GetBiomeAt(System.Int32,System.Int32,System.Single&)"),
   P(GameCapability.TerrainGeneration,true,"both","BiomeDefinition WorldBiomeProviderFromImage::GetBiomeAt(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,true,"both","BiomeDefinition WorldBiomeProviderFromImage::GetBiomeOrSubAt(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,true,"both","BlockValue WorldBiomeProviderFromImage::GetTopmostBlockValue(System.Int32,System.Int32)"),
   P(GameCapability.TerrainGeneration,true,"both","BiomeIntensity Chunk::GetBiomeIntensity(System.Int32,System.Int32)"),
   P(GameCapability.WorldCoordinates,false,"both","System.Single World::InBoundsForPlayersPercent(UnityEngine.Vector3)"),
   P(GameCapability.WorldCoordinates,false,"both","System.Boolean World::IsPositionInBounds(UnityEngine.Vector3)"),
   P(GameCapability.WorldCoordinates,false,"both","System.Single WorldBiomeProviderFromImage::GetRadiationAt(System.Int32,System.Int32)"),
   P(GameCapability.WorldCoordinates,true,"both","UnityEngine.Vector3 World::ClampToValidWorldPos(UnityEngine.Vector3)"),
   P(GameCapability.WorldCoordinates,true,"client","System.Void EntityPlayerLocal::WorldBoundsUpdate()"),
   P(GameCapability.WorldCoordinates,false,"client","System.Boolean EntityPlayerLocal::canEntityMove()"),
   P(GameCapability.DistantView,true,"both","System.Void UnityDistantTerrain::Init(UnityEngine.GameObject,UnityDistantTerrain/Config,System.Int32,UnityEngine.Material,UnityEngine.Material,System.Int32,System.Byte[],ITileArea`1<System.Single[0...,0...]>,TileArea`1<UnityEngine.Color32[]>,TileArea`1<UnityEngine.Color32[]>,TileArea`1<UnityEngine.Color32[]>)"),
   P(GameCapability.DistantView,false,"both","System.Void GameManager::ChangeBlocks(PlatformUserIdentifierAbs,System.Collections.Generic.List`1<BlockChangeInfo>)"),
   P(GameCapability.DistantView,false,"both","System.Void WaterSimulationApplyChanges::ApplyChanges(Chunk,System.Collections.Generic.Dictionary`2<System.Int32,WaterValue>)"),
   P(GameCapability.DistantView,false,"client","System.Void PrefabLODManager::UpdatePrefabsAround(System.Collections.Generic.Dictionary`2<System.Int32,PrefabInstance>,System.Collections.Generic.Dictionary`2<System.Int32,PrefabInstance>)"),
   P(GameCapability.DistantView,false,"client","System.Void PrefabLODManager::FrameUpdate()"),
   P(GameCapability.ViewDistance,true,"both","System.Void GameManager::RequestToSpawn(System.Int32)"),
   P(GameCapability.ViewDistance,true,"both","System.Void GameManager::RequestToSpawnPlayer(ClientInfo,System.Int32,PlayerProfile,System.Int32)"),
   P(GameCapability.ViewDistance,true,"both","System.Void GameManager::PlayerId(System.Int32,System.Int32,PlayerDataFile,System.Int32)"),
   P(GameCapability.ViewDistance,true,"both","System.Void ChunkManager::.ctor()"),
   P(GameCapability.ViewDistance,true,"both","System.Void ChunkManager::Init(World)"),
   P(GameCapability.TerrainRendering,true,"client","System.Void VoxelMeshTerrain::GetColorForTexId(Transvoxel/BuildVertex&)"),
   P(GameCapability.TerrainRendering,true,"client","System.Int32 ChunkGameObject::copyToMesh(System.Int32)"),
   N(GameCapability.Gameplay,"both","System.Boolean World::GetWorldExtent(Vector3i&,Vector3i&)"),
   N(GameCapability.Gameplay,"both","System.Boolean World::AdjustBoundsForPlayers(UnityEngine.Vector3&,System.Single)"),
   N(GameCapability.Gameplay,"both","System.Boolean AIDirectorHordeComponent::FindOnGroundPos(UnityEngine.Vector3&)"),
   N(GameCapability.Gameplay,"both","System.Void EntityVehicle::CheckPosition()"),
   N(GameCapability.Gameplay,"both","System.Boolean WaterSimulationNative::IsChunkInWorldBounds(Chunk)"),
   P(GameCapability.Gameplay,false,"server","System.Void World::SpawnEntityInWorld(Entity)"),
   P(GameCapability.Seasons,false,"server","System.Void WeatherManager/BiomeWeather::FrameUpdate(System.Boolean)"),
   N(GameCapability.Seasons,"server","System.Void BlockPlantGrowing::addScheduledTick(WorldBase,Vector3i)"),
   N(GameCapability.Seasons,"server","System.Boolean BlockPlantGrowing::UpdateTick(WorldBase,Vector3i,BlockValue,System.Boolean,System.UInt64,GameRandom)"),
   N(GameCapability.FuelStill,"both","System.Boolean TileEntityWorkstation::HandleFuel(World,System.Single)"),
   N(GameCapability.FuelStill,"both","System.Void TileEntityWorkstation::HandleRecipeQueue(System.Single)"),
   N(GameCapability.FuelStill,"both","System.Void TileEntityWorkstation::ReplacedBy(BlockValue,BlockValue,TileEntity)"),
   N(GameCapability.SeedReturn,"client","System.Void GameUtils::HarvestOnAttack(ItemActionData,System.Collections.Generic.Dictionary`2<System.String,ItemActionAttack/Bonuses>)"),
   N(GameCapability.BloodMoon,"server","System.Void AIDirectorBloodMoonComponent::CalcNextDay(System.Boolean)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::PositionMapAt(UnityEngine.Vector3)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::DragMap(UnityEngine.Vector2)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::updateFullMap()"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::SendMapPositionToServer()"),
   P(GameCapability.WorldMap,true,"client","UnityEngine.Vector3 XUiC_MapArea::worldPosToScreenPos(UnityEngine.Vector3)"),
   P(GameCapability.WorldMap,true,"client","UnityEngine.Vector3 XUiC_MapArea::screenPosToWorldPos(UnityEngine.Vector3,System.Boolean)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::Update(System.Single)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::Cleanup()"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::teleportPlayerOnMap(UnityEngine.Vector3)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::OnWaypointCreated(System.String)"),
   P(GameCapability.WorldMap,true,"client","System.Void XUiC_MapArea::OnSetWaypoint()"),
   P(GameCapability.PoiMenu,true,"client","System.Void XUiC_PoiList::OnOpen()"),
   P(GameCapability.PoiMenu,true,"client","System.Void XUiC_PoiTeleportMenu::EntryPressed(XUiC_PoiList/PoiListEntry)"),
   P(GameCapability.Fullscreen,true,"client","System.Void Platform.Shared.PlatformApplicationStandalone::SetResolution(System.Int32,System.Int32,UnityEngine.FullScreenMode)"),
   P(GameCapability.Diagnostics,false,"both","System.Void World::SetBlocksRPC(System.Collections.Generic.List`1<BlockChangeInfo>)"),
   P(GameCapability.Diagnostics,false,"both","System.Boolean World::CanPlaceBlockAt(Vector3i,PersistentPlayerData,System.Boolean)"),
   P(GameCapability.Diagnostics,false,"both","System.Boolean Block::CanPlaceBlockAt(WorldBase,Vector3i,BlockValue,System.Boolean)"),
   P(GameCapability.Diagnostics,false,"both","System.Void NetPackageSetBlock::ProcessPackage(World,GameManager)"),
   P(GameCapability.Diagnostics,false,"both","System.Void EntityPlayer::CheckPosition()"),
   P(GameCapability.Diagnostics,false,"both","System.Void NetPackageEntityPosAndRot::ProcessPackage(World,GameManager)"),
   P(GameCapability.Diagnostics,false,"both","System.Void PlayerDataFile::ToPlayer(EntityPlayer,StreamModeRead)"),
   P(GameCapability.Diagnostics,false,"both","System.Void PlayerDataFile::FromPlayer(EntityPlayer,StreamModeWrite)"),
   P(GameCapability.Diagnostics,false,"both","System.Void PlayerDataFile::Load(System.String,System.String)"),
   P(GameCapability.Diagnostics,false,"both","System.Void PlayerDataFile::Save(System.String,System.String)"),
   P(GameCapability.Diagnostics,false,"both","System.Int32 Block::OnBlockDamaged(WorldBase,BlockValueRef,BlockValue,System.Int32,System.Int32,ItemActionAttack/AttackHitInfo,System.Boolean,System.Boolean,System.Int32)"),
   P(GameCapability.Diagnostics,false,"both","System.Void ItemActionAttack::Hit(WorldRayHitInfo,System.Int32,EnumDamageTypes,System.Single,System.Single,System.Single,System.Single,System.Single,System.Single,System.String,DamageMultiplier,System.Collections.Generic.List`1<System.String>,ItemActionAttack/AttackHitInfo,System.Int32,System.Int32,System.Single,ItemActionAttack,System.Collections.Generic.Dictionary`2<System.String,ItemActionAttack/Bonuses>,ItemActionAttack/EnumAttackMode,System.Collections.Generic.Dictionary`2<System.String,System.String>,System.Int32,ItemValue,System.Boolean,System.Boolean,System.Boolean,System.Collections.Generic.Dictionary`2<System.String,System.Single>)"),
   P(GameCapability.Diagnostics,false,"client","System.Void GameManager::ShowTooltip(EntityPlayerLocal,System.String,System.Boolean,System.Boolean,System.Single)"),
   P(GameCapability.Diagnostics,false,"client","System.Boolean BlockToolSelection::ExecuteUseAction(ItemInventoryData,System.Boolean,PlayerActionsLocal)"),
   P(GameCapability.Diagnostics,false,"client","System.Boolean BlockToolSelection::PlaceBlock(ItemInventoryData,BlockPlacement/Result,ItemInventoryData,Block,BlockValue)"),
   P(GameCapability.Diagnostics,false,"client","System.Void ItemActionPlaceAsBlock::ExecuteAction(ItemActionData,System.Boolean)"),
   P(GameCapability.Diagnostics,false,"client","System.Void vp_FPController::AddForce(System.Single,System.Single,System.Single)"),
  };
 }
}
