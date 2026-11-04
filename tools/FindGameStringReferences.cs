using System;using System.Linq;using Mono.Cecil;using Mono.Cecil.Cil;
class FindGameStringReferences
{
 static System.Collections.Generic.IEnumerable<TypeDefinition> All(TypeDefinition t){yield return t;foreach(var n in t.NestedTypes.SelectMany(All))yield return n;}
 static void Main(string[] args){using(var a=AssemblyDefinition.ReadAssembly(args[0]))foreach(var t in a.MainModule.Types.SelectMany(All))foreach(var m in t.Methods.Where(v=>v.HasBody))foreach(var i in m.Body.Instructions.Where(v=>v.OpCode==OpCodes.Ldstr))if(args.Skip(1).Any(s=>((string)i.Operand).Contains(s)))Console.WriteLine(m.MetadataToken.ToInt32()+"\t"+t.FullName+"\t"+m.Name+"\t"+i.Operand+"\t"+m.FullName);}
}
