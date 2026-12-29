using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace InfiniteWorld.Generation
{
 public sealed class LodGraphicsSettings
 {
  public bool Enabled=true,AutoWorkers=true;
  // Ephemeral admission decision, not a saved setting or a benchmark switch.
  public bool BackgroundGenerationAllowed=true;
  public int GenerationPerformance=1,TargetFps=60;
  public string Profile="Balanced";
  /// <summary>Trees and plants: 0 off, 1..4 how many of them are drawn as real models.</summary>
  public int Objects=2;
  /// <summary>Real block shapes close to the player: 0..3.</summary>
  public int Buildings=1;
  /// <summary>First level behind the loaded chunks, with the meshes of the game itself: 0 Performance, 1 Balanced, 2 Quality, 3 Near Native. See NearRing.</summary>
  public int NearDetail=1;
  /// <summary>0 off, 1 terrain, 2 trees and buildings as well, 3 real shadows of near buildings, 4 and of near trees.</summary>
  public int Shadows=2;
  /// <summary>How early detailed models are prepared behind the edge of the loaded chunks: 0..2.</summary>
  public int Transition=1;
  /// <summary>0 keeps the haze of the game, 1 thins it in clear weather so that the chosen distance can be seen.</summary>
  public int Haze=1;
  public int Radius=4096,Geometry=1,Material=1,Workers=2,Uploads=2,CacheTiles=128,TileBudget=256;
  public LodGraphicsSettings Copy(){return (LodGraphicsSettings)MemberwiseClone();}
  public static LodGraphicsSettings Preset(string name)
  {
   var q=LodQualitySettings.Parse(name);var s=new LodGraphicsSettings{Profile=q.Name,Radius=q.DefaultRadius,Workers=q.Workers,Uploads=q.Uploads};
   if(q.Name=="Performance"){s.Geometry=0;s.Material=0;s.Objects=1;s.Buildings=0;s.NearDetail=0;s.Shadows=1;s.Transition=0;s.CacheTiles=64;s.TileBudget=128;}
   if(q.Name=="Quality"||q.Name=="Ultra"){bool ultra=q.Name=="Ultra";s.Geometry=2;s.Material=2;s.Objects=ultra?4:3;s.Buildings=ultra?3:2;s.NearDetail=ultra?3:2;s.Shadows=ultra?4:3;s.Transition=ultra?2:1;s.CacheTiles=ultra?512:256;s.Uploads=ultra?4:3;}
   return s;
  }
  public void Validate()
  {
   if(Array.IndexOf(new[]{"Performance","Balanced","Quality","Ultra","Custom"},Profile)<0)throw new InvalidDataException("Invalid graphics profile");
   if(GenerationPerformance<0||GenerationPerformance>3||TargetFps<30||TargetFps>144)throw new InvalidDataException("Invalid generation budget");
   if(Array.IndexOf(new[]{1024,2048,4096,8192,16384},Radius)<0||Objects<0||Objects>4||Buildings<0||Buildings>3||NearDetail<0||NearDetail>3||Shadows<0||Shadows>4||Transition<0||Transition>2||Haze<0||Haze>1||Geometry<0||Geometry>2||Material<0||Material>2||Workers<1||Workers>24||Uploads<1||Uploads>4||CacheTiles<32||CacheTiles>512||TileBudget<128||TileBudget>256)throw new InvalidDataException("Invalid IWE graphics setting");
  }
  public string Canonical
  {get{Validate();return "IWE-LOD-1\nenabled="+(Enabled?"1":"0")+"\nprofile="+Profile+"\nradius="+Radius+"\ngeometry="+Geometry+"\nmaterial="+Material+"\nworkers="+Workers+"\nuploads="+Uploads+"\ncache="+CacheTiles+"\ntiles="+TileBudget+"\nobjects="+Objects+"\nbuildings="+Buildings+"\nnearDetail="+NearDetail+"\nshadows="+Shadows+"\ntransition="+Transition+"\nhaze="+Haze+"\nautoWorkers="+(AutoWorkers?1:0)+"\ngenerationPerformance="+GenerationPerformance+"\ntargetFps="+TargetFps+"\n";}}
  public static LodGraphicsSettings Parse(string text)
  {
   if(text==null||text.Length>4096)throw new InvalidDataException("Bounded graphics config required");
   var lines=text.Split('\n');if(lines[0].TrimEnd('\r')!="IWE-LOD-1")throw new InvalidDataException("Unsupported graphics schema");
   var values=new Dictionary<string,string>();for(int i=1;i<lines.Length;i++){var line=lines[i].TrimEnd('\r');if(line=="")continue;int eq=line.IndexOf('=');if(eq<1)throw new InvalidDataException("Malformed graphics config");values.Add(line.Substring(0,eq),line.Substring(eq+1));}
   string preset;var s=values.TryGetValue("profile",out preset)&&preset!="Custom"?Preset(preset):new LodGraphicsSettings();
   foreach(var value in values){int n;switch(value.Key){
    case "profile":s.Profile=value.Value;break;
    case "enabled":if(value.Value!="0"&&value.Value!="1")throw new InvalidDataException("Invalid enabled flag");s.Enabled=value.Value=="1";break;
    case "autoWorkers":case "generationPerformance":case "targetFps":case "objects":case "buildings":case "nearDetail":case "shadows":case "transition":case "haze":case "radius":case "geometry":case "material":case "workers":case "uploads":case "cache":case "tiles":
     if(!int.TryParse(value.Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n))throw new InvalidDataException("Invalid number");
     switch(value.Key){case "autoWorkers":if(n<0||n>1)throw new InvalidDataException("Invalid auto workers flag");s.AutoWorkers=n==1;break;case "generationPerformance":s.GenerationPerformance=n;break;case "targetFps":s.TargetFps=n;break;case "objects":s.Objects=n;break;case "buildings":s.Buildings=n;break;case "nearDetail":s.NearDetail=n;break;case "shadows":s.Shadows=n;break;case "transition":s.Transition=n;break;case "haze":s.Haze=n;break;case "radius":s.Radius=n;break;case "geometry":s.Geometry=n;break;case "material":s.Material=n;break;case "workers":s.Workers=n;break;case "uploads":s.Uploads=n;break;case "cache":s.CacheTiles=n;break;case "tiles":s.TileBudget=n;break;}break;
   }}s.Validate();return s;
  }
  public static LodGraphicsSettings Load(string path,out string error)
  {
   error=null;if(!File.Exists(path))return new LodGraphicsSettings();
   try{if(new FileInfo(path).Length>4096)throw new InvalidDataException("Graphics config too large");return Parse(File.ReadAllText(path));}
   catch(Exception ex){if(!(ex is IOException||ex is InvalidDataException||ex is ArgumentException||ex is FormatException))throw;error=ex.Message;return new LodGraphicsSettings();}
  }
  public void Save(string path)
  {
   string text=Canonical;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
   string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    byte[] bytes=new UTF8Encoding(false).GetBytes(text);stream.Write(bytes,0,bytes.Length);stream.Flush(true);
   }if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);}
   finally{if(File.Exists(temporary))File.Delete(temporary);}
  }
 }
}
