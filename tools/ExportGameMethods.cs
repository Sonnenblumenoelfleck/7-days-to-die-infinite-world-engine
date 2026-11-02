using System;using System.Linq;using Mono.Cecil;
class ExportGameMethods
{
 static System.Collections.Generic.IEnumerable<TypeDefinition> All(TypeDefinition t){yield return t;foreach(var n in t.NestedTypes.SelectMany(All))yield return n;}
 static void Main(string[] args){using(var a=AssemblyDefinition.ReadAssembly(args[0]))foreach(var t in a.MainModule.Types.SelectMany(All))foreach(var m in t.Methods)Console.WriteLine(m.MetadataToken.ToInt32()+"\t"+t.FullName+"\t"+m.Name+"\t"+m.Parameters.Count+"\t"+m.FullName);}
}
