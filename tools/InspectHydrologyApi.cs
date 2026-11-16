using System;using System.Linq;using Mono.Cecil;
class InspectHydrologyApi
{
 static void Main(string[] args){using(var module=ModuleDefinition.ReadModule(args[0])){
  foreach(string type in new[]{"WaterValue","Chunk","BlockLiquidv2","WorldDecoratorWater"}){
   var t=module.Types.FirstOrDefault(v=>v.Name==type);if(t==null){Console.WriteLine("TYPE_NOT_FOUND "+type);continue;}Console.WriteLine("TYPE "+t.FullName);
   foreach(var field in t.Fields.Where(f=>type=="WaterValue"))Console.WriteLine("FIELD "+field.Attributes+" "+field.FullName+(field.HasConstant?" value="+field.Constant:""));
   foreach(var method in t.Methods.Where(m=>type=="WaterValue"||m.Name.IndexOf("Water",StringComparison.OrdinalIgnoreCase)>=0)){
    Console.WriteLine("METHOD "+method.Attributes+" "+method.FullName);
    if(method.HasBody&&(type=="WaterValue"||method.Name=="SetWaterRaw"))foreach(var instruction in method.Body.Instructions)Console.WriteLine("  "+instruction);
   }
  }
 }}
}
