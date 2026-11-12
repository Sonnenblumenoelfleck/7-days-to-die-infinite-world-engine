#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using HarmonyLib;using UnityEngine;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Keep native assets resident as fallback. Transfer entire connected POI footprints atomically.
 internal static class BuildingLodOwnership
 {
  private sealed class Hidden{public GameObject Object;public bool NativeVisible;}
  private static readonly Dictionary<int,Hidden> hidden=new Dictionary<int,Hidden>();private static readonly HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>(),proxies=new HashSet<ChunkCoordinate>();private static BuildingLodCoverage plan=new BuildingLodCoverage();private static float nextPlan;private static bool dirty=true,faulted;private static float retry;private static string error="none";private static Dictionary<string,PrefabInstance> preferred=new Dictionary<string,PrefabInstance>(StringComparer.Ordinal);private static int nativeInstances,uniqueIds,duplicateIds,hiddenModels;private static long switches;
  private static bool Enabled{get{return InfiniteNativeWorldAdapter.DiagnosticScope&&AdvancedWorldAdapter.Enabled&&LodClientSettings.Current.Enabled;}}
  public static string Diagnostics{get{return "buildingOwnershipError="+error+" nativeIweModels="+nativeInstances+" nativeUniqueGlobalPoiIds="+uniqueIds+" duplicateNativeGlobalPoiIds="+duplicateIds+" hiddenNativeModels="+hiddenModels+" blockOwnerIds="+plan.BlockOwners.Count+" completeBuildingGroups="+plan.CompleteGroups+" nativeFallbackGroups="+plan.NativeGroups+" pendingBuildingGroups="+plan.PendingGroups+" buildingOwnerSwitches="+switches;}}
  public static void Install(Harmony harmony){var method=AccessTools.Method(typeof(PrefabLODManager),"FrameUpdate");RuntimeGuard.RequirePatchTarget(method);harmony.Patch(method,postfix:new HarmonyMethod(typeof(BuildingLodOwnership),"Apply"));}
  public static void Publish(HashSet<ChunkCoordinate> nativeReady,HashSet<ChunkCoordinate> proxyReady)
  {
   if(!native.SetEquals(nativeReady)||!proxies.SetEquals(proxyReady)){native.Clear();native.UnionWith(nativeReady);proxies.Clear();proxies.UnionWith(proxyReady);dirty=true;}
   var manager=GameManager.Instance.prefabLODManager;if(manager!=null)Apply(manager);
  }
  public static bool NativeOwns(ChunkCoordinate chunk){return faulted||plan.NativeFallbackChunks.Contains(chunk);}
  public static void Apply(PrefabLODManager __instance)
  {
   if(faulted&&Time.realtimeSinceStartup<retry)return;try{ApplyCore(__instance);faulted=false;error="none";}catch(Exception failure){Restore();faulted=true;retry=Time.realtimeSinceStartup+1;error=failure.GetType().Name+":"+failure.Message;new GameLog().Error("BUILDING_LOD_OWNERSHIP_FAILED",failure);}
  }
  private static void ApplyCore(PrefabLODManager __instance)
  {
   if(!Enabled){Restore();return;}
   if(dirty||Time.realtimeSinceStartup>=nextPlan){dirty=false;nextPlan=Time.realtimeSinceStartup+.25f;var records=new Dictionary<string,PrefabInstance>(StringComparer.Ordinal);foreach(var row in NativePoiSync.LodInstances())records[row.Key]=row.Value;var ready=new HashSet<string>(StringComparer.Ordinal);
    foreach(var row in __instance.displayedPrefabs){var value=row.Value;string id=NativePoiSync.GlobalLodId(value.prefabInstance);if(id==null)continue;if(!records.ContainsKey(id))records[id]=value.prefabInstance;if(value.go==null||!object.ReferenceEquals(records[id],value.prefabInstance))continue;Hidden state;bool visible=value.go.activeInHierarchy||hidden.TryGetValue(value.go.GetInstanceID(),out state)&&state.NativeVisible;if(!visible)continue;var filters=value.go.GetComponentsInChildren<MeshFilter>(true);if(filters.Any(f=>f.sharedMesh!=null&&f.sharedMesh.vertexCount>0))ready.Add(id);}
    preferred=records;var footprints=new List<BuildingFootprint>();foreach(var row in records.OrderBy(r=>r.Key,StringComparer.Ordinal)){var p=row.Value;footprints.Add(new BuildingFootprint(row.Key,p.boundingBoxPosition.x,p.boundingBoxPosition.z,p.boundingBoxSize.x,p.boundingBoxSize.z));}var modified=new HashSet<ChunkCoordinate>();foreach(var row in StaticBlockLodService.KnownRevisions())if(row.Value>1)modified.Add(row.Key);var next=BuildingLodCoverage.Resolve(footprints.ToArray(),native,proxies,ready,modified);if(!next.BlockOwners.SetEquals(plan.BlockOwners))switches++;plan=next;
   }
   var ids=new HashSet<string>(StringComparer.Ordinal);nativeInstances=duplicateIds=hiddenModels=0;var live=new HashSet<int>();var nativeDrawn=new HashSet<string>(StringComparer.Ordinal);foreach(var row in __instance.displayedPrefabs){var p=row.Value;string id=NativePoiSync.GlobalLodId(p.prefabInstance);if(id==null||p.go==null)continue;nativeInstances++;if(!ids.Add(id))duplicateIds++;int key=p.go.GetInstanceID();live.Add(key);Hidden previous;PrefabInstance chosen;bool duplicate=preferred.TryGetValue(id,out chosen)&&!object.ReferenceEquals(chosen,p.prefabInstance)||!nativeDrawn.Add(id);if(plan.BlockOwners.Contains(id)||duplicate){if(!hidden.TryGetValue(key,out previous)||!object.ReferenceEquals(previous.Object,p.go)){previous=new Hidden{Object=p.go,NativeVisible=p.go.activeSelf};hidden[key]=previous;}else if(p.go.activeSelf)previous.NativeVisible=true;p.go.SetActive(false);hiddenModels++;}else if(hidden.TryGetValue(key,out previous)){p.go.SetActive(previous.NativeVisible);hidden.Remove(key);}}
   uniqueIds=ids.Count;foreach(int key in hidden.Keys.ToArray())if(hidden[key].Object==null||!live.Contains(key))hidden.Remove(key);
  }
  private static void Restore(){foreach(var item in hidden.Values)if(item.Object!=null)item.Object.SetActive(item.NativeVisible);hidden.Clear();plan=new BuildingLodCoverage();dirty=true;}
  public static void Reset(){Restore();native.Clear();proxies.Clear();preferred.Clear();faulted=false;error="none";}
 }
}
#endif
