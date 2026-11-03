using System;
using System.Linq;
using Mono.Cecil;
class TestBoundaryClientLifecycle
{
 static void Require(bool value,string message){if(!value)throw new Exception(message);}
 static bool Calls(Mono.Cecil.Cil.Instruction i,string name){var m=i.Operand as MethodReference;return m!=null&&m.Name==name;}
 static int Main(string[] args)
 {
  try{using(var a=AssemblyDefinition.ReadAssembly(args[0])){
   var type=a.MainModule.Types.Single(t=>t.Name=="InfiniteNativeWorldAdapter");
   var start=type.Methods.Single(m=>m.Name=="Start").Body.Instructions;
   var store=start.Single(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Stfld&&((FieldReference)i.Operand).Name=="owner");
   Require(store.Previous.OpCode.Code==Mono.Cecil.Cil.Code.Ldnull,"Client Start must defer owner instead of retaining GameStartDone World");
   var update=type.Methods.Single(m=>m.Name=="Update").Body.Instructions;
   int attach=update.ToList().FindIndex(i=>Calls(i,"MayAttach")),owned=update.ToList().FindIndex(i=>Calls(i,"Owned"));
   Require(attach>=0&&owned>attach,"Client must attempt deferred attachment before rejecting an unowned world");
   Require(update.Take(attach).Any(i=>Calls(i,"IsValidated")),"Attachment must require handshake validation");
   Require(update.Take(attach).Any(i=>Calls(i,"get_HasTargetBindings")),"Attachment must require native terrain binding");
   Require(update.Skip(attach).Take(owned-attach).Any(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Stfld&&((FieldReference)i.Operand).Name=="owner"),"Attachment must retain the later world");
   var diag=a.MainModule.Types.Single(t=>t.Name=="BoundaryDiagnostics");
   foreach(string handler in new[]{"Invocation","Decision","WorldPlacement","BlockPlacement","PositionAfter","Tooltip","Force"})Require(diag.Methods.Single(m=>m.Name==handler).ReturnType.FullName=="System.Void","Diagnostic observer must not skip original: "+handler);
   Require(diag.Methods.Single(m=>m.Name=="Observe").Body.Instructions.Any(i=>Calls(i,"RequirePatchTarget")),"Diagnostic patch target guard missing");
   Console.WriteLine("PASS compiled b10 client lifecycle/observer contracts (13 checks; no network/Survival claim)");return 0;
  }}catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
