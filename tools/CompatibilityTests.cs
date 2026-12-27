// Checks the compatibility decision against changed fixture assemblies, one process each. The fixtures are invented:
// passing here proves the check and binary loading of an unchanged mod, not that a real game version works.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Reflection;using InfiniteWorld.Core;
static class CompatibilityTests
{
 private const string Height="System.Single FixtureTerrain::Height(System.Int32,System.Int32)",Fill="System.Single FixtureTerrain::Fill(FixtureChunk/Layer,System.Single[0...,0...],System.Collections.Generic.Dictionary`2<System.String,FixtureChunk/Layer>[])",Menu="System.Void FixtureMap::Open()";
 private static readonly GamePatch[] patches={new GamePatch(GameCapability.TerrainGeneration,true,"both",Height),new GamePatch(GameCapability.TerrainGeneration,false,"both",Fill),new GamePatch(GameCapability.WorldMap,true,"both",Menu)};
 private static int checks;private static void Check(bool ok,string what){checks++;if(!ok)throw new Exception("FAIL "+what);}
 private static GameCapability? Owner(string type){return type.Contains("Generation")?GameCapability.TerrainGeneration:type.Contains("Persistence")?GameCapability.ChunkAccess:type.Contains("Map")?GameCapability.WorldMap:type.Contains("Package")?GameCapability.NetworkSync:(GameCapability?)null;}
 private static Assembly game;private static Assembly Load(string directory){AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>new AssemblyName(e.Name).Name=="Assembly-CSharp"?game:null;return game=Assembly.LoadFrom(Path.Combine(directory,"Assembly-CSharp.dll"));}
 private static GameBuildProfile reference;
 private static GameBuildProfile Reviewed(GameIdentity g){return reference!=null&&g.AssemblyHash==reference.AssemblyHash&&g.Version.Build==reference.Build?reference:null;}
 private static string Execute(Assembly mod,string type,string method){try{mod.GetType("Fixture."+type).GetMethod(method,BindingFlags.Public|BindingFlags.Static).Invoke(null,null);return "ok";}catch(TargetInvocationException e){return e.InnerException.GetType().Name;}catch(TypeLoadException){return "TypeLoadException";}}
 private static void Record(string directory,string modPath,string output)
 {
  var g=Load(directory);var mod=Assembly.LoadFrom(modPath);string hash=CompatibilityCheck.FileHash(g.Location);var id=new GameIdentity("server",CompatibilityCheck.Version(g),hash,"2022.3.62f2");
  bool refused=false;try{CompatibilityCheck.Record(id,g,new[]{mod},patches,Reviewed,Owner);}catch(InvalidOperationException){refused=true;}Check(refused,"an unreviewed assembly must never become the reference");
  reference=Profile(g,hash);var contract=CompatibilityCheck.Record(id,g,new[]{mod},patches,Reviewed,Owner);contract.Literals["FixtureChunk::CurrentSaveVersion"]="47";contract.Save(output);
  Check(contract.Methods.ContainsKey(Height)&&contract.Methods.ContainsKey("System.Single FixtureTerrain::Raw(System.Int32,System.Int32)"),"patched and called methods recorded");Check(contract.Enums.ContainsKey("FixturePreference"),"copied enum recorded");
  var again=GameContract.Load(output);Check(again.Digest==contract.Digest,"contract round trip");string raw=File.ReadAllText(output);foreach(string bad in new[]{Seal(contract,"role\tserver\nrole\tserver"),Seal(contract,"method\tX\t-\tSystem.Void A::B()"),Seal(contract,"method\tS\tabc\tSystem.Void A::B()"),Seal(contract,"enum\tA"),raw.Replace("role\tserver","role\tclient"),raw.Substring(0,raw.Length/2),"",raw.Replace("\tS\t","\tI\t")}){bool rejected=false;try{GameContract.Parse(bad);}catch(InvalidDataException){rejected=true;}Check(rejected,"damaged contract");}
  // A contract that leaves something out is not a contract that agrees.
  var unknown=new GameIdentity("server",id.Version,hash,"2022.3.70f1");Action<string,Action<GameContract>,GameCapability> gap=(what,change,where)=>{var c=GameContract.Load(output);change(c);var check=new CompatibilityCheck(id,g,Reviewed,patches,Owner,true);check.Use(c);check.Add(mod,true,null);var d=check.Decide(null);Check(!d.WorldAllowed&&d.Status==CompatibilityStatus.Unknown&&d.Findings.Any(f=>f.Capability==where&&f.State==ApiState.Unclear),"incomplete contract accepted: "+what+"\n"+d.Text());Check(!check.Decide("0000000000000000").WorldAllowed,"nor by approval");};
  gap("save version",c=>c.Literals.Remove("Chunk::CurrentSaveVersion"),GameCapability.ChunkAccess);gap("density",c=>c.Literals.Remove("MarchingCubes::DensityAir"),GameCapability.TerrainGeneration);gap("patched method",c=>c.Methods.Remove(Height),GameCapability.TerrainGeneration);gap("enum",c=>c.Enums.Clear(),contract.Enums.Count>0?GameContractOwner(g,mod,output):GameCapability.ModRuntime);
  var nothing=new CompatibilityCheck(unknown,g,x=>null,patches,Owner,true);Check(!nothing.Decide(null).WorldAllowed,"a check that compared nothing allows nothing");
  // The reviewed file itself.
  var decision=Decide(id,g,mod,contract,null);Check(decision.Status==CompatibilityStatus.Verified&&decision.WorldAllowed&&!decision.ApprovalRequired,"reference verified "+decision.Text());
  // Same file, wrong role or Unity: no longer the reviewed combination.
  Check(Decide(new GameIdentity("client",id.Version,hash+"0",id.Unity),g,mod,contract,null).Status==CompatibilityStatus.Unknown,"contract of the other role");
  // The same file compared as if it were unknown: the contract must accept its own reference without a finding.
  var strict=new CompatibilityCheck(id,g,Reviewed,patches,Owner,true);strict.Use(contract);strict.Add(mod,true,null);var self=strict.Decide(null);Check(self.Status==CompatibilityStatus.CompatibleCandidate&&self.WorldAllowed&&self.Findings.Length==0,"contract fits its own reference\n"+self.Text());
  string history=output+".history";Check(WorldRuntimeHistory.Note(history,"3.4.0 b10","aa","x")==null&&WorldRuntimeHistory.Note(history,"3.4.0 b10","aa","y")==null&&File.ReadAllLines(history).Length==1,"first game version of a world");Check(WorldRuntimeHistory.Note(history,"3.4.0 b11","bb","y")=="3.4.0 b10"&&WorldRuntimeHistory.Note(history,"3.4.0 b11","bb","y")==null&&File.ReadAllLines(history).Length==2,"changed game version of a world");
  Console.WriteLine("PASS reference fixture ("+checks+" checks)");
 }
 private static string Seal(GameContract c,string line){string path=Path.GetTempFileName();try{c.Save(path);string text=File.ReadAllText(path);int end=text.LastIndexOf("sha256\t",StringComparison.Ordinal);string body=text.Substring(0,end)+line+"\n";using(var sha=System.Security.Cryptography.SHA256.Create())return body+"sha256\t"+BitConverter.ToString(sha.ComputeHash(new System.Text.UTF8Encoding(false).GetBytes(body))).Replace("-","").ToLowerInvariant()+"\n";}finally{File.Delete(path);}}
 private static GameCapability GameContractOwner(Assembly g,Assembly mod,string output){var c=GameContract.Load(output);c.Enums.Clear();var check=new CompatibilityCheck(new GameIdentity("server",CompatibilityCheck.Version(g),CompatibilityCheck.FileHash(g.Location),"2022.3.62f2"),g,Reviewed,patches,Owner,true);check.Use(c);check.Add(mod,true,null);var f=check.Decide(null).Findings.FirstOrDefault(x=>x.Reason.Contains("not recorded"));Check(f!=null,"missing enum is a finding");return f==null?GameCapability.ModRuntime:f.Capability;}
 private static GameBuildProfile Profile(Assembly g,string hash)
 {
  var rows=new List<VerifiedMethod>();foreach(var p in patches){string problem;var m=CompatibilityCheck.Find(g,p.Signature,out problem);if(m==null)throw new Exception(problem);using(var sha=System.Security.Cryptography.SHA256.Create())rows.Add(new VerifiedMethod(m.MetadataToken,m.DeclaringType.FullName,m.Name,m.GetParameters().Length,BitConverter.ToString(sha.ComputeHash(m.GetMethodBody().GetILAsByteArray())).Replace("-","").ToLowerInvariant(),p.Signature));}
  return new GameBuildProfile("server",10,hash,"2022.3.62f2",rows.ToArray());
 }
 private static CompatibilityCheck last;
 private static CompatibilityDecision Decide(GameIdentity id,Assembly g,Assembly mod,GameContract contract,string approval,string error=null){last=new CompatibilityCheck(id,g,Reviewed,patches,Owner);last.Use(contract,error);last.Add(mod,true,new[]{new InlinedValue(GameCapability.ModRuntime,"FixtureChunk","CurrentSaveVersion",id.Unity=="pinned"?46:Convert.ToInt64(CompatibilityCheck.Literal(g,"FixtureChunk::CurrentSaveVersion")))});return last.Decide(approval);}
 private static void Case(string name,string directory,string modPath,string contractPath,string referenceHash,string expected,string component,string execution)
 {
  var g=Load(directory);string hash=CompatibilityCheck.FileHash(g.Location);reference=new GameBuildProfile("server",10,referenceHash,"2022.3.62f2",new VerifiedMethod[0]);var contract=GameContract.Load(contractPath);var id=new GameIdentity("server",CompatibilityCheck.Version(g),hash,"2022.3.62f2");Assembly mod=Assembly.LoadFrom(modPath);
  Check(hash!=referenceHash,"fixture must be another file");var d=Decide(id,g,mod,contract,null);
  Check(d.Status.ToString()+(d.ApprovalRequired?"+approval":"")==expected,name+": "+d.Status+" approval="+d.ApprovalRequired+", expected "+expected+"\n"+d.Text());
  Check(d.WorldAllowed==(expected=="CompatibleCandidate"||expected=="PartiallyCompatible"),name+": world start");Check(d.Status!=CompatibilityStatus.Verified&&d.Json().Contains("\"tested\":false"),name+": never called tested");
  if(component!="-")Check(d.Findings.Any(f=>f.Capability.ToString()==component&&f.State>ApiState.Compatible),name+": component "+component+"\n"+d.Text());
  var lines=d.Lines().ToArray();Check(lines[0].StartsWith("IWE_COMPATIBILITY_CHECK ")&&lines.Last().StartsWith(d.WorldAllowed?"IWE_COMPATIBILITY_ACCEPTED ":"IWE_COMPATIBILITY_REJECTED ")&&lines.All(l=>l.IndexOf('\n')<0),name+": log lines");
  string ignored;var target=CompatibilityCheck.Find(g,Height,out ignored);bool terrain=d.Findings.Any(f=>f.Capability==GameCapability.TerrainGeneration&&f.State>=ApiState.Unclear);
  Check(last.Accepts(target,d)==(target!=null&&!terrain&&d.WorldAllowed),name+": patch admission");string map;Check(last.Accepts(CompatibilityCheck.Find(g,Menu,out map),d)==(d.Enabled(GameCapability.WorldMap)&&d.WorldAllowed),name+": optional patch admission");Check(!last.Accepts(g.GetType("FixtureStore").GetMethod("Get"),d),name+": unlisted method is never patched");
  if(d.ApprovalRequired)
  {
   Check(d.Status==CompatibilityStatus.CompatibleCandidate,"approval only for candidates");Check(!Decide(id,g,mod,contract,"0000000000000000").WorldAllowed,name+": wrong approval");
   var ok=Decide(id,g,mod,contract,d.ApprovalCode);Check(ok.WorldAllowed&&ok.Approved&&ok.Status==CompatibilityStatus.CompatibleCandidate,name+": approval");
   Check(!Decide(new GameIdentity("server",id.Version,hash.Substring(1)+"0",id.Unity),g,mod,contract,d.ApprovalCode).WorldAllowed,name+": approval belongs to one game file");
  }
  else Check(!d.WorldAllowed==!Decide(id,g,mod,contract,"0000000000000000").WorldAllowed,name+": approval cannot lift a rejection");
  // The unchanged mod file is really executed against this assembly, to confirm the prediction.
  foreach(string part in execution.Split(',')){var f=part.Split('=');var call=f[0].Split('.');string result=Execute(mod,call[0],call[1]);Check(result==f[1],name+": "+f[0]+" gave "+result+", expected "+f[1]);}
  if(name=="rebuilt")
  {
   Check(Decide(id,g,mod,null,null,"missing").Status==CompatibilityStatus.Unknown,"without contract nothing is confirmed");
   Check(Decide(new GameIdentity("server",id.Version,hash,"6000.1.2f1"),g,mod,contract,null).ApprovalRequired,"other Unity generation");Check(!Decide(new GameIdentity("server",id.Version,hash,"2022.3.70f1"),g,mod,contract,null).ApprovalRequired,"Unity service release");
   Check(Decide(new GameIdentity("server",id.Version,hash,"pinned"),g,mod,contract,null).Status==CompatibilityStatus.Incompatible,"copied constant differs");
  }
  if(name=="callee")
  {
   // Two mods start one after another. The codes shown before the start must satisfy both of their decisions.
   Func<string,CompatibilityDecision> both=codes=>{var c=new CompatibilityCheck(new GameIdentity("server",id.Version,hash,"6000.1.2f1"),g,Reviewed,patches,Owner);c.Use(contract);var first=c.Decide(codes);c.Use(contract);c.Add(mod,true,null);return CompatibilityCheck.Combine(first,c.Decide(codes));};
   var open=both(null);Check(!open.WorldAllowed&&open.ApprovalRequired&&open.ApprovalCode.Split(',').Length==2,name+": codes of both starts "+open.ApprovalCode);var given=both(open.ApprovalCode);Check(given.WorldAllowed&&given.Approved,name+": both starts approved");
   Check(!both(open.ApprovalCode.Split(',')[1]).WorldAllowed&&!both(open.ApprovalCode.Split(',')[0]).WorldAllowed,"one of two codes is not enough");
  }
  if(name=="body")
  {
   // A reviewed change is added as data. The mod file stays the same.
   contract.Add(Height,false,IlFingerprint.Of(target));var after=Decide(id,g,mod,contract,null);Check(after.Status==CompatibilityStatus.CompatibleCandidate&&after.WorldAllowed,"reviewed change accepted as data");
  }
  Console.WriteLine("PASS "+name+" -> "+d.Status+(d.ApprovalRequired?" (approval)":"")+" ("+checks+" checks)");
 }
 private static int Main(string[] a){try{if(a[0]=="record")Record(a[1],a[2],a[3]);else Case(a[1],a[2],a[3],a[4],a[5],a[6],a[7],a[8]);return 0;}catch(Exception e){Console.WriteLine(e.Message.StartsWith("FAIL")?e.Message:"FAIL "+e);return 1;}}
}
