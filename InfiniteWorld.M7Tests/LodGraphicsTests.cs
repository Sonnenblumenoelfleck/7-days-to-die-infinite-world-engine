using System;
using System.IO;
using System.Linq;
using InfiniteWorld.Generation;
static class LodGraphicsTests
{
 static int n;
 static void Check(bool c,string message){n++;if(!c)throw new Exception(message);}
 public static int Run()
 {
  string root=Path.Combine(Path.GetTempPath(),"iwe-graphics-"+Guid.NewGuid().ToString("N")),path=Path.Combine(root,"client-lod.ini");
  try{
   string error;var defaults=LodGraphicsSettings.Load(path,out error);Check(error==null&&defaults.Profile=="Balanced","missing graphics defaults");
   foreach(string preset in new[]{"Performance","Balanced","Quality","Ultra"}){
    var s=LodGraphicsSettings.Preset(preset);s.Save(path);var restored=LodGraphicsSettings.Load(path,out error);
    Check(error==null&&s.Canonical==restored.Canonical,"atomic settings roundtrip");
   }
   var custom=LodGraphicsSettings.Preset("Quality");custom.Profile="Custom";custom.Radius=2048;custom.Material=0;custom.Enabled=false;custom.Save(path);
   Check(LodGraphicsSettings.Load(path,out error).Canonical==custom.Canonical,"custom values survive restart");
   File.WriteAllText(path,"IWE-LOD-1\nprofile=Performance\n");var migrated=LodGraphicsSettings.Load(path,out error);Check(error==null&&migrated.Geometry==0&&migrated.Radius==2048,"missing values follow preset defaults");
   foreach(string bad in new[]{"garbage","IWE-LOD-99\n","IWE-LOD-1\nradius=5\n","IWE-LOD-1\nuploads=100\n","IWE-LOD-1\nenabled=2\n","IWE-LOD-1\nradius=2048\nradius=4096\n"}){
    File.WriteAllText(path,bad);var recovered=LodGraphicsSettings.Load(path,out error);Check(error!=null&&recovered.Profile=="Balanced"&&File.ReadAllText(path)==bad,"corrupt config defaults without overwriting evidence");
   }
   Check(!Directory.GetFiles(root,"*.tmp").Any(),"no abandoned temporary config files");
   var profile=new CoherentProfile(414141);string fingerprint=AdvancedWorldProfile.Fingerprint(profile);
   foreach(int radius in new[]{1024,2048,4096,8192,16384}){
    var plan=ProceduralLodPlanner.PlanBudgeted(-6145,3051,radius,128);Check(plan.Length<=128,"GPU active tile budget");
    for(int z=-radius;z<=radius;z+=radius/8)for(int x=-radius;x<=radius;x+=radius/8){
     if((long)x*x+(long)z*z>(long)radius*radius)continue;long gx=-6145+x,gz=3051+z;
     Check(plan.Count(t=>gx>=t.OriginX&&gx<t.OriginX+t.Size&&gz>=t.OriginZ&&gz<t.OriginZ+t.Size)==1,"budget coarsening preserves complete nonoverlapping coverage");
    }
   }
   var low=LodQualitySettings.FromGraphics(LodGraphicsSettings.Preset("Performance"));var high=LodQualitySettings.FromGraphics(LodGraphicsSettings.Preset("Quality"));
   Check(low.NearCells<high.NearCells&&low.Workers<=high.Workers&&low.Uploads<=high.Uploads,"settings affect real geometry and scheduling parameters");
   Check(fingerprint==AdvancedWorldProfile.Fingerprint(profile),"graphics persistence leaves world fingerprint intact");
   Console.WriteLine("PASS graphics configuration/budgets: "+n+" checks (UI/GPU separate)");return n;
  }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
}
