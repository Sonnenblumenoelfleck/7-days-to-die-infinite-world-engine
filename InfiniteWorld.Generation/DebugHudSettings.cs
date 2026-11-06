using System;using System.IO;using System.Globalization;
namespace InfiniteWorld.Generation
{
 public sealed class DebugHudSettings
 {
  public bool Enabled,Overlays;public int Detail=1,RefreshMs=500;public string Hotkey="F8",SnapshotKey="F9";
  public void Validate(){if(Detail<0||Detail>2||RefreshMs<100||RefreshMs>5000||Array.IndexOf(new[]{"F6","F7","F8","F9","F10","F11","F12"},Hotkey)<0||Array.IndexOf(new[]{"F6","F7","F8","F9","F10","F11","F12"},SnapshotKey)<0||Hotkey==SnapshotKey)throw new InvalidDataException("HUD config");}
  public string Canonical{get{Validate();return "IWE-HUD-1\nenabled="+(Enabled?1:0)+"\ndetail="+Detail+"\nrefreshMs="+RefreshMs+"\noverlays="+(Overlays?1:0)+"\nhotkey="+Hotkey+"\nsnapshot="+SnapshotKey+"\n";}}
  public static DebugHudSettings Parse(string text){var s=new DebugHudSettings();if(text==null||text.Length>4096||!text.StartsWith("IWE-HUD-1\n"))throw new InvalidDataException("HUD schema");foreach(var line in text.Split('\n')){int at=line.IndexOf('=');if(at<0)continue;string k=line.Substring(0,at),v=line.Substring(at+1).Trim();switch(k){case "enabled":if(v!="0"&&v!="1")throw new InvalidDataException();s.Enabled=v=="1";break;case "overlays":if(v!="0"&&v!="1")throw new InvalidDataException();s.Overlays=v=="1";break;case "detail":s.Detail=int.Parse(v,CultureInfo.InvariantCulture);break;case "refreshMs":s.RefreshMs=int.Parse(v,CultureInfo.InvariantCulture);break;case "hotkey":s.Hotkey=v;break;case "snapshot":s.SnapshotKey=v;break;}}s.Validate();return s;}
  public static DebugHudSettings Load(string path){try{if(!File.Exists(path)||new FileInfo(path).Length>4096)return new DebugHudSettings();return Parse(File.ReadAllText(path));}catch(IOException){return new DebugHudSettings();}catch(ArgumentException){return new DebugHudSettings();}catch(FormatException){return new DebugHudSettings();}catch(OverflowException){return new DebugHudSettings();}}
  public void Save(string path){string value=Canonical;Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,value);if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 }
}
