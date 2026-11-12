using System;
using System.Collections.Generic;
using System.Text;
namespace InfiniteWorld.Protocol
{
 /// <summary>Optional generator identities use the existing handshake: no additional native packet IDs.</summary>
 public sealed class GeneratorIdentityRegistry
 {
  private readonly object gate=new object();private readonly Dictionary<string,string> values=new Dictionary<string,string>(StringComparer.Ordinal);
  public void Register(string world,string version)
  {
   if(string.IsNullOrWhiteSpace(world)||string.IsNullOrWhiteSpace(version)||Encoding.UTF8.GetByteCount(world)>128||Encoding.UTF8.GetByteCount(version)>128)throw new ArgumentException("Bounded world/generator identity required.");
   lock(gate){string old;if(values.TryGetValue(world,out old)){if(old!=version)throw new InvalidOperationException("Conflicting generator identity.");return;}if(values.Count>=16)throw new InvalidOperationException("Generator identity registry full.");values.Add(world,version);}
  }
  public void RegisterWorld(string world,string version)
  {
   Register(world,version);
   using(var sha=System.Security.Cryptography.SHA256.Create())
    Register(BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(world))).Replace("-", "").ToLowerInvariant(),version);
  }
  public string ResolveRequired(string world){string version=Resolve(world,null);if(version==null)throw new InvalidOperationException("IWE terrain runtime did not finish initialization; refusing a world without its required adapters.");return version;}
  public string Resolve(string world,string fallback){lock(gate){string version;return values.TryGetValue(world,out version)?version:fallback;}}
 }
}
