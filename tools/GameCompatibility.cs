// Offline use of the check that the mod itself runs at start (InfiniteWorld.Core.CompatibilityCheck).
// Loads the game assembly for reflection only: no game code is executed and nothing is written, except by "record".
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Reflection;using System.Text;using System.Text.RegularExpressions;using InfiniteWorld.Core;
static class GameCompatibility
{
 private const string Usage="Usage: IWE.Compatibility.exe check ROLE GAME_DIR MOD_DIR... [--approval CODE] [--text] [--as-unreviewed]\n       IWE.Compatibility.exe record ROLE GAME_DIR MOD_DIR... [--with MOD_DIR]";
 private static string Unity(string data)
 {
  foreach(string name in new[]{"data.unity3d","globalgamemanagers"}){string path=Path.Combine(data,name);if(!File.Exists(path))continue;var head=new byte[256];int n;using(var f=File.OpenRead(path))n=f.Read(head,0,head.Length);var m=Regex.Match(Encoding.ASCII.GetString(head,0,n),@"[0-9]{4}\.[0-9]+\.[0-9]+[abfp][0-9]+");if(m.Success)return m.Value;}
  throw new InvalidDataException("Unity version not found in "+data);
 }
 private static int Main(string[] args)
 {
  try
  {
   var rest=args.ToList();string approval=null;int at=rest.IndexOf("--approval");if(at>=0){approval=rest[at+1];rest.RemoveRange(at,2);}string with=null;at=rest.IndexOf("--with");if(at>=0){with=Path.GetFullPath(rest[at+1]);rest.RemoveRange(at,2);}bool text=rest.Remove("--text"),strict=rest.Remove("--as-unreviewed");
   if(rest.Count<4||rest[0]!="check"&&rest[0]!="record"||rest[1]!="server"&&rest[1]!="client"){Console.Error.WriteLine(Usage);return 2;}
   string role=rest[1],root=Path.GetFullPath(rest[2]),data=Path.Combine(root,role=="server"?"7DaysToDieServer_Data":"7DaysToDie_Data"),managed=Path.Combine(data,"Managed");var folders=rest.Skip(3).Select(Path.GetFullPath).ToArray();
   var search=new[]{managed}.Concat(folders).Concat(with==null?new string[0]:new[]{with}).Concat(Directory.Exists(Path.Combine(root,"Mods"))?Directory.GetDirectories(Path.Combine(root,"Mods")):new string[0]).ToArray();
   AppDomain.CurrentDomain.AssemblyResolve+=(sender,e)=>{string file=new AssemblyName(e.Name).Name+".dll";foreach(string folder in search){string path=Path.Combine(folder,file);if(File.Exists(path))return Assembly.LoadFrom(path);}return null;};
   string gamePath=Path.Combine(managed,CompatibilityCheck.GameAssembly+".dll");var game=Assembly.LoadFrom(gamePath);var identity=new GameIdentity(role,CompatibilityCheck.Version(game),CompatibilityCheck.FileHash(gamePath),Unity(data));
   Func<string,Assembly[]> mods=folder=>Directory.GetFiles(folder,"InfiniteWorld.*.dll").OrderBy(p=>p,StringComparer.Ordinal).Select(Assembly.LoadFrom).Where(CompatibilityCheck.UsesGame).ToArray();
   if(rest[0]=="record")
   {
    foreach(string folder in folders){var parts=mods(folder);var contract=CompatibilityCheck.Record(identity,game,parts,parts.Any(m=>m.GetName().Name==CompatibilityCheck.PatchAssembly)?GameCapabilities.Patches:new GamePatch[0]);contract.Save(Path.Combine(folder,GameContract.FileName));Console.WriteLine("Recorded "+contract.Methods.Count+" methods, "+contract.Enums.Count+" enums from V"+identity.Version+" "+role+" for "+Path.GetFileName(folder));}
    return 0;
   }
   var check=new CompatibilityCheck(identity,game,asUnreviewed:strict);// Same order as in the game: folder by folder, the bridge with its list of compiled values first.
   var starts=new List<CompatibilityDecision>();foreach(string folder in folders){check.Use(folder);foreach(var mod in mods(folder).OrderByDescending(m=>m.GetName().Name=="InfiniteWorld.Bridge"))check.Add(mod);starts.Add(check.Decide(approval));}
   var decision=CompatibilityCheck.Combine(starts.ToArray());Console.WriteLine(text?decision.Text():decision.Json());return decision.WorldAllowed?0:3;
  }
  catch(Exception e){Console.Error.WriteLine("Compatibility check failed: "+e.GetType().Name+": "+e.Message);return 1;}
 }
}
