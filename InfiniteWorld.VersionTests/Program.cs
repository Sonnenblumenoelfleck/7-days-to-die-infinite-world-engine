using System;
using System.Text;
using System.Security.Cryptography;
using InfiniteWorld.Core;
using InfiniteWorld.Protocol;
class Program
{
 static int count;
 static void Check(bool ok){count++;if(!ok)throw new Exception("Version assertion "+count);}
 static void Reject(Action f){bool rejected=false;try{f();}catch(InvalidOperationException){rejected=true;}Check(rejected);}
 static CompatibilityIdentity Identity(string game,string generator="coherent-v2:profile~iwe:build"){return new CompatibilityIdentity(game,"0.1.0",1,generator,"world");}
 static void Main(){
 foreach(var p in VerifiedGameProfiles.All){Check(VerifiedGameProfiles.Require(p.Role,3,40,p.Build,p.AssemblyHash)==p);Reject(()=>VerifiedGameProfiles.Require(p.Role,3,40,p.Build,"unknown"));Reject(()=>VerifiedGameProfiles.Require(p.Role,3,40,11,p.AssemblyHash));Reject(()=>VerifiedGameProfiles.Require(p.Role=="client"?"server":"client",3,40,p.Build,p.AssemblyHash));}
 Reject(()=>Identity("3.4.0 b10").RequireCompatible(Identity("3.4.0 b9")));
 Reject(()=>Identity("3.4.0 b9").RequireCompatible(Identity("3.4.0 b10")));
 Reject(()=>Identity("3.4.0 b10").RequireCompatible(Identity("3.4.0 b10","coherent-v2:other~iwe:build")));
 Reject(()=>Identity("3.4.0 b10").RequireCompatible(Identity("3.4.0 b10","coherent-v2:profile~iwe:other")));
 Identity("3.4.0 b10").RequireCompatible(Identity("3.4.0 b10"));Check(true);
 // A build that was accepted locally may talk to the same build, whatever its number.
 foreach(string game in new[]{"3.4.0 b11","3.5.0 b3","4.0.0 b1"}){Identity(game).RequireCompatible(Identity(game));Reject(()=>Identity(game).RequireCompatible(Identity("3.4.0 b10")));}
 string net=new string('a',12),rules=new string('b',12),build1=new string('1',24),build2=new string('2',24);Func<string,string,string,string> wire=WorldContract.Compose;
 Identity("3.4.0 b10",wire("coherent-v2:p",net+rules,build1)).RequireCompatible(Identity("3.4.0 b10",wire("coherent-v2:p",net+rules,build2)));Check(true);
 foreach(var other in new[]{wire("coherent-v2:q",net+rules,build1),wire("coherent-v2:p",new string('c',12)+rules,build1),wire("coherent-v2:p",net+new string('c',12),build1),"coherent-v2:p~iwe:"+build1,"coherent-v2:p","coherent-v2:p~c:","coherent-v2:p~c:"+net,"~b:x"})
 {string peer=other;Reject(()=>Identity("3.4.0 b10",wire("coherent-v2:p",net+rules,build1)).RequireCompatible(Identity("3.4.0 b10",peer)));Reject(()=>Identity("3.4.0 b10",peer).RequireCompatible(Identity("3.4.0 b10",wire("coherent-v2:p",net+rules,build1))));}
 Func<string,string> why=peer=>{try{WorldContract.Require(wire("coherent-v2:p",net+rules,build1),peer);return null;}catch(InvalidOperationException e){return e.Message;}};
 Check(why(wire("coherent-v2:q",net+rules,build2)).Contains("generator profile"));Check(why(wire("coherent-v2:p",new string('c',12)+rules,build2)).Contains("network format"));Check(why(wire("coherent-v2:p",net+new string('c',12),build2)).Contains("world rules differs (IWE builds 111111111111 and 222222222222)"));
 // Longest real identity: the contract always fits, the build name is dropped first.
 string longest="m8a1:"+new string('f',64)+":"+IweInfiniteWorld.GeneratorIdentity;Check(WorldContract.Compose(longest).Length<=WorldContract.MaximumLength);Check(WorldContract.Compose(longest).Contains("~b:"));Check(!WorldContract.Compose(longest+new string('x',8)).Contains("~b:"));Check(WorldContract.Current.Length==24);
 var r=new GeneratorIdentityRegistry();bool unreadyRejected=false;try{r.ResolveRequired("World/Save");}catch(InvalidOperationException){unreadyRejected=true;}Check(unreadyRejected);r.RegisterWorld("World/Save","coherent-v2:test");string key;using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("World/Save"))).Replace("-","").ToLowerInvariant();Check(r.Resolve(key,"fallback")=="coherent-v2:test");Check(r.Resolve("World/Save","fallback")=="coherent-v2:test");Check(r.ResolveRequired("World/Save")=="coherent-v2:test");
 Console.WriteLine("PASS version/profile/handshake: "+count+" assertions (offline)");
 }
}
