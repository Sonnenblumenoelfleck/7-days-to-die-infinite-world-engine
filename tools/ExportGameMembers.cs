using System;using System.Linq;using Mono.Cecil;
/// <summary>Prints fields and methods of named types of an assembly, to compare them with what an adapter expects. Reads only. A name ending in * stands for all types that begin so.</summary>
class ExportGameMembers
{
 static int Main(string[] args)
 {
  if(args.Length<2){Console.Error.WriteLine("ExportGameMembers ASSEMBLY TYPE...");return 2;}int missing=0;
  var a=AssemblyDefinition.ReadAssembly(args[0]);var names=args.Skip(1).SelectMany(n=>n.EndsWith("*")?a.MainModule.Types.Select(t=>t.FullName).Where(t=>t.StartsWith(n.TrimEnd('*'),StringComparison.Ordinal)).OrderBy(t=>t,StringComparer.Ordinal).DefaultIfEmpty(n):new[]{n});foreach(string name in names)
  {
   var t=a.MainModule.GetType(name);if(t==null){Console.WriteLine("missing "+name);missing++;continue;}Console.WriteLine("type "+t.FullName);
   foreach(var f in t.Fields)Console.WriteLine(" field "+(f.IsPublic?"public ":"private ")+(f.IsStatic?"static ":"")+(f.IsInitOnly||f.IsLiteral?"readonly ":"")+f.FieldType.FullName+" "+f.Name);
   foreach(var m in t.Methods)Console.WriteLine(" method "+(m.IsPublic?"public ":"private ")+(m.IsStatic?"static ":"")+m.FullName);
  }
  return missing==0?0:1;
 }
}
