using System;
using System.IO;
using System.Reflection;
using System.Text;

// Reflection-only loading reads constants without executing package code.
class CheckWorldBuild
{
 static bool Contains(byte[] data, byte[] value)
 {
  for(int i=0;i<=data.Length-value.Length;i++) {
   int j=0;while(j<value.Length && data[i+j]==value[j])j++;
   if(j==value.Length)return true;
  }
  return false;
 }
 static int Main(string[] args)
 {
  try {
   string expected=null,generation=null,natural=null;
   foreach(string path in args) {
    var bytes=File.ReadAllBytes(path);
    // C# const identities are inlined in Generation.Canonical, not read from Core.
    if(path.EndsWith("InfiniteWorld.Generation.dll")) {
     if(generation==null || !Contains(bytes,Encoding.Unicode.GetBytes(generation)) || natural!=null && !Contains(bytes,Encoding.Unicode.GetBytes(natural)))
      throw new InvalidOperationException("World creation build mismatch: stale generation assembly "+path+"; rebuild terrain and bootstrap together.");
     continue;
    }
    var assembly=Assembly.ReflectionOnlyLoad(bytes);
    var type=assembly.GetType("InfiniteWorld.Core.BuildIdentity",true);
    string identity="";
    foreach(string name in new[]{"Id","AdvancedGenerationId","NaturalGenerationId","TerrainAlgorithmId"}) {
     // Absent before the natural landscape existed.
     var field=type.GetField(name);identity+=name+"="+(field==null?"none":field.GetRawConstantValue())+";";
    }
    Console.WriteLine(path+": "+identity);
    if(expected==null) {
     expected=identity;
     generation=(string)type.GetField("AdvancedGenerationId").GetRawConstantValue();
     var naturalField=type.GetField("NaturalGenerationId");natural=naturalField==null?null:(string)naturalField.GetRawConstantValue();
    } else if(identity!=expected)
     throw new InvalidOperationException("World creation build mismatch: bootstrap/planner and native packages differ. Rebuild mods, terrain, bootstrap and world manager together before creating a world.");
   }
   return 0;
  } catch(Exception error) {Console.Error.WriteLine(error.Message);return 1;}
 }
}
