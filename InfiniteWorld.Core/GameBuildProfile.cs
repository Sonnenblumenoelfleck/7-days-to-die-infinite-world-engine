using System;
namespace InfiniteWorld.Core
{
 public sealed class VerifiedMethod
 {
  public readonly int Token,Parameters;public readonly string Type,Name,IlHash,Signature;
  public VerifiedMethod(int token,string type,string name,int parameters,string ilHash,string signature){Token=token;Type=type;Name=name;Parameters=parameters;IlHash=ilHash;Signature=signature;}
 }
 public sealed class GameBuildProfile
 {
  public readonly string Role,AssemblyHash,UnityVersion;public readonly int Build;public readonly VerifiedMethod[] Methods;
  public GameBuildProfile(string role,int build,string hash,string unity,VerifiedMethod[] methods){Role=role;Build=build;AssemblyHash=hash;UnityVersion=unity;Methods=(VerifiedMethod[])methods.Clone();}
  public string GameVersion{get{return "3.4.0 b"+Build;}}
 }
 public static partial class VerifiedGameProfiles
 {
  /// <summary>The reviewed profile of exactly this assembly, or null.</summary>
  public static GameBuildProfile Find(GameIdentity g){foreach(var p in All)if(p.Role==g.Role&&g.Version.Major==3&&g.Version.Minor==40&&p.Build==g.Version.Build&&p.AssemblyHash==g.AssemblyHash&&p.UnityVersion==g.Unity)return p;return null;}
  public static GameBuildProfile Require(string role,int major,int minor,int build,string hash)
  {
   foreach(var p in All)if(p.Role==role&&major==3&&minor==40&&p.Build==build&&p.AssemblyHash==hash)return p;
   throw new InvalidOperationException("Unsupported game identity: role="+role+" version="+major+"/"+minor+" b"+build+" SHA256="+hash+". This role/build has no reviewed compatibility profile.");
  }
 }
}
