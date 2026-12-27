using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Security.Cryptography;using System.Text;
namespace InfiniteWorld.Core
{
 public struct GameVersionNumber
 {
  public readonly int Major,Minor,Build;public GameVersionNumber(int major,int minor,int build){Major=major;Minor=minor;Build=build;}
  /// <summary>The game stores 3.4.0 as major 3, minor 40.</summary>
  public override string ToString(){var c=CultureInfo.InvariantCulture;return Major.ToString(c)+"."+(Minor/10).ToString(c)+"."+(Minor%10).ToString(c)+" b"+Build.ToString(c);}
 }
 /// <summary>What IWE was built against, taken from one reviewed game assembly: code prints of the methods it attaches to or calls,
 /// enum values the compiler copied and save format constants. It is data next to the mod, so a reviewed
 /// change of the game is added here without compiling the mod again.</summary>
 public sealed class GameContract
 {
  public const string FileName="IWE.GameContract",Header="IWE-GAME-CONTRACT 1";
  /// <summary>Recorded value of a constant the reference does not have.</summary>
  public const string Missing="missing";
  public string Role,ReferenceHash,Unity;public GameVersionNumber Reference;
  public sealed class Method{public bool Static;public readonly HashSet<string> Prints=new HashSet<string>(StringComparer.Ordinal);}
  public readonly SortedDictionary<string,Method> Methods=new SortedDictionary<string,Method>(StringComparer.Ordinal);
  public readonly SortedDictionary<string,SortedDictionary<string,long>> Enums=new SortedDictionary<string,SortedDictionary<string,long>>(StringComparer.Ordinal);
  public readonly SortedDictionary<string,string> Literals=new SortedDictionary<string,string>(StringComparer.Ordinal);
  /// <summary>Changes of the save format do not stop the game itself, but an IWE world must not follow them unnoticed.</summary>
  public static readonly string[] WatchedLiterals={"Chunk::CurrentSaveVersion","Chunk::SupportedSaveVersion","WorldChunkCache::InvalidChunk","MarchingCubes::DensityAir","MarchingCubes::DensityTerrain"};
  /// <summary>Constants whose value the compiler copied into the mod.</summary>
  public static bool Compiled(string literal){return literal.StartsWith("MarchingCubes::",StringComparison.Ordinal);}
  public string Digest{get{return Hash(Body());}}
  private static bool Hex(string text){return text!=null&&text.Length==64&&text.All(x=>x>='0'&&x<='9'||x>='a'&&x<='f');}
  private static string Hash(string text){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(new UTF8Encoding(false).GetBytes(text))).Replace("-","").ToLowerInvariant();}
  private string Body()
  {
   var c=CultureInfo.InvariantCulture;var b=new StringBuilder(Header).Append('\n').Append("role\t").Append(Role).Append("\nreference\t").Append(ReferenceHash).Append('\t').Append(Reference.Major.ToString(c)).Append('\t').Append(Reference.Minor.ToString(c)).Append('\t').Append(Reference.Build.ToString(c)).Append("\nunity\t").Append(Unity).Append('\n');
   foreach(var m in Methods)foreach(string print in m.Value.Prints.OrderBy(p=>p,StringComparer.Ordinal))b.Append("method\t").Append(m.Value.Static?'S':'I').Append('\t').Append(print).Append('\t').Append(m.Key).Append('\n');
   foreach(var e in Enums)b.Append("enum\t").Append(e.Key).Append('\t').Append(string.Join(",",e.Value.Select(v=>v.Key+"="+v.Value.ToString(c)))).Append('\n');
   foreach(var l in Literals)b.Append("literal\t").Append(l.Key).Append('\t').Append(l.Value).Append('\n');return b.ToString();
  }
  public void Save(string path){string body=Body();AtomicFile.WriteText(path,body+"sha256\t"+Hash(body)+"\n");}
  public void Add(string signature,bool isStatic,string print){Method m;if(!Methods.TryGetValue(signature,out m))Methods.Add(signature,m=new Method{Static=isStatic});if(m.Static!=isStatic)throw new FormatException("Contradicting method kind: "+signature);m.Prints.Add(print??"-");}
  public void Merge(GameContract other)
  {
   foreach(var m in other.Methods)foreach(string print in m.Value.Prints)Add(m.Key,m.Value.Static,print);foreach(var e in other.Enums)Enums[e.Key]=e.Value;foreach(var l in other.Literals)Literals[l.Key]=l.Value;
  }
  public static GameContract Load(string path)
  {
   if(new FileInfo(path).Length>16777216)throw new InvalidDataException("Game contract too large.");return Parse(File.ReadAllText(path,new UTF8Encoding(false,true)));
  }
  public static GameContract Parse(string text)
  {
   int end=text.LastIndexOf("sha256\t",StringComparison.Ordinal);if(end<1||text[end-1]!='\n'||text.Substring(end+7).TrimEnd('\n')!=Hash(text.Substring(0,end)))throw new InvalidDataException("Game contract is damaged.");
   var lines=text.Substring(0,end-1).Split('\n');if(lines[0]!=Header)throw new InvalidDataException("Unknown game contract format.");var r=new GameContract();var c=CultureInfo.InvariantCulture;
   try
   {
    foreach(string line in lines.Skip(1))
    {
     var f=line.Split('\t');if(f.Length!=(f[0]=="reference"?5:f[0]=="method"?4:f[0]=="role"||f[0]=="unity"?2:3)||(f[0]=="role"&&r.Role!=null)||(f[0]=="unity"&&r.Unity!=null)||(f[0]=="reference"&&r.ReferenceHash!=null))throw new FormatException(f[0]);
     switch(f[0])
     {
      case "role":r.Role=f[1];break;case "unity":r.Unity=f[1];break;case "reference":r.ReferenceHash=f[1];r.Reference=new GameVersionNumber(int.Parse(f[2],c),int.Parse(f[3],c),int.Parse(f[4],c));break;
      case "method":if(f[1]!="S"&&f[1]!="I"||f[2]!="-"&&!Hex(f[2]))throw new FormatException(f[3]);r.Add(f[3],f[1]=="S",f[2]);break;case "literal":r.Literals.Add(f[1],f[2]);break;
      case "enum":var values=new SortedDictionary<string,long>(StringComparer.Ordinal);foreach(string v in f[2].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){int at=v.IndexOf('=');values.Add(v.Substring(0,at),long.Parse(v.Substring(at+1),c));}r.Enums.Add(f[1],values);break;
      default:throw new FormatException(f[0]);
     }
    }
   }catch(Exception e)when(e is FormatException||e is IndexOutOfRangeException||e is ArgumentException||e is OverflowException){throw new InvalidDataException("Game contract is not readable.",e);}
   if(r.Role!="server"&&r.Role!="client"||!Hex(r.ReferenceHash)||string.IsNullOrEmpty(r.Unity)||r.Methods.Count==0)throw new InvalidDataException("Game contract is incomplete.");return r;
  }
 }
}
