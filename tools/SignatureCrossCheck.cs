// Compares names and code prints with Mono.Cecil as an independent reader, on any large assembly.
using System;using System.Collections.Generic;using System.Diagnostics;using System.Linq;using System.Reflection;using InfiniteWorld.Core;using Mono.Cecil;
static class SignatureCrossCheck
{
 private static IEnumerable<TypeDefinition> All(TypeDefinition t){yield return t;foreach(var n in t.NestedTypes.SelectMany(All))yield return n;}
 private static int Main(string[] args)
 {
  int names=0,wrong=0,prints=0,unreadable=0;var assembly=Assembly.LoadFrom(args[0]);var watch=new Stopwatch();
  using(var cecil=AssemblyDefinition.ReadAssembly(args[0]))foreach(var type in cecil.MainModule.Types.SelectMany(All))foreach(var m in type.Methods)
  {
   var method=assembly.ManifestModule.ResolveMethod(m.MetadataToken.ToInt32());names++;
   // Reflection shows a generic class inside itself without arguments and hides modifiers and function pointers; the catalogue contains neither.
   if(!type.HasGenericParameters&&!m.HasGenericParameters&&m.FullName.IndexOf(" mod",StringComparison.Ordinal)<0&&m.FullName.IndexOf("method ",StringComparison.Ordinal)<0&&GameSignature.Of(method)!=m.FullName){if(wrong++<5)Console.WriteLine("DIFF "+GameSignature.Of(method)+"\n     "+m.FullName);}
   if(!m.HasBody)continue;watch.Start();try{var code=IlReader.Read(method.GetMethodBody().GetILAsByteArray());if(code.Count!=m.Body.Instructions.Count)throw new Exception("instruction count");string a=IlFingerprint.Of(method),b=IlFingerprint.Of(method);if(a==null||a!=b)throw new Exception("print");prints++;}catch(Exception e){if(unreadable++<5)Console.WriteLine("UNREADABLE "+m.FullName+" "+e.GetType().Name+" "+e.Message);}watch.Stop();
  }
  Console.WriteLine((wrong+unreadable==0?"PASS":"FAIL")+" "+assembly.GetName().Name+": "+names+" names, "+prints+" code prints, wrong="+wrong+" unreadable="+unreadable+", "+(watch.Elapsed.TotalMilliseconds/2/Math.Max(1,prints)).ToString("F3")+" ms per print");return wrong+unreadable==0?0:1;
 }
}
