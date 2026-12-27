using System;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class Program
{
 static int Main(string[] args)
 {
  try{
   if(args.Length!=3)throw new ArgumentException("OUTPUT SEED SIZE");long seed=long.Parse(args[1]);int size=int.Parse(args[2]);string optionText=Environment.GetEnvironmentVariable("IWE_WORLDGEN_OPTIONS");var options=optionText==null?null:new WorldgenOptions(optionText);
   var profile=new CoherentProfile(seed,-size/2,-size/2,size/2,size/2,Environment.GetEnvironmentVariable("IWE_TERRAIN_SHAPE")??"balanced-v2",24,options);
   string regionalText=Environment.GetEnvironmentVariable("IWE_REGIONAL_SETTINGS");var regional=RegionalWorldSettings.Parse(regionalText??RegionalWorldSettings.Default.Canonical);
   if(options!=null)regional=options.Regional(regional.SizeDistribution);
   string traderText=Environment.GetEnvironmentVariable("IWE_TRADER_OPTIONS");if(!string.IsNullOrEmpty(traderText)){if(options==null)throw new ArgumentException("Traders need IWE_WORLDGEN_OPTIONS");regional=regional.With(TraderSettings.Parse(traderText,TraderSettings.ReadCatalogue(System.IO.File.ReadAllText(Environment.GetEnvironmentVariable("IWE_TRADER_CATALOGUE")))));}
   int cityDensity=options==null?int.Parse(Environment.GetEnvironmentVariable("IWE_CITY_DENSITY")??"65"):options["cityDensity"];
   var definition=new IweWorldDefinition(Guid.NewGuid().ToString(),"IWE_World_001",seed,size,profile.Fingerprint,DateTime.UtcNow.ToString("O"));
   IweWorldBootstrapper.Create(args[0],definition,profile,p=>Console.WriteLine("IWE_BOOTSTRAP_PROGRESS percent="+p),Environment.GetEnvironmentVariable("IWE_ADVANCED_WORLD")=="1",Environment.GetEnvironmentVariable("IWE_WORLD_FEATURES")=="1",cityDensity,regional);
   Console.WriteLine("IWE_BOOTSTRAP_RASTERS_READY id="+definition.Id+" profile="+profile.Fingerprint);return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
