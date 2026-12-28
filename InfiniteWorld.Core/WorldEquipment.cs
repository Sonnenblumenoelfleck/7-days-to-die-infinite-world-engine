using System;using System.IO;using System.Linq;using System.Security.Cryptography;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>Equipment system of a world. Modern is the unchanged game.</summary>
 public enum EquipmentMode{Modern,Classic}
 /// <summary>
 /// Reads what the dashboard has fixed for a world, and keeps a world closed while its data are being changed. The server asks before the game opens
 /// the save, so a start past the dashboard is stopped as well.
 /// </summary>
 public static class WorldEquipment
 {
  public const string ModeFile=".iwe-equipment",MaintenanceFile=".iwe-maintenance",Contract="classic-equipment-v1";
  /// <summary>The settings that make the classic system, in the runtime of one world. Its seal lists every file.</summary>
  public const string Module="ZY_IweClassicEquipment",SealFile="IWE.ClassicEquipment";
  private static string Hash(byte[] data){using(var sha=SHA256.Create())return string.Concat(sha.ComputeHash(data).Select(b=>b.ToString("x2")));}
  private static string[] Files(string module){int n=module.TrimEnd('/','\\').Length+1;return Directory.GetFiles(module,"*",SearchOption.AllDirectories).Select(f=>f.Substring(n).Replace('\\','/')).Where(f=>f!=SealFile).OrderBy(f=>f,StringComparer.Ordinal).ToArray();}
  public static string Seal(string module){return "IWE-CLASSIC-MODULE-1\ncontract="+Contract+"\n"+string.Concat(Files(module).Select(f=>Hash(File.ReadAllBytes(Path.Combine(module,f)))+"  "+f+"\n"));}
  /// <summary>Null if the module of this runtime fits the world. Items that only one of the two systems knows would be dropped by the game when a chest or a player is loaded.</summary>
  private static string ModuleProblem(string root,EquipmentMode mode)
  {
   string module=Path.Combine(root,"runtime/Mods",Module),seal=Path.Combine(module,SealFile);bool there=Directory.Exists(module);
   if(mode==EquipmentMode.Modern)return there?"the classic equipment module is installed, but this world uses the modern system":null;
   if(!there)return "this world uses the classic equipment system, but its module is missing: "+module;return File.Exists(seal)&&File.ReadAllText(seal)==Seal(module)?null:"the classic equipment module of this world is changed or incomplete: "+module;
  }
  public static string Text(string world,EquipmentMode mode,string acknowledged=null)
  {
   string body="IWE-EQUIPMENT-1\nworld="+world+"\nmode="+(mode==EquipmentMode.Classic?"classic":"modern")+"\ncontract="+(mode==EquipmentMode.Classic?Contract:"game")+"\n"+(string.IsNullOrEmpty(acknowledged)?"":"acknowledged="+acknowledged+"\n");
   using(var sha=SHA256.Create())return body+"sha256="+string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(body)).Select(b=>b.ToString("x2")))+"\n";
  }
  /// <summary>A world without the file is older than this choice. InvalidDataException: damaged, or it belongs to another world.</summary>
  public static EquipmentMode Read(string root,string world)
  {
   string path=Path.Combine(root,ModeFile);if(!File.Exists(path))return EquipmentMode.Modern;if(new FileInfo(path).Length>4096)throw new InvalidDataException("Equipment system of the world");string text=File.ReadAllText(path),given=null;foreach(string line in text.Split('\n'))if(line.StartsWith("acknowledged=",StringComparison.Ordinal))given=line.Substring(13);
   foreach(EquipmentMode mode in Enum.GetValues(typeof(EquipmentMode)))if(text==Text(world,mode,given))return mode;throw new InvalidDataException("The equipment system of this world is damaged or belongs to another world: "+path);
  }
  /// <summary>Null if the world may be opened.</summary>
  public static string StartProblem(string root,string world)
  {
   if(File.Exists(Path.Combine(root,MaintenanceFile)))return "a backup, migration or restore of this world has not been completed; finish or undo it in the dashboard";
   try{return ModuleProblem(root,Read(root,world));}catch(InvalidDataException e){return e.Message;}
  }
 }
}
