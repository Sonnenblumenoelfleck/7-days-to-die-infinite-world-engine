using System;using InfiniteWorld.Core;using InfiniteWorld.Generation;
class Program
{
 static int Main(string[] args){try{if(args.Length!=3)throw new ArgumentException("OUTPUT SEED SIZE");long seed=long.Parse(args[1]);int size=int.Parse(args[2]);var profile=new CoherentProfile(seed,-size/2,-size/2,size/2,size/2);var definition=new IweWorldDefinition(Guid.NewGuid().ToString(),"IWE_World_001",seed,size,profile.Fingerprint,DateTime.UtcNow.ToString("O"));IweWorldBootstrapper.Create(args[0],definition,profile,p=>Console.WriteLine("IWE_BOOTSTRAP_PROGRESS percent="+p),Environment.GetEnvironmentVariable("IWE_ADVANCED_WORLD")=="1",Environment.GetEnvironmentVariable("IWE_WORLD_FEATURES")=="1",int.Parse(Environment.GetEnvironmentVariable("IWE_CITY_DENSITY")??"65"));Console.WriteLine("IWE_BOOTSTRAP_RASTERS_READY id="+definition.Id+" profile="+profile.Fingerprint);return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
