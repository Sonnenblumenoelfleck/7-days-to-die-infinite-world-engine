using System;using System.IO;using System.Security.Cryptography;using InfiniteWorld.Core;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 // Optional server-specific, public metadata installed with the client mod.
 // No launcher, test marker, graphics override or automatic connection.
 internal static class MultiplayerClientContext
 {
  public static string Root{get;private set;}
#if IWE_TERRAIN_CLIENT
  private static readonly string[] files={".iwe-world",".iwe-coherent-profile",".iwe-advanced-profile",".iwe-infinite"};
#endif
  public static void Prepare()
  {
#if IWE_TERRAIN_CLIENT
   if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IWE_NATIVE_TERRAIN")))return;
   string mod=Path.GetDirectoryName(typeof(MultiplayerClientContext).Assembly.Location),bundle=Path.Combine(mod,"ClientWorld");
   if(!Directory.Exists(bundle))return;
   var definition=IweWorldDefinition.Parse(Read(bundle,".iwe-world",2048));var profile=CoherentProfile.Parse(Read(bundle,".iwe-coherent-profile",16384));string advanced=Read(bundle,".iwe-advanced-profile",32768),infinite=Read(bundle,".iwe-infinite",8192);
   if(definition.Seed!=profile.Seed||definition.ProfileFingerprint!=profile.Fingerprint||profile.MinX!= -definition.Size/2||profile.MaxX!=definition.Size/2||profile.MinZ!= -definition.Size/2||profile.MaxZ!=definition.Size/2||infinite!=IweInfiniteWorld.Configuration)throw new InvalidDataException("Client world identity/profile mismatch.");
   bool features=AdvancedWorldProfile.HasFeatures(advanced);if(advanced!=AdvancedWorldProfile.Canonical(profile,features,AdvancedWorldProfile.CityDensity(advanced),RegionalWorldSettings.FromProfile(advanced)))throw new InvalidDataException("Client generator implementation mismatch; install matching server client package.");
   string radiation=Path.Combine(bundle,"radiation.png");using(var hash=SHA256.Create())using(var stream=File.OpenRead(radiation))if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!="b044152915ed6e34cd342174a7d462451ea9089d252ea369c566dfa50ba27ffe")throw new InvalidDataException("Client radiation contract mismatch.");
   string root=Path.Combine(GameIO.GetUserGameDataDir(),"IWE","MultiplayerWorlds",definition.Id,profile.Fingerprint);Directory.CreateDirectory(root);Directory.CreateDirectory(Path.Combine(root,"userdata"));string data=Path.Combine(root,"runtime","Data","Worlds",definition.Name);Directory.CreateDirectory(data);
   foreach(string name in files){CopyImmutable(Path.Combine(bundle,name),Path.Combine(root,name));CopyImmutable(Path.Combine(bundle,name),Path.Combine(data,name));}CopyImmutable(radiation,Path.Combine(data,"radiation.png"));
   // Diagnostics read only mod identities from the real installed directory.
   string mods=Path.Combine(root,"runtime","Mods");foreach(string name in new[]{"InfiniteWorldEngine","ZZ_InfiniteWorldTerrain"}){string directory=Path.Combine(mods,name);Directory.CreateDirectory(directory);CopyImmutable(Path.Combine(Path.GetDirectoryName(mod),name,"ModInfo.xml"),Path.Combine(directory,"ModInfo.xml"));}
   Root=root;Environment.SetEnvironmentVariable("IWE_TEST_ROOT",root);Environment.SetEnvironmentVariable("IWE_NATIVE_TERRAIN","coherent-v2");Environment.SetEnvironmentVariable("IWE_ADVANCED_WORLD","1");Environment.SetEnvironmentVariable("IWE_INFINITE_WORLD","1");Environment.SetEnvironmentVariable("IWE_WORLD_FEATURES",features?"1":"0");Environment.SetEnvironmentVariable("IWE_PROCEDURAL_LOD","1");
   InfiniteWorld.Bridge.GameLog.Info("MULTIPLAYER_CLIENT_CONFIGURED world="+definition.Id+" profile="+profile.Fingerprint+" autoConnect=false graphicsUnchanged=true");
#endif
  }
  public static bool Owns(string root){return Root!=null&&Path.GetFullPath(root)==Root;}
  public static string SessionData(string root){return Owns(root)?Path.Combine(root,"userdata"):GameIO.GetUserGameDataDir();}
  private static string Read(string root,string name,int max){var file=new FileInfo(Path.Combine(root,name));if(file.Length>max)throw new InvalidDataException("Client metadata exceeds budget");return File.ReadAllText(file.FullName);}
  private static void CopyImmutable(string from,string to){byte[] bytes=File.ReadAllBytes(from);if(File.Exists(to)){byte[] existing=File.ReadAllBytes(to);if(Convert.ToBase64String(existing)!=Convert.ToBase64String(bytes))throw new InvalidDataException("Cached client metadata differs; refusing to overwrite "+Path.GetFileName(to));return;}try{using(var stream=new FileStream(to,FileMode.CreateNew,FileAccess.Write,FileShare.Read))stream.Write(bytes,0,bytes.Length);}catch(IOException){if(!File.Exists(to)||Convert.ToBase64String(File.ReadAllBytes(to))!=Convert.ToBase64String(bytes))throw;}}
 }
}
