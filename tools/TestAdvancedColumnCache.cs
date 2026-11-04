using System;
using System.Reflection;
using InfiniteWorld.Generation;

class TestAdvancedColumnCache
{
 static int Main(string[] args)
 {
  try {
   var assembly=Assembly.LoadFrom(args[0]);
   var adapter=assembly.GetType("InfiniteWorld.Terrain.Experiment.AdvancedWorldAdapter",true);
   var field=adapter.GetField("<Source>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
   var method=adapter.GetMethod("Column");
   var first=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(414141)));
   var second=new AdvancedWorldGenerator(new CoherentTerrainProvider(new CoherentProfile(42)));
   object original=field.GetValue(null);
   try {
    field.SetValue(null,first);var a=(AdvancedColumn)method.Invoke(null,new object[]{6144L,-4096L});
    if(!object.ReferenceEquals(a,method.Invoke(null,new object[]{6144L,-4096L})))throw new Exception("same-source cache miss");
    field.SetValue(null,second);var b=(AdvancedColumn)method.Invoke(null,new object[]{6144L,-4096L});
    if(object.ReferenceEquals(a,b))throw new Exception("stale column reused after world source replacement");
    var expected=second.Column(6144,-4096);
    if(b.Biome!=expected.Biome||b.Height!=expected.Height||b.Surface!=expected.Surface)throw new Exception("column belongs to previous world");
    field.SetValue(null,null);
    try{method.Invoke(null,new object[]{6144L,-4096L});throw new Exception("uninstalled source reused cached data");}
    catch(TargetInvocationException error){if(!(error.InnerException is InvalidOperationException))throw;}
   } finally{field.SetValue(null,original);}
   Console.WriteLine("PASS compiled M8 adapter cache: reuse/source replacement/uninstalled (no game runtime)");
   return 0;
  }catch(Exception error){Console.Error.WriteLine(error);return 1;}
 }
}
