#if IWE_TERRAIN_CLIENT
using System;
using System.IO;
using InfiniteWorld.Generation;
using InfiniteWorld.Bridge;

namespace InfiniteWorld.Terrain.Experiment
{
 public static class LodClientSettings
 {
  private static LodGraphicsSettings saved;private static string path;
  public static int Revision{get;private set;}
  public static int SourceRevision{get;private set;}
  public static bool DebugOverrides{get{return Environment.GetEnvironmentVariable("IWE_LOD_DEBUG_OVERRIDES")=="1";}}
  public static void Initialize()
  {
   if(saved!=null)return;
   path=Path.Combine(GameIO.GetUserGameDataDir(),"IWE","client-lod.ini");string error;saved=LodGraphicsSettings.Load(path,out error);
   if(error!=null)GameLog.Info("IWE_LOD_CONFIG_DEFAULTS reason="+error);
  }
  public static LodGraphicsSettings Current
  {get{Initialize();var s=saved.Copy();if(DebugOverrides){
   string profile=Environment.GetEnvironmentVariable("IWE_LOD_QUALITY");if(!string.IsNullOrEmpty(profile))s=LodGraphicsSettings.Preset(profile);
   int radius;if(int.TryParse(Environment.GetEnvironmentVariable("IWE_LOD_RADIUS"),out radius))s.Radius=radius;
   string enabled=Environment.GetEnvironmentVariable("IWE_PROCEDURAL_LOD");if(enabled=="0")s.Enabled=false;
   s.Validate();
  }return s;}}
  public static void Apply(LodGraphicsSettings settings)
  {Initialize();settings.Validate();if(settings.Canonical==saved.Canonical)return;settings.Save(path);if(settings.Enabled!=saved.Enabled||settings.Radius!=saved.Radius||settings.Objects!=saved.Objects||settings.CacheTiles!=saved.CacheTiles||settings.Buildings!=saved.Buildings||settings.Transition!=saved.Transition||settings.NearDetail!=saved.NearDetail)SourceRevision++;saved=settings.Copy();Revision++;GameLog.Info("IWE_LOD_SETTINGS_APPLIED revision="+Revision+" sourceRevision="+SourceRevision+" profile="+saved.Profile+" radius="+saved.Radius+" generatorChanged=false");}
 }
}
#endif
