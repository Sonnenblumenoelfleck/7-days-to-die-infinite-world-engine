namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>
 /// The only way IWE reads a prefab file. Prefab.readBlockData and Prefab.Cells of the game read through static buffers, and IWE needs prefabs on several
 /// threads: planning of places, chunk generation, distant view. Two loads at once give a building with wrong blocks or without its containers, and the game
 /// only writes an error to the log. Nothing else of IWE is locked in here and nothing waits for the main thread, so this lock is always the innermost one.
 /// </summary>
 internal static class NativePrefabs
 {
  private static readonly object gate=new object();
  /// <summary>Null if the game cannot read the prefab.</summary>
  internal static Prefab Load(string name,int rotation)
  {
   var prefab=new Prefab();lock(gate)if(!prefab.Load(name,true,true,false,false))return null;if(rotation!=0)prefab.RotateY(false,rotation);return prefab;
  }
 }
#if IWE_TERRAIN_SERVER
 /// <summary>
 /// Containers, doors, signs and claims are composite blocks. All chunks share one table per block that says where a feature is, and the game adds to it while
 /// it reads (TileEntityCompositeData.GetFeatureIndex), without a lock. IWE reads stored chunks on several threads, so two of them could damage the table: a
 /// container then fails to load, and stays broken until the server ends. Filled completely before the first read, the table is never written again.
 /// </summary>
 public static class NativeFeatures
 {
  // Asked for by the game although no composite block can have them; the answer "none" is stored as well.
  private static readonly System.Type[] others={typeof(TileEntityCollector),typeof(TileEntityPoweredRangedTrap),typeof(TileEntityPowerSource),typeof(TileEntityWorkstation)};
  public static System.Collections.Generic.HashSet<System.Type> Asked()
  {
   var all=new System.Collections.Generic.HashSet<System.Type>(others);
   foreach(var feature in TileEntityCompositeData.knownFeatures.Values){for(var t=feature;t!=null;t=t.BaseType)all.Add(t);foreach(var i in feature.GetInterfaces())all.Add(i);}
   return all;
  }
  /// <summary>The same answers as those of the game: the first feature that fits, or -1. Game thread, after the blocks are loaded and before the first chunk.</summary>
  public static int Prepare()
  {
   var asked=Asked();int added=0;
   foreach(var data in TileEntityCompositeData.FeaturesByBlock.Values)foreach(var t in asked)if(!data.featureIndexByType.ContainsKey(t)){data.featureIndexByType.Add(t,data.Features.FindIndex(f=>t.IsAssignableFrom(f.Type)));added++;}
   return added;
  }
 }
#endif
}
