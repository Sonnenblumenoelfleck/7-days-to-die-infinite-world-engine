using System;using System.Collections.Generic;using System.IO;using System.Linq;using Mono.Cecil;using Mono.Cecil.Cil;
/// <summary>
/// Prints what named types of an assembly do: base type, constants with their values, and the instructions of the methods. Reads only.
/// TYPE, PREFIX*, TYPE::METHOD, or @TYPE for every method of the game that uses the type. Signatures alone do not show, for example, which places count as armour.
/// </summary>
class ExportGameCode
{
 static IEnumerable<TypeDefinition> All(TypeDefinition t){yield return t;foreach(var n in t.NestedTypes.SelectMany(All))yield return n;}
 static readonly HashSet<string> printed=new HashSet<string>(StringComparer.Ordinal);
 static bool Is(TypeReference t,string name){while(t is TypeSpecification)t=((TypeSpecification)t).ElementType;return t!=null&&t.FullName==name;}
 static bool Uses(MethodDefinition m,string name)
 {
  if(m.Parameters.Any(p=>Is(p.ParameterType,name))||Is(m.ReturnType,name))return true;if(!m.HasBody)return false;if(m.Body.Variables.Any(v=>Is(v.VariableType,name)))return true;
  foreach(var i in m.Body.Instructions){var member=i.Operand as MemberReference;if(member==null)continue;if(Is(member as TypeReference,name)||Is(member.DeclaringType,name))return true;var f=member as FieldReference;if(f!=null&&Is(f.FieldType,name))return true;var c=member as MethodReference;if(c!=null&&(Is(c.ReturnType,name)||c.Parameters.Any(p=>Is(p.ParameterType,name))))return true;}return false;
 }
 static string Text(object value){return value==null?"null":value is string?"\""+((string)value).Replace("\\","\\\\").Replace("\r","\\r").Replace("\n","\\n")+"\"":Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture);}
 static void Head(TypeDefinition t)
 {
  if(!printed.Add("type "+t.FullName))return;Console.WriteLine("type "+t.FullName+" base="+(t.BaseType==null?"-":t.BaseType.FullName)+string.Concat(t.Interfaces.Select(i=>" implements="+i.InterfaceType.FullName)));
  foreach(var f in t.Fields)Console.WriteLine(" field "+(f.IsPublic?"public ":"private ")+(f.IsStatic?"static ":"")+f.FieldType.FullName+" "+f.Name+(f.HasConstant?" = "+Text(f.Constant):""));
 }
 static void Body(MethodDefinition m)
 {
  if(!printed.Add(m.FullName))return;Console.WriteLine("method "+(m.IsPublic?"public ":"private ")+(m.IsStatic?"static ":"")+(m.IsVirtual?"virtual ":"")+m.FullName);if(!m.HasBody)return;
  foreach(var v in m.Body.Variables)Console.WriteLine("  local "+v.Index+" "+v.VariableType.FullName);
  foreach(var i in m.Body.Instructions)Console.WriteLine("  "+(i.Operand is string?"IL_"+i.Offset.ToString("x4")+": ldstr "+Text(i.Operand):i.ToString()));
  foreach(var h in m.Body.ExceptionHandlers)Console.WriteLine("  "+h.HandlerType+" try="+At(h.TryStart)+".."+At(h.TryEnd)+" handler="+At(h.HandlerStart)+".."+At(h.HandlerEnd)+(h.CatchType==null?"":" "+h.CatchType.FullName));
 }
 static string At(Instruction i){return i==null?"end":"IL_"+i.Offset.ToString("x4");}
 static int Main(string[] args)
 {
  if(args.Length<2){Console.Error.WriteLine("ExportGameCode ASSEMBLY TYPE|PREFIX*|TYPE::METHOD|@TYPE...");return 2;}int missing=0;
  using(var sha=System.Security.Cryptography.SHA256.Create())using(var file=File.OpenRead(args[0]))Console.WriteLine("assembly sha256 "+string.Concat(sha.ComputeHash(file).Select(b=>b.ToString("x2"))));
  using(var a=AssemblyDefinition.ReadAssembly(args[0]))
  {
   var top=a.MainModule.Types.OrderBy(t=>t.FullName,StringComparer.Ordinal).ToArray();var all=top.SelectMany(All).ToArray();
   foreach(string wanted in args.Skip(1))
   {
    int found=0;int split=wanted.IndexOf("::",StringComparison.Ordinal);
    if(wanted[0]=='@'){string name=wanted.Substring(1);foreach(var t in all)foreach(var m in t.Methods)if(Uses(m,name)){found++;Head(t);Body(m);}}
    else if(split>0){foreach(var t in all.Where(x=>x.FullName==wanted.Substring(0,split)))foreach(var m in t.Methods.Where(x=>x.Name==wanted.Substring(split+2))){found++;Head(t);Body(m);}}
    else foreach(var t in top.Where(x=>wanted.EndsWith("*")?x.FullName.StartsWith(wanted.TrimEnd('*'),StringComparison.Ordinal):x.FullName==wanted).SelectMany(All)){found++;Head(t);foreach(var m in t.Methods)Body(m);}
    if(found==0){missing++;Console.WriteLine("missing "+wanted);}
   }
  }
  return missing==0?0:1;
 }
}
