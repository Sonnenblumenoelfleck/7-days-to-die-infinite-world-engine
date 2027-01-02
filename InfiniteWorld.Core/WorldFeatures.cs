using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// Says before a world is opened whether this build can read everything IWE has stored in it. Two sources: a list beside the database with the kinds of
 /// data and their versions, and the names of the blocks and items that the game has noted for the save. Reads only, except Note.
 /// </summary>
 public static class WorldFeatures
 {
  /// <summary>Kinds of data and the newest version this build reads. Also read from the finished assembly by the launcher, so it stays one plain text.</summary>
  public const string Formats="IWE-DATA;seasons=1;farming=2;plants=3;water=1;climate=1;rooms=1;bloodmoon=1;weather=1;";
  public const string FileName="features.txt";private const string Header="IWE-FEATURES-1";
  private static readonly string[,] files={{"seasons","seasons.txt"},{"farming","farming.txt"},{"plants","farming-plants.bin"},{"water","farming-water.bin"},{"climate","climate.txt"},{"rooms","climate-state.bin"},{"bloodmoon","bloodmoon.txt"},{"weather","weather.txt"}};
  public static Dictionary<string,int> Known(string formats=Formats){return formats.Split(';').Skip(1).Where(p=>p.Length>0).Select(p=>p.Split('=')).ToDictionary(p=>p[0],p=>int.Parse(p[1],CultureInfo.InvariantCulture),StringComparer.Ordinal);}
  /// <summary>Null if the list is absent or everything in it can be read. Otherwise the reason, for an operator.</summary>
  public static string Problem(string folder,string formats=Formats)
  {
   string file=Path.Combine(folder,FileName);if(!File.Exists(file))return null;Dictionary<string,int> stored;
   try{stored=Read(file);}catch(InvalidDataException e){return "the list of stored IWE data is damaged ("+e.Message+"): "+file+"; restore it from the backup, nothing was changed";}
   var known=Known(formats);int v;var gap=stored.Where(s=>!known.TryGetValue(s.Key,out v)||v<s.Value).Select(s=>s.Key+" "+s.Value+(known.TryGetValue(s.Key,out v)?" (this build reads "+v+")":" (unknown to this build)")).ToArray();
   return gap.Length==0?null:"the world was used with a newer IWE build; it contains "+string.Join(", ",gap)+"; start it with that build or a newer one, nothing was changed";
  }
  private static Dictionary<string,int> Read(string file)
  {
   if(new FileInfo(file).Length>8192)throw new InvalidDataException("size");string text=File.ReadAllText(file);var t=StateText.Read(Header,text);var map=new Dictionary<string,int>(StringComparer.Ordinal);foreach(string l in text.Split('\n').Skip(1)){int e=l.IndexOf('=');if(e<=0||l.StartsWith("check=",StringComparison.Ordinal))continue;string name=l.Substring(0,e);map.Add(name,t.Int(name,1,1000000));}return map;
  }
  /// <summary>Writes the list for the files that exist now. Called after the world was accepted; an unchanged list is not written again.</summary>
  public static bool Note(string folder)
  {
   string file=Path.Combine(folder,FileName);var map=File.Exists(file)?Read(file):new Dictionary<string,int>(StringComparer.Ordinal);var known=Known();
   for(int i=0;i<files.GetLength(0);i++)if(File.Exists(Path.Combine(folder,files[i,1])))map[files[i,0]]=known[files[i,0]];if(map.Count==0)return false;
   string text=StateText.Write(Header,map.OrderBy(m=>m.Key,StringComparer.Ordinal).Select(m=>new KeyValuePair<string,string>(m.Key,m.Value.ToString(CultureInfo.InvariantCulture))));if(File.Exists(file)&&File.ReadAllText(file)==text)return false;AtomicFile.WriteText(file,text);return true;
  }
  /// <summary>Names from a list of the game (blockmappings.nim, itemmappings.nim): version, count, then number and name of each.</summary>
  public static string[] Names(byte[] data)
  {
   using(var r=new BinaryReader(new MemoryStream(data),Encoding.UTF8))
   try
   {
    int version=r.ReadInt32(),count=r.ReadInt32();if(version!=1||count<0||count>1000000)throw new InvalidDataException("version "+version+" count "+count);var names=new string[count];for(int i=0;i<count;i++){r.ReadInt32();names[i]=r.ReadString();}if(r.BaseStream.Position!=data.Length)throw new InvalidDataException("length");return names;
   }
   catch(EndOfStreamException e){throw new InvalidDataException("cut off",e);}catch(ArgumentException e){throw new InvalidDataException("text",e);}catch(FormatException e){throw new InvalidDataException("text",e);}
  }
  /// <summary>Names that a list of blocks or items of a mod declares.</summary>
  public static IEnumerable<string> Declared(string xml){foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xml,"<(?:block|item)\\s[^>]*?name=\"(IWE_[^\"]+)\""))yield return m.Groups[1].Value;}
  /// <summary>IWE names of a save that this installation does not have. Loading them would lose blocks, or stop the server in the middle of the world start.</summary>
  public static string Missing(string what,IEnumerable<string> used,Func<string,bool> exists)
  {
   var gone=used.Where(n=>n.StartsWith("IWE_",StringComparison.Ordinal)&&!exists(n)).OrderBy(n=>n,StringComparer.Ordinal).ToArray();if(gone.Length==0)return null;
   return "the save contains "+gone.Length+" IWE "+what+" that this build does not have: "+string.Join(", ",gone.Take(8))+(gone.Length>8?", ...":"")+"; start it with the build that has them, nothing was changed";
  }
 }
}
