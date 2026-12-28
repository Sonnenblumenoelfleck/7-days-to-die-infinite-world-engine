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
  /// <summary>No module of IWE makes the classic system playable yet. A world that needs it must not be opened with the modern one: the game would drop items it does not know.</summary>
  public const bool ClassicAvailable=false;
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
   try{return Read(root,world)==EquipmentMode.Classic&&!ClassicAvailable?"this world uses the classic equipment system, which this build cannot run":null;}catch(InvalidDataException e){return e.Message;}
  }
 }
}
