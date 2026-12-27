using System;using System.Linq;using Mono.Cecil;
/// <summary>Prints fields and methods of named types of an assembly, to compare them with what an adapter expects. Reads only.</summary>
class ExportGameMembers
{
 static int Main(string[] args)
 {
  if(args.Length<2){Console.Error.WriteLine("ExportGameMembers ASSEMBLY TYPE...");return 2;}int missing=0;
  var a=AssemblyDefinition.ReadAssembly(args[0]);foreach(string name in args.Skip(1))
  {
   var t=a.MainModule.GetType(name);if(t==null){Console.WriteLine("missing "+name);missing++;continue;}Console.WriteLine("type "+t.FullName);
   foreach(var f in t.Fields)Console.WriteLine(" field "+(f.IsPublic?"public ":"private ")+(f.IsStatic?"static ":"")+(f.IsInitOnly||f.IsLiteral?"readonly ":"")+f.FieldType.FullName+" "+f.Name);
   foreach(var m in t.Methods)Console.WriteLine(" method "+(m.IsPublic?"public ":"private ")+(m.IsStatic?"static ":"")+m.FullName);
  }
  return missing==0?0:1;
 }
}
