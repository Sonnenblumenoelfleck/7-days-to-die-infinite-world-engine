#if IWE_TERRAIN_CLIENT
using System;using System.Collections.Generic;using System.Linq;using HarmonyLib;using UnityEngine;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Bridge;
namespace InfiniteWorld.Terrain.Experiment
{
 // Keep native assets resident as fallback. Transfer entire connected POI footprints atomically.
 internal static class BuildingLodOwnership
 {
  private sealed class Hidden{public GameObject Object;public bool NativeVisible;}
  private static readonly Dictionary<int,Hidden> hidden=new Dictionary<int,Hidden>();private static readonly HashSet<ChunkCoordinate> native=new HashSet<ChunkCoordinate>(),proxies=new HashSet<ChunkCoordinate>();private static BuildingLodCoverage plan=new BuildingLodCoverage();private static float nextPlan;private static bool dirty=true,faulted;private static float retry;private static string error="none";private static Dictionary<string,PrefabInstance> preferred=new Dictionary<string,PrefabInstance>(StringComparer.Ordinal);private static int nativeInstances,uniqueIds,duplicateIds,hiddenModels;private static long switches,rotationCorrections;private static int rotationMismatches;
  // What a model of the game consists of never changes after it was made; looking for its parts creates garbage and is done once.
  private sealed class Model{public GameObject Object;public MeshRenderer[] Parts;public bool Drawable;}
  private static readonly Dictionary<int,Model> models=new Dictionary<int,Model>();
  private static Model ModelOf(GameObject go)
  {
   int key=go.GetInstanceID();Model m;if(models.TryGetValue(key,out m)&&object.ReferenceEquals(m.Object,go))return m;
   m=new Model{Object=go,Parts=go.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.gameObject!=go).ToArray(),Drawable=go.GetComponentsInChildren<MeshFilter>(true).Any(f=>f.sharedMesh!=null&&f.sharedMesh.vertexCount>0)};models[key]=m;return m;
  }
  // The game places and switches its models once a second, and a new model appears when its file is read. Between those moments nothing here can
  // change, so a picture only compares what is there.
  private static HashSet<ChunkCoordinate> nativeSeen,proxySeen;private static KeyValuePair<ChunkCoordinate,long>[] revisionsSeen;private static long stateSeen;private static float updateSeen,settleUntil;private static Vector3 originSeen;private static long applied,skipped;
  private static long State(PrefabLODManager manager)
  {
   unchecked{long h=manager.displayedPrefabs.Count;foreach(var row in manager.displayedPrefabs){var go=row.Value.go;h=h*1000003+row.Key;h=h*1000003+(object.ReferenceEquals(go,null)?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(go)*2L+(go!=null&&go.activeSelf?1:0));}return h;}
  }
  private static bool Enabled{get{return InfiniteNativeWorldAdapter.DiagnosticScope&&AdvancedWorldAdapter.Enabled&&LodClientSettings.Current.Enabled;}}
  public static string Diagnostics{get{return "buildingRotationMismatches="+rotationMismatches+" rotationCorrections="+rotationCorrections+" buildingOwnershipError="+error+" nativeIweModels="+nativeInstances+" nativeUniqueGlobalPoiIds="+uniqueIds+" duplicateNativeGlobalPoiIds="+duplicateIds+" hiddenNativeModels="+hiddenModels+" ownershipRuns="+applied+" ownershipSkips="+skipped+" blockOwnerIds="+plan.BlockOwners.Count+" completeBuildingGroups="+plan.CompleteGroups+" nativeFallbackGroups="+plan.NativeGroups+" pendingBuildingGroups="+plan.PendingGroups+" buildingOwnerSwitches="+switches;}}
  public static void Install(Harmony harmony){var method=AccessTools.Method(typeof(PrefabLODManager),"FrameUpdate");RuntimeGuard.RequirePatchTarget(method);harmony.Patch(method,postfix:new HarmonyMethod(typeof(BuildingLodOwnership),"Apply"));}
  public static void Publish(HashSet<ChunkCoordinate> nativeReady,HashSet<ChunkCoordinate> proxyReady)
  {
   if(!object.ReferenceEquals(nativeReady,nativeSeen)||!object.ReferenceEquals(proxyReady,proxySeen)){nativeSeen=nativeReady;proxySeen=proxyReady;if(!native.SetEquals(nativeReady)||!proxies.SetEquals(proxyReady)){native.Clear();native.UnionWith(nativeReady);proxies.Clear();proxies.UnionWith(proxyReady);dirty=true;}}
   var manager=GameManager.Instance.prefabLODManager;if(manager!=null)Apply(manager);
  }
  public static bool NativeOwns(ChunkCoordinate chunk){return faulted||plan.NativeFallbackChunks.Contains(chunk);}
  /// <summary>Chunks where the game shows its own distant model of a building.</summary>
  public static HashSet<ChunkCoordinate> Fallback{get{return faulted?none:plan.NativeFallbackChunks;}}private static readonly HashSet<ChunkCoordinate> none=new HashSet<ChunkCoordinate>();
  public static void Apply(PrefabLODManager __instance)
  {
   if(faulted&&Time.realtimeSinceStartup<retry)return;try{ApplyCore(__instance);faulted=false;error="none";}catch(Exception failure){Restore();faulted=true;retry=Time.realtimeSinceStartup+1;error=failure.GetType().Name+":"+failure.Message;new GameLog().Error("BUILDING_LOD_OWNERSHIP_FAILED",failure);}
  }
  private static void ApplyCore(PrefabLODManager __instance)
  {
   if(!Enabled){if(hidden.Count>0||plan.BlockOwners.Count>0)Restore();return;}
   // An update time of zero means that the game has not finished its own work.
   float now=Time.realtimeSinceStartup;var revisions=StaticBlockLodService.KnownRevisions();if(originSeen!=Origin.position)settleUntil=now+1;if(!dirty&&now<nextPlan&&now>=settleUntil&&__instance.lastDisplayUpdate!=0&&__instance.lastDisplayUpdate==updateSeen&&object.ReferenceEquals(revisions,revisionsSeen)&&State(__instance)==stateSeen){skipped++;return;}
   applied++;updateSeen=__instance.lastDisplayUpdate;originSeen=Origin.position;if(!object.ReferenceEquals(revisions,revisionsSeen)){revisionsSeen=revisions;dirty=true;}
   if(dirty||now>=nextPlan){dirty=false;nextPlan=Time.realtimeSinceStartup+.25f;var records=new Dictionary<string,PrefabInstance>(StringComparer.Ordinal);foreach(var row in NativePoiSync.LodInstances())records[row.Key]=row.Value;var ready=new HashSet<string>(StringComparer.Ordinal);
    foreach(var row in __instance.displayedPrefabs){var value=row.Value;string id=NativePoiSync.GlobalLodId(value.prefabInstance);if(id==null)continue;if(!records.ContainsKey(id))records[id]=value.prefabInstance;if(value.go==null||!object.ReferenceEquals(records[id],value.prefabInstance))continue;Hidden state;bool visible=value.go.activeInHierarchy||hidden.TryGetValue(value.go.GetInstanceID(),out state)&&state.NativeVisible;if(!visible)continue;if(ModelOf(value.go).Drawable)ready.Add(id);}
    preferred=records;var footprints=new List<BuildingFootprint>();foreach(var row in records.OrderBy(r=>r.Key,StringComparer.Ordinal)){var p=row.Value;footprints.Add(new BuildingFootprint(row.Key,p.boundingBoxPosition.x,p.boundingBoxPosition.z,p.boundingBoxSize.x,p.boundingBoxSize.z));}var modified=new HashSet<ChunkCoordinate>();foreach(var row in revisions)if(row.Value>1)modified.Add(row.Key);var next=BuildingLodCoverage.Resolve(footprints.ToArray(),native,proxies,ready,modified);if(!next.BlockOwners.SetEquals(plan.BlockOwners))switches++;plan=next;
   }
   var ids=new HashSet<string>(StringComparer.Ordinal);nativeInstances=duplicateIds=hiddenModels=rotationMismatches=0;var live=new HashSet<int>();var nativeDrawn=new HashSet<string>(StringComparer.Ordinal);foreach(var row in __instance.displayedPrefabs){var p=row.Value;string id=NativePoiSync.GlobalLodId(p.prefabInstance);if(id==null||p.go==null)continue;// IWE templates use RotateY(false,r): native localRotation decreases,
   // while PrefabLODManager interprets instance.rotation in the opposite direction.
   var instance=p.prefabInstance;int visual=PrefabLodTransform.NativeVisualRotation(instance.rotation);var expected=Quaternion.Euler(0,PrefabLodTransform.YawDegrees(instance.rotation),0);var transform=p.go.transform;
   float cx=instance.boundingBoxSize.x*.5f,cz=instance.boundingBoxSize.z*.5f;
   float[] shiftX={-.5f,.5f,.5f,-.5f},shiftZ={-.5f,-.5f,.5f,.5f};
   decimal gx=(decimal)instance.boundingBoxPosition.x+(decimal)cx+(cx%1!=0?(decimal)shiftX[visual]:0),gz=(decimal)instance.boundingBoxPosition.z+(decimal)cz+(cz%1!=0?(decimal)shiftZ[visual]:0);
   var position=new Vector3((float)(gx-(decimal)Origin.position.x),instance.boundingBoxPosition.y-4+instance.yOffsetOfPrefab-Origin.position.y,(float)(gz-(decimal)Origin.position.z));
   if(Quaternion.Angle(transform.rotation,expected)>.01f||(transform.position-position).sqrMagnitude>.0001f){rotationMismatches++;rotationCorrections++;transform.SetPositionAndRotation(position,expected);}
   // Native UpdateDisplay clips child meshes using its opposite rotation convention.
   // Re-evaluate those static mesh bounds in their corrected world transform.
   foreach(var renderer in ModelOf(p.go).Parts){if(renderer==null)continue;var b=renderer.bounds;bool covered=true;long minX=(long)Math.Floor((decimal)b.min.x+(decimal)Origin.position.x),maxX=(long)Math.Floor((decimal)b.max.x+(decimal)Origin.position.x-.001m),minZ=(long)Math.Floor((decimal)b.min.z+(decimal)Origin.position.z),maxZ=(long)Math.Floor((decimal)b.max.z+(decimal)Origin.position.z-.001m);
    long nx=CoordinateConverter.FloorDivide(maxX,16)-CoordinateConverter.FloorDivide(minX,16),nz=CoordinateConverter.FloorDivide(maxZ,16)-CoordinateConverter.FloorDivide(minZ,16);if(nx<0||nz<0||nx>64||nz>64)continue;
    for(long z=CoordinateConverter.FloorDivide(minZ,16);z<=CoordinateConverter.FloorDivide(maxZ,16)&&covered;z++)for(long x=CoordinateConverter.FloorDivide(minX,16);x<=CoordinateConverter.FloorDivide(maxX,16);x++)if(!native.Contains(new ChunkCoordinate(x,z))){covered=false;break;}
    renderer.gameObject.SetActive(!covered);
   }
   nativeInstances++;if(!ids.Add(id))duplicateIds++;int key=p.go.GetInstanceID();live.Add(key);Hidden previous;PrefabInstance chosen;bool duplicate=preferred.TryGetValue(id,out chosen)&&!object.ReferenceEquals(chosen,p.prefabInstance)||!nativeDrawn.Add(id);if(plan.BlockOwners.Contains(id)||duplicate){if(!hidden.TryGetValue(key,out previous)||!object.ReferenceEquals(previous.Object,p.go)){previous=new Hidden{Object=p.go,NativeVisible=p.go.activeSelf};hidden[key]=previous;}else if(p.go.activeSelf)previous.NativeVisible=true;p.go.SetActive(false);hiddenModels++;}else if(hidden.TryGetValue(key,out previous)){p.go.SetActive(previous.NativeVisible);hidden.Remove(key);}}
   uniqueIds=ids.Count;foreach(int key in hidden.Keys.ToArray())if(hidden[key].Object==null||!live.Contains(key))hidden.Remove(key);if(models.Count>live.Count)foreach(int key in models.Keys.ToArray())if(!live.Contains(key))models.Remove(key);stateSeen=State(__instance);
  }
  private static void Restore(){foreach(var item in hidden.Values)if(item.Object!=null)item.Object.SetActive(item.NativeVisible);hidden.Clear();plan=new BuildingLodCoverage();dirty=true;}
  public static void Reset(){Restore();native.Clear();proxies.Clear();preferred.Clear();models.Clear();nativeSeen=proxySeen=null;revisionsSeen=null;faulted=false;error="none";}
 }
}
#endif
