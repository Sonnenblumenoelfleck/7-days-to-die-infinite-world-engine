using System;using System.IO;using System.Globalization;using System.Collections.Generic;using System.Text.RegularExpressions;
namespace InfiniteWorld.Core
{
 public interface IWorldMetadataPersistence { long ReadCommittedRun(IweWorldDefinition definition); void CommitRun(long previous,long current); }
 /// <summary>Immutable identity. Native .7rg files own block mutations; this is the bootstrap contract.</summary>
 public sealed class IweWorldDefinition
 {
  public const string Header="IWE-WORLD-1";
  public readonly string Id,Name,ProfileFingerprint,CreatedUtc;
  public readonly long Seed;public readonly int Size;
  public IweWorldDefinition(string id,string name,long seed,int size,string profile,string created)
  {
   Guid guid;if(!Guid.TryParse(id,out guid)||!Regex.IsMatch(name??"","^IWE_[A-Za-z0-9_]{1,48}$")||seed<int.MinValue||seed>int.MaxValue||size!=1024&&size!=2048&&size!=4096||!Regex.IsMatch(profile??"","^[a-f0-9]{64}$"))throw new ArgumentException("Invalid standalone bootstrap identity.");
   DateTime parsed;if(!DateTime.TryParse(created,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out parsed))throw new ArgumentException("Invalid creation time.");
   Id=guid.ToString("D");Name=name;Seed=seed;Size=size;ProfileFingerprint=profile;CreatedUtc=created;
  }
  public string NativeSaveName{get{return "IWE_"+ProfileFingerprint.Substring(0,16);}}
  public string Canonical{get{return Header+"\nid="+Id+"\nname="+Name+"\nseed="+Seed.ToString(CultureInfo.InvariantCulture)+"\nsize="+Size+"\nalgorithm=coherent-v2\nprofile="+ProfileFingerprint+"\ncreatedUtc="+CreatedUtc+"\nimplementation="+BuildIdentity.TerrainAlgorithmId+"\nstatus=raster-ready\n";}}
  public static IweWorldDefinition Parse(string text)
  {
   if(text==null||text.Length>2048)throw new ArgumentException("Bounded world identity required.");var lines=text.Split('\n');if(lines[0]!=Header)throw new ArgumentException("Unknown world format.");var d=new Dictionary<string,string>();for(int i=1;i<lines.Length;i++){if(lines[i]=="")continue;int eq=lines[i].IndexOf('=');if(eq<1||d.ContainsKey(lines[i].Substring(0,eq)))throw new ArgumentException("Malformed world identity.");d.Add(lines[i].Substring(0,eq),lines[i].Substring(eq+1));}
   if(d.Count!=9||d["implementation"]!=BuildIdentity.TerrainAlgorithmId||d["algorithm"]!="coherent-v2"||d["status"]!="raster-ready")throw new ArgumentException("Unsupported generator/status.");return new IweWorldDefinition(d["id"],d["name"],long.Parse(d["seed"],CultureInfo.InvariantCulture),int.Parse(d["size"],CultureInfo.InvariantCulture),d["profile"],d["createdUtc"]);
  }
  public static IweWorldDefinition FromRoot(string root){return string.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,".iwe-world"))?null:Parse(File.ReadAllText(Path.Combine(root,".iwe-world")));}
 }
}
