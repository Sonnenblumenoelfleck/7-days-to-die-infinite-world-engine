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
 var r=new GeneratorIdentityRegistry();bool unreadyRejected=false;try{r.ResolveRequired("World/Save");}catch(InvalidOperationException){unreadyRejected=true;}Check(unreadyRejected);r.RegisterWorld("World/Save","coherent-v2:test");string key;using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("World/Save"))).Replace("-","").ToLowerInvariant();Check(r.Resolve(key,"fallback")=="coherent-v2:test");Check(r.Resolve("World/Save","fallback")=="coherent-v2:test");Check(r.ResolveRequired("World/Save")=="coherent-v2:test");
 Console.WriteLine("PASS version/profile/handshake: "+count+" assertions (offline)");
 }
}
