using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Small state of a module as lines "name=value" below a header with its version, closed by a checksum.</summary>
 public sealed class StateText
 {
  public const int MaximumBytes=262144;private readonly Dictionary<string,string> values;private int asked;
  private StateText(Dictionary<string,string> values){this.values=values;}
  public static string Write(string header,IEnumerable<KeyValuePair<string,string>> lines)
  {
   var b=new StringBuilder(header).Append('\n');foreach(var l in lines){if(l.Key.IndexOfAny(new[]{'=','\n','\r'})>=0||l.Value==null||l.Value.IndexOfAny(new[]{'\n','\r'})>=0)throw new ArgumentException("State line "+l.Key);b.Append(l.Key).Append('=').Append(l.Value).Append('\n');}
   string body=b.ToString();return body+"check="+Check(body)+"\n";
  }
  private static string Check(string body){byte[] b=Encoding.UTF8.GetBytes(body);return BitConverter.ToString(AtomicFile.Hash(b,0,b.Length),0,16).Replace("-","").ToLowerInvariant();}
  /// <summary>Throws InvalidDataException for everything that was not written by Write with this header.</summary>
  public static StateText Read(string header,string text)
  {
   if(text==null||text.Length>MaximumBytes)throw new InvalidDataException("size");if(!text.StartsWith(header+"\n",StringComparison.Ordinal))throw new InvalidDataException("version");int at=text.LastIndexOf("\ncheck=",StringComparison.Ordinal)+1;if(at<=0||text.Substring(at)!="check="+Check(text.Substring(0,at))+"\n")throw new InvalidDataException("checksum");
   var map=new Dictionary<string,string>(StringComparer.Ordinal);foreach(string line in text.Substring(0,at).Split('\n').Skip(1)){if(line.Length==0)continue;int e=line.IndexOf('=');if(e<=0||map.ContainsKey(line.Substring(0,e)))throw new InvalidDataException("line");map.Add(line.Substring(0,e),line.Substring(e+1));}return new StateText(map);
  }
  public string Text(string name){string v;if(!values.TryGetValue(name,out v))throw new InvalidDataException("missing "+name);asked++;return v;}
  public bool Has(string name){return values.ContainsKey(name);}
  public long Long(string name,long minimum,long maximum){long v;if(!long.TryParse(Text(name),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v)||v<minimum||v>maximum)throw new InvalidDataException(name);return v;}
  public int Int(string name,int minimum,int maximum){return (int)Long(name,minimum,maximum);}
  public ulong Unsigned(string name){ulong v;if(!ulong.TryParse(Text(name),NumberStyles.None,CultureInfo.InvariantCulture,out v))throw new InvalidDataException(name);return v;}
  public bool Flag(string name){return Long(name,0,1)==1;}
  public double Number(string name,double minimum,double maximum){double v;if(!double.TryParse(Text(name),NumberStyles.Float,CultureInfo.InvariantCulture,out v)||!(v>=minimum&&v<=maximum))throw new InvalidDataException(name);return v;}
  /// <summary>A line nobody asked for belongs to another version.</summary>
  public void Finished(){if(asked!=values.Count)throw new InvalidDataException("unknown line");}
 }
 /// <summary>One file with the previous state next to it. A damaged file is never overwritten silently; a copy of it is kept.</summary>
 public sealed class StateFile
 {
  private readonly string path;public StateFile(string path){if(path==null)throw new ArgumentNullException("path");this.path=path;}
  public string Previous{get{return path+".previous";}}
  /// <summary>Default of T if nothing was stored. Throws InvalidDataException if what is there cannot be used.</summary>
  public T Load<T>(Func<string,T> parse,out bool recovered)where T:class
  {
   recovered=false;bool main=File.Exists(path),previous=File.Exists(Previous);if(!main&&!previous)return null;Exception problem=null;if(main)try{return parse(Read(path));}catch(InvalidDataException e){problem=e;}
   if(previous)try{var r=parse(Read(Previous));recovered=true;return r;}catch(InvalidDataException e){problem=problem??e;}throw new InvalidDataException(Path.GetFileName(path)+" is damaged and has no usable copy",problem);
  }
  private static string Read(string file){if(new FileInfo(file).Length>StateText.MaximumBytes)throw new InvalidDataException("size");return File.ReadAllText(file);}
  public void Save<T>(string text,Func<string,T> parse)where T:class
  {
   Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));if(File.Exists(path)){string old=null;try{old=Read(path);parse(old);}catch(InvalidDataException){string kept=path+".damaged";if(!File.Exists(kept))File.Copy(path,kept);old=null;}if(old!=null)AtomicFile.WriteText(Previous,old);}AtomicFile.WriteText(path,text);
  }
 }
 /// <summary>SplitMix64. The whole state is one number, so a stored generator goes on exactly where it stopped.</summary>
 public struct SavedRandom
 {
  public ulong State;public SavedRandom(ulong state){State=state;}
  public ulong Next(){ulong z=State+=0x9E3779B97F4A7C15UL;z=(z^z>>30)*0xBF58476D1CE4E5B9UL;z=(z^z>>27)*0x94D049BB133111EBUL;return z^z>>31;}
  /// <summary>Both ends included, every value equally likely.</summary>
  public int Range(int first,int last){if(last<first)throw new ArgumentOutOfRangeException("last");ulong n=(ulong)((long)last-first+1),limit=ulong.MaxValue-ulong.MaxValue%n,v;do v=Next();while(v>=limit);return (int)(first+(long)(v%n));}
  public double Unit(){return (Next()>>11)*(1.0/9007199254740992.0);}
 }
}
