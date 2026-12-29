// Resolves every interface method of every class in one assembly, as the compatibility check does, and prints one summary line.
// "compare" asks the runtime as well. That call ends old versions of Mono (6.12) with a segmentation fault, so it is only for newer ones.
using System;using System.IO;using System.Linq;using System.Reflection;using System.Security.Cryptography;using System.Text;using InfiniteWorld.Core;
static class InterfaceSurvey
{
 private static int Main(string[] args)
 {
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{string path=Path.Combine(args[0],new AssemblyName(e.Name).Name+".dll");return File.Exists(path)?Assembly.LoadFrom(path):null;};
  bool compare=args.Contains("compare");var assembly=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(args[0],args[1])));Type[] types;try{types=assembly.GetTypes();}catch(ReflectionTypeLoadException e){types=e.Types.Where(t=>t!=null).ToArray();}
  int methods=0,code=0,none=0,unclear=0,different=0,overrides=0;var all=new System.Collections.Generic.List<string>();
  foreach(var type in types.Where(t=>!t.IsInterface))
  {
   foreach(var i in type.GetInterfaces())
   {
    InterfaceMapping map=default(InterfaceMapping);if(compare)map=type.GetInterfaceMap(i);
    foreach(var wanted in InterfaceCode.Required(i))
    {
     methods++;string mine;MethodInfo found=null;try{found=InterfaceCode.Find(type,i,wanted);mine=found==null?"none":GameSignature.Of(found);if(found==null)none++;else code++;}catch(UnclearImplementationException e){unclear++;mine="unclear "+e.Message;if(unclear<=5)Console.WriteLine("unclear "+GameSignature.Name(type)+" "+GameSignature.Of(i)+": "+e.Message);}
     all.Add(GameSignature.Name(type)+"|"+GameSignature.Of(wanted)+"|"+mine);if(!compare)continue;
     int at=Array.FindIndex(map.InterfaceMethods,m=>m.MetadataToken==wanted.MetadataToken);var other=at<0?null:map.TargetMethods[at];
     if((found==null)!=(other==null)||found!=null&&(found.MetadataToken!=other.MetadataToken||found.Module!=other.Module)){different++;if(different<=12)Console.WriteLine("different "+GameSignature.Name(type)+" | "+GameSignature.Of(wanted)+"\n   mine    "+mine+"\n   runtime "+(other==null?"none":GameSignature.Of(other)));}
    }
   }
   foreach(var m in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly).Where(m=>m.IsVirtual)){overrides++;var up=InterfaceCode.Overridden(m);if(compare&&(up==null)!=(m.GetBaseDefinition()==m)){different++;if(different<=12)Console.WriteLine("different override "+GameSignature.Of(m));}}
  }
  all.Sort(StringComparer.Ordinal);// Versions of Mono list the same members in another order.
  string digest;using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",all)))).Replace("-","").ToLowerInvariant();
  Console.WriteLine("INTERFACES "+args[1]+" classes="+types.Length+" methods="+methods+" code="+code+" none="+none+" unclear="+unclear+" overrides="+overrides+(compare?" different="+different:"")+" digest="+digest);return different==0&&unclear==0?0:1;
 }
}
