using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>Which game versions have run a world. Informs only: no world is converted or refused because of it.</summary>
 public static class WorldRuntimeHistory
 {
  private const int Limit=200;
  /// <summary>The world has run before, but its database is gone. A new one would start silently at the first run.</summary>
  public static bool DatabaseMissing(string path,string database){return !File.Exists(database)&&File.Exists(path)&&File.ReadAllLines(path).Any(l=>l.Split('\t').Length==4);}
  /// <summary>Adds a line when the game file changed. Returns the previous version then, otherwise null.</summary>
  public static string Note(string path,string version,string assemblyHash,string build)
  {
   var lines=File.Exists(path)?File.ReadAllLines(path).Where(l=>l.Split('\t').Length==4).ToList():new List<string>();var last=lines.Count==0?null:lines[lines.Count-1].Split('\t');if(last!=null&&last[1]==version&&last[2]==assemblyHash)return null;
   lines.Add(string.Join("\t",DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture),version,assemblyHash,build));AtomicFile.WriteText(path,string.Join("\n",lines.Skip(Math.Max(0,lines.Count-Limit)))+"\n");return last==null?null:last[1];
  }
 }
}
