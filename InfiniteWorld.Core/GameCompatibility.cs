using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Reflection;using System.Reflection.Emit;using System.Security.Cryptography;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Verified: this exact game assembly was reviewed and played. Candidate: every checked interface agrees, the game itself is untested.</summary>
 public enum CompatibilityStatus{Verified,CompatibleCandidate,PartiallyCompatible,Incompatible,Unknown}
 /// <summary>Changed: callable as before, but the code behind it differs. Unclear: the check could not establish enough.</summary>
 public enum ApiState{Verified,Compatible,Changed,Unclear,Incompatible}
 public sealed class CompatibilityFinding{public GameCapability Capability;public ApiState State;public string Subject,Reason;}
 public sealed class CapabilityResult{public GameCapability Capability;public bool Critical,Enabled;public ApiState State;public string Reason;public int Checked;}
 public sealed class GameIdentity
 {
  public readonly string Role,AssemblyHash,Unity;public readonly GameVersionNumber Version;
  public GameIdentity(string role,GameVersionNumber version,string hash,string unity){Role=role;Version=version;AssemblyHash=hash;Unity=unity;}
 }
 /// <summary>The one decision that the running mod, the start scripts and the dashboard use.</summary>
 public sealed class CompatibilityDecision
 {
  public GameIdentity Game;public CompatibilityStatus Status;public bool WorldAllowed,ApprovalRequired,Approved;public string ApprovalCode,Reason,Reference;public CapabilityResult[] Capabilities;public CompatibilityFinding[] Findings;
  public bool Enabled(GameCapability c){var r=Capabilities.FirstOrDefault(x=>x.Capability==c);return WorldAllowed&&(r==null||r.Enabled);}
  public string Action{get{return WorldAllowed?"world start allowed":ApprovalRequired&&Status!=CompatibilityStatus.Incompatible&&Status!=CompatibilityStatus.Unknown?"world start blocked until approved":"world start blocked";}}
  private string Head(string name){return "IWE_COMPATIBILITY_"+name+" status="+Status+" role="+Game.Role+" game=V"+Game.Version.ToString().Replace(" ","-")+" unity="+Game.Unity+" reference=V"+(Reference??"none").Replace(" ","-")+" adapter="+GameCapabilities.AdapterVersion.ToString(CultureInfo.InvariantCulture);}
  /// <summary>Structured log lines. The last one is ACCEPTED or REJECTED.</summary>
  public IEnumerable<string> Lines()
  {
   yield return Head("CHECK")+" sha256="+Game.AssemblyHash+" "+string.Join(" ",Capabilities.Select(c=>c.Capability+"="+(c.Enabled||c.Critical?c.State.ToString():"Disabled")));
   foreach(var f in Findings.Take(40))yield return "IWE_COMPATIBILITY_WARNING component="+f.Capability+" state="+f.State+" subject="+FaultLog.Value(f.Subject)+" reason="+FaultLog.Value(f.Reason);
   if(Findings.Length>40)yield return "IWE_COMPATIBILITY_WARNING component=all state=Unclear subject=further-findings reason="+(Findings.Length-40).ToString(CultureInfo.InvariantCulture);
   if(WorldAllowed)yield return Head("ACCEPTED")+" approved="+Approved+" tested="+(Status==CompatibilityStatus.Verified);
   else{var first=Findings.FirstOrDefault(f=>GameCapabilities.Critical(f.Capability)&&f.State>ApiState.Compatible);yield return Head("REJECTED")+" component="+(first==null?"all":first.Capability.ToString())+" reason="+FaultLog.Value(first==null?Reason:first.Subject+": "+first.Reason)+" action="+FaultLog.Value(Action)+(ApprovalRequired&&ApprovalCode!=null?" approval="+ApprovalCode:"");}
  }
  public string Text()
  {
   var b=new StringBuilder(WorldAllowed?"IWE_COMPATIBILITY_ACCEPTED":"IWE_COMPATIBILITY_REJECTED").Append("\nGame version: ").Append(Game.Version).Append("\nStatus: ").Append(Status).Append(Status==CompatibilityStatus.Verified?"":" (not tested in the game)").Append("\nReference: ").Append(Reference??"none").Append('\n');
   foreach(var c in Capabilities)b.Append("Component: ").Append(c.Capability).Append(" - ").Append(c.State).Append(c.Enabled?"":c.Critical?" (required)":" (switched off)").Append(c.Reason==null?"":": "+c.Reason).Append('\n');
   if(Reason!=null)b.Append("Reason: ").Append(Reason).Append('\n');b.Append("Action: ").Append(Action).Append('\n');if(ApprovalRequired&&!Approved&&ApprovalCode!=null)b.Append("Approval code: ").Append(ApprovalCode).Append('\n');return b.ToString();
  }
  public string Json()
  {
   var c=CultureInfo.InvariantCulture;Func<string,string> q=v=>{if(v==null)return "null";var b=new StringBuilder("\"");foreach(char x in v)if(x=='"'||x=='\\')b.Append('\\').Append(x);else if(x<' '||x>'~')b.Append("\\u").Append(((int)x).ToString("x4",c));else b.Append(x);return b.Append('"').ToString();};Func<bool,string> f=v=>v?"true":"false";
   return "{\"schema\":1,\"status\":"+q(Status.ToString())+",\"tested\":"+f(Status==CompatibilityStatus.Verified)+",\"worldAllowed\":"+f(WorldAllowed)+",\"approvalRequired\":"+f(ApprovalRequired)+",\"approved\":"+f(Approved)+",\"approvalCode\":"+q(ApprovalCode)+",\"reason\":"+q(Reason)+",\"action\":"+q(Action)+",\"role\":"+q(Game.Role)+",\"gameVersion\":"+q(Game.Version.ToString())+",\"unity\":"+q(Game.Unity)+",\"assemblySha256\":"+q(Game.AssemblyHash)+",\"reference\":"+q(Reference)+",\"adapterVersion\":"+GameCapabilities.AdapterVersion.ToString(c)+
    ",\"components\":["+string.Join(",",Capabilities.Select(x=>"{\"name\":"+q(x.Capability.ToString())+",\"critical\":"+f(x.Critical)+",\"enabled\":"+f(x.Enabled)+",\"state\":"+q(x.State.ToString())+",\"checked\":"+x.Checked.ToString(c)+",\"reason\":"+q(x.Reason)+"}"))+"],\"findings\":["+string.Join(",",Findings.Take(200).Select(x=>"{\"component\":"+q(x.Capability.ToString())+",\"state\":"+q(x.State.ToString())+",\"subject\":"+q(x.Subject)+",\"reason\":"+q(x.Reason)+"}"))+"]}";
  }
 }
 /// <summary>Compares a loaded game assembly with what the mod needs. Uses reflection only, once at start; nothing of the game is executed.</summary>
 public sealed class CompatibilityCheck
 {
  public const string GameAssembly="Assembly-CSharp",PatchAssembly="InfiniteWorld.Terrain.Experiment";
  private sealed class Link{public MemberInfo Member;public GameCapability Capability;}
  private readonly GameIdentity identity;private readonly Assembly game;private readonly GameBuildProfile profile;private readonly GamePatch[] patches;private readonly Func<string,GameCapability?> owner;private readonly Func<GameIdentity,GameBuildProfile> reviewed;private GameContract contract;
  private readonly List<CompatibilityFinding> findings=new List<CompatibilityFinding>();private readonly Dictionary<GameCapability,int> checks=new Dictionary<GameCapability,int>();private readonly HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
  private bool complete;private readonly Dictionary<MethodBase,GameCapability> accepted=new Dictionary<MethodBase,GameCapability>();private readonly HashSet<string> compared=new HashSet<string>(StringComparer.Ordinal);private readonly HashSet<string> pinned=new HashSet<string>(StringComparer.Ordinal);
  /// <summary>asUnreviewed: compare with the contract even if the file is reviewed. Shows that the contract fits its own reference.</summary>
  public CompatibilityCheck(GameIdentity identity,Assembly game,Func<GameIdentity,GameBuildProfile> reviewed=null,GamePatch[] patches=null,Func<string,GameCapability?> owner=null,bool asUnreviewed=false)
  {this.identity=identity;this.game=game;this.reviewed=reviewed??VerifiedGameProfiles.Find;this.patches=patches??GameCapabilities.Patches;this.owner=owner??GameCapabilities.Owner;profile=asUnreviewed?null:this.reviewed(identity);}
  /// <summary>Takes the contract of one mod folder. Without any, only a reviewed assembly is accepted.</summary>
  public void Use(string folder)
  {
   string path=Path.Combine(folder,GameContract.FileName);GameContract next=null;string error=null;
   if(!File.Exists(path))error="no game contract in the package";else try{next=GameContract.Load(path);}catch(Exception e)when(FaultPolicy.Handleable(e)){error="game contract not readable: "+Short(e);}
   Use(next,error);
  }
  public void Use(GameContract next,string error=null)
  {
   // A contract counts only if it was taken from a reviewed assembly of the same role.
   if(next!=null){if(next.Role!=identity.Role)error="game contract belongs to the "+next.Role;else if(reviewed(new GameIdentity(next.Role,next.Reference,next.ReferenceHash,next.Unity))==null)error="game contract was not taken from a reviewed game assembly";else if(contract!=null&&contract.ReferenceHash!=next.ReferenceHash)error="mod folders were built for different game references";}
   if(profile!=null)return;
   if(next==null||error!=null){Report(GameCapability.ModRuntime,ApiState.Unclear,"game contract",error??"no game contract in the package");return;}
   if(contract==null)contract=new GameContract{Role=next.Role,Reference=next.Reference,ReferenceHash=next.ReferenceHash,Unity=next.Unity};contract.Merge(next);
   if(contract.Reference.Major!=identity.Version.Major)Report(GameCapability.ModRuntime,ApiState.Changed,"game version "+identity.Version,"another major version than the reference "+contract.Reference);
   if(Generation(contract.Unity)!=Generation(identity.Unity))
   {
    Report(GameCapability.ModRuntime,ApiState.Changed,"Unity "+identity.Unity,"reference "+contract.Unity);
    if(identity.Role=="client")foreach(var c in new[]{GameCapability.DistantView,GameCapability.TerrainRendering})Report(c,ApiState.Unclear,"Unity "+identity.Unity,"shader bundles were built for "+contract.Unity);
   }
   foreach(var literal in contract.Literals)
   {
    // Densities are compiled into the terrain mod; the others describe the saves the game writes itself.
    bool compiled=GameContract.Compiled(literal.Key);var c=compiled?GameCapability.TerrainGeneration:GameCapability.ChunkAccess;Count(c);string now=Literal(game,literal.Key)??GameContract.Missing;
    if(now!=literal.Value)Report(c,compiled?ApiState.Incompatible:ApiState.Changed,literal.Key,"was "+literal.Value+", is "+now);
   }
   // What the contract leaves out was not compared. That must not look like agreement.
   foreach(string name in GameContract.WatchedLiterals)if(!contract.Literals.ContainsKey(name))Report(GameContract.Compiled(name)?GameCapability.TerrainGeneration:GameCapability.ChunkAccess,ApiState.Unclear,name,"not recorded in the game contract");
  }
  private static string Generation(string unity){var parts=(unity??"").Split('.');return parts.Length<2?unity:parts[0]+"."+parts[1];}
  private void Count(GameCapability c){int n;checks.TryGetValue(c,out n);checks[c]=n+1;}
  private void Report(GameCapability c,ApiState state,string subject,string reason){if(seen.Add(c+"|"+subject+"|"+reason))findings.Add(new CompatibilityFinding{Capability=c,State=state,Subject=subject,Reason=reason});}
  private static string Short(Exception e){string text=e.Message??e.GetType().Name;int line=text.IndexOf('\n');return e.GetType().Name+": "+(line<0?text:text.Substring(0,line));}
  /// <summary>Raw value of a constant, or null.</summary>
  public static string Literal(Assembly game,string name)
  {
   int at=name.IndexOf("::",StringComparison.Ordinal);var type=game.GetType(name.Substring(0,at).Replace('/','+'),false);var field=type==null?null:type.GetField(name.Substring(at+2),GameSignature.Declared);return field==null||!field.IsLiteral?null:Convert.ToString(field.GetRawConstantValue(),CultureInfo.InvariantCulture);
  }
  private static int Number(Assembly game,string name){string value=Literal(game,"Constants::"+name);if(value==null)throw new InvalidOperationException("Game version constant missing: "+name);return int.Parse(value,CultureInfo.InvariantCulture);}
  public static GameVersionNumber Version(Assembly game){return new GameVersionNumber(Number(game,"cVersionMajor"),Number(game,"cVersionMinor"),Number(game,"cVersionBuild"));}
  public static string FileHash(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}

  /// <summary>Exactly this method, never a similar one: a moved, renamed or changed method is not guessed.</summary>
  public static MethodBase Find(Assembly game,string signature,out string problem)
  {
   int space=signature.IndexOf(' '),at=signature.IndexOf("::",StringComparison.Ordinal),bracket=signature.IndexOf('(',at);string typeName=signature.Substring(space+1,at-space-1),name=signature.Substring(at+2,bracket-at-2);problem=null;
   Type type;MethodBase[] named;
   try{type=game.GetType(typeName.Replace('/','+'),false);if(type==null){problem="class missing";return null;}named=GameSignature.Methods(type).Where(m=>m.Name==name).ToArray();}
   catch(Exception e)when(FaultPolicy.Handleable(e)){problem="class cannot be read: "+Short(e);return null;}
   var match=named.Where(m=>GameSignature.Of(m)==signature).ToArray();if(match.Length==1)return match[0];
   problem=match.Length>1?"method is not unique":named.Length==0?"method missing":"signature changed, now "+string.Join(" or ",named.Take(4).Select(m=>GameSignature.Of(m)));return null;
  }
  private void AddPatches()
  {
   foreach(var patch in patches.Where(p=>p.For(identity.Role)))
   {
    Count(patch.Capability);string problem;var method=Find(game,patch.Signature,out problem);
    if(method==null){Report(patch.Capability,ApiState.Incompatible,patch.Signature,problem);continue;}
    if(method.GetMethodBody()==null){Report(patch.Capability,ApiState.Incompatible,patch.Signature,"method has no managed body");continue;}
    if(profile!=null)
    {
     // Identical file: the reviewed raw code must be found again, otherwise the check itself is not trustworthy.
     var expected=profile.Methods.FirstOrDefault(m=>m.Signature==patch.Signature);if(expected==null&&!patch.Recorded){Report(patch.Capability,ApiState.Compatible,patch.Signature,"exact signature found; native code not reviewed yet");accepted[method]=patch.Capability;continue;}
     if(expected==null){Report(patch.Capability,ApiState.Unclear,patch.Signature,"not part of the reviewed profile");continue;}
     string raw;using(var sha=SHA256.Create())raw=BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-","").ToLowerInvariant();
     if(raw!=expected.IlHash||method.MetadataToken!=expected.Token){Report(patch.Capability,ApiState.Incompatible,patch.Signature,"differs from the reviewed profile");continue;}
     accepted[method]=patch.Capability;continue;
    }
    if(contract==null)continue;var callees=new List<MethodBase>();
    if(Compare(method,patch.Capability,patch.Strict?ApiState.Unclear:ApiState.Changed,callees))accepted[method]=patch.Capability;
    // What the native code calls at the attached places decides what the patch does. One level, reported but not blocking by itself.
    if(patch.Strict&&!Disabled(patch.Capability))foreach(var callee in Called(callees))
    {
     Compare(callee,patch.Capability,ApiState.Changed,null);
     // A further implementation is a change of the game, not a gap in the contract.
     // One that cannot be determined was not compared, and that must not look like agreement.
     MethodBase[] behind;try{behind=Implementations(callee).ToArray();}catch(Exception e)when(FaultPolicy.Handleable(e)){Report(patch.Capability,ApiState.Unclear,GameSignature.Of(Definition(callee)),"implementation not clear: "+Short(e));continue;}
     foreach(var code in behind)Compare(code,patch.Capability,ApiState.Changed,null,ApiState.Changed);
    }
   }
  }
  private bool Disabled(GameCapability c){return findings.Any(f=>f.Capability==c&&f.State>=ApiState.Unclear);}
  // False when the method must not be used.
  private bool Compare(MethodBase method,GameCapability capability,ApiState changed,ICollection<MethodBase> callees,ApiState absent=ApiState.Unclear)
  {
   var definition=Definition(method);string signature=GameSignature.Of(definition);if(callees==null&&!compared.Add(capability+"|"+signature))return true;Count(capability);GameContract.Method expected;
   if(!contract.Methods.TryGetValue(signature,out expected)){Report(capability,absent,signature,absent==ApiState.Unclear?"not recorded in the game contract":"implementation is new");return false;}
   if(expected.Static!=definition.IsStatic){Report(capability,ApiState.Incompatible,signature,"static and instance method exchanged");return false;}
   string print;try{print=Print(definition,callees);}catch(Exception e)when(FaultPolicy.Handleable(e)){Report(capability,ApiState.Unclear,signature,"code not readable: "+Short(e));return false;}
   if(expected.Prints.Contains(print))return true;Report(capability,changed,signature,"code of the method changed");return changed<ApiState.Unclear;
  }
  // Recording and checking use the same rules from here on. A method that only one of them leaves out would make a contract contradict its own reference.
  /// <summary>Print of one method. An interface or abstract method has no code; its print says that it is one, so that it is recorded like any other and a change of its kind is seen.</summary>
  private static string Print(MethodBase definition,ICollection<MethodBase> callees)
  {
   if(!definition.IsAbstract)return IlFingerprint.Of(definition,callees)??"-";
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes((definition.DeclaringType.IsInterface?"interface ":"abstract ")+GameSignature.Of(definition)))).Replace("-","").ToLowerInvariant();
  }
  private IEnumerable<MethodBase> Called(IEnumerable<MethodBase> callees){return Called(callees,game);}
  private static IEnumerable<MethodBase> Called(IEnumerable<MethodBase> callees,Assembly game){return callees.Where(m=>m.Module.Assembly==game);}
  private Type[] gameTypes;private IEnumerable<MethodBase> Implementations(MethodBase m){return Definition(m).IsAbstract?Implementations(m,gameTypes??(gameTypes=Types(game))):Enumerable.Empty<MethodBase>();}
  // A class that cannot be loaded may be one of the implementations. Leaving it out would look like agreement.
  private static Type[] Types(Assembly a){try{return a.GetTypes();}catch(ReflectionTypeLoadException e){throw new UnclearImplementationException(e.Types.Count(t=>t==null)+" classes of the game cannot be loaded: "+string.Join("; ",e.LoaderExceptions.Where(x=>x!=null).Select(Short).Distinct().Take(3)));}}
  /// <summary>The code of the game behind an interface or abstract method: every implementation or override in the same assembly. Throws when a class that can be created has none, or more than one fits.</summary>
  private static IEnumerable<MethodBase> Implementations(MethodBase method,Type[] types)
  {
   var wanted=Definition(method);var found=new HashSet<MethodBase>();if(!wanted.IsAbstract)return found;var owner=wanted.DeclaringType;
   foreach(var type in types.Where(t=>!t.IsInterface))
   {
    if(!owner.IsInterface)
    {
     if(type!=owner&&Derives(type,owner,false))foreach(var m in type.GetMethods(GameSignature.Declared))if(m.IsVirtual&&!m.IsAbstract&&m.Name==wanted.Name&&InterfaceCode.SamePlace(m,(MethodInfo)wanted))found.Add(m);
     continue;
    }
    foreach(var i in type.GetInterfaces().Where(x=>(x.IsGenericType?x.GetGenericTypeDefinition():x)==owner))
    {
     var code=InterfaceCode.Find(type,i,InterfaceCode.Required(i).Single(m=>m.MetadataToken==wanted.MetadataToken));
     if(code==null||code.IsAbstract){if(!type.IsAbstract)throw new UnclearImplementationException(GameSignature.Of(wanted)+" has no code in "+GameSignature.Name(type));}else if(code.Module==wanted.Module)found.Add(Definition(code));
    }
   }
   return found;
  }
  private static MethodBase Definition(MethodBase m)
  {
   if(m.IsGenericMethod&&!m.IsGenericMethodDefinition)m=((MethodInfo)m).GetGenericMethodDefinition();var type=m.DeclaringType;if(type==null||!type.IsGenericType||type.IsGenericTypeDefinition)return m;
   var open=type.GetGenericTypeDefinition();return GameSignature.Methods(open).FirstOrDefault(x=>x.MetadataToken==m.MetadataToken)??m;
  }
  /// <summary>Whether a loaded assembly belongs to the check at all.</summary>
  public static bool UsesGame(Assembly mod){return mod.GetReferencedAssemblies().Any(a=>a.Name==GameAssembly);}
  /// <summary>One IWE assembly, with the values its compiler copied and, for the terrain part, all native methods it attaches to.</summary>
  public void Add(Assembly mod)
  {
   var values=mod.GetType("InfiniteWorld.Bridge.InlinedGameValues",false);Add(mod,mod.GetName().Name==PatchAssembly,values==null?null:(InlinedValue[])values.GetField("All",BindingFlags.Public|BindingFlags.Static).GetValue(null));
  }
  /// <summary>Checks one mod assembly: everything it refers to outside itself, its base classes and copied constants.</summary>
  public void Add(Assembly mod,bool withPatches,InlinedValue[] inlined)
  {
   if(withPatches){AddPatches();complete=true;}
   foreach(var value in inlined??new InlinedValue[0])
   {
    pinned.Add(value.Type);Count(value.Capability);string now=null;var type=game.GetType(value.Type.Replace('/','+'),false);if(type!=null){var field=type.GetField(value.Name,GameSignature.Declared);if(field!=null)now=field.IsLiteral?Convert.ToInt64(field.GetRawConstantValue(),CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture):value.Value.ToString(CultureInfo.InvariantCulture);}
    if(now!=value.Value.ToString(CultureInfo.InvariantCulture))Report(value.Capability,ApiState.Incompatible,value.Type+"."+value.Name,"compiled value "+value.Value.ToString(CultureInfo.InvariantCulture)+", game has "+(now??"none"));
   }
   var uses=Links(mod,owner,(c,subject,reason)=>Report(c,ApiState.Incompatible,subject,reason),Count);if(profile!=null||contract==null)return;
   foreach(var use in uses)
   {
    var method=use.Member as MethodBase;if(method!=null)Compare(method,use.Capability,ApiState.Changed,null);
    foreach(var type in EnumTypes(use.Member))if(!pinned.Contains(GameSignature.Name(type))&&compared.Add(use.Capability+"|enum|"+GameSignature.Name(type)))
    {
     string name=GameSignature.Name(type);Count(use.Capability);SortedDictionary<string,long> expected;if(!contract.Enums.TryGetValue(name,out expected)){Report(use.Capability,ApiState.Unclear,name,"values not recorded in the game contract");continue;}
     var now=Values(type);if(expected.Count==0&&now.Count>0){Report(use.Capability,ApiState.Unclear,name,"values not recorded in the game contract");continue;}foreach(var v in expected){long actual;if(!now.TryGetValue(v.Key,out actual)||actual!=v.Value){Report(use.Capability,ApiState.Incompatible,name+"."+v.Key,"enum value changed");break;}}
    }
   }
  }
  private static SortedDictionary<string,long> Values(Type type){var r=new SortedDictionary<string,long>(StringComparer.Ordinal);foreach(var f in type.GetFields(BindingFlags.Public|BindingFlags.Static))r[f.Name]=unchecked((long)Convert.ToDecimal(f.GetRawConstantValue(),CultureInfo.InvariantCulture));return r;}
  private static IEnumerable<Type> EnumTypes(MemberInfo member)
  {
   var all=new List<Type>();var field=member as FieldInfo;var method=member as MethodBase;if(field!=null)all.Add(field.FieldType);else if(method!=null){all.AddRange(method.GetParameters().Select(p=>p.ParameterType));var info=method as MethodInfo;if(info!=null)all.Add(info.ReturnType);}
   foreach(var t in all){var x=t;while(x.HasElementType)x=x.GetElementType();if(x.IsEnum&&x.Assembly.GetName().Name==GameAssembly)yield return x;}
  }
  /// <summary>Resolves every reference of the mod exactly as the runtime will, but before anything runs. Returns the members of the game.</summary>
  private static List<Link> Links(Assembly mod,Func<string,GameCapability?> owner,Action<GameCapability,string,string> broken,Action<GameCapability> count)
  {
   var result=new List<Link>();var known=new HashSet<string>(StringComparer.Ordinal);Type[] types;
   try{types=mod.GetTypes();}
   catch(ReflectionTypeLoadException e){types=e.Types.Where(t=>t!=null).ToArray();foreach(var text in e.LoaderExceptions.Where(x=>x!=null).Select(Short).Distinct())broken(GameCapability.ModRuntime,mod.GetName().Name,"class cannot be loaded: "+text);}
   foreach(var type in types)
   {
    var outer=type;while(outer.DeclaringType!=null)outer=outer.DeclaringType;var capability=owner(outer.FullName??outer.Name)??GameCapability.ModRuntime;string label=GameSignature.Name(type);
    try
    {
     if(!type.IsAbstract&&!type.IsInterface)
     {
      foreach(var m in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).Where(m=>m.IsAbstract))broken(capability,label,"required method not implemented: "+GameSignature.Of(m));
      foreach(var i in type.GetInterfaces())foreach(var m in InterfaceCode.Required(i)){var code=InterfaceCode.Find(type,i,m);if(code==null||code.IsAbstract)broken(capability,label,"required method not implemented: "+GameSignature.Of(m));}
     }
     foreach(var m in type.GetMethods(GameSignature.Declared))if(m.IsVirtual&&(m.Attributes&MethodAttributes.VtableLayoutMask)==MethodAttributes.ReuseSlot&&!m.IsFinal&&InterfaceCode.Overridden(m)==null)broken(capability,label,"overridden game method no longer exists: "+GameSignature.Of(m));
    }
    catch(Exception e)when(FaultPolicy.Handleable(e)){broken(capability,label,"class cannot be used: "+Short(e));continue;}
    MethodBase[] methods;try{methods=GameSignature.Methods(type).ToArray();}catch(Exception e)when(FaultPolicy.Handleable(e)){broken(capability,label,"members cannot be read: "+Short(e));continue;}
    foreach(var method in methods)
    {
     List<IlInstruction> code;try{var body=method.GetMethodBody();if(body==null)continue;foreach(var local in body.LocalVariables){var ignored=local.LocalType;}code=IlReader.Read(body.GetILAsByteArray());}
     catch(Exception e)when(FaultPolicy.Handleable(e)){broken(capability,label+"."+method.Name,"code cannot be read: "+Short(e));continue;}
     foreach(var item in code)
     {
      if(!IlReader.IsMember(item.Code))continue;int token=(int)item.Operand;if(!known.Add(capability+"|"+token.ToString("x8",CultureInfo.InvariantCulture)+(method.IsGenericMethod||type.IsGenericType?label+method.Name:"")))continue;
      MemberInfo member;try{member=IlReader.Resolve(method,token);}catch(Exception e)when(FaultPolicy.Handleable(e)){count(capability);broken(capability,label+"."+method.Name,"game interface missing or changed: "+Short(e));continue;}
      if(member==null){broken(capability,label+"."+method.Name,"game interface not resolved");continue;}if(member.Module.Assembly==mod)continue;
      count(capability);string problem=Access(member,item.Code,type);if(problem!=null){broken(capability,GameSignature.Of(member),problem);continue;}
      if(member.Module.Assembly.GetName().Name==GameAssembly)result.Add(new Link{Member=member,Capability=capability});
     }
    }
   }
   return result;
  }
  private static bool Visible(Type t){if(t.HasElementType)return Visible(t.GetElementType());if(t.IsGenericParameter)return true;return t.IsPublic||t.IsNestedPublic&&Visible(t.DeclaringType)||t.IsNestedFamily||t.IsNestedFamORAssem;}
  private static string Access(MemberInfo member,OpCode code,Type user)
  {
   var type=member as Type;if(type!=null)return Visible(type)?null:"class is no longer public";if(member.DeclaringType!=null&&!Visible(member.DeclaringType))return "class is no longer public";bool derived=member.DeclaringType!=null&&Derives(user,member.DeclaringType);
   var field=member as FieldInfo;
   if(field!=null)
   {
    if(!(field.IsPublic||derived&&(field.IsFamily||field.IsFamilyOrAssembly)))return "field is no longer public";if(field.IsLiteral)return "field became a constant";
    bool wantsStatic=code==OpCodes.Ldsfld||code==OpCodes.Stsfld||code==OpCodes.Ldsflda,wantsInstance=code==OpCodes.Stfld;if(wantsStatic&&!field.IsStatic||wantsInstance&&field.IsStatic)return "static and instance field exchanged";
    return (code==OpCodes.Stfld||code==OpCodes.Stsfld)&&field.IsInitOnly?"field became read-only":null;
   }
   var method=(MethodBase)member;return method.IsPublic||derived&&(method.IsFamily||method.IsFamilyOrAssembly)?null:"method is no longer public";
  }
  private static bool Derives(Type user,Type target,bool nested=true){if(target.IsGenericType)target=target.GetGenericTypeDefinition();for(var outer=user;outer!=null;outer=nested?outer.DeclaringType:null)for(var t=outer;t!=null;t=t.BaseType)if((t.IsGenericType?t.GetGenericTypeDefinition():t)==target)return true;return false;}

  /// <summary>The method may be patched: it was checked and its capability is on.</summary>
  public bool Accepts(MethodBase method,CompatibilityDecision decision){GameCapability c;return method!=null&&accepted.TryGetValue(method,out c)&&decision.Enabled(c);}
  public CompatibilityDecision Decide(string approval)
  {
   // No finding means agreement only where something was compared.
   if(profile==null){if(checks.Count==0)Report(GameCapability.ModRuntime,ApiState.Unclear,"compatibility check","nothing was compared");if(complete)foreach(var c in GameCapabilities.Evidence){int n;if(!checks.TryGetValue(c,out n)||n==0)Report(c,ApiState.Unclear,"compatibility check","nothing was compared");}}
   var d=new CompatibilityDecision{Game=identity,Reference=contract!=null?contract.Reference.ToString():profile!=null?identity.Version.ToString():null,Findings=findings.OrderByDescending(f=>GameCapabilities.Critical(f.Capability)).ThenByDescending(f=>f.State).ThenBy(f=>f.Subject,StringComparer.Ordinal).ToArray()};
   d.Capabilities=checks.Keys.Concat(findings.Select(f=>f.Capability)).Distinct().OrderBy(c=>c).Select(c=>
   {
    var mine=d.Findings.Where(f=>f.Capability==c).ToArray();var state=mine.Length==0?profile!=null?ApiState.Verified:ApiState.Compatible:mine.Max(f=>f.State);int n;checks.TryGetValue(c,out n);bool critical=GameCapabilities.Critical(c);
    return new CapabilityResult{Capability=c,Critical=critical,Checked=n,State=state,Enabled=state<ApiState.Unclear,Reason=mine.Length==0?null:mine[0].Subject+": "+mine[0].Reason+(mine.Length>1?" (and "+(mine.Length-1).ToString(CultureInfo.InvariantCulture)+" more)":"")};
   }).ToArray();
   var worst=d.Capabilities.Where(c=>c.Critical).Select(c=>c.State).DefaultIfEmpty(profile!=null?ApiState.Verified:ApiState.Compatible).Max();bool off=d.Capabilities.Any(c=>!c.Critical&&!c.Enabled);
   var questions=d.Findings.Where(f=>GameCapabilities.Critical(f.Capability)&&f.State==ApiState.Changed).Select(f=>f.Capability+"|"+f.Subject+"|"+f.Reason).OrderBy(q=>q,StringComparer.Ordinal).ToArray();
   if(worst==ApiState.Incompatible)d.Status=CompatibilityStatus.Incompatible;else if(worst==ApiState.Unclear)d.Status=CompatibilityStatus.Unknown;
   else if(off)d.Status=CompatibilityStatus.PartiallyCompatible;else d.Status=profile!=null?CompatibilityStatus.Verified:CompatibilityStatus.CompatibleCandidate;
   if(worst<ApiState.Unclear&&questions.Length>0)
   {
    // Bound to this exact game file and exactly these differences: it approves neither the next update nor a further finding.
    d.ApprovalRequired=true;using(var sha=SHA256.Create())d.ApprovalCode=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity.Role+"\n"+identity.AssemblyHash+"\n"+(contract==null?"":contract.Digest)+"\n"+string.Join("\n",questions)))).Replace("-","").ToLowerInvariant().Substring(0,16);
    d.Approved=approval!=null&&approval.Split(new[]{',',' ','\n','\r','\t'},StringSplitOptions.RemoveEmptyEntries).Contains(d.ApprovalCode);
   }
   d.WorldAllowed=worst<ApiState.Unclear&&(!d.ApprovalRequired||d.Approved);
   d.Reason=worst==ApiState.Incompatible?"a required game interface is missing or changed":worst==ApiState.Unclear?"a required game interface could not be confirmed":d.ApprovalRequired?d.Approved?"approved by the administrator, untested":"administrator approval required":off?"optional functions are switched off":profile!=null?null:"interfaces agree, not tested in the game";
   return d;
  }
  /// <summary>The mods start one after another and each start decides with what is loaded by then. Returns the last decision,
  /// allowed only if every one is, with the approval codes of all of them.</summary>
  public static CompatibilityDecision Combine(params CompatibilityDecision[] starts)
  {
   var last=starts[starts.Length-1];last.WorldAllowed=starts.All(d=>d.WorldAllowed);last.Approved=last.WorldAllowed&&last.Approved;var codes=starts.Where(d=>d.ApprovalRequired).Select(d=>d.ApprovalCode).Distinct().ToArray();if(codes.Length>0)last.ApprovalCode=string.Join(",",codes);
   if(!last.WorldAllowed&&last.Status==CompatibilityStatus.CompatibleCandidate)last.Reason="administrator approval required";return last;
  }
  /// <summary>Takes the contract from a reviewed game assembly. Used by the build only.</summary>
  public static GameContract Record(GameIdentity identity,Assembly game,Assembly[] mods,GamePatch[] patches,Func<GameIdentity,GameBuildProfile> reviewed=null,Func<string,GameCapability?> owner=null)
  {
   if((reviewed??VerifiedGameProfiles.Find)(identity)==null)throw new InvalidOperationException("A game contract is taken only from a reviewed game assembly, not from V"+identity.Version+" "+identity.AssemblyHash+".");
   var r=new GameContract{Role=identity.Role,Reference=identity.Version,ReferenceHash=identity.AssemblyHash,Unity=identity.Unity};var done=new HashSet<MethodBase>();
   Action<MethodBase,ICollection<MethodBase>> add=(m,callees)=>{var d=Definition(m);if(done.Add(d)||callees!=null)r.Add(GameSignature.Of(d),d.IsStatic,Print(d,callees));};Type[] types=null;
   foreach(var patch in patches.Where(p=>p.For(identity.Role)))
   {string problem;var method=Find(game,patch.Signature,out problem);if(method==null){if(!patch.Recorded)continue;throw new InvalidOperationException(patch.Signature+": "+problem);}var callees=new List<MethodBase>();add(method,callees);if(patch.Strict)foreach(var c in Called(callees,game)){add(c,null);if(Definition(c).IsAbstract)foreach(var code in Implementations(c,types??(types=Types(game))))add(code,null);}}
   var errors=new List<string>();foreach(var mod in mods)foreach(var use in Links(mod,owner??GameCapabilities.Owner,(c,subject,reason)=>errors.Add(subject+": "+reason),c=>{}))
   {var method=use.Member as MethodBase;if(method!=null)add(method,null);foreach(var type in EnumTypes(use.Member))r.Enums[GameSignature.Name(type)]=Values(type);}
   if(errors.Count>0)throw new InvalidOperationException("Mod does not fit its own reference: "+string.Join("; ",errors.Take(10)));
   foreach(string name in GameContract.WatchedLiterals){r.Literals[name]=Literal(game,name)??GameContract.Missing;}return r;
  }
 }
}
