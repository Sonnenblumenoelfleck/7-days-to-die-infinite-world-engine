// How the compatibility check finds the code behind an interface. Runs in processes of its own: a crash of the runtime must count as a failure.
//   make DLL VARIANT   gives a compiled fixture what C# 7 cannot express: interfaces with static methods and default code, unclear metadata
//   cases DLL          asks which method answers a call and compares; everything in the fixture is executed
//   game DIR ...       records and compares contracts of the written assemblies
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Reflection;using InfiniteWorld.Core;
static class InterfaceTests
{
 private static int checks;private static void Check(bool ok,string what){checks++;if(!ok)throw new Exception("FAIL "+what);}
 // Changes rows of the metadata tables in the file. The assembly is loaded only to look up the row numbers.
 private static void Make(string path,string variant)
 {
  var a=Assembly.LoadFrom(Path.GetFullPath(path));var file=File.ReadAllBytes(path);var m=new MetadataTables(file);const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
  Func<string,string,int> row=(type,name)=>m.Row(6,a.GetType(type).GetMethods(All).Single(x=>x.Name==name).MetadataToken&0xffffff);Func<string,int> kind=type=>a.GetType(type).MetadataToken&0xffffff;
  Action<int,int> address=(to,from)=>Array.Copy(file,from,file,to,4),signature=(to,from)=>Array.Copy(file,from+8+m.TextSize,file,to+8+m.TextSize,m.BlobSize);Action<int,MethodAttributes> attributes=(to,v)=>BitConverter.GetBytes((ushort)v).CopyTo(file,to+6);
  const MethodAttributes Open=MethodAttributes.Public|MethodAttributes.HideBySig,Hidden=MethodAttributes.Private|MethodAttributes.Virtual|MethodAttributes.Final|MethodAttributes.NewSlot|MethodAttributes.HideBySig;
  int usual=row("IAccess","Usual"),helper=row("IAccess","Helper");address(usual,row("Donor","Usual"));attributes(usual,Open|MethodAttributes.Virtual|MethodAttributes.NewSlot);address(helper,row("Donor","Helper"));signature(helper,row("Donor","Helper"));attributes(helper,Open|MethodAttributes.Static);attributes(row("Both","Get"),Open);
  int width=m.Index(2),code=m.Coded(1,6,10);
  foreach(string side in variant=="ambiguous"?new[]{"Left","Right"}:new[]{"Left"})
  {
   int body=a.GetType("I"+side).GetMethod(side).MetadataToken&0xffffff,to=m.Row(6,body);address(to,row(side+"Donor","IAccess.Get"));attributes(to,Hidden);
   int at=Enumerable.Range(1,m.Rows(25)).Select(i=>m.Row(25,i)).Single(x=>m.Read(x,width)==kind(side+"Donor"));Array.Copy(BitConverter.GetBytes(kind("I"+side)),0,file,at,width);Array.Copy(BitConverter.GetBytes(body<<1),0,file,at+width,code);
  }
  File.WriteAllBytes(path,file);
 }
 private static object Value(Type t){if(t.IsByRef)t=t.GetElementType();return t.IsValueType?Activator.CreateInstance(t):null;}
 private static void Cases(string path)
 {
  var a=Assembly.LoadFrom(Path.GetFullPath(path));int classes=0;
  foreach(var open in a.GetTypes().Where(t=>!t.IsInterface))
  {
   var arguments=open.IsGenericTypeDefinition?open.GetGenericArguments().Select((x,i)=>i==0?typeof(int):typeof(string)).ToArray():null;
   // The definition of a generic class and a class made from it must give the same code.
   foreach(var type in arguments==null?new[]{open}:new[]{open.MakeGenericType(arguments),open})foreach(var contract in type.GetInterfaces())foreach(var wanted in InterfaceCode.Required(contract))
   {
    string what=GameSignature.Of(type)+" for "+GameSignature.Of(wanted);var found=InterfaceCode.Find(type,contract,wanted);Check(found!=null&&InterfaceCode.SameSignature(found,wanted),what+" found");
    if(type.IsAbstract){Check(found.IsAbstract==(wanted.Name=="M"),what+" abstract");continue;}Check(!found.IsAbstract,what+" has code");if(type.IsGenericTypeDefinition){var closed=type.MakeGenericType(arguments);var other=closed.GetInterfaces().Single(i=>i.GetGenericTypeDefinition()==contract.GetGenericTypeDefinition());Check(InterfaceCode.Find(closed,other,InterfaceCode.Required(other).Single(m=>m.MetadataToken==wanted.MetadataToken)).MetadataToken==found.MetadataToken,what+" definition");continue;}
    var call=wanted.IsGenericMethodDefinition?wanted.MakeGenericMethod(wanted.GetGenericArguments().Select(x=>typeof(int)).ToArray()):wanted;var real=(MethodBase)call.Invoke(Activator.CreateInstance(type),call.GetParameters().Select(p=>Value(p.ParameterType)).ToArray());
    Check(real!=null&&real.MetadataToken==found.MetadataToken&&real.Module==found.Module,what+": found "+GameSignature.Of(found)+", the program runs "+(real==null?"none":GameSignature.Of(real)));
   }
   classes++;
  }
  // Signatures that differ in one point each.
  var plain=a.GetType("Cases.IPlain").GetMethods();for(int i=0;i<plain.Length;i++)for(int k=0;k<plain.Length;k++)Check(InterfaceCode.SameSignature(plain[i],plain[k])==(i==k||plain[i].GetParameters().Length==0&&plain[k].GetParameters().Length==0),"signature "+plain[i]+" and "+plain[k]);
  var file=File.ReadAllBytes(path);bool refused=false;try{new ImplementationTables(file,Guid.NewGuid());}catch(InvalidDataException){refused=true;}Check(refused,"another file at the place of the assembly");
  refused=false;try{new MetadataTables(file.Take(file.Length/2).ToArray());}catch(Exception e)when(FaultPolicy.Handleable(e)){refused=true;}Check(refused,"a damaged file");Console.WriteLine("PASS interface cases ("+classes+" classes, "+checks+" checks)");
 }
 private const string Run="System.Int32 User::Run(IAccess)";
 private static readonly GamePatch[] patches={new GamePatch(GameCapability.TerrainGeneration,true,"both",Run)};
 private static GameIdentity Identity(Assembly g){return new GameIdentity("server",CompatibilityCheck.Version(g),CompatibilityCheck.FileHash(g.Location),"2022.3.62f2");}
 private static GameBuildProfile Reviewed(GameIdentity g){return new GameBuildProfile("server",10,g.AssemblyHash,g.Unity,new VerifiedMethod[0]);}
 private static void Game(string directory,string variant,string contract)
 {
  var g=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(directory,"Assembly-CSharp.dll")));var id=Identity(g);
  if(variant=="record")
  {
   var c=CompatibilityCheck.Record(id,g,new Assembly[0],patches,Reviewed);c.Save(contract);foreach(string m in new[]{Run,"System.Int32 IAccess::Get(System.Int32)","System.Int32 World::Get(System.Int32)","System.Int32 ILeft::Left(System.Int32)"})Check(c.Methods.ContainsKey(m),"recorded "+m+"\n"+string.Join("\n",c.Methods.Keys));
   var i=g.GetType("IAccess");var usual=InterfaceCode.Required(i).Single(m=>m.Name=="Usual");Check(InterfaceCode.Required(i).Count()==2,"a static method is not required");Check(InterfaceCode.Find(g.GetType("World"),i,usual).DeclaringType.Name=="World"&&InterfaceCode.Find(g.GetType("Both"),i,InterfaceCode.Required(i).Single(m=>m.Name=="Get")).Name=="Left","a class counts before default code");
   // The same question to the running program.
   foreach(var pair in new[]{"World=50","Both=30"}){var type=g.GetType(pair.Split('=')[0]);int real=(int)g.GetType("User").GetMethod("Run").Invoke(null,new[]{Activator.CreateInstance(type)});Check(real==int.Parse(pair.Split('=')[1]),type.Name+" runs "+real);}
  }
  if(variant=="ambiguous"||variant=="missing"){bool refused=false;try{CompatibilityCheck.Record(id,g,new Assembly[0],patches,Reviewed);}catch(UnclearImplementationException){refused=true;}catch(TypeLoadException){refused=variant=="missing";}Check(refused,"nothing is recorded from unclear metadata");}
  var check=new CompatibilityCheck(id,g,Reviewed,patches,null,true);check.Use(GameContract.Load(contract));check.Add(typeof(InterfaceTests).Assembly,true,null);var found=check.Decide(null).Findings.Where(f=>f.Capability==GameCapability.TerrainGeneration).Where(f=>!f.Subject.StartsWith("MarchingCubes")).ToArray();
  var worst=found.Select(f=>f.State).DefaultIfEmpty(ApiState.Compatible).Max();var expected=variant=="ambiguous"||variant=="missing"?ApiState.Unclear:variant=="changed"||variant=="added"?ApiState.Changed:ApiState.Compatible;Check(worst==expected,variant+": "+worst+", expected "+expected+"\n"+string.Join("\n",found.Select(f=>f.State+" "+f.Subject+": "+f.Reason)));
  Console.WriteLine("PASS interface contract "+variant+" -> "+worst+" ("+checks+" checks)");
 }
 private static int Main(string[] a)
 {
  try{if(a[0]=="make")Make(a[1],a[2]);else if(a[0]=="cases")Cases(a[1]);else if(a[0]=="game")Game(a[1],a[2],a[3]);else return 2;return 0;}
  catch(Exception e){Console.WriteLine(e.Message.StartsWith("FAIL")?e.Message:"FAIL "+e);return 1;}
 }
}
