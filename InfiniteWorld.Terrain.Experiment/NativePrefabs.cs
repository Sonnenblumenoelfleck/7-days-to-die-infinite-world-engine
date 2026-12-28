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
}
